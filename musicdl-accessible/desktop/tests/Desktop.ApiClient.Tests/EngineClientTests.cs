using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Desktop.ApiClient;
using Desktop.Models;
using Newtonsoft.Json;
using Xunit;

namespace Desktop.ApiClient.Tests
{
    public sealed class EngineClientTests
    {
        private const string BaseUrl = "http://127.0.0.1:8765/";
        private const string Token = "ENGINE_TOKEN_PLACEHOLDER";

        [Fact]
        public async Task HealthAsyncSendsTokenAndParsesRelativeHealthPath()
        {
            var handler = CreateHandler(HttpStatusCode.OK, new
            {
                status = "ok",
                engine_version = "0.1.0",
                api_version = "1.0.0",
                musicdl_version = "0.2.0"
            });
            var client = new EngineClient(BaseUrl, Token, handler);

            EngineInfo health = await client.HealthAsync(CancellationToken.None);

            Assert.Equal("health", handler.LastRequest.RequestUri.AbsolutePath.Trim('/'));
            Assert.Equal(Token, handler.LastRequest.Headers.GetValues("X-Engine-Token").Single());
            Assert.Equal("ok", health.Status);
            Assert.Equal("0.1.0", health.EngineVersion);
            Assert.Equal("1.0.0", health.ApiVersion);
            Assert.Equal("0.2.0", health.MusicdlVersion);
        }

        [Fact]
        public async Task SourcesAsyncSendsTokenAndParsesRelativeSourcesPath()
        {
            var handler = CreateHandler(HttpStatusCode.OK, new[]
            {
                new
                {
                    id = "netease",
                    display_name = "NetEase",
                    enabled = true,
                    requires_cookie = false,
                    status = "ready"
                }
            });
            var client = new EngineClient(BaseUrl, Token, handler);

            IReadOnlyList<SourceInfo> sources = await client.SourcesAsync(CancellationToken.None);

            Assert.Equal("sources", handler.LastRequest.RequestUri.AbsolutePath.Trim('/'));
            Assert.Equal(Token, handler.LastRequest.Headers.GetValues("X-Engine-Token").Single());
            SourceInfo source = Assert.Single(sources);
            Assert.Equal("netease", source.Id);
            Assert.Equal("NetEase", source.DisplayName);
            Assert.True(source.Enabled);
            Assert.False(source.RequiresCookie);
            Assert.Equal("ready", source.Status);
        }

        [Fact]
        public async Task SearchAsyncPostsRequestAndParsesResultsAndPartialFailures()
        {
            HttpResponseMessage response = CreateResponse(
                HttpStatusCode.OK,
                "{\"keyword\":\"hello\",\"results\":{\"migu\":[{\"song_id\":\"migu-song-1\",\"source\":\"migu\",\"title\":\"Hello\",\"artists\":[\"Artist\"],\"album\":\"Album\",\"ext\":\"mp3\",\"quality\":\"320k\",\"downloadable\":true}]},\"failures\":[{\"source\":\"qq\",\"code\":\"source_error\",\"message\":\"QQ search failed.\"}]}");
            string capturedRequestJson = null;
            var handler = new FakeHttpHandler
            {
                Responder = request =>
                {
                    capturedRequestJson = request.Content.ReadAsStringAsync().Result;
                    return response;
                }
            };
            var client = new EngineClient(BaseUrl, Token, handler);
            var searchRequest = new SearchRequest
            {
                Keyword = "hello",
                LimitPerSource = 5
            };

            SearchResponse result = await client.SearchAsync(searchRequest, CancellationToken.None);

            Assert.Equal(HttpMethod.Post, handler.LastRequest.Method);
            Assert.EndsWith("/search", handler.LastRequest.RequestUri.AbsolutePath);
            string requestJson = capturedRequestJson;
            Assert.Contains("\"keyword\":\"hello\"", requestJson);
            Assert.Contains("\"limit_per_source\":5", requestJson);
            Assert.True(handler.LastRequest.Headers.Contains("X-Engine-Token"));

            Song song = Assert.Single(result.Results["migu"]);
            Assert.Equal("migu-song-1", song.SongId);
            Assert.Equal("migu", song.Source);
            Assert.Equal("Hello", song.Title);

            SourceFailure failure = Assert.Single(result.Failures);
            Assert.Equal("qq", failure.Source);
            Assert.Equal("source_error", failure.Code);
            Assert.Equal("QQ search failed.", failure.Message);
        }

        [Fact]
        public async Task HealthAsyncParsesFastApiErrorDetail()
        {
            var handler = new FakeHttpHandler
            {
                Responder = request => CreateResponse(
                    HttpStatusCode.Unauthorized,
                    "{\"detail\":{\"code\":\"unauthorized\",\"message\":\"Invalid engine token.\",\"details\":{}}}")
            };
            var client = new EngineClient(BaseUrl, Token, handler);

            EngineApiException exception = await Assert.ThrowsAsync<EngineApiException>(
                () => client.HealthAsync(CancellationToken.None));

            Assert.Equal("unauthorized", exception.Code);
            Assert.Equal(401, exception.StatusCode);
            Assert.Equal("Invalid engine token.", exception.Message);
        }

