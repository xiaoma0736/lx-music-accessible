using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using LXMusicAccessible.Audio;
using LXMusicAccessible.Models;
using LXMusicAccessible.Services;
using LXMusicAccessible.Tests.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace LXMusicAccessible.Tests;

public sealed class MusicPlayerBackgroundTests
{
    [Fact]
    public async Task Playback_opens_before_noncritical_lyrics_can_hold_the_remote_endpoint()
    {
        var endpoint = new ContendedRemoteEndpoint(TimeSpan.FromMilliseconds(300));
        var sources = new ContendedPlaybackSources(endpoint);
        using var fixture = new PlayerFixture(sources: sources);
        using var lyrics = new LyricsWorkflow(
            NullLogger<LyricsWorkflow>.Instance,
            endpoint,
            fixture.Player,
            fixture.AudioControl,
            fixture.Background,
            fixture.Announcer,
            startPositionTracking: false);
        var timer = Stopwatch.StartNew();

        var result = await fixture.Player.PlayAsync(new(
            [NetworkSong("song", "qq")],
            NetworkSong("song", "qq"),
            Origin: PlaybackQueueOrigin.Search));

        Assert.Equal(PlaybackResultStatus.Playing, result.Status);
        Assert.True(
            fixture.Audio.FirstLoadElapsed < TimeSpan.FromMilliseconds(100),
            $"Enter-to-audio-open took {fixture.Audio.FirstLoadElapsed.TotalMilliseconds:F0} ms");
        Assert.True(timer.Elapsed < TimeSpan.FromMilliseconds(150));
    }

    [Fact]
    public async Task Sequential_previous_next_and_natural_end_are_observable_through_the_public_seam()
    {
        using var fixture = new PlayerFixture();
        var songs = new[] { LocalSong("a"), LocalSong("b"), LocalSong("c") };
        var completed = new List<PlaybackQueueOrigin>();
        fixture.Player.QueueCompleted += (_, args) => completed.Add(args.Origin);

        await fixture.Player.PlayAsync(new(songs, songs[1], Origin: PlaybackQueueOrigin.Search));
        Assert.Equal("a", (await fixture.Player.PreviousAsync()).Music?.Id);
        Assert.Equal("b", (await fixture.Player.NextAsync()).Music?.Id);
        Assert.Equal("c", (await fixture.Player.NextAsync()).Music?.Id);

        fixture.Audio.RaiseCompleted();
        await fixture.Background.WaitAsync("music-player.play");

        Assert.Equal(new[] { PlaybackQueueOrigin.Search }, completed);
        Assert.Equal("c", fixture.Player.CurrentMusic?.Id);
    }

    [Fact]
    public async Task List_loop_wraps_both_directions()
    {
        using var fixture = new PlayerFixture();
        var songs = new[] { LocalSong("a"), LocalSong("b") };
        fixture.Player.Mode = PlayMode.Loop;
        await fixture.Player.PlayAsync(new(songs, songs[1]));

        Assert.Equal("a", (await fixture.Player.NextAsync()).Music?.Id);
        Assert.Equal("b", (await fixture.Player.PreviousAsync()).Music?.Id);
    }

    [Fact]
    public async Task Single_loop_replays_current_song_on_natural_end()
    {
        using var fixture = new PlayerFixture();
        var songs = new[] { LocalSong("a"), LocalSong("b") };
        fixture.Player.Mode = PlayMode.SingleLoop;
        await fixture.Player.PlayAsync(new(songs, songs[0]));

        fixture.Audio.RaiseCompleted();
        await fixture.Background.WaitAsync("music-player.play");

        Assert.Equal("a", fixture.Player.CurrentMusic?.Id);
        Assert.Equal(new[] { "a", "a" }, fixture.Audio.LoadedUrls);
    }

    [Fact]
    public async Task Shuffle_uses_the_controlled_random_adapter()
    {
        using var fixture = new PlayerFixture(random: new FixedRandom(2));
        var songs = new[] { LocalSong("a"), LocalSong("b"), LocalSong("c") };
        fixture.Player.Mode = PlayMode.Shuffle;
        await fixture.Player.PlayAsync(new(songs, songs[0]));

        var result = await fixture.Player.NextAsync();

        Assert.Equal("c", result.Music?.Id);
    }

