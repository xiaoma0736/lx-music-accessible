using Newtonsoft.Json;

namespace Desktop.Models
{
    public sealed class SourceInfo
    {
        [JsonProperty("id")]
        public string Id { get; set; }

        [JsonProperty("display_name")]
        public string DisplayName { get; set; }

        [JsonProperty("enabled")]
        public bool Enabled { get; set; }

        [JsonProperty("requires_cookie")]
        public bool RequiresCookie { get; set; }

        [JsonProperty("status")]
        public string Status { get; set; }
    }
}
