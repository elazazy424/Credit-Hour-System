using System.Text.Json;
using System.Text.Json.Nodes;

namespace Credit_Hours_System.Api.CustomMiddlewareLogs
{
    /// <summary>
    /// Removes secrets (passwords, tokens, keys) from request/response bodies before they are logged.
    /// </summary>
    public static class SensitiveDataRedactor
    {
        public const string Mask = "***";
        public const int MaxLoggedBodyLength = 4000;

        private static readonly string[] SensitiveKeyParts =
        {
            "password", "token", "secret", "apikey", "api_key", "authorization"
        };

        /// <summary>
        /// Returns the body with sensitive JSON values masked. Non-JSON bodies are not logged at all,
        /// because they cannot be inspected reliably. Long bodies are truncated.
        /// </summary>
        public static string? Redact(string? body)
        {
            if (string.IsNullOrWhiteSpace(body))
                return body;

            JsonNode? node;
            try
            {
                node = JsonNode.Parse(body);
            }
            catch (JsonException)
            {
                return "[non-JSON body not logged]";
            }

            if (node is null)
                return body;

            RedactNode(node);
            var redacted = node.ToJsonString();
            return redacted.Length > MaxLoggedBodyLength
                ? redacted[..MaxLoggedBodyLength] + "...[truncated]"
                : redacted;
        }

        public static bool IsSensitiveKey(string key)
        {
            var normalized = key.Replace("-", string.Empty).ToLowerInvariant();
            return SensitiveKeyParts.Any(part => normalized.Contains(part));
        }

        private static void RedactNode(JsonNode node)
        {
            switch (node)
            {
                case JsonObject obj:
                    foreach (var key in obj.Select(p => p.Key).ToList())
                    {
                        if (IsSensitiveKey(key))
                            obj[key] = Mask;
                        else if (obj[key] is JsonNode child)
                            RedactNode(child);
                    }
                    break;
                case JsonArray array:
                    foreach (var item in array)
                    {
                        if (item != null)
                            RedactNode(item);
                    }
                    break;
            }
        }
    }
}
