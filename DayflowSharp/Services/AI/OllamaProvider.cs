using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;

namespace DayflowSharp.Services.AI
{
    public class OllamaProvider : IAIProvider
    {
        private readonly HttpClient _http = new HttpClient { Timeout = System.TimeSpan.FromSeconds(120) };
        private readonly string _baseUrl;
        public OllamaProvider(string baseUrl = "http://localhost:11434")
        {
            _baseUrl = baseUrl.TrimEnd('/');
        }

        public async Task<string> GenerateTextAsync(string prompt, string model, int timeoutSeconds, IEnumerable<string>? imagesBase64 = null)
        {
            _http.Timeout = System.TimeSpan.FromSeconds(timeoutSeconds);

            if (imagesBase64 == null || !imagesBase64.Any())
            {
                var payload = new
                {
                    model = model,
                    prompt = prompt,
                    stream = false
                };
                var resp = await _http.PostAsJsonAsync($"{_baseUrl}/api/generate", payload);
                resp.EnsureSuccessStatusCode();
                var json = await resp.Content.ReadAsStringAsync();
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

                var resp = await _http.PostAsJsonAsync($"{_baseUrl}/api/generate", payload);
                resp.EnsureSuccessStatusCode();
                var json = await resp.Content.ReadAsStringAsync();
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
