using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using DayflowSharp.Services;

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
                    var text = r.GetString() ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(text))
                    {
                        var done = doc.RootElement.TryGetProperty("done", out var doneEl) ? doneEl.ToString() : "n/a";
                        var doneReason = doc.RootElement.TryGetProperty("done_reason", out var reasonEl) ? reasonEl.GetString() : null;
                        var evalCount = doc.RootElement.TryGetProperty("eval_count", out var evalEl) ? evalEl.ToString() : "n/a";
                        var promptEvalCount = doc.RootElement.TryGetProperty("prompt_eval_count", out var promptEvalEl) ? promptEvalEl.ToString() : "n/a";
                        Logger.Warn($"[OllamaProvider] Empty response from model '{model}'. done={done}, done_reason='{doneReason ?? "n/a"}', eval_count={evalCount}, prompt_eval_count={promptEvalCount}, images=0");
                    }
                    return text;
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
                    var text = r.GetString() ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(text))
                    {
                        var done = doc.RootElement.TryGetProperty("done", out var doneEl) ? doneEl.ToString() : "n/a";
                        var doneReason = doc.RootElement.TryGetProperty("done_reason", out var reasonEl) ? reasonEl.GetString() : null;
                        var evalCount = doc.RootElement.TryGetProperty("eval_count", out var evalEl) ? evalEl.ToString() : "n/a";
                        var promptEvalCount = doc.RootElement.TryGetProperty("prompt_eval_count", out var promptEvalEl) ? promptEvalEl.ToString() : "n/a";
                        Logger.Warn($"[OllamaProvider] Empty response from model '{model}'. done={done}, done_reason='{doneReason ?? "n/a"}', eval_count={evalCount}, prompt_eval_count={promptEvalCount}, images={imagesBase64.Count()}");
                    }
                    return text;
                }
                return json;
            }
        }
    }
}
