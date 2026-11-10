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
        public async Task CheckUpstreamAsync_ReturnsSnakeCasePayload()
        {
            var handler = CreateHandler(HttpStatusCode.OK, new
            {
                project = "CharlesPikachu/musicdl",
                current_version = "2.14.0",
                latest_version = "2.15.0",
                update_available = true,
                release_url = "https://example.com/release",
                error = ""
            });
            var client = new EngineClient(BaseUrl, Token, handler);

            UpstreamCheck result = await client.CheckUpstreamAsync(CancellationToken.None);

            Assert.Equal(HttpMethod.Get, handler.LastRequest.Method);
            Assert.Equal("upstream/check", handler.LastRequest.RequestUri.AbsolutePath.Trim('/'));
            Assert.Equal(Token, handler.LastRequest.Headers.GetValues("X-Engine-Token").Single());
            Assert.Equal("CharlesPikachu/musicdl", result.Project);
            Assert.Equal("2.14.0", result.CurrentVersion);
            Assert.Equal("2.15.0", result.LatestVersion);
            Assert.True(result.UpdateAvailable);
            Assert.Equal("https://example.com/release", result.ReleaseUrl);
            Assert.Equal("", result.Error);
        }

        [Fact]
        public async Task GetDiagnosticsAsync_ReturnsAuthenticatedSnakeCasePayload()
        {
            var handler = CreateHandler(HttpStatusCode.OK, new
            {
                engine_version = "0.1.0",
                api_version = "v1",
                musicdl_version = "2.14.0",
                python_version = "3.13.12",
                python_executable = @"C:\Python\python.exe",
                platform = "Windows",
                engine_pid = 1234,
                engine_uptime_seconds = 61,
                engine_root = @"D:\engine",
                download_directory = @"D:\Music",
                download_directory_writable = true,
                search_work_directory = @"D:\Search",
                search_work_directory_writable = false,
                upstream_project = "CharlesPikachu/musicdl",
                upstream_locked_version = "2.14.0",
                source_count = 7,
                cookie_source_count = 2,
                proxy_configured = false,
                log_directory = @"D:\Logs",
                log_file_path = @"D:\Logs\musicdl-accessible.log"
            });
            var client = new EngineClient(BaseUrl, Token, handler);

            DiagnosticsInfo result = await client.GetDiagnosticsAsync(CancellationToken.None);

            Assert.Equal(HttpMethod.Get, handler.LastRequest.Method);
            Assert.Equal("diagnostics", handler.LastRequest.RequestUri.AbsolutePath.Trim('/'));
            Assert.Equal(string.Empty, handler.LastRequest.RequestUri.Query);
            Assert.Equal(Token, handler.LastRequest.Headers.GetValues("X-Engine-Token").Single());
            Assert.Equal("0.1.0", result.EngineVersion);
            Assert.Equal("v1", result.ApiVersion);
            Assert.Equal("2.14.0", result.MusicdlVersion);
            Assert.Equal("3.13.12", result.PythonVersion);
            Assert.Equal(@"C:\Python\python.exe", result.PythonExecutable);
            Assert.Equal("Windows", result.Platform);
            Assert.Equal(1234, result.EnginePid);
            Assert.Equal(61, result.EngineUptimeSeconds);
            Assert.Equal(@"D:\engine", result.EngineRoot);
            Assert.Equal(@"D:\Music", result.DownloadDirectory);
            Assert.True(result.DownloadDirectoryWritable);
            Assert.Equal(@"D:\Search", result.SearchWorkDirectory);
            Assert.False(result.SearchWorkDirectoryWritable);
            Assert.Equal("CharlesPikachu/musicdl", result.UpstreamProject);
            Assert.Equal("2.14.0", result.UpstreamLockedVersion);
            Assert.Equal(7, result.SourceCount);
            Assert.Equal(2, result.CookieSourceCount);
            Assert.False(result.ProxyConfigured);
            Assert.Equal(@"D:\Logs", result.LogDirectory);
            Assert.Equal(@"D:\Logs\musicdl-accessible.log", result.LogFilePath);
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
        public async Task SearchAsyncSerializesSelectedSourcesAsSnakeCaseSources()
        {
            HttpResponseMessage response = CreateResponse(
                HttpStatusCode.OK,
                "{\"keyword\":\"hello\",\"results\":{},\"failures\":[]}");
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

            await client.SearchAsync(
                new SearchRequest
                {
                    Keyword = "hello",
                    LimitPerSource = 5,
                    Sources = new[] { "MiguMusicClient", "NeteaseMusicClient" }
                },
                CancellationToken.None);

            Assert.Equal(
                "{\"keyword\":\"hello\",\"limit_per_source\":5,\"sources\":[\"MiguMusicClient\",\"NeteaseMusicClient\"]}",
                capturedRequestJson);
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

        [Fact]
        public async Task CreateDownloadAsyncPostsSongIdAndParsesTask()
        {
            HttpResponseMessage response = CreateHandler(HttpStatusCode.OK, new
            {
                task_id = "task-1",
                song_id = "abc",
                status = "queued"
            }).Responder(null);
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

            DownloadTask task = await client.CreateDownloadAsync("abc", CancellationToken.None);

            Assert.Equal(HttpMethod.Post, handler.LastRequest.Method);
            Assert.Equal("/downloads", handler.LastRequest.RequestUri.AbsolutePath);
            Assert.Equal("{\"song_id\":\"abc\"}", capturedRequestJson);
            Assert.True(handler.LastRequest.Headers.Contains("X-Engine-Token"));
            Assert.Equal("task-1", task.TaskId);
            Assert.Equal("abc", task.SongId);
            Assert.Equal(Desktop.Models.TaskStatus.Queued, task.Status);
        }

        [Fact]
        public async Task ListTasksAsyncGetsDownloadsAndParsesTasks()
        {
            var handler = CreateHandler(HttpStatusCode.OK, new[]
            {
                new
                {
                    task_id = "task-1",
                    song_id = "abc",
                    source = "migu",
                    title = "Song",
                    status = "downloading",
                    progress = 25
                }
            });
            var client = new EngineClient(BaseUrl, Token, handler);

            IReadOnlyList<DownloadTask> tasks = await client.ListTasksAsync(CancellationToken.None);

            Assert.Equal(HttpMethod.Get, handler.LastRequest.Method);
            Assert.Equal("/downloads", handler.LastRequest.RequestUri.AbsolutePath);
            Assert.True(handler.LastRequest.Headers.Contains("X-Engine-Token"));
            DownloadTask task = Assert.Single(tasks);
            Assert.Equal("task-1", task.TaskId);
            Assert.Equal("abc", task.SongId);
            Assert.Equal("migu", task.Source);
            Assert.Equal("Song", task.Title);
            Assert.Equal(Desktop.Models.TaskStatus.Downloading, task.Status);
            Assert.Equal(25, task.Progress);
        }

        [Fact]
        public async Task GetTaskAsyncGetsEscapedTaskUriAndParsesTask()
        {
            var handler = CreateHandler(HttpStatusCode.OK, new
            {
                task_id = "task/1?x= y",
                song_id = "abc",
                source = "migu",
                title = "Song",
                artists = new[] { "Artist One", "Artist Two" },
                album = "Album",
                status = "failed",
                progress = 40,
                downloaded_bytes = 128,
                total_bytes = 512,
                speed_bytes_per_second = 32,
                error_code = "source_error",
                error_message = "Download failed.",
                created_at = "2026-01-01T00:00:00Z",
                completed_at = "2026-01-01T00:01:00Z",
                file_path = @"C:\Downloads\Song.mp3",
                file_available = true
            });
            var client = new EngineClient(BaseUrl, Token, handler);

            DownloadTask task = await client.GetTaskAsync("task/1?x= y", CancellationToken.None);

            Assert.Equal(HttpMethod.Get, handler.LastRequest.Method);
            Assert.Equal("/downloads/task%2F1%3Fx%3D%20y", handler.LastRequest.RequestUri.AbsolutePath);
            Assert.True(handler.LastRequest.Headers.Contains("X-Engine-Token"));
            Assert.Equal("task/1?x= y", task.TaskId);
            Assert.Equal("abc", task.SongId);
            Assert.Equal("migu", task.Source);
            Assert.Equal("Song", task.Title);
            Assert.Equal(new[] { "Artist One", "Artist Two" }, task.Artists);
            Assert.Equal("Album", task.Album);
            Assert.Equal(Desktop.Models.TaskStatus.Failed, task.Status);
            Assert.Equal(40, task.Progress);
            Assert.Equal(128, task.DownloadedBytes);
            Assert.Equal(512, task.TotalBytes);
            Assert.Equal(32, task.SpeedBytesPerSecond);
            Assert.Equal("source_error", task.ErrorCode);
            Assert.Equal("Download failed.", task.ErrorMessage);
            Assert.Equal("2026-01-01T00:00:00Z", task.CreatedAt);
            Assert.Equal("2026-01-01T00:01:00Z", task.CompletedAt);
            Assert.Equal(@"C:\Downloads\Song.mp3", task.FilePath);
            Assert.True(task.FileAvailable);
        }

        [Fact]
        public async Task CancelAsyncPostsEscapedTaskUriAndParsesCancelledTask()
        {
            var handler = CreateHandler(HttpStatusCode.OK, new
            {
                task_id = "task/1?x= y",
                song_id = "abc",
                status = "cancelled"
            });
            var client = new EngineClient(BaseUrl, Token, handler);

            DownloadTask task = await client.CancelAsync("task/1?x= y", CancellationToken.None);

            Assert.Equal(HttpMethod.Post, handler.LastRequest.Method);
            Assert.Equal("/downloads/task%2F1%3Fx%3D%20y/cancel", handler.LastRequest.RequestUri.AbsolutePath);
            Assert.True(handler.LastRequest.Headers.Contains("X-Engine-Token"));
            Assert.Equal("task/1?x= y", task.TaskId);
            Assert.Equal("abc", task.SongId);
            Assert.Equal(Desktop.Models.TaskStatus.Cancelled, task.Status);
        }

        [Fact]
        public async Task RetryAsyncPostsEscapedTaskUriAndParsesTask()
        {
            var handler = CreateHandler(HttpStatusCode.OK, new
            {
                task_id = "task/1?x= y",
                song_id = "abc",
                status = "downloading",
                error_code = (string)null,
                error_message = (string)null
            });
            var client = new EngineClient(BaseUrl, Token, handler);

            DownloadTask task = await client.RetryAsync("task/1?x= y", CancellationToken.None);

            Assert.Equal(HttpMethod.Post, handler.LastRequest.Method);
            Assert.Equal("/downloads/task%2F1%3Fx%3D%20y/retry", handler.LastRequest.RequestUri.AbsolutePath);
            Assert.True(handler.LastRequest.Headers.Contains("X-Engine-Token"));
            Assert.Equal("task/1?x= y", task.TaskId);
            Assert.Equal("abc", task.SongId);
            Assert.Equal(Desktop.Models.TaskStatus.Downloading, task.Status);
            Assert.Null(task.ErrorCode);
            Assert.Null(task.ErrorMessage);
        }

        [Fact]
        public async Task StartSearchJobAsyncPostsRequestAndParsesCreatedJob()
        {
            var request = new SearchRequest
            {
                Keyword = "hello",
                LimitPerSource = 5,
                Sources = new[] { "MiguMusicClient" }
            };
            string requestJson = null;
            var handler = new FakeHttpHandler
            {
                Responder = httpRequest =>
            {
                requestJson = httpRequest.Content.ReadAsStringAsync().Result;
                return CreateResponse(
                    HttpStatusCode.Created,
                    "{\"search_job_id\":\"job-1\",\"state\":\"running\"}");
            }
            };
            var client = new EngineClient(BaseUrl, Token, handler);

            SearchJobCreated created = await client.StartSearchJobAsync(request, CancellationToken.None);

            Assert.Equal(HttpMethod.Post, handler.LastRequest.Method);
            Assert.Equal("search-jobs", handler.LastRequest.RequestUri.AbsolutePath.Trim('/'));
            Assert.Equal(Token, handler.LastRequest.Headers.GetValues("X-Engine-Token").Single());
            Assert.Equal(JsonConvert.SerializeObject(request), requestJson);
            Assert.Equal("job-1", created.SearchJobId);
            Assert.Equal("running", created.State);
        }

        [Fact]
        public async Task GetSearchJobAsyncGetsEscapedUriAndParsesStatus()
        {
            var handler = CreateHandler(HttpStatusCode.OK, new
            {
                search_job_id = "job/1?x= y",
                keyword = "hello",
                state = "completed",
                sources = new[]
                {
                    new
                    {
                        source = "MiguMusicClient",
                        status = "completed",
                        result_count = 1,
                        error_message = (string)null
                    }
                },
                results = new Dictionary<string, object[]>
                {
                    ["MiguMusicClient"] = new object[]
                    {
                        new
                        {
                            song_id = "song-1",
                            source = "MiguMusicClient",
                            title = "Song One"
                        }
                    }
                },
                failures = new object[0],
                completed_source_count = 1,
                total_source_count = 1,
                result_count = 1
            });
            var client = new EngineClient(BaseUrl, Token, handler);

            SearchJobStatus status = await client.GetSearchJobAsync("job/1?x= y", CancellationToken.None);

            Assert.Equal(HttpMethod.Get, handler.LastRequest.Method);
            Assert.Equal("/search-jobs/job%2F1%3Fx%3D%20y", handler.LastRequest.RequestUri.AbsolutePath);
            Assert.Equal(Token, handler.LastRequest.Headers.GetValues("X-Engine-Token").Single());
            Assert.Equal("job/1?x= y", status.SearchJobId);
            Assert.Equal("hello", status.Keyword);
            Assert.Equal("completed", status.State);
            SearchJobSourceStatus source = Assert.Single(status.Sources);
            Assert.Equal("MiguMusicClient", source.Source);
            Assert.Equal("completed", source.Status);
            Assert.Equal(1, source.ResultCount);
            KeyValuePair<string, Song[]> groupedResults = Assert.Single(status.Results);
            Assert.Equal("MiguMusicClient", groupedResults.Key);
            Song result = Assert.Single(groupedResults.Value);
            Assert.Equal("song-1", result.SongId);
            Assert.Empty(status.Failures);
            Assert.Equal(1, status.CompletedSourceCount);
            Assert.Equal(1, status.TotalSourceCount);
            Assert.Equal(1, status.ResultCount);
        }


        [Fact]
        public async Task CancelSearchJobAsyncPostsAuthenticatedEscapedUriAndAcceptsExpectedStatus()
        {
            var handler = CreateHandler(HttpStatusCode.Accepted, new
            {
                search_job_id = "job/1?x= y",
                keyword = "hello",
                state = "running",
                cancel_requested = true,
                sources = new[]
                {
                    new
                    {
                        source = "MiguMusicClient",
                        status = "searching",
                        result_count = 1,
                        cancel_requested = true,
                        display_name = "咪咕音乐",
                        error_message = (string)null
                    }
                },
                results = new Dictionary<string, object[]>(),
                failures = new object[0],
                completed_source_count = 0,
                total_source_count = 1,
                result_count = 1
            });
            var client = new EngineClient(BaseUrl, Token, handler);

            SearchJobStatus status = await client.CancelSearchJobAsync(
                "job/1?x= y",
                CancellationToken.None);

            Assert.Equal(HttpMethod.Post, handler.LastRequest.Method);
            Assert.Equal(
                "/search-jobs/job%2F1%3Fx%3D%20y/cancel",
                handler.LastRequest.RequestUri.AbsolutePath);
            Assert.Equal(string.Empty, handler.LastRequest.RequestUri.Query);
            Assert.Equal(Token, handler.LastRequest.Headers.GetValues("X-Engine-Token").Single());
            Assert.True(status.CancelRequested);
            SearchJobSourceStatus source = Assert.Single(status.Sources);
            Assert.True(source.CancelRequested);
            Assert.Equal("咪咕音乐", source.DisplayName);
        }
        [Fact]
        public async Task UpdateSourceCookiesAsyncSendsAuthenticatedSnakeCaseMappingWithoutResponsePayload()
        {
            string cookie = "SYNTHETIC-COOKIE-7302";
            string sentBody = null;
            var handler = new FakeHttpHandler
            {
                Responder = request =>
                {
                    sentBody = request.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                    return new HttpResponseMessage(HttpStatusCode.NoContent);
                }
            };
            var client = new EngineClient(BaseUrl, Token, handler);

            await client.UpdateSourceCookiesAsync(
                new Dictionary<string, string> { ["QQMusicClient"] = cookie },
                CancellationToken.None);

            Assert.Equal(HttpMethod.Put, handler.LastRequest.Method);
            Assert.Equal("runtime/source-cookies", handler.LastRequest.RequestUri.AbsolutePath.Trim('/'));
            Assert.Equal(Token, handler.LastRequest.Headers.GetValues("X-Engine-Token").Single());
            Assert.Equal("{\"cookies\":{\"QQMusicClient\":\"SYNTHETIC-COOKIE-7302\"}}", sentBody);
        }
        [Fact]
        public async Task UpdateSourceCookiesAsyncSanitizesCookieValueEchoedByNonconformingError()
        {
            string cookie = "SYNTHETIC-COOKIE-7308";
            string body = "{\"detail\":{\"code\":\"invalid_request\",\"message\":\"engine echoed "
                + cookie + "\",\"details\":{}}}";
            var handler = new FakeHttpHandler
            {
                Responder = request => new HttpResponseMessage(HttpStatusCode.Conflict)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json")
                }
            };
            var client = new EngineClient(BaseUrl, Token, handler);

            var exception = await Assert.ThrowsAsync<EngineApiException>(
                () => client.UpdateSourceCookiesAsync(
                    new Dictionary<string, string> { ["QQMusicClient"] = cookie },
                    CancellationToken.None));

            Assert.Equal("invalid_request", exception.Code);
            Assert.DoesNotContain(cookie, exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        public async Task UpdateProxyAsyncSendsAuthenticatedSnakeCaseConfigurationWithoutResponsePayload()
        {
            string sentBody = null;
            var handler = new FakeHttpHandler
            {
                Responder = request =>
                {
                    sentBody = request.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                    return new HttpResponseMessage(HttpStatusCode.NoContent);
                }
            };
            var client = new EngineClient(BaseUrl, Token, handler);

            await client.UpdateProxyAsync(
                new ProxyConfiguration
                {
                    Mode = "socks5",
                    Host = "proxy.example.invalid",
                    Port = 1080,
                    Username = "SYNTHETIC-PROXY-USER-7305",
                    Password = "SYNTHETIC-PROXY-PASSWORD-7306"
                },
                CancellationToken.None);

            Assert.Equal(HttpMethod.Put, handler.LastRequest.Method);
            Assert.Equal("runtime/proxy", handler.LastRequest.RequestUri.AbsolutePath.Trim('/'));
            Assert.Equal(Token, handler.LastRequest.Headers.GetValues("X-Engine-Token").Single());
            Assert.Equal(
                "{\"mode\":\"socks5\",\"host\":\"proxy.example.invalid\",\"port\":1080,\"username\":\"SYNTHETIC-PROXY-USER-7305\",\"password\":\"SYNTHETIC-PROXY-PASSWORD-7306\"}",
                sentBody);
        }

        [Fact]
        public async Task UpdateProxyAsyncSanitizesAllConfigurationValuesEchoedByNonconformingError()
        {
            const string host = "proxy.example.invalid";
            const string username = "SYNTHETIC-PROXY-USER-7307";
            const string password = "SYNTHETIC-PROXY-PASSWORD-7308";
            string body = "{\"detail\":{\"code\":\"invalid_request\",\"message\":\"engine echoed "
                + host + " " + username + " " + password
                + " socks5://" + username + ":" + password + "@" + host + ":1080\"}}";
            var handler = new FakeHttpHandler
            {
                Responder = request => new HttpResponseMessage(HttpStatusCode.Conflict)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json")
                }
            };
            var client = new EngineClient(BaseUrl, Token, handler);

            EngineApiException exception = await Assert.ThrowsAsync<EngineApiException>(
                () => client.UpdateProxyAsync(
                    new ProxyConfiguration
                    {
                        Mode = "socks5",
                        Host = host,
                        Port = 1080,
                        Username = username,
                        Password = password
                    },
                    CancellationToken.None));

            Assert.Equal("invalid_request", exception.Code);
            Assert.DoesNotContain(host, exception.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(username, exception.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(password, exception.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("socks5://", exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        public async Task UpdateProxyAsyncRedactsPercentEncodedAndPlainUserinfoFromNonconformingError()
        {
            const string host = "example.invalid";
            const string username = "user@example";
            const string password = "p@ssword";
            const string httpUrl = "http://user%40example:p%40ssword@example.invalid:8080";
            const string socksUrl = "socks5://user%40example:p%40ssword@example.invalid:1080";
            string body = "{\"detail\":{\"code\":\"invalid_request\",\"message\":\"engine echoed "
                + httpUrl + " and " + socksUrl
                + " with plain " + username + " " + password + "\"}}";
            var handler = new FakeHttpHandler
            {
                Responder = request => new HttpResponseMessage(HttpStatusCode.Conflict)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json")
                }
            };
            var client = new EngineClient(BaseUrl, Token, handler);

            EngineApiException exception = await Assert.ThrowsAsync<EngineApiException>(
                () => client.UpdateProxyAsync(
                    new ProxyConfiguration
                    {
                        Mode = "http",
                        Host = host,
                        Port = 8080,
                        Username = username,
                        Password = password
                    },
                    CancellationToken.None));

            Assert.Equal("invalid_request", exception.Code);
            Assert.Contains("engine echoed", exception.Message, StringComparison.Ordinal);
            string[] forbiddenValues =
            {
                httpUrl,
                socksUrl,
                username,
                password,
                "user%40example",
                "p%40ssword",
                "user%40",
                "%40example",
                "p%40",
                "%40ssword"
            };
            Assert.All(
                forbiddenValues,
                value => Assert.DoesNotContain(value, exception.Message, StringComparison.Ordinal));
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
