using Newtonsoft.Json;

namespace Desktop.Models
{
    public enum TaskStatus
    {
        [JsonProperty("queued")]
        Queued,
        [JsonProperty("parsing")]
        Parsing,
        [JsonProperty("downloading")]
        Downloading,
        [JsonProperty("completed")]
        Completed,
        [JsonProperty("failed")]
        Failed,
        [JsonProperty("cancelled")]
        Cancelled
    }

    public sealed class DownloadRequest
    {
        [JsonProperty("song_id")]
        public string SongId { get; set; }
    }

    public sealed class DownloadTask
    {
        [JsonProperty("task_id")]
        public string TaskId { get; set; }

        [JsonProperty("song_id")]
        public string SongId { get; set; }

        [JsonProperty("source")]
        public string Source { get; set; }

        [JsonProperty("title")]
        public string Title { get; set; }

        [JsonProperty("artists")]
        public string[] Artists { get; set; }

        [JsonProperty("album")]
        public string Album { get; set; }

        [JsonProperty("status")]
        public TaskStatus Status { get; set; }

        [JsonProperty("progress")]
        public int Progress { get; set; }

        [JsonProperty("downloaded_bytes")]
        public int DownloadedBytes { get; set; }

        [JsonProperty("total_bytes")]
        public int? TotalBytes { get; set; }

        [JsonProperty("speed_bytes_per_second")]
        public int? SpeedBytesPerSecond { get; set; }

        [JsonProperty("error_code")]
        public string ErrorCode { get; set; }

        [JsonProperty("error_message")]
        public string ErrorMessage { get; set; }

        [JsonProperty("created_at")]
        public string CreatedAt { get; set; }

        [JsonProperty("completed_at")]
        public string CompletedAt { get; set; }

        [JsonProperty("file_path")]
        public string FilePath { get; set; }

        [JsonProperty("file_available")]
        public bool FileAvailable { get; set; }
    }
}
