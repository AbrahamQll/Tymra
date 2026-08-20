using System;
using System.Threading.Tasks;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class NtpClientTests
{
    [Fact]
    public async Task GetNetworkTimeAsync_QueriesServerOrTimesOutGracefully()
    {
        var client = new NtpClient();
        try
        {
            var result = await client.GetNetworkTimeAsync("time.google.com", timeoutMs: 2500);

            Assert.True(result.ServerUtc > new DateTime(2025, 1, 1));
            Assert.True(Math.Abs(result.OffsetMilliseconds) < 60000); // System clock offset should be within 60s
        }
        catch (TimeoutException)
        {
            // Expected fallback if network/firewall blocks UDP 123
        }
        catch (System.Net.Sockets.SocketException)
        {
            // Expected fallback if offline
        }
    }
}