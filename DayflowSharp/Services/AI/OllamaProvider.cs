using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace DayflowSharp.Services.AI
{
    public class OllamaProvider : IAIProvider
    {
        private readonly string _baseUrl;
        public OllamaProvider(string baseUrl = "http://localhost:11434")
        {
            _baseUrl = baseUrl.TrimEnd('/');
        }

        public async Task<string> GenerateTextAsync(string prompt, string model, int timeoutSeconds, IEnumerable<string>? imagesBase64 = null, CancellationToken cancellationToken = default)
        {
            using var client = new HttpClient();
            client.Timeout = System.TimeSpan.FromSeconds(timeoutSeconds);

            if (imagesBase64 == null || !imagesBase64.Any())
            {
                var payload = new
                {
                    model = model,
                    prompt = prompt,
                    stream = false
                };
                var resp = await client.PostAsJsonAsync($"{_baseUrl}/api/generate", payload, cancellationToken);
                resp.EnsureSuccessStatusCode();
                var json = await resp.Content.ReadAsStringAsync(cancellationToken);
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("response", out var r))
                {
                    return r.GetString() ?? string.Empty;
                }
                return json;
            }
            else
            {
                var payload = new Dictionary<string, object>
                {
                    ["model"] = model,
                    ["prompt"] = prompt,
                    ["stream"] = false,
                    ["images"] = imagesBase64.ToArray()
                };

                var resp = await client.PostAsJsonAsync($"{_baseUrl}/api/generate", payload, cancellationToken);
                resp.EnsureSuccessStatusCode();
                var json = await resp.Content.ReadAsStringAsync(cancellationToken);
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("response", out var r))
                {
                    return r.GetString() ?? string.Empty;
                }
                return json;
            }
        }
    }
}