    [Fact]
    public async Task Alternative_sources_fail_in_order_then_the_first_playable_match_wins()
    {
        var sources = new ControlledPlaybackSources(["b", "c"]);
        var requested = NetworkSong("original", "a");
        requested.PlayUrl = "bad-a";
        sources.AddAlternative("b", NetworkSong("match-b", "b"), "bad-b");
        sources.AddAlternative("c", NetworkSong("match-c", "c"), "good-c");
        using var fixture = new PlayerFixture(sources: sources);
        fixture.Audio.FailingUrls.UnionWith(["bad-a", "bad-b"]);

        var result = await fixture.Player.PlayAsync(new(
            [requested],
            requested,
            "320k"));

        Assert.Equal(PlaybackResultStatus.Playing, result.Status);
        Assert.Equal("c", result.Music?.Source);
        Assert.Equal("bad-a", fixture.Audio.LoadedUrls[0]);
        Assert.Equal("good-c", fixture.Audio.LoadedUrls[^1]);
        Assert.Equal(new[] { "b", "c" }, sources.SearchedSources.OrderBy(item => item));
        Assert.NotEmpty(sources.ResolvedQualities);
        Assert.Equal("320k", sources.ResolvedQualities.First());
        Assert.All(sources.ResolvedQualities.Skip(1), quality => Assert.Equal("128k", quality));
        Assert.Single(fixture.Announcer.Announcements, item =>
            item.Kind == AnnouncementKind.Success);
    }

    [Fact]
    public async Task Short_license_notice_audio_is_rejected_before_playback_and_falls_back()
    {
        var sources = new ControlledPlaybackSources(["b"]);
        var requested = NetworkSong("original", "qq");
        requested.PlayUrl = "notice-audio";
        sources.AddAlternative("b", NetworkSong("match-b", "b"), "good-b");
        using var fixture = new PlayerFixture(sources: sources);
        fixture.Audio.UrlDurations["notice-audio"] = TimeSpan.FromSeconds(7);

        var result = await fixture.Player.PlayAsync(new([requested], requested, "128k"));

        Assert.Equal(PlaybackResultStatus.Playing, result.Status);
        Assert.Equal("b", result.Music?.Source);
        Assert.Contains("notice-audio", fixture.Audio.LoadedUrls);
        Assert.DoesNotContain("notice-audio", fixture.Audio.PlayedUrls);
        Assert.Equal("good-b", fixture.Audio.PlayedUrls.Single());
    }

    [Fact]
    public async Task Unknown_audio_duration_does_not_reject_normal_playback()
    {
        var requested = NetworkSong("unknown-duration", "qq");
        requested.PlayUrl = "unknown-audio";
        using var fixture = new PlayerFixture();
        fixture.Audio.UrlDurations["unknown-audio"] = TimeSpan.Zero;

        var result = await fixture.Player.PlayAsync(new([requested], requested, "128k"));

        Assert.Equal(PlaybackResultStatus.Playing, result.Status);
        Assert.Equal("unknown-audio", fixture.Audio.PlayedUrls.Single());
    }

    [Fact]
    public async Task Preferred_source_success_opens_audio_without_starting_unrelated_sources()
    {
        var sources = new DelayedAlternativeSources(
            ["b", "c", "d"],
            TimeSpan.FromMilliseconds(20),
            playableSource: "a");
        using var fixture = new PlayerFixture(sources: sources);
        var requested = NetworkSong("preferred", "a");

        var result = await fixture.Player.PlayAsync(new([requested], requested));

        Assert.Equal(PlaybackResultStatus.Playing, result.Status);
        Assert.Equal("a", result.Music?.Source);
        Assert.Empty(sources.SearchedSources);
        Assert.True(fixture.Audio.FirstLoadElapsed < TimeSpan.FromMilliseconds(100));
    }

    [Fact]
    public async Task Slow_alternative_sources_do_not_accumulate_into_playback_start_delay()
    {
        var sources = new DelayedAlternativeSources(
            ["b", "c", "d", "e", "f"],
            TimeSpan.FromMilliseconds(60),
            playableSource: "c");
        using var fixture = new PlayerFixture(sources: sources);
        var requested = NetworkSong("original", "a");

        var result = await fixture.Player.PlayAsync(new([requested], requested));

        Assert.Equal(PlaybackResultStatus.Playing, result.Status);
        Assert.Equal("c", result.Music?.Source);
        Assert.True(
            fixture.Audio.FirstLoadElapsed < TimeSpan.FromMilliseconds(260),
            $"Scaled slow-source fallback took {fixture.Audio.FirstLoadElapsed.TotalMilliseconds:F0} ms");
    }

