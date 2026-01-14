using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace DayflowSharp.Services
{
    public static class AppNameHelper
    {
        public static IReadOnlyList<string> ParseAppNames(string? raw)
        {
            var s = (raw ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(s)) return Array.Empty<string>();

            // Try JSON array first
            if (s.StartsWith("[", StringComparison.Ordinal))
            {
                try
                {
                    using var doc = JsonDocument.Parse(s);
                    if (doc.RootElement.ValueKind == JsonValueKind.Array)
                    {
                        var list = new List<string>();
                        foreach (var el in doc.RootElement.EnumerateArray())
                        {
                            if (el.ValueKind != JsonValueKind.String) continue;
                            var v = el.GetString();
                            if (!string.IsNullOrWhiteSpace(v)) list.Add(v.Trim());
                        }
                        return list;
                    }
                }
                catch
                {
                    // ignore JSON parse failures
                }
            }

            // Fallback: comma/semicolon/pipe separated
            return s.Split(new[] { ',', ';', '|' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Trim())
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .ToList();
        }

        public static string GetMainApp(string? appNamesRaw)
        {
            var apps = ParseAppNames(appNamesRaw);
            if (apps.Count == 0) return string.Empty;

            // Pick the most frequent; tie-break by first appearance.
            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in apps)
            {
                if (counts.TryGetValue(a, out var n)) counts[a] = n + 1;
                else counts[a] = 1;
            }

            string best = apps[0];
            var bestCount = counts.TryGetValue(best, out var bc) ? bc : 1;
            foreach (var a in apps)
            {
                var c = counts[a];
                if (c > bestCount)
                {
                    best = a;
                    bestCount = c;
                }
            }

            return best;
        }
    }
}
