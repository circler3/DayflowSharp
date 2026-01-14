using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace DayflowSharp.Services.AI
{
    public class GeminiProvider : IAIProvider
    {
        private readonly string _baseUrl;

        public GeminiProvider(string baseUrl = "http://localhost:11434")
        {
            _baseUrl = baseUrl.TrimEnd('/');
        }

        public async Task<string> GenerateTextAsync(string prompt, string model, int timeoutSeconds, IEnumerable<string>? imagesBase64 = null, CancellationToken cancellationToken = default)
        {
            // Create new client per request to avoid concurrency issues with Timeout property
            using var client = new HttpClient();
            client.Timeout = System.TimeSpan.FromSeconds(timeoutSeconds);

            var payload = new Dictionary<string, object>
            {
                ["model"] = model,
                ["prompt"] = prompt,
                ["stream"] = false
            };

            if (imagesBase64 != null && imagesBase64.Any())
            {
                payload["images"] = imagesBase64.ToArray();
            }

            var resp = await client.PostAsJsonAsync($"{_baseUrl}/api/generate", payload, cancellationToken);
            resp.EnsureSuccessStatusCode();
            var json = await resp.Content.ReadAsStringAsync(cancellationToken);

            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                if (root.TryGetProperty("response", out var r))
                {
                    return r.GetString() ?? string.Empty;
                }
                if (root.TryGetProperty("output", out var o))
                {
                    return o.GetString() ?? string.Empty;
                }
                if (root.TryGetProperty("output_text", out var ot))
                {
                    return ot.GetString() ?? string.Empty;
                }
            }
            catch { }

            return json;
        }
    }
}