    [Fact]
    public async Task All_slow_sources_fail_within_one_bounded_fallback_window()
    {
        var sources = new DelayedAlternativeSources(
            ["b", "c", "d", "e", "f"],
            TimeSpan.FromMilliseconds(60),
            playableSource: null);
        using var fixture = new PlayerFixture(sources: sources);
        var requested = NetworkSong("original", "a");
        var timer = Stopwatch.StartNew();

        var result = await fixture.Player.PlayAsync(new([requested], requested));

        Assert.Equal(PlaybackResultStatus.Failed, result.Status);
        Assert.True(
            timer.Elapsed < TimeSpan.FromMilliseconds(300),
            $"Scaled all-source failure took {timer.Elapsed.TotalMilliseconds:F0} ms");
        Assert.Equal(5, sources.SearchedSources.Count);
    }

    [Fact]
    public async Task All_sources_fail_at_the_fixed_limit_and_announce_one_understandable_error()
    {
        var sourceIds = Enumerable.Range(1, 7).Select(index => $"s{index}").ToArray();
        var sources = new ControlledPlaybackSources(sourceIds);
        var requested = NetworkSong("original", "a");
        foreach (var sourceId in sourceIds)
            sources.AddAlternative(sourceId, NetworkSong($"match-{sourceId}", sourceId), null);
        using var fixture = new PlayerFixture(sources: sources);

        var result = await fixture.Player.PlayAsync(new([requested], requested));

        Assert.Equal(PlaybackResultStatus.Failed, result.Status);
        Assert.Equal(sourceIds.Take(5).OrderBy(item => item), sources.SearchedSources.OrderBy(item => item));
        var error = Assert.Single(fixture.Announcer.Announcements, item =>
            item.Kind == AnnouncementKind.Error);
        Assert.Contains("已尝试所有可用音源", error.Text);
    }

    [Fact]
    public async Task New_queue_cancels_old_generation_before_it_can_publish_or_advance()
    {
        using var fixture = new PlayerFixture(blockedUrl: "old");
        var oldMusic = LocalSong("old");
        var newMusic = LocalSong("new");
        var oldPlay = fixture.Player.PlayAsync(new([oldMusic], oldMusic));
        await fixture.Audio.BlockedLoadStarted.Task;

        var newPlay = fixture.Player.PlayAsync(new([newMusic], newMusic));
        var results = await Task.WhenAll(oldPlay, newPlay);

        Assert.Equal(PlaybackResultStatus.Superseded, results[0].Status);
        Assert.Equal(PlaybackResultStatus.Playing, results[1].Status);
        Assert.Same(newMusic, fixture.Player.CurrentMusic);
        Assert.Equal(PlaybackResultStatus.QueueCompleted, (await fixture.Player.NextAsync()).Status);
        Assert.Equal(0, fixture.Background.ActiveCount);
    }

    [Fact]
    public async Task Replacing_queue_cancels_precache_and_removes_its_owned_temp_file()
    {
        var content = new BlockingContent();
        using var http = new HttpClient(new SingleResponseHandler(content));
        using var fixture = new PlayerFixture(httpClient: http);
        var current = LocalSong("current");
        var next = NetworkSong("next", "fixture");
        next.PlayUrl = "https://fixture.invalid/next.mp3";
        await fixture.Player.PlayAsync(new([current, next], current));
        await content.ReadStarted.Task;
        Assert.Single(Directory.EnumerateFiles(fixture.CacheDirectory, "lxmusic_pre_*.tmp"));

        var replacement = LocalSong("replacement");
        await fixture.Player.PlayAsync(new([replacement], replacement));
        await fixture.Background.WaitAsync("music-player.precache");

        Assert.Empty(Directory.EnumerateFiles(fixture.CacheDirectory));
        Assert.Equal(1, content.DisposeCount);
    }

    private static MusicInfo LocalSong(string id) => new()
    {
        Id = id,
        Source = "Local",
        Title = id,
        Artist = "fixture",
        Duration = "03:00",
        PlayUrl = id
    };

    private static MusicInfo NetworkSong(string id, string source) => new()
    {
        Id = id,
        Source = source,
        Title = "同一首歌",
        Artist = "同一歌手",
        Album = "同一专辑",
        Duration = "03:00"
    };

    private sealed class PlayerFixture : IAsyncDisposable
    {
        private readonly string _directory =
            Path.Combine(Path.GetTempPath(), "LXMusicAccessible.Player-" + Guid.NewGuid().ToString("N"));
        private readonly HttpClient _httpClient;
        private readonly MusicPlayerService _implementation;

