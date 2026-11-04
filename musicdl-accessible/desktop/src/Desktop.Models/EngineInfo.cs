using Newtonsoft.Json;

namespace Desktop.Models
{
    public sealed class EngineInfo
    {
        [JsonProperty("engine_version")]
        public string EngineVersion { get; set; }

        [JsonProperty("api_version")]
        public string ApiVersion { get; set; }

        [JsonProperty("musicdl_version")]
        public string MusicdlVersion { get; set; }

        [JsonProperty("status")]
        public string Status { get; set; }
    }
}
