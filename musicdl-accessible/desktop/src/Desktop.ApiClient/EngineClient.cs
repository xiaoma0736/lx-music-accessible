using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Desktop.Models;
using Newtonsoft.Json;

namespace Desktop.ApiClient
{
    public sealed class EngineClient : IEngineClient
    {
        private readonly HttpClient _httpClient;
        private readonly Uri _baseUrl;
        private readonly string _token;

        public EngineClient(string baseUrl, string token)
            : this(baseUrl, token, new HttpClientHandler(), TimeSpan.FromMinutes(5))
        {
        }

        internal EngineClient(string baseUrl, string token, HttpMessageHandler handler)
            : this(baseUrl, token, handler, TimeSpan.FromMinutes(5))
        {
        }

        internal EngineClient(string baseUrl, string token, HttpMessageHandler handler, TimeSpan requestTimeout)
        {
            _baseUrl = NormalizeBaseUrl(new Uri(baseUrl));
            _token = token;
            _httpClient = new HttpClient(handler);
            _httpClient.Timeout = requestTimeout;
            _httpClient.DefaultRequestHeaders.Add("X-Engine-Token", token);
        }

        public Task<EngineInfo> HealthAsync(CancellationToken cancellationToken)
        {
            return GetAsync<EngineInfo>("health", cancellationToken);
        }

        public async Task<IReadOnlyList<SourceInfo>> SourcesAsync(CancellationToken cancellationToken)
        {
            return await GetAsync<SourceInfo[]>("sources", cancellationToken).ConfigureAwait(false);
        }

        public async Task<UpstreamCheck> CheckUpstreamAsync(CancellationToken cancellation)
        {
            return await GetAsync<UpstreamCheck>("upstream/check", cancellation).ConfigureAwait(false);
        }

        public Task<DiagnosticsInfo> GetDiagnosticsAsync(CancellationToken cancellationToken)
        {
            return GetAsync<DiagnosticsInfo>("diagnostics", cancellationToken);
        }

        public Task UpdateSourceCookiesAsync(
            IReadOnlyDictionary<string, string> cookies,
            CancellationToken cancellationToken)
        {
            IReadOnlyDictionary<string, string> requestCookies = CopyCookies(cookies);
            return PutWithoutResponseBodyAsync(
                "runtime/source-cookies",
                new SourceCookieUpdateRequest { Cookies = requestCookies },
                cancellationToken,
                SelectSensitiveCookieValues(requestCookies));
        }

        public Task UpdateProxyAsync(
            ProxyConfiguration proxy,
            CancellationToken cancellationToken)
        {
            ProxyConfiguration requestProxy = proxy == null
                ? ProxyConfiguration.None()
                : proxy.ToNormalized();
            return PutWithoutResponseBodyAsync(
                "runtime/proxy",
                requestProxy,
                cancellationToken,
                SelectSensitiveProxyValues(requestProxy));
        }

        public Task<DownloadTask> CreateDownloadAsync(string songId, CancellationToken cancellationToken)
        {
            return PostAsync<DownloadTask>(
                "downloads",
                new DownloadRequest { SongId = songId },
                cancellationToken);
        }

        public async Task<IReadOnlyList<DownloadTask>> ListTasksAsync(CancellationToken cancellationToken)
        {
            DownloadTask[] tasks = await GetAsync<DownloadTask[]>("downloads", cancellationToken).ConfigureAwait(false);
            return tasks;
        }

        public Task<DownloadTask> GetTaskAsync(string taskId, CancellationToken cancellationToken)
        {
            return GetAsync<DownloadTask>(
                "downloads/" + Uri.EscapeDataString(taskId),
                cancellationToken);
        }

        public Task<DownloadTask> CancelAsync(string taskId, CancellationToken cancellationToken)
        {
            return PostAsync<DownloadTask>(
                "downloads/" + Uri.EscapeDataString(taskId) + "/cancel",
                null,
                cancellationToken);
        }

        public Task<DownloadTask> RetryAsync(string taskId, CancellationToken cancellationToken)
        {
            return PostAsync<DownloadTask>(
                "downloads/" + Uri.EscapeDataString(taskId) + "/retry",
                null,
                cancellationToken);
        }

        public Task<SearchResponse> SearchAsync(SearchRequest request, CancellationToken cancellationToken)
        {
            return PostAsync<SearchResponse>("search", request, cancellationToken);
        }

