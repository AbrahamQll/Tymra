using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class NtpClientTests
{
    private static readonly DateTime NtpEpoch = new(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static void WriteNtpTimestamp(byte[] buffer, int offset, DateTime utc)
    {
        long elapsedTicks = Math.Max(0L, utc.Ticks - NtpEpoch.Ticks);
        uint ntpSeconds = (uint)((ulong)(elapsedTicks / TimeSpan.TicksPerSecond) & 0xFFFFFFFFUL);
        long subSecondTicks = elapsedTicks % TimeSpan.TicksPerSecond;
        uint fraction = (uint)Math.Clamp(Math.Round(subSecondTicks * (4294967296.0 / TimeSpan.TicksPerSecond)), 0.0, uint.MaxValue);

        buffer[offset] = (byte)(ntpSeconds >> 24);
        buffer[offset + 1] = (byte)(ntpSeconds >> 16);
        buffer[offset + 2] = (byte)(ntpSeconds >> 8);
        buffer[offset + 3] = (byte)ntpSeconds;
        buffer[offset + 4] = (byte)(fraction >> 24);
        buffer[offset + 5] = (byte)(fraction >> 16);
        buffer[offset + 6] = (byte)(fraction >> 8);
        buffer[offset + 7] = (byte)fraction;
    }

    private static byte[] BuildValidNtpResponse(
        byte[] request,
        DateTime serverReceiveUtc,
        DateTime serverTransmitUtc,
        byte firstByte = 0x24, // LI=0, VN=4, Mode=4 (Server)
        byte stratum = 1,
        bool echoOriginTimestamp = true)
    {
        var response = new byte[48];
        response[0] = firstByte;
        response[1] = stratum;

        if (echoOriginTimestamp && request.Length >= 48)
        {
            Array.Copy(request, 40, response, 24, 8);
        }

        WriteNtpTimestamp(response, 32, serverReceiveUtc);
        WriteNtpTimestamp(response, 40, serverTransmitUtc);
        return response;
    }

    [Fact]
    public async Task GetNetworkTimeAsync_LocalMockServer_ParsesPacketAndComputesOffset()
    {
        using var server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        int port = ((IPEndPoint)server.Client.LocalEndPoint!).Port;

        const double injectedOffsetMs = 500.0;
        var serverTask = Task.Run(async () =>
        {
            var received = await server.ReceiveAsync();
            DateTime serverNow = DateTime.UtcNow.AddMilliseconds(injectedOffsetMs);
            byte[] response = BuildValidNtpResponse(received.Buffer, serverNow, serverNow.AddMilliseconds(2));
            await server.SendAsync(response, received.RemoteEndPoint);
        });

        var client = new NtpClient();
        var result = await client.GetNetworkTimeAsync("127.0.0.1", port: port, timeoutMs: 2000);
        await serverTask;

        Assert.InRange(result.OffsetMilliseconds, injectedOffsetMs - 150.0, injectedOffsetMs + 150.0);
        Assert.True(result.RoundTripDelayMilliseconds >= 0.0);
        Assert.True(Math.Abs((result.ServerUtc - DateTime.UtcNow.AddMilliseconds(injectedOffsetMs)).TotalSeconds) < 2.0);
    }

    [Fact]
    public async Task GetNetworkTimeAsync_OriginTimestampMismatch_ThrowsInvalidDataException()
    {
        using var server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        int port = ((IPEndPoint)server.Client.LocalEndPoint!).Port;

        var serverTask = Task.Run(async () =>
        {
            var received = await server.ReceiveAsync();
            DateTime serverNow = DateTime.UtcNow;
            byte[] response = BuildValidNtpResponse(received.Buffer, serverNow, serverNow, echoOriginTimestamp: false);
            response[24] = 0xDE;
            response[25] = 0xAD;
            await server.SendAsync(response, received.RemoteEndPoint);
        });

        var client = new NtpClient();
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            client.GetNetworkTimeAsync("127.0.0.1", port: port, timeoutMs: 2000));
        await serverTask;
    }

    [Theory]
    [InlineData((byte)0x23, (byte)1)]  // Invalid mode 3 (client) instead of 4 (server)
    [InlineData((byte)0xE4, (byte)1)]  // LI = 3 (unsynchronized)
    [InlineData((byte)0x24, (byte)0)]  // Stratum 0 (kiss-o'-death)
    [InlineData((byte)0x24, (byte)16)] // Stratum 16 (unsynchronized)
    public async Task GetNetworkTimeAsync_InvalidHeaderFields_ThrowsInvalidDataException(byte firstByte, byte stratum)
    {
        using var server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        int port = ((IPEndPoint)server.Client.LocalEndPoint!).Port;

        var serverTask = Task.Run(async () =>
        {
            var received = await server.ReceiveAsync();
            DateTime serverNow = DateTime.UtcNow;
            byte[] response = BuildValidNtpResponse(received.Buffer, serverNow, serverNow, firstByte: firstByte, stratum: stratum);
            await server.SendAsync(response, received.RemoteEndPoint);
        });

        var client = new NtpClient();
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            client.GetNetworkTimeAsync("127.0.0.1", port: port, timeoutMs: 2000));
        await serverTask;
    }

    [Fact]
    public async Task GetNetworkTimeAsync_TruncatedResponse_ThrowsInvalidDataException()
    {
        using var server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        int port = ((IPEndPoint)server.Client.LocalEndPoint!).Port;

        var serverTask = Task.Run(async () =>
        {
            var received = await server.ReceiveAsync();
            await server.SendAsync(new byte[16], received.RemoteEndPoint);
        });

        var client = new NtpClient();
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            client.GetNetworkTimeAsync("127.0.0.1", port: port, timeoutMs: 2000));
        await serverTask;
    }

    [Fact]
    public async Task GetNetworkTimeAsync_SilentServer_ThrowsTimeoutException()
    {
        using var silentServer = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        int port = ((IPEndPoint)silentServer.Client.LocalEndPoint!).Port;

        var client = new NtpClient();
        await Assert.ThrowsAsync<TimeoutException>(() =>
            client.GetNetworkTimeAsync("127.0.0.1", port: port, timeoutMs: 120));
    }

    [Fact]
    public async Task GetNetworkTimeAsync_CancelledToken_ThrowsOperationCanceledException()
    {
        using var silentServer = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        int port = ((IPEndPoint)silentServer.Client.LocalEndPoint!).Port;

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var client = new NtpClient();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.GetNetworkTimeAsync("127.0.0.1", port: port, timeoutMs: 5000, cancellationToken: cts.Token));
    }

    [Fact]
    public async Task GetNetworkTimeAsync_IPv6LoopbackMockServer_SucceedsWithMatchingAddressFamily()
    {
        if (!Socket.OSSupportsIPv6) return;

        using var server = new UdpClient(new IPEndPoint(IPAddress.IPv6Loopback, 0));
        int port = ((IPEndPoint)server.Client.LocalEndPoint!).Port;

        var serverTask = Task.Run(async () =>
        {
            var received = await server.ReceiveAsync();
            DateTime serverNow = DateTime.UtcNow;
            byte[] response = BuildValidNtpResponse(received.Buffer, serverNow, serverNow);
            await server.SendAsync(response, received.RemoteEndPoint);
        });

        var client = new NtpClient();
        var result = await client.GetNetworkTimeAsync("::1", port: port, timeoutMs: 2000);
        await serverTask;

        Assert.InRange(result.OffsetMilliseconds, -150.0, 150.0);
        Assert.True(result.RoundTripDelayMilliseconds >= 0.0);
    }

    [Fact]
    public async Task GetNetworkTimeAsync_InvalidArguments_ThrowExpectedExceptions()
    {
        var client = new NtpClient();

        await Assert.ThrowsAsync<ArgumentException>(() => client.GetNetworkTimeAsync("   "));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.GetNetworkTimeAsync("127.0.0.1", port: 0));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.GetNetworkTimeAsync("127.0.0.1", port: 70000));
    }
}