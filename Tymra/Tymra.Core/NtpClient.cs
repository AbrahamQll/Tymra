using System;
using System.IO;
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
    private static readonly DateTime NtpEpoch = new(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime NtpEra1Epoch = NtpEpoch.AddSeconds(0x1_0000_0000L); // 2036-02-07T06:28:16Z

    public async Task<NtpResult> GetNetworkTimeAsync(string server = "time.google.com", int port = 123, int timeoutMs = 3000, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(server);
        if (port is < 1 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(port), port, "Port must be between 1 and 65535.");
        }

        int effectiveTimeoutMs = Math.Max(1, timeoutMs);
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(effectiveTimeoutMs);
        CancellationToken linkedToken = timeoutCts.Token;

        var ntpData = new byte[48];
        ntpData[0] = 0x23; // LI = 0, Version = 4, Mode = 3 (Client)

        IPAddress[] addresses;
        try
        {
            addresses = await Dns.GetHostAddressesAsync(server.Trim(), linkedToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"DNS resolution for NTP server '{server}' timed out after {effectiveTimeoutMs}ms.");
        }

        if (addresses.Length == 0)
        {
            throw new InvalidOperationException($"Could not resolve NTP host: {server}");
        }

        IPAddress targetIp = SelectTargetAddress(addresses);
        var endPoint = new IPEndPoint(targetIp, port);

        using var udpClient = new UdpClient(targetIp.AddressFamily);

        DateTime t1 = DateTime.UtcNow;
        SetNtpTimestamp(ntpData, 40, t1); // Client Transmit Timestamp

        UdpReceiveResult result;
        try
        {
            await udpClient.SendAsync(ntpData, endPoint, linkedToken);
            result = await udpClient.ReceiveAsync(linkedToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"NTP server '{server}' did not respond within {effectiveTimeoutMs}ms.");
        }

        DateTime t4 = DateTime.UtcNow;

        if (!IpAddressesMatch(result.RemoteEndPoint.Address, targetIp) || result.RemoteEndPoint.Port != port)
        {
            throw new InvalidDataException(
                $"Unexpected NTP response endpoint '{result.RemoteEndPoint}' (expected '{targetIp}:{port}').");
        }

        byte[] response = result.Buffer;
        ValidateNtpResponse(response, server);

        if (!OriginTimestampMatches(ntpData, response))
        {
            throw new InvalidDataException($"NTP response from '{server}' failed RFC 5905 Origin Timestamp verification.");
        }

        DateTime t2 = ParseNtpTimestamp(response, 32); // Server Receive Timestamp
        DateTime t3 = ParseNtpTimestamp(response, 40); // Server Transmit Timestamp

        double offsetMs = ((t2 - t1).TotalMilliseconds + (t3 - t4).TotalMilliseconds) / 2.0;
        double delayMs = Math.Max(0.0, (t4 - t1).TotalMilliseconds - (t3 - t2).TotalMilliseconds);

        return new NtpResult(offsetMs, delayMs, t3);
    }

    internal static IPAddress SelectTargetAddress(IPAddress[] addresses)
    {
        return Array.Find(addresses, static a => a.AddressFamily == AddressFamily.InterNetwork)
            ?? Array.Find(addresses, static a => a.AddressFamily == AddressFamily.InterNetworkV6)
            ?? addresses[0];
    }

    internal static bool IpAddressesMatch(IPAddress actual, IPAddress expected)
    {
        return actual.Equals(expected) || actual.MapToIPv6().Equals(expected.MapToIPv6());
    }

    internal static bool OriginTimestampMatches(byte[] request, byte[] response)
    {
        if (request.Length < 48 || response.Length < 48) return false;
        for (int i = 0; i < 8; i++)
        {
            if (response[24 + i] != request[40 + i]) return false;
        }
        return true;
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
        DateTime utc = target.Kind == DateTimeKind.Local ? target.ToUniversalTime() : target;
        long elapsedTicks = utc.Ticks - NtpEpoch.Ticks;
        if (elapsedTicks < 0) elapsedTicks = 0;

        ulong totalSeconds = (ulong)(elapsedTicks / TimeSpan.TicksPerSecond);
        uint ntpSeconds = (uint)(totalSeconds & 0xFFFFFFFFUL);
        long subSecondTicks = elapsedTicks % TimeSpan.TicksPerSecond;

        double rawFraction = Math.Round(subSecondTicks * (4294967296.0 / TimeSpan.TicksPerSecond));
        uint fraction = (uint)Math.Clamp(rawFraction, 0.0, uint.MaxValue);

        buffer[offset] = (byte)(ntpSeconds >> 24);
        buffer[offset + 1] = (byte)(ntpSeconds >> 16);
        buffer[offset + 2] = (byte)(ntpSeconds >> 8);
        buffer[offset + 3] = (byte)ntpSeconds;

        buffer[offset + 4] = (byte)(fraction >> 24);
        buffer[offset + 5] = (byte)(fraction >> 16);
        buffer[offset + 6] = (byte)(fraction >> 8);
        buffer[offset + 7] = (byte)fraction;
    }

    internal static DateTime ParseNtpTimestamp(byte[] buffer, int offset)
    {
        uint seconds = ((uint)buffer[offset] << 24)
            | ((uint)buffer[offset + 1] << 16)
            | ((uint)buffer[offset + 2] << 8)
            | buffer[offset + 3];

        uint fraction = ((uint)buffer[offset + 4] << 24)
            | ((uint)buffer[offset + 5] << 16)
            | ((uint)buffer[offset + 6] << 8)
            | buffer[offset + 7];

        if (seconds == 0 && fraction == 0)
        {
            return NtpEpoch;
        }

        // RFC 4330 / RFC 5905 Era handling: MSB=1 -> Era 0 (1968..2036), MSB=0 -> Era 1 (2036..2104)
        DateTime baseEpoch = (seconds & 0x8000_0000U) != 0 ? NtpEpoch : NtpEra1Epoch;
        long fractionalTicks = (long)Math.Round(fraction * ((double)TimeSpan.TicksPerSecond / 4294967296.0));
        return baseEpoch.AddTicks(((long)seconds * TimeSpan.TicksPerSecond) + fractionalTicks);
    }
}