        public Task<SearchJobCreated> StartSearchJobAsync(SearchRequest request, CancellationToken cancellation)
        {
            return PostAsync<SearchJobCreated>("search-jobs", request, cancellation);
        }

        public Task<SearchJobStatus> GetSearchJobAsync(string searchJobId, CancellationToken cancellation)
        {
            return GetAsync<SearchJobStatus>(
                "search-jobs/" + Uri.EscapeDataString(searchJobId),
                cancellation);
        }

        public Task<SearchJobStatus> CancelSearchJobAsync(string searchJobId, CancellationToken cancellation)
        {
            return PostAsync<SearchJobStatus>(
                "search-jobs/" + Uri.EscapeDataString(searchJobId) + "/cancel",
                null,
                cancellation);
        }

        private async Task<T> PostAsync<T>(string relativePath, object request, CancellationToken cancellationToken)
        {
            string requestJson = JsonConvert.SerializeObject(request);
            using (var content = new StringContent(requestJson, Encoding.UTF8, "application/json"))
            using (HttpResponseMessage response = await _httpClient
                .PostAsync(BuildRequestUri(relativePath), content, cancellationToken)
                .ConfigureAwait(false))
            {
                string body = response.Content == null
                    ? string.Empty
                    : await response.Content.ReadAsStringAsync().ConfigureAwait(false);

                if (!response.IsSuccessStatusCode)
                {
                    throw CreateApiException(response.StatusCode, body);
                }

                T result = JsonConvert.DeserializeObject<T>(body);
                if (result == null)
                {
                    throw new EngineApiException(
                        "Engine returned a null response for " + relativePath + ".",
                        null,
                        (int)response.StatusCode);
                }

                return result;
            }
        }

        private async Task PutWithoutResponseBodyAsync(
            string relativePath,
            object request,
            CancellationToken cancellationToken,
            IEnumerable<string> sensitiveValues = null)
        {
            string json = JsonConvert.SerializeObject(
                request,
                new JsonSerializerSettings { Culture = System.Globalization.CultureInfo.InvariantCulture });
            using (StringContent content = new StringContent(json, Encoding.UTF8, "application/json"))
            using (HttpResponseMessage response = await _httpClient
                .PutAsync(BuildRequestUri(relativePath), content, cancellationToken)
                .ConfigureAwait(false))
            {
                if (!response.IsSuccessStatusCode)
                {
                    string body = response.Content == null
                        ? string.Empty
                        : await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    throw CreateApiException(
                        response.StatusCode,
                        RedactSensitiveValues(body, sensitiveValues));
                }
            }
        }

        private static IEnumerable<string> SelectSensitiveProxyValues(ProxyConfiguration proxy)
        {
            string username = proxy.Username ?? string.Empty;
            string password = proxy.Password ?? string.Empty;
            string encodedUsername = Uri.EscapeDataString(username);
            string encodedPassword = Uri.EscapeDataString(password);
            string encodedUserinfo = BuildProxyUserinfo(encodedUsername, encodedPassword);
            string rawUserinfo = BuildProxyUserinfo(username, password);
            string authority = proxy.Host + ":" + proxy.Port.ToString(
                System.Globalization.CultureInfo.InvariantCulture);

            if (encodedUserinfo.Length > 0)
            {
                yield return proxy.Mode + "://" + encodedUserinfo + "@" + authority;
                yield return proxy.Mode + "://" + rawUserinfo + "@" + authority;
            }

            yield return proxy.Mode + "://" + authority;
            yield return encodedUsername;
            yield return encodedPassword;
            yield return Uri.UnescapeDataString(username);
            yield return Uri.UnescapeDataString(password);
            yield return username;
            yield return password;
            yield return proxy.Host;
            yield return proxy.Mode + "://";
        }

        private static string BuildProxyUserinfo(string username, string password)
        {
            if (username.Length == 0 && password.Length == 0)
            {
                return string.Empty;
            }

            return username + ":" + password;
        }

        private static IEnumerable<string> SelectSensitiveCookieValues(
            IReadOnlyDictionary<string, string> cookies)
        {
            foreach (KeyValuePair<string, string> item in cookies)
            {
                if (!string.IsNullOrEmpty(item.Value))
                {
                    yield return item.Value;
                }
            }
        }