        public PlayerFixture(
            IPlaybackSourceAdapter? sources = null,
            string? blockedUrl = null,
            HttpClient? httpClient = null,
            Random? random = null,
            TimeSpan? audioDuration = null)
        {
            Audio = new ControlledAudioPlayer(blockedUrl, audioDuration);
            Sources = sources ?? new ControlledPlaybackSources([]);
            Announcer = new RecordingAnnouncer();
            Background = new BackgroundWorkHost(NullLogger<BackgroundWorkHost>.Instance);
            CacheDirectory = Path.Combine(_directory, "cache");
            _httpClient = httpClient ?? new HttpClient(new RejectAllHandler());
            _implementation = new MusicPlayerService(
                NullLogger<MusicPlayerService>.Instance,
                Audio,
                Sources,
                Announcer,
                Background,
                _httpClient,
                CacheDirectory,
                random);
        }

        public ControlledAudioPlayer Audio { get; }
        public IPlaybackSourceAdapter Sources { get; }
        public RecordingAnnouncer Announcer { get; }
        public BackgroundWorkHost Background { get; }
        public IPlaybackCoordinator Player => _implementation;
        public IAudioPlaybackControl AudioControl => _implementation;
        public string CacheDirectory { get; }

        public async ValueTask DisposeAsync()
        {
            await _implementation.DisposeAsync();
            await Background.DisposeAsync();
            _httpClient.Dispose();
            Directory.Delete(_directory, recursive: true);
        }
    }

    private sealed class ContendedRemoteEndpoint(TimeSpan lyricHold) : ILyricService
    {
        private readonly SemaphoreSlim _connection = new(1, 1);

        public async Task<LyricResult?> GetLyricAsync(
            MusicInfo music,
            CancellationToken cancellationToken = default)
        {
            await _connection.WaitAsync(cancellationToken);
            try
            {
                await Task.Delay(lyricHold, cancellationToken);
                return null;
            }
            finally
            {
                _connection.Release();
            }
        }

        public async Task<string> ResolveAsync(CancellationToken cancellationToken)
        {
            await _connection.WaitAsync(cancellationToken);
            try { return "https://fixture.invalid/song.mp3"; }
            finally { _connection.Release(); }
        }
    }

