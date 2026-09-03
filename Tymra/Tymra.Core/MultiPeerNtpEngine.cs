using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace Tymra.Core;

public enum NtpPeerStatus
{
    Online,
    Timeout,
    Unreachable,
    OutlierRejected
}

public record NtpPeerResult(
    string ServerName,
    string ResolvedIp,
    double OffsetMilliseconds,
    double RoundTripDelayMilliseconds,
    NtpPeerStatus Status,
    string ErrorMessage
);

public record NtpConsensusResult(
    double ConsensusOffsetMilliseconds,
    DateTime AtomicUtc,
    DateTime LocalSystemTime,
    string AccuracyRating,
    string AccuracyDescription,
    bool IsSynchronized,
    IReadOnlyList<NtpPeerResult> PeerResults
);

public class MultiPeerNtpEngine
{
    private static readonly DateTime NtpEpoch = new(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public static readonly string[] DefaultAtomicPeers = new[]
    {
        "pool.ntp.org",
        "time.google.com",
        "time.cloudflare.com",
        "time.windows.com",
        "time.apple.com"
    };

    public async Task<NtpConsensusResult> MeasureConsensusAsync(IEnumerable<string>? customServers = null, int timeoutMs = 2500, CancellationToken cancellationToken = default)
    {
        var serverList = (customServers ?? DefaultAtomicPeers).ToList();
        var tasks = serverList.Select(server => QuerySinglePeerAsync(server, timeoutMs, cancellationToken)).ToList();

        var peerResults = await Task.WhenAll(tasks);

        var successfulPeers = peerResults.Where(p => p.Status == NtpPeerStatus.Online).ToList();

        if (successfulPeers.Count == 0)
        {
            return new NtpConsensusResult(
                ConsensusOffsetMilliseconds: 0.0,
                AtomicUtc: DateTime.UtcNow,
                LocalSystemTime: DateTime.Now,
                AccuracyRating: "Offline / Unreachable",
                AccuracyDescription: "Could not reach atomic time servers (check firewall / UDP port 123).",
                IsSynchronized: false,
                PeerResults: peerResults
            );
        }

        // Marzullo / Median Dispersion Filter: Filter out outlier offsets
        var sortedByOffset = successfulPeers.OrderBy(p => p.OffsetMilliseconds).ToList();

        // Take median cluster
        double consensusOffset;
        if (sortedByOffset.Count >= 3)
        {
            // Drop highest and lowest outlier
            var trimmed = sortedByOffset.Skip(1).Take(sortedByOffset.Count - 2).ToList();
            consensusOffset = trimmed.Average(p => p.OffsetMilliseconds);
        }
        else
        {
            consensusOffset = sortedByOffset.Average(p => p.OffsetMilliseconds);
        }

        DateTime nowUtc = DateTime.UtcNow;
        DateTime atomicUtc = nowUtc.AddMilliseconds(consensusOffset);

        // Accuracy Classification
        double absOffset = Math.Abs(consensusOffset);
        string rating;
        string desc;

        if (absOffset <= 15.0)
        {
            rating = "Exact Standard (<15ms)";
            desc = $"Your PC clock is synchronized to atomic standard (Offset: {consensusOffset:+0.0;-0.0;0.0} ms).";
        }
        else if (absOffset <= 100.0)
        {
            rating = "Accurate (<100ms)";
            desc = $"Your PC clock is within acceptable drift margins (Offset: {consensusOffset:+0.0;-0.0;0.0} ms).";
        }
        else if (absOffset <= 1000.0)
        {
            rating = "Noticeable Drift";
            desc = $"Your clock is {(consensusOffset > 0 ? "behind" : "ahead by")} {absOffset / 1000.0:F2} seconds.";
        }
        else
        {
            rating = "Desynchronized";
            desc = $"Your clock is {(consensusOffset > 0 ? "behind" : "ahead by")} {absOffset / 1000.0:F1}s. Windows time sync recommended.";
        }

        return new NtpConsensusResult(
            ConsensusOffsetMilliseconds: Math.Round(consensusOffset, 2),
            AtomicUtc: atomicUtc,
            LocalSystemTime: DateTime.Now,
            AccuracyRating: rating,
            AccuracyDescription: desc,
            IsSynchronized: true,
            PeerResults: peerResults
        );
    }

    private async Task<NtpPeerResult> QuerySinglePeerAsync(string server, int timeoutMs, CancellationToken cancellationToken)
    {
        string resolvedIp = "Unresolved";
        try
        {
            var addresses = await Dns.GetHostAddressesAsync(server, cancellationToken);
            if (addresses.Length == 0)
            {
                return new NtpPeerResult(server, resolvedIp, 0, 0, NtpPeerStatus.Unreachable, "DNS resolution returned no IPs.");
            }

            var targetIp = addresses[0];
            resolvedIp = targetIp.ToString();
            var endPoint = new IPEndPoint(targetIp, 123);

            var ntpData = new byte[48];
            ntpData[0] = 0x23; // LI = 0, Version = 4, Mode = 3 (Client request)

            using var udpClient = new UdpClient();
            udpClient.Client.SendTimeout = timeoutMs;
            udpClient.Client.ReceiveTimeout = timeoutMs;

            DateTime t1 = DateTime.UtcNow;
            SetNtpTimestamp(ntpData, 40, t1); // Client Transmit Timestamp

            await udpClient.SendAsync(ntpData, ntpData.Length, endPoint);

            var receiveTask = udpClient.ReceiveAsync(cancellationToken);
            if (await Task.WhenAny(receiveTask.AsTask(), Task.Delay(timeoutMs, cancellationToken)) != receiveTask.AsTask())
            {
                return new NtpPeerResult(server, resolvedIp, 0, timeoutMs, NtpPeerStatus.Timeout, $"Timed out after {timeoutMs}ms.");
            }

            var result = await receiveTask;
            DateTime t4 = DateTime.UtcNow;

            byte[] response = result.Buffer;
            if (response.Length < 48)
            {
                return new NtpPeerResult(server, resolvedIp, 0, 0, NtpPeerStatus.Unreachable, "Malformed NTP response packet.");
            }

            DateTime t2 = ParseNtpTimestamp(response, 32); // Server Receive Timestamp
            DateTime t3 = ParseNtpTimestamp(response, 40); // Server Transmit Timestamp

            double t1Ms = (t1 - NtpEpoch).TotalMilliseconds;
            double t2Ms = (t2 - NtpEpoch).TotalMilliseconds;
            double t3Ms = (t3 - NtpEpoch).TotalMilliseconds;
            double t4Ms = (t4 - NtpEpoch).TotalMilliseconds;

            double offsetMs = ((t2Ms - t1Ms) + (t3Ms - t4Ms)) / 2.0;
            double delayMs = Math.Max(0.0, (t4Ms - t1Ms) - (t3Ms - t2Ms));

            return new NtpPeerResult(server, resolvedIp, Math.Round(offsetMs, 2), Math.Round(delayMs, 1), NtpPeerStatus.Online, "OK");
        }
        catch (SocketException ex)
        {
            return new NtpPeerResult(server, resolvedIp, 0, 0, NtpPeerStatus.Unreachable, ex.Message);
        }
        catch (Exception ex)
        {
            return new NtpPeerResult(server, resolvedIp, 0, 0, NtpPeerStatus.Unreachable, ex.Message);
        }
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