        [Fact]
        public async Task HealthAsyncUsesRedactedStatusAndBodyWhenErrorParsingFails()
        {
            const string body = "{\"unexpected\":\"contains ENGINE_TOKEN_PLACEHOLDER\"}";
            var handler = new FakeHttpHandler
            {
                Responder = request => CreateResponse(HttpStatusCode.InternalServerError, body)
            };
            var client = new EngineClient(BaseUrl, Token, handler);

            EngineApiException exception = await Assert.ThrowsAsync<EngineApiException>(
                () => client.HealthAsync(CancellationToken.None));

            Assert.Equal(500, exception.StatusCode);
            Assert.Contains("500 InternalServerError", exception.Message);
            Assert.Contains("{\"unexpected\":\"contains [redacted]\"}", exception.Message);
            Assert.DoesNotContain(Token, exception.Message);
        }

        [Theory]
        [InlineData("http://127.0.0.1:8765/api")]
        [InlineData("http://127.0.0.1:8765/api/")]
        public async Task HealthAsyncJoinsApiBasePathWithAndWithoutTrailingSlash(string baseUrl)
        {
            var handler = CreateHandler(HttpStatusCode.OK, new
            {
                status = "ok",
                engine_version = "0.1.0",
                api_version = "1.0.0",
                musicdl_version = "0.2.0"
            });
            var client = new EngineClient(baseUrl, Token, handler);

            await client.HealthAsync(CancellationToken.None);

            Assert.Equal("/api/health", handler.LastRequest.RequestUri.AbsolutePath);
        }

        [Theory]
        [InlineData("http://127.0.0.1:8765/api")]
        [InlineData("http://127.0.0.1:8765/api/")]
        public async Task SourcesAsyncJoinsApiBasePathWithAndWithoutTrailingSlash(string baseUrl)
        {
            var handler = CreateHandler(HttpStatusCode.OK, new[]
            {
                new
                {
                    id = "netease",
                    display_name = "NetEase",
                    enabled = true,
                    requires_cookie = false,
                    status = "ready"
                }
            });
            var client = new EngineClient(baseUrl, Token, handler);

            await client.SourcesAsync(CancellationToken.None);

            Assert.Equal("/api/sources", handler.LastRequest.RequestUri.AbsolutePath);
        }

        [Fact]
        public async Task HealthAsyncThrowsApiExceptionWhenSuccessBodyIsNull()
        {
            var handler = new FakeHttpHandler
            {
                Responder = request => CreateResponse(HttpStatusCode.OK, "null")
            };
            var client = new EngineClient(BaseUrl, Token, handler);

            EngineApiException exception = await Assert.ThrowsAsync<EngineApiException>(
                () => client.HealthAsync(CancellationToken.None));

            Assert.Equal(200, exception.StatusCode);
            Assert.Null(exception.Code);
            Assert.Contains("health", exception.Message);
            Assert.Contains("null", exception.Message);
        }

        [Fact]
        public async Task SourcesAsyncThrowsApiExceptionWhenSuccessBodyIsNull()
        {
            var handler = new FakeHttpHandler
            {
                Responder = request => CreateResponse(HttpStatusCode.OK, "null")
            };
            var client = new EngineClient(BaseUrl, Token, handler);

            EngineApiException exception = await Assert.ThrowsAsync<EngineApiException>(
                () => client.SourcesAsync(CancellationToken.None));

            Assert.Equal(200, exception.StatusCode);
            Assert.Null(exception.Code);
            Assert.Contains("sources", exception.Message);
            Assert.Contains("null", exception.Message);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        public async Task HealthAsyncFallsBackToStatusBodyWhenErrorMessageIsEmptyOrWhitespace(string errorMessage)
        {
            string body = "{\"detail\":{\"code\":\"server_error\",\"message\":\"" + errorMessage + "\"}}";
            var handler = new FakeHttpHandler
            {
                Responder = request => CreateResponse(HttpStatusCode.ServiceUnavailable, body)
            };
            var client = new EngineClient(BaseUrl, Token, handler);

            EngineApiException exception = await Assert.ThrowsAsync<EngineApiException>(
                () => client.HealthAsync(CancellationToken.None));

            Assert.Equal(503, exception.StatusCode);
            Assert.Null(exception.Code);
            Assert.Contains("503 ServiceUnavailable", exception.Message);
            Assert.Contains("\"code\":\"server_error\"", exception.Message);
        }

        private static FakeHttpHandler CreateHandler(HttpStatusCode statusCode, object payload)
        {
            return new FakeHttpHandler
            {
                Responder = request => CreateResponse(
                    statusCode,
                    JsonConvert.SerializeObject(payload))
            };
        }

        private static HttpResponseMessage CreateResponse(HttpStatusCode statusCode, string json)
        {
            return new HttpResponseMessage(statusCode)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        }
    }
}
