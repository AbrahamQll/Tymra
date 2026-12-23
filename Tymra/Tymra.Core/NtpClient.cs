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

        var targetIp = addresses[0];
        var endPoint = new IPEndPoint(targetIp, port);

        DateTime t1 = DateTime.UtcNow;
        SetNtpTimestamp(ntpData, 40, t1); // Client Transmit Timestamp

        await udpClient.SendAsync(ntpData, ntpData.Length, endPoint);

        Task<UdpReceiveResult> receiveTask = udpClient.ReceiveAsync(cancellationToken).AsTask();
        if (await Task.WhenAny(receiveTask, Task.Delay(timeoutMs, cancellationToken)) != receiveTask)
        {
            _ = receiveTask.ContinueWith(static t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
            throw new TimeoutException($"NTP server '{server}' did not respond within {timeoutMs}ms.");
        }
        var result = await receiveTask;

        DateTime t4 = DateTime.UtcNow;

        if (!IpAddressesMatch(result.RemoteEndPoint.Address, targetIp))
        {
            throw new InvalidDataException($"Unexpected NTP response source '{result.RemoteEndPoint.Address}' (expected '{targetIp}').");
        }

        byte[] response = result.Buffer;
        ValidateNtpResponse(response, server);

        DateTime t2 = ParseNtpTimestamp(response, 32); // Server Receive Timestamp
        DateTime t3 = ParseNtpTimestamp(response, 40); // Server Transmit Timestamp

        double t1Ms = (t1 - NtpEpoch).TotalMilliseconds;
        double t2Ms = (t2 - NtpEpoch).TotalMilliseconds;
        double t3Ms = (t3 - NtpEpoch).TotalMilliseconds;
        double t4Ms = (t4 - NtpEpoch).TotalMilliseconds;

        double offsetMs = ((t2Ms - t1Ms) + (t3Ms - t4Ms)) / 2.0;
        double delayMs = Math.Max(0.0, (t4Ms - t1Ms) - (t3Ms - t2Ms));

        return new NtpResult(offsetMs, delayMs, t3);
    }

    internal static bool IpAddressesMatch(IPAddress actual, IPAddress expected)
    {
        return actual.Equals(expected) || actual.MapToIPv6().Equals(expected.MapToIPv6());
    }

    internal static void ValidateNtpResponse(byte[] response, string server)
    {
        if (response.Length < 48)
        {
            throw new InvalidDataException($"Malformed NTP response from '{server}' (expected >= 48 bytes, got {response.Length}).");
        }

        int leapIndicator = (response[0] >> 6) & 0x03;
        int mode = response[0] & 0x07;
        int stratum = response[1];

        if (mode != 4)
        {
            throw new InvalidDataException($"Invalid NTP mode ({mode}) from '{server}'; expected server mode (4).");
        }
        if (leapIndicator == 3)
        {
            throw new InvalidDataException($"NTP server '{server}' reports unsynchronized clock (LI=3).");
        }
        if (stratum == 0 || stratum > 15)
        {
            throw new InvalidDataException($"NTP server '{server}' returned invalid stratum ({stratum}).");
        }
    }

    internal static void SetNtpTimestamp(byte[] buffer, int offset, DateTime target)
    {
        double rawMs = (target - NtpEpoch).TotalMilliseconds;
        ulong totalMilliseconds = rawMs <= 0 ? 0UL : (ulong)rawMs;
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

    internal static DateTime ParseNtpTimestamp(byte[] buffer, int offset)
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