    private sealed class ContendedPlaybackSources(ContendedRemoteEndpoint endpoint)
        : IPlaybackSourceAdapter
    {
        public IReadOnlyList<string> GetAlternativeSourceIds(string currentSource) => [];

        public async Task<string?> ResolveAsync(
            MusicInfo music,
            string quality,
            CancellationToken cancellationToken) =>
            await endpoint.ResolveAsync(cancellationToken);

        public Task<IReadOnlyList<MusicInfo>> FindAlternativesAsync(
            MusicInfo music,
            string sourceId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MusicInfo>>([]);

        public Task<PlaybackSourceResolution?> ResolveExactAsync(
            MusicInfo music,
            string sourceId,
            string quality,
            CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }

    private sealed class ControlledPlaybackSources(
        IReadOnlyList<string> sourceIds) : IPlaybackSourceAdapter
    {
        private readonly Dictionary<string, (MusicInfo Music, string? Url)> _alternatives =
            new(StringComparer.OrdinalIgnoreCase);

        public ConcurrentQueue<string> SearchedSources { get; } = [];
        public ConcurrentQueue<string> ResolvedQualities { get; } = [];

        public void AddAlternative(string sourceId, MusicInfo music, string? url) =>
            _alternatives[sourceId] = (music, url);

        public IReadOnlyList<string> GetAlternativeSourceIds(string currentSource) => sourceIds;

        public Task<PlaybackSourceResolution?> ResolveAsync(
            MusicInfo music,
            string quality,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ResolvedQualities.Enqueue(quality);
            var match = _alternatives.Values.FirstOrDefault(entry =>
                ReferenceEquals(entry.Music, music));
            return Task.FromResult(match.Music is null ? music.PlayUrl : match.Url);
        }

        public Task<IReadOnlyList<MusicInfo>> FindAlternativesAsync(
            MusicInfo music,
            string sourceId,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            SearchedSources.Enqueue(sourceId);
            IReadOnlyList<MusicInfo> result = _alternatives.TryGetValue(sourceId, out var entry)
                ? [entry.Music]
                : [];
            return Task.FromResult(result);
        }

        public Task<PlaybackSourceResolution?> ResolveExactAsync(
            MusicInfo music,
            string sourceId,
            string quality,
            CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }

    private sealed class DelayedAlternativeSources(
        IReadOnlyList<string> sourceIds,
        TimeSpan delay,
        string? playableSource) : IPlaybackSourceAdapter
    {
        public ConcurrentQueue<string> SearchedSources { get; } = [];

        public IReadOnlyList<string> GetAlternativeSourceIds(string currentSource) => sourceIds;

        public async Task<string?> ResolveAsync(
            MusicInfo music,
            string quality,
            CancellationToken cancellationToken)
        {
            await Task.Delay(delay, cancellationToken);
            return string.Equals(music.Source, playableSource, StringComparison.OrdinalIgnoreCase)
                ? $"good-{music.Source}"
                : null;
        }

        public async Task<IReadOnlyList<MusicInfo>> FindAlternativesAsync(
            MusicInfo music,
            string sourceId,
            CancellationToken cancellationToken)
        {
            await Task.Delay(delay, cancellationToken);
            SearchedSources.Enqueue(sourceId);
            return [NetworkSong($"match-{sourceId}", sourceId)];
        }

        public Task<PlaybackSourceResolution?> ResolveExactAsync(
            MusicInfo music,
            string sourceId,
            string quality,
            CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }

    private sealed class ControlledAudioPlayer(
        string? blockedUrl = null,
        TimeSpan? duration = null) : IAudioPlayer
    {
        private readonly Stopwatch _timer = Stopwatch.StartNew();
        private readonly TimeSpan _duration = duration ?? TimeSpan.FromMinutes(3);
        private string? _loadedUrl;
        public TaskCompletionSource<object?> BlockedLoadStarted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public List<string> LoadedUrls { get; } = [];
        public List<string> PlayedUrls { get; } = [];
        public HashSet<string> FailingUrls { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, TimeSpan> UrlDurations { get; } = new(StringComparer.Ordinal);
        public TimeSpan FirstLoadElapsed { get; private set; } = Timeout.InfiniteTimeSpan;
        public double Volume { get; set; }
        public TimeSpan Position { get; set; }
        public TimeSpan Duration => _loadedUrl is not null && UrlDurations.TryGetValue(_loadedUrl, out var duration)
            ? duration
            : _duration;
        public int CurrentOutputDeviceIndex => -1;
        public AudioPlayerState State { get; set; }
        public event EventHandler<AudioPlayerState>? StateChanged { add { } remove { } }
        public event EventHandler? PlaybackCompleted;

        public async Task LoadAsync(string url, CancellationToken cancellationToken = default)
        {
            if (FirstLoadElapsed == Timeout.InfiniteTimeSpan) FirstLoadElapsed = _timer.Elapsed;
            LoadedUrls.Add(url);
            _loadedUrl = url;
            if (FailingUrls.Contains(url)) throw new InvalidOperationException("fixture failure");
            if (!string.Equals(url, blockedUrl, StringComparison.Ordinal)) return;
            BlockedLoadStarted.TrySetResult(null);
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }

        public Task PlayAsync()
        {
            if (_loadedUrl is not null) PlayedUrls.Add(_loadedUrl);
            State = AudioPlayerState.Playing;
            return Task.CompletedTask;
        }

        public void RaiseCompleted() => PlaybackCompleted?.Invoke(this, EventArgs.Empty);
        public void Pause() => State = AudioPlayerState.Paused;
        public void Stop() => State = AudioPlayerState.Stopped;
        public string? GetActualQuality() => null;
        public IReadOnlyList<OutputDeviceInfo> GetOutputDevices() => [];
        public bool SwitchOutputDevice(int index) => false;
        public void SeekTo(TimeSpan position) => Position = position;
        public void Dispose() { }
    }

    private sealed class FixedRandom(int index) : Random
    {
        public override int Next(int maxValue) => index % maxValue;
    }

    private sealed class RejectAllHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Unexpected HTTP request in playback test.");
    }

    private sealed class SingleResponseHandler(HttpContent content) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
    }

    private sealed class BlockingContent : HttpContent
    {
        private int _disposed;
        public TaskCompletionSource<object?> ReadStarted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int DisposeCount { get; private set; }

        protected override async Task SerializeToStreamAsync(
            Stream stream,
            TransportContext? context)
        {
            ReadStarted.TrySetResult(null);
            await Task.Delay(Timeout.InfiniteTimeSpan);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 1;
            return true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && Interlocked.Exchange(ref _disposed, 1) == 0)
                DisposeCount++;
            base.Dispose(disposing);
        }
    }
}
