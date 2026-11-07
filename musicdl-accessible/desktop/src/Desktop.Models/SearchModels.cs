using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using Newtonsoft.Json;

namespace Desktop.Models
{
    public sealed class Song
    {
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

        [JsonProperty("ext")]
        public string Ext { get; set; }

        [JsonProperty("quality")]
        public string Quality { get; set; }

        [JsonProperty("file_size_bytes")]
        public int? FileSizeBytes { get; set; }

        [JsonProperty("duration_s")]
        public int? DurationSeconds { get; set; }

        [JsonProperty("bitrate")]
        public int? Bitrate { get; set; }

        [JsonProperty("cover_url")]
        public string CoverUrl { get; set; }

        [JsonProperty("downloadable")]
        public bool Downloadable { get; set; }
    }

    public sealed class UpstreamCheck
    {
        [JsonProperty("project")]
        public string Project { get; set; } = "";

        [JsonProperty("current_version")]
        public string CurrentVersion { get; set; } = "";

        [JsonProperty("latest_version")]
        public string LatestVersion { get; set; } = "";

        [JsonProperty("update_available")]
        public bool UpdateAvailable { get; set; }

        [JsonProperty("release_url")]
        public string ReleaseUrl { get; set; } = "";

        [JsonProperty("error")]
        public string Error { get; set; } = "";
    }

    public sealed class SearchRequest
    {
        [JsonProperty("keyword")]
        public string Keyword { get; set; }

        [JsonProperty("limit_per_source")]
        public int LimitPerSource { get; set; }

        [JsonProperty("sources", NullValueHandling = NullValueHandling.Ignore)]
        public string[] Sources { get; set; }
    }

    public sealed class SourceFailure
    {
        [JsonProperty("source")]
        public string Source { get; set; }

        [JsonProperty("code")]
        public string Code { get; set; }

        [JsonProperty("message")]
        public string Message { get; set; }
    }

    public sealed class SearchResponse
    {
        [JsonProperty("keyword")]
        public string Keyword { get; set; }

        [JsonProperty("results")]
        public Dictionary<string, Song[]> Results { get; set; }

        [JsonProperty("failures")]
        public SourceFailure[] Failures { get; set; }
    }

    public sealed class SearchJobCreated
    {
        [JsonProperty("search_job_id")]
        public string SearchJobId { get; set; } = "";

        [JsonProperty("state")]
        public string State { get; set; } = "";
    }

    public sealed class SearchJobSourceStatus
    {
        [JsonProperty("source")]
        public string Source { get; set; } = "";

        [JsonProperty("status")]
        public string Status { get; set; } = "";

        [JsonProperty("result_count")]
        public int ResultCount { get; set; }

        [JsonProperty("cancel_requested")]
        public bool CancelRequested { get; set; }

        [JsonProperty("display_name")]
        public string DisplayName { get; set; } = "";

        /// <summary>
        /// Gets or sets backend failure detail; JSON null and omitted values remain null.
        /// The engine sends null while queued, searching, and completed.
        /// </summary>
        [JsonProperty("error_message")]
        public string ErrorMessage { get; set; }
    }

    public sealed class SearchJobStatus
    {
        [JsonProperty("search_job_id")]
        public string SearchJobId { get; set; } = "";

        [JsonProperty("keyword")]
        public string Keyword { get; set; } = "";

        [JsonProperty("state")]
        public string State { get; set; } = "";

        [JsonProperty("cancel_requested")]
        public bool CancelRequested { get; set; }

        [JsonProperty("sources")]
        public SearchJobSourceStatus[] Sources { get; set; } = new SearchJobSourceStatus[0];

        /// <summary>
        /// Gets or sets completed songs grouped by source ID using ordinal source keys.
        /// </summary>
        [JsonProperty("results")]
        public Dictionary<string, Song[]> Results { get; set; } =
            new Dictionary<string, Song[]>(StringComparer.Ordinal);

        [JsonProperty("failures")]
        public SourceFailure[] Failures { get; set; } = new SourceFailure[0];

        [JsonProperty("completed_source_count")]
        public int CompletedSourceCount { get; set; }

        [JsonProperty("total_source_count")]
        public int TotalSourceCount { get; set; }

        [JsonProperty("result_count")]
        public int ResultCount { get; set; }

        [OnDeserialized]
        private void NormalizeCollectionsAfterDeserialization(StreamingContext context)
        {
            if (Sources == null)
            {
                Sources = new SearchJobSourceStatus[0];
            }

            if (Results == null)
            {
                Results = new Dictionary<string, Song[]>(StringComparer.Ordinal);
            }

            if (Failures == null)
            {
                Failures = new SourceFailure[0];
            }
        }
    }
}