        private static string RedactSensitiveValues(
            string value,
            IEnumerable<string> sensitiveValues)
        {
            string result = value ?? string.Empty;
            if (sensitiveValues == null)
            {
                return result;
            }

            foreach (string sensitiveValue in sensitiveValues)
            {
                if (string.IsNullOrEmpty(sensitiveValue))
                {
                    continue;
                }

                var redacted = new StringBuilder();
                int sourceIndex = 0;
                int sensitiveIndex;
                while ((sensitiveIndex = result.IndexOf(
                    sensitiveValue,
                    sourceIndex,
                    StringComparison.Ordinal)) >= 0)
                {
                    redacted.Append(result, sourceIndex, sensitiveIndex - sourceIndex);
                    redacted.Append("[redacted]");
                    sourceIndex = sensitiveIndex + sensitiveValue.Length;
                }

                redacted.Append(result, sourceIndex, result.Length - sourceIndex);
                result = redacted.ToString();
            }

            return result;
        }

        private static IReadOnlyDictionary<string, string> CopyCookies(IReadOnlyDictionary<string, string> cookies)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            if (cookies != null)
            {
                foreach (KeyValuePair<string, string> item in cookies)
                {
                    result[item.Key] = item.Value ?? string.Empty;
                }
            }

            return result;
        }

        private async Task<T> GetAsync<T>(string relativePath, CancellationToken cancellationToken)
        {
            using (HttpResponseMessage response = await _httpClient
                .GetAsync(BuildRequestUri(relativePath), HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false))
            {
                string body = response.Content == null
                    ? string.Empty
                    : await response.Content.ReadAsStringAsync().ConfigureAwait(false);

                if (!response.IsSuccessStatusCode)
                {
                    throw CreateApiException(response.StatusCode, body);
                }

                T result = JsonConvert.DeserializeObject<T>(body);
                if (result == null)
                {
                    throw new EngineApiException(
                        "Engine returned a null response for " + relativePath + ".",
                        null,
                        (int)response.StatusCode);
                }

                return result;
            }
        }

        private Uri BuildRequestUri(string relativePath)
        {
            return new Uri(_baseUrl.AbsoluteUri + relativePath);
        }

        private static Uri NormalizeBaseUrl(Uri baseUrl)
        {
            var builder = new UriBuilder(baseUrl);
            if (!builder.Path.EndsWith("/", StringComparison.Ordinal))
            {
                builder.Path += "/";
            }

            return builder.Uri;
        }

        private EngineApiException CreateApiException(HttpStatusCode statusCode, string body)
        {
            int statusCodeValue = (int)statusCode;
            string code = null;
            string message = null;

            try
            {
                var errorResponse = JsonConvert.DeserializeObject<ApiErrorResponse>(body);
                if (errorResponse != null && errorResponse.Detail != null)
                {
                    code = RedactToken(errorResponse.Detail.Code);
                    message = RedactToken(errorResponse.Detail.Message);
                }
            }
            catch (JsonException)
            {
            }

            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(message))
            {
                code = null;
                message = "Engine request failed with status " + statusCodeValue + " " + statusCode + ": " + RedactToken(body);
            }

            return new EngineApiException(message, code, statusCodeValue);
        }

        private string RedactToken(string value)
        {
            if (string.IsNullOrEmpty(value) || string.IsNullOrEmpty(_token))
            {
                return value;
            }

            if (value.IndexOf(_token, StringComparison.Ordinal) < 0)
            {
                return value;
            }

            var redacted = new StringBuilder();
            int sourceIndex = 0;
            int tokenIndex;
            while ((tokenIndex = value.IndexOf(_token, sourceIndex, StringComparison.Ordinal)) >= 0)
            {
                redacted.Append(value, sourceIndex, tokenIndex - sourceIndex);
                redacted.Append("[redacted]");
                sourceIndex = tokenIndex + _token.Length;
            }

            redacted.Append(value, sourceIndex, value.Length - sourceIndex);
            return redacted.ToString();
        }

        private sealed class SourceCookieUpdateRequest
        {
            [JsonProperty("cookies")]
            public IReadOnlyDictionary<string, string> Cookies { get; set; }
        }

        private sealed class ApiErrorDetail
        {
            [JsonProperty("code")]
            public string Code { get; set; }

            [JsonProperty("message")]
            public string Message { get; set; }

            [JsonProperty("details")]
            public object Details { get; set; }
        }

        private sealed class ApiErrorResponse
        {
            [JsonProperty("detail")]
            public ApiErrorDetail Detail { get; set; }
        }
    }
}
