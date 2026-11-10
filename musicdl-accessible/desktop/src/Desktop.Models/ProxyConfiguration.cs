using System;
using System.Globalization;
using Newtonsoft.Json;

namespace Desktop.Models
{
    public sealed class ProxyConfiguration
    {
        public const string NoneMode = "none";
        public const string HttpMode = "http";
        public const string Socks5Mode = "socks5";

        [JsonProperty("mode")]
        public string Mode { get; set; } = NoneMode;

        [JsonProperty("host")]
        public string Host { get; set; } = string.Empty;

        [JsonProperty("port")]
        public int Port { get; set; }

        [JsonProperty("username")]
        public string Username { get; set; } = string.Empty;

        [JsonProperty("password")]
        public string Password { get; set; } = string.Empty;

        [JsonIgnore]
        public bool IsValid
        {
            get
            {
                if (string.Equals(Mode, NoneMode, StringComparison.Ordinal))
                {
                    return true;
                }

                return (string.Equals(Mode, HttpMode, StringComparison.Ordinal)
                        || string.Equals(Mode, Socks5Mode, StringComparison.Ordinal))
                    && !string.IsNullOrWhiteSpace(Host)
                    && Port >= 1
                    && Port <= 65535;
            }
        }

        public static bool IsPortTextValid(string portText)
        {
            int port;
            return !string.IsNullOrEmpty(portText)
                && int.TryParse(
                    portText,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out port)
                && port >= 1
                && port <= 65535;
        }

        public ProxyConfiguration ToNormalized()
        {
            if (!IsValid)
            {
                throw new InvalidOperationException("Invalid proxy configuration.");
            }

            if (string.Equals(Mode, NoneMode, StringComparison.Ordinal))
            {
                return None();
            }

            return new ProxyConfiguration
            {
                Mode = Mode,
                Host = (Host ?? string.Empty).Trim(),
                Port = Port,
                Username = (Username ?? string.Empty).Trim(),
                Password = Password ?? string.Empty
            };
        }

        public static ProxyConfiguration None()
        {
            return new ProxyConfiguration();
        }
    }
}
