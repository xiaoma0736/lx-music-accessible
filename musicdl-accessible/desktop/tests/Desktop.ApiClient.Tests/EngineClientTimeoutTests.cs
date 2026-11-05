using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Desktop.ApiClient;
using Desktop.Models;
using Xunit;

public sealed class EngineClientTimeoutTests
{
    private sealed class DelayedHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            await Task.Delay(300, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{}", Encoding.UTF8, "application/json"),
            };
        }
    }


    [Fact]
    public async Task SearchAsync_HonorsConfiguredEngineTimeout()
    {
        EngineClient client = new EngineClient(
            "http://127.0.0.1:8765",
            "test-token",
            new DelayedHandler(),
            TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<Exception>(() =>
            client.SearchAsync(
                new SearchRequest { Keyword = "test", LimitPerSource = 1 },
                CancellationToken.None));
    }
}
