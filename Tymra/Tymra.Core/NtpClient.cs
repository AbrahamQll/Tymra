using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace Tymra.Core;

public record NtpResult(
    double OffsetMilliseconds,
    double RoundTripDelayMilliseconds,
    DateTime ServerUtc
);

public class NtpClient
{
    private static readonly DateTime NtpEpoch = new DateTime(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public async Task<NtpResult> GetNetworkTimeAsync(string server = "time.google.com", int port = 123, int timeoutMs = 3000, CancellationToken cancellationToken = default)
    {
        var ntpData = new byte[48];
        ntpData[0] = 0x23; // LI = 0, Version = 4, Mode = 3 (Client)

        using var udpClient = new UdpClient();
        udpClient.Client.SendTimeout = timeoutMs;
        udpClient.Client.ReceiveTimeout = timeoutMs;

        var addresses = await Dns.GetHostAddressesAsync(server, cancellationToken);
        if (addresses.Length == 0)
        {
            throw new InvalidOperationException($"Could not resolve NTP host: {server}");
        }

        var endPoint = new IPEndPoint(addresses[0], port);

        DateTime t1 = DateTime.UtcNow;
        SetNtpTimestamp(ntpData, 40, t1); // Client Transmit Timestamp

        await udpClient.SendAsync(ntpData, ntpData.Length, endPoint);

        var receiveTask = udpClient.ReceiveAsync(cancellationToken);
        if (await Task.WhenAny(receiveTask.AsTask(), Task.Delay(timeoutMs, cancellationToken)) != receiveTask.AsTask())
        {
            throw new TimeoutException($"NTP server '{server}' did not respond within {timeoutMs}ms.");
        }

        var result = await receiveTask;
        DateTime t4 = DateTime.UtcNow;

        byte[] response = result.Buffer;

        DateTime t2 = ParseNtpTimestamp(response, 32); // Server Receive Timestamp
        DateTime t3 = ParseNtpTimestamp(response, 40); // Server Transmit Timestamp

        double t1Ms = (t1 - NtpEpoch).TotalMilliseconds;
        double t2Ms = (t2 - NtpEpoch).TotalMilliseconds;
        double t3Ms = (t3 - NtpEpoch).TotalMilliseconds;
        double t4Ms = (t4 - NtpEpoch).TotalMilliseconds;

        double offsetMs = ((t2Ms - t1Ms) + (t3Ms - t4Ms)) / 2.0;
        double delayMs = (t4Ms - t1Ms) - (t3Ms - t2Ms);

        return new NtpResult(offsetMs, delayMs, t3);
    }

    private static void SetNtpTimestamp(byte[] buffer, int offset, DateTime target)
    {
        ulong totalMilliseconds = (ulong)(target - NtpEpoch).TotalMilliseconds;
        ulong seconds = totalMilliseconds / 1000;
        ulong fraction = ((totalMilliseconds % 1000) * 0x100000000L) / 1000;

        for (int i = 3; i >= 0; i--)
        {
            buffer[offset + i] = (byte)(seconds & 0xFF);
            seconds >>= 8;
        }

        for (int i = 7; i >= 4; i--)
        {
            buffer[offset + i] = (byte)(fraction & 0xFF);
            fraction >>= 8;
        }
    }

    private static DateTime ParseNtpTimestamp(byte[] buffer, int offset)
    {
        ulong seconds = 0;
        for (int i = 0; i < 4; i++)
        {
            seconds = (seconds << 8) | buffer[offset + i];
        }

        ulong fraction = 0;
        for (int i = 4; i < 8; i++)
        {
            fraction = (fraction << 8) | buffer[offset + i];
        }

        ulong ms = (seconds * 1000) + ((fraction * 1000) / 0x100000000L);
        return NtpEpoch.AddMilliseconds(ms);
    }
}