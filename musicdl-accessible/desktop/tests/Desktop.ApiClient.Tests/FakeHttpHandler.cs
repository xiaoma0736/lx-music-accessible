using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Desktop.ApiClient.Tests
{
    public sealed class FakeHttpHandler : HttpMessageHandler
    {
        private HttpRequestMessage _lastRequest;

        public HttpRequestMessage LastRequest
        {
            get { return Volatile.Read(ref _lastRequest); }
            private set { Volatile.Write(ref _lastRequest, value); }
        }

        public Func<HttpRequestMessage, HttpResponseMessage> Responder { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            LastRequest = request;
            return Task.FromResult(Responder(request));
        }
    }
}
