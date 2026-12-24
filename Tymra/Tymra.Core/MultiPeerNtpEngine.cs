using System;
using System.Collections.Generic;
using System.Globalization;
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
    private const int NtpPort = 123;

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
        int effectiveTimeoutMs = Math.Max(1, timeoutMs);
        var serverList = (customServers ?? DefaultAtomicPeers).ToList();
        var tasks = serverList.Select(server => QuerySinglePeerAsync(server, effectiveTimeoutMs, cancellationToken)).ToList();

        var peerResults = await Task.WhenAll(tasks);

        var successfulPeers = peerResults.Where(p => p.Status == NtpPeerStatus.Online).ToList();

        if (successfulPeers.Count == 0)
        {
            DateTime offlineUtc = DateTime.UtcNow;
            return new NtpConsensusResult(
                ConsensusOffsetMilliseconds: 0.0,
                AtomicUtc: offlineUtc,
                LocalSystemTime: offlineUtc.ToLocalTime(),
                AccuracyRating: "Offline / Unreachable",
                AccuracyDescription: "Could not reach atomic time servers (check firewall / UDP port 123).",
                IsSynchronized: false,
                PeerResults: peerResults
            );
        }

        // Median consensus is resistant to up to <50% same-side outliers
        double consensusOffset = ComputeMedianOffset(successfulPeers);

        DateTime nowUtc = DateTime.UtcNow;
        DateTime atomicUtc = nowUtc.AddMilliseconds(consensusOffset);
        DateTime localSystemTime = nowUtc.ToLocalTime();

        // Accuracy Classification
        double absOffset = Math.Abs(consensusOffset);
        string rating;
        string desc;

        if (absOffset <= 15.0)
        {
            rating = "Exact Standard (<15ms)";
            desc = $"Your PC clock is synchronized to atomic standard (Offset: {consensusOffset.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture)} ms).";
        }
        else if (absOffset <= 100.0)
        {
            rating = "Accurate (<100ms)";
            desc = $"Your PC clock is within acceptable drift margins (Offset: {consensusOffset.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture)} ms).";
        }
        else if (absOffset <= 1000.0)
        {
            rating = "Noticeable Drift";
            desc = $"Your clock is {(consensusOffset > 0 ? "behind by" : "ahead by")} {(absOffset / 1000.0).ToString("F2", CultureInfo.InvariantCulture)} seconds.";
        }
        else
        {
            rating = "Desynchronized";
            desc = $"Your clock is {(consensusOffset > 0 ? "behind by" : "ahead by")} {(absOffset / 1000.0).ToString("F1", CultureInfo.InvariantCulture)}s. Windows time sync recommended.";
        }

        return new NtpConsensusResult(
            ConsensusOffsetMilliseconds: Math.Round(consensusOffset, 2),
            AtomicUtc: atomicUtc,
            LocalSystemTime: localSystemTime,
            AccuracyRating: rating,
            AccuracyDescription: desc,
            IsSynchronized: true,
            PeerResults: peerResults
        );
    }

    internal static double ComputeMedianOffset(IReadOnlyList<NtpPeerResult> peers)
    {
        if (peers.Count == 0) return 0.0;
        var sorted = peers.Select(p => p.OffsetMilliseconds).OrderBy(x => x).ToList();
        int mid = sorted.Count / 2;
        if ((sorted.Count & 1) == 1)
        {
            return sorted[mid];
        }
        return (sorted[mid - 1] + sorted[mid]) / 2.0;
    }

    private async Task<NtpPeerResult> QuerySinglePeerAsync(string? server, int timeoutMs, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(server))
        {
            return new NtpPeerResult(server ?? "", "Unresolved", 0, 0, NtpPeerStatus.Unreachable, "Server name is empty or whitespace.");
        }

        string trimmedServer = server.Trim();
        string resolvedIp = "Unresolved";

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeoutMs);
        CancellationToken linkedToken = timeoutCts.Token;

        try
        {
            var addresses = await Dns.GetHostAddressesAsync(trimmedServer, linkedToken);
            if (addresses.Length == 0)
            {
                return new NtpPeerResult(trimmedServer, resolvedIp, 0, 0, NtpPeerStatus.Unreachable, "DNS resolution returned no IPs.");
            }

            IPAddress targetIp = NtpClient.SelectTargetAddress(addresses);
            resolvedIp = targetIp.ToString();
            var endPoint = new IPEndPoint(targetIp, NtpPort);

            var ntpData = new byte[48];
            ntpData[0] = 0x23; // LI = 0, Version = 4, Mode = 3 (Client request)

            using var udpClient = new UdpClient(targetIp.AddressFamily);

            DateTime t1 = DateTime.UtcNow;
            NtpClient.SetNtpTimestamp(ntpData, 40, t1); // Client Transmit Timestamp

            await udpClient.SendAsync(ntpData, endPoint, linkedToken);
            var result = await udpClient.ReceiveAsync(linkedToken);
            DateTime t4 = DateTime.UtcNow;

            if (!NtpClient.IpAddressesMatch(result.RemoteEndPoint.Address, targetIp) || result.RemoteEndPoint.Port != NtpPort)
            {
                return new NtpPeerResult(trimmedServer, resolvedIp, 0, 0, NtpPeerStatus.OutlierRejected, $"Unexpected source endpoint '{result.RemoteEndPoint}'.");
            }

            byte[] response = result.Buffer;
            if (response.Length < 48)
            {
                return new NtpPeerResult(trimmedServer, resolvedIp, 0, 0, NtpPeerStatus.Unreachable, "Malformed NTP response packet.");
            }

            int leapIndicator = (response[0] >> 6) & 0x03;
            int mode = response[0] & 0x07;
            int stratum = response[1];
            if (mode != 4 || leapIndicator == 3 || stratum == 0 || stratum > 15)
            {
                return new NtpPeerResult(trimmedServer, resolvedIp, 0, 0, NtpPeerStatus.OutlierRejected, $"Rejected NTP packet (mode={mode}, LI={leapIndicator}, stratum={stratum}).");
            }

            if (!NtpClient.OriginTimestampMatches(ntpData, response))
            {
                return new NtpPeerResult(trimmedServer, resolvedIp, 0, 0, NtpPeerStatus.OutlierRejected, "RFC 5905 Origin Timestamp mismatch.");
            }

            DateTime t2 = NtpClient.ParseNtpTimestamp(response, 32); // Server Receive Timestamp
            DateTime t3 = NtpClient.ParseNtpTimestamp(response, 40); // Server Transmit Timestamp

            double offsetMs = ((t2 - t1).TotalMilliseconds + (t3 - t4).TotalMilliseconds) / 2.0;
            double delayMs = Math.Max(0.0, (t4 - t1).TotalMilliseconds - (t3 - t2).TotalMilliseconds);

            return new NtpPeerResult(trimmedServer, resolvedIp, Math.Round(offsetMs, 2), Math.Round(delayMs, 1), NtpPeerStatus.Online, "OK");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return new NtpPeerResult(trimmedServer, resolvedIp, 0, timeoutMs, NtpPeerStatus.Timeout, $"Timed out after {timeoutMs}ms.");
        }
        catch (SocketException ex)
        {
            return new NtpPeerResult(trimmedServer, resolvedIp, 0, 0, NtpPeerStatus.Unreachable, ex.Message);
        }
        catch (Exception ex)
        {
            return new NtpPeerResult(trimmedServer, resolvedIp, 0, 0, NtpPeerStatus.Unreachable, ex.Message);
        }
    }
}