using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using Desktop.Models;
using Newtonsoft.Json;

namespace Desktop.UI.Security
{
    public sealed class ProtectedSettings
    {
        private readonly Func<byte[], byte[]> _protect;
        private readonly Func<byte[], byte[]> _unprotect;

        public ProtectedSettings()
            : this(
                bytes => ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser),
                bytes => ProtectedData.Unprotect(bytes, null, DataProtectionScope.CurrentUser))
        {
        }

        public ProtectedSettings(
            Func<byte[], byte[]> protect,
            Func<byte[], byte[]> unprotect)
        {
            if (protect == null)
            {
                throw new ArgumentNullException(nameof(protect));
            }

            if (unprotect == null)
            {
                throw new ArgumentNullException(nameof(unprotect));
            }

            _protect = protect;
            _unprotect = unprotect;
        }

        public string Protect(IReadOnlyDictionary<string, string> values)
        {
            if (values == null || values.Count == 0)
            {
                return string.Empty;
            }

            var payload = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, string> item in values)
            {
                payload[item.Key] = item.Value;
            }
            string json = JsonConvert.SerializeObject(
                payload,
                Formatting.None,
                new JsonSerializerSettings { Culture = System.Globalization.CultureInfo.InvariantCulture });
            byte[] protectedBytes = _protect(Encoding.UTF8.GetBytes(json));
            return Convert.ToBase64String(protectedBytes);
        }

        public string ProtectProxyConfiguration(ProxyConfiguration configuration)
        {
            if (configuration == null || !configuration.IsValid)
            {
                throw new ArgumentException("The proxy configuration is invalid.", nameof(configuration));
            }

            ProxyConfiguration normalized = configuration.ToNormalized();
            string json = JsonConvert.SerializeObject(
                normalized,
                Formatting.None,
                new JsonSerializerSettings { Culture = System.Globalization.CultureInfo.InvariantCulture });
            byte[] protectedBytes = _protect(Encoding.UTF8.GetBytes(json));
            return Convert.ToBase64String(protectedBytes);
        }

        public ProxyConfiguration UnprotectProxyConfiguration(string encryptedValue)
        {
            if (string.IsNullOrWhiteSpace(encryptedValue))
            {
                return ProxyConfiguration.None();
            }

            try
            {
                byte[] encryptedBytes = Convert.FromBase64String(encryptedValue);
                byte[] jsonBytes = _unprotect(encryptedBytes);
                string json = Encoding.UTF8.GetString(jsonBytes);
                ProxyConfiguration configuration = JsonConvert.DeserializeObject<ProxyConfiguration>(json);
                if (configuration == null || !configuration.IsValid)
                {
                    return ProxyConfiguration.None();
                }

                return configuration.ToNormalized();
            }
            catch (Exception)
            {
                // Corrupt, incompatible, or non-Current-user payloads must never break settings or UI startup.
                return ProxyConfiguration.None();
            }
        }

        public IReadOnlyDictionary<string, string> Unprotect(string encryptedValue)
        {
            if (string.IsNullOrWhiteSpace(encryptedValue))
            {
                return new Dictionary<string, string>(StringComparer.Ordinal);
            }

            try
            {
                byte[] encryptedBytes = Convert.FromBase64String(encryptedValue);
                byte[] jsonBytes = _unprotect(encryptedBytes);
                string json = Encoding.UTF8.GetString(jsonBytes);
                var values = JsonConvert.DeserializeObject<Dictionary<string, string>>(json);
                if (values == null)
                {
                    return new Dictionary<string, string>(StringComparer.Ordinal);
                }

                var result = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, string> item in values)
                {
                    result[item.Key] = item.Value;
                }

                return result;
            }
            catch (Exception)
            {
                // Corrupt, incompatible, or non-Current-user payloads must never break settings or UI startup.
                return new Dictionary<string, string>(StringComparer.Ordinal);
            }
        }
    }
}
