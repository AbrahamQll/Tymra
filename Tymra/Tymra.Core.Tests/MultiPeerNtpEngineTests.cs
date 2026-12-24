using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class MultiPeerNtpEngineTests
{
    private static double InvokeComputeMedianOffset(IReadOnlyList<NtpPeerResult> peers)
    {
        var method = typeof(MultiPeerNtpEngine).GetMethod("ComputeMedianOffset", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(method);
        return (double)method!.Invoke(null, new object[] { peers })!;
    }

    [Fact]
    public void ComputeMedianOffset_RejectsSameSideOutliersAccurately()
    {
        // Odd count with 2 massive same-side outliers (+5000, +6000) -> median is +3.0 (not corrupted trimmed mean +1668)
        var oddPeers = new List<NtpPeerResult>
        {
            new("p1", "1.1.1.1", 1.0, 10, NtpPeerStatus.Online, "OK"),
            new("p2", "1.1.1.2", 2.0, 10, NtpPeerStatus.Online, "OK"),
            new("p3", "1.1.1.3", 3.0, 10, NtpPeerStatus.Online, "OK"),
            new("p4", "1.1.1.4", 5000.0, 10, NtpPeerStatus.Online, "OK"),
            new("p5", "1.1.1.5", 6000.0, 10, NtpPeerStatus.Online, "OK")
        };
        Assert.Equal(3.0, InvokeComputeMedianOffset(oddPeers), precision: 6);

        // Even count: average of middle two (20 + 30) / 2 = 25.0
        var evenPeers = new List<NtpPeerResult>
        {
            new("p1", "1.1.1.1", 10.0, 10, NtpPeerStatus.Online, "OK"),
            new("p2", "1.1.1.2", 20.0, 10, NtpPeerStatus.Online, "OK"),
            new("p3", "1.1.1.3", 30.0, 10, NtpPeerStatus.Online, "OK"),
            new("p4", "1.1.1.4", 5000.0, 10, NtpPeerStatus.Online, "OK")
        };
        Assert.Equal(25.0, InvokeComputeMedianOffset(evenPeers), precision: 6);

        Assert.Equal(0.0, InvokeComputeMedianOffset(Array.Empty<NtpPeerResult>()));
    }

    [Fact]
    public async Task MeasureConsensusAsync_EmptyAndWhitespaceServers_RejectedAsUnreachable()
    {
        var engine = new MultiPeerNtpEngine();
        var result = await engine.MeasureConsensusAsync(new[] { "", "   " }, timeoutMs: 200);

        Assert.False(result.IsSynchronized);
        Assert.Equal(0.0, result.ConsensusOffsetMilliseconds);
        Assert.Equal("Offline / Unreachable", result.AccuracyRating);
        Assert.Equal(2, result.PeerResults.Count);
        Assert.All(result.PeerResults, p =>
        {
            Assert.Equal(NtpPeerStatus.Unreachable, p.Status);
            Assert.Equal("Unresolved", p.ResolvedIp);
            Assert.Contains("empty", p.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public async Task MeasureConsensusAsync_EmptyServerSequence_ReturnsOfflineConsensusWithAlignedTimestamps()
    {
        var engine = new MultiPeerNtpEngine();
        var result = await engine.MeasureConsensusAsync(Array.Empty<string>(), timeoutMs: 200);

        Assert.False(result.IsSynchronized);
        Assert.Equal("Offline / Unreachable", result.AccuracyRating);
        Assert.Empty(result.PeerResults);
        Assert.Equal(result.AtomicUtc.ToLocalTime(), result.LocalSystemTime);
    }

    [Fact]
    public async Task MeasureConsensusAsync_CancelledToken_ThrowsOperationCanceledException()
    {
        var engine = new MultiPeerNtpEngine();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            engine.MeasureConsensusAsync(new[] { "127.0.0.1" }, timeoutMs: 2000, cancellationToken: cts.Token));
    }

    [Fact]
    public async Task MeasureConsensusAsync_UnresponsiveTestNetPeer_TimesOutOrUnreachableGracefully()
    {
        var engine = new MultiPeerNtpEngine();
        // RFC 5737 TEST-NET-1 documentation IP (non-routable) with short 60ms timeout
        var result = await engine.MeasureConsensusAsync(new[] { "192.0.2.1" }, timeoutMs: 60);

        Assert.False(result.IsSynchronized);
        Assert.Single(result.PeerResults);
        Assert.True(
            result.PeerResults[0].Status is NtpPeerStatus.Timeout or NtpPeerStatus.Unreachable,
            $"Unexpected status: {result.PeerResults[0].Status}");
    }

    [Fact]
    public void DefaultAtomicPeers_ContainsExpectedWellKnownPeers()
    {
        Assert.Equal(5, MultiPeerNtpEngine.DefaultAtomicPeers.Length);
        Assert.Contains("time.google.com", MultiPeerNtpEngine.DefaultAtomicPeers);
        Assert.Contains("time.cloudflare.com", MultiPeerNtpEngine.DefaultAtomicPeers);
        Assert.Contains("pool.ntp.org", MultiPeerNtpEngine.DefaultAtomicPeers);
    }
}

