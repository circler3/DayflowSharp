using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Timers;
using DayflowSharp.Models;
using DayflowSharp.Services.AI;

namespace DayflowSharp.Services
{
    public sealed class ScheduledAnalysisService : IDisposable
    {
        private readonly StorageService _storage;
        private readonly Func<Config> _loadConfig;

        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private System.Timers.Timer? _timer;
        private DateTime? _lastRun;

        public ScheduledAnalysisService(StorageService storage, Func<Config> loadConfig)
        {
            _storage = storage;
            _loadConfig = loadConfig;
        }

        public void Start()
        {
            if (_timer != null)
            {
                return;
            }

            // Same cadence as WPF: poll every 30 seconds.
            _timer = new System.Timers.Timer(30_000);
            _timer.AutoReset = true;
            _timer.Elapsed += OnElapsed;
            _timer.Start();
        }

        public void Stop()
        {
            if (_timer == null)
            {
                return;
            }

            _timer.Stop();
            _timer.Elapsed -= OnElapsed;
            _timer.Dispose();
            _timer = null;
        }

        private void OnElapsed(object? sender, ElapsedEventArgs e)
        {
            _ = Task.Run(() => RunOnceAsync());
        }

        public async Task RunOnceAsync(CancellationToken cancellationToken = default)
        {
            if (!await _gate.WaitAsync(0, cancellationToken).ConfigureAwait(false))
            {
                return;
            }

            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                Config cfg;
                try
                {
                    cfg = _loadConfig();
                }
                catch
                {
                    return;
                }

                var analysis = cfg.Analysis;
                if (analysis == null)
                {
                    return;
                }

                var intervalMinutes = analysis.AnalysisIntervalMinutes;
                if (intervalMinutes <= 0)
                {
                    return;
                }

                var now = DateTime.Now;
                if (_lastRun.HasValue && (now - _lastRun.Value).TotalMinutes < intervalMinutes)
                {
                    return;
                }

                Logger.Info($"Scheduled analysis triggered at {now:yyyy-MM-dd HH:mm:ss}");

                await GenerateAndSaveAnalysisAsync(DateTime.Today, cfg, cancellationToken).ConfigureAwait(false);

                _lastRun = DateTime.Now;
            }
            catch (OperationCanceledException)
            {
                // ignore
            }
            catch (Exception ex)
            {
                Logger.Error("Analysis timer error: " + ex.Message);
            }
            finally
            {
                _gate.Release();
            }
        }

        private async Task GenerateAndSaveAnalysisAsync(DateTime date, Config cfg, CancellationToken cancellationToken)
        {
            // Analyze today's unanalyzed chunks.
            var unanalyzedChunks = _storage.GetUnanalyzedChunks(date);
            Logger.Info($"[Scheduled Analysis] Found {unanalyzedChunks.Count} unanalyzed chunks for {date:yyyy-MM-dd}");

            if (!unanalyzedChunks.Any())
            {
                return;
            }

            var provider = ProviderFactory.Create(cfg.Analysis.Provider);
            var model = cfg.Analysis.ModelName;
            var timeout = cfg.Analysis.LlmTimeoutSeconds;

            var sessions = GroupIntoSessions(unanalyzedChunks);
            Logger.Info($"[Scheduled Analysis] Grouped into {sessions.Count} sessions for analysis.");

            foreach (var session in sessions)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    var firstChunk = session.First();
                    var lastChunk = session.Last();
                    var startTime = firstChunk.StartTime;
                    var endTime = lastChunk.EndTime;
                    var durationMinutes = (endTime - startTime).TotalMinutes;

                    var prompt = BuildPrompt(startTime, endTime, durationMinutes, firstChunk.FilePath, session.Count);
                    Logger.Info($"[Scheduled Analysis] Analyzing session {startTime:HH:mm}-{endTime:HH:mm} ({session.Count} chunks)");

                    var imagesBase64 = new List<string>();
                    try
                    {
                        var selectedChunks = new List<RecordingChunkEntity>();
                        if (session.Count <= 3)
                        {
                            selectedChunks.AddRange(session);
                        }
                        else
                        {
                            selectedChunks.Add(session.First());
                            selectedChunks.Add(session[session.Count / 2]);
                            selectedChunks.Add(session.Last());
                        }

                        foreach (var chunk in selectedChunks)
                        {
                            var frames = global::DayflowSharp.Services.Media.VideoFrameExtractor.ExtractFramesBase64(chunk.FilePath, 1);
                            if (frames.Count > 0)
                            {
                                imagesBase64.Add(frames[0]);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Logger.Warn($"[Scheduled Analysis] Frame extraction failed: {ex.Message}");
                        imagesBase64.Clear();
                    }

                    var result = await provider.GenerateTextAsync(prompt, model, timeout, imagesBase64: imagesBase64).ConfigureAwait(false);
                    if (string.IsNullOrWhiteSpace(result))
                    {
                        Logger.Warn($"[Scheduled Analysis] Empty result for session {startTime:HH:mm}");
                        continue;
                    }

                    try
                    {
                        var json = ExtractJsonObject(result);

                        using var doc = JsonDocument.Parse(json);
                        var root = doc.RootElement;

                        string title = string.Empty;
                        string summary = string.Empty;
                        string categoryRaw = string.Empty;
                        string? tags = null;
                        int? productivityScore = null;
                        string? projectName = null;
                        string? appNames = null;

                        if (root.ValueKind == JsonValueKind.Object)
                        {
                            if (root.TryGetProperty("title", out var t)) title = t.GetString() ?? string.Empty;
                            if (root.TryGetProperty("summary", out var s)) summary = s.GetString() ?? string.Empty;
                            if (root.TryGetProperty("category", out var c)) categoryRaw = c.GetString() ?? string.Empty;

                            if (root.TryGetProperty("tags", out var tg) && tg.ValueKind == JsonValueKind.Array)
                            {
                                tags = tg.GetRawText();
                            }

                            if (root.TryGetProperty("productivity_score", out var ps))
                            {
                                if (ps.ValueKind == JsonValueKind.Number && ps.TryGetInt32(out var score))
                                {
                                    productivityScore = score;
                                }
                            }

                            if (root.TryGetProperty("project_name", out var pn)) projectName = pn.GetString();

                            if (root.TryGetProperty("app_names", out var an) && an.ValueKind == JsonValueKind.Array)
                            {
                                appNames = an.GetRawText();
                            }
                        }

                        if (string.IsNullOrWhiteSpace(title))
                        {
                            title = "未命名活动";
                        }

                        var category = PromptTemplates.ParseCategory(categoryRaw);

                        _storage.SaveActivityAnalysis(firstChunk.FilePath, title, summary, category, startTime, endTime, tags, productivityScore, projectName, appNames);
                        Logger.Info($"[Scheduled Analysis] Saved analysis for session {startTime:HH:mm}");
                    }
                    catch (Exception parseEx)
                    {
                        Logger.Error($"[Scheduled Analysis] Failed to parse JSON: {parseEx.Message}");
                        _storage.SaveActivityAnalysis(firstChunk.FilePath, "分析结果(非JSON)", result.Trim(), "其他", startTime, endTime);
                    }
                }
                catch (Exception ex)
                {
                    Logger.Error($"[Scheduled Analysis] Failed to analyze session: {ex.Message}");
                }
            }
        }

        private static List<List<RecordingChunkEntity>> GroupIntoSessions(List<RecordingChunkEntity> chunks)
        {
            var sessions = new List<List<RecordingChunkEntity>>();
            var current = new List<RecordingChunkEntity>();

            foreach (var chunk in chunks.OrderBy(c => c.StartTime))
            {
                if (current.Count == 0)
                {
                    current.Add(chunk);
                    continue;
                }

                var last = current.Last();
                var gapMinutes = (chunk.StartTime - last.EndTime).TotalMinutes;
                var sessionDurationMinutes = (last.EndTime - current.First().StartTime).TotalMinutes;

                if (gapMinutes > 1.0 || sessionDurationMinutes >= 15.0)
                {
                    sessions.Add(current);
                    current = new List<RecordingChunkEntity>();
                }

                current.Add(chunk);
            }

            if (current.Count > 0)
            {
                sessions.Add(current);
            }

            return sessions;
        }

        private static string BuildPrompt(DateTime startTime, DateTime endTime, double durationMinutes, string contextPath, int chunkCount)
        {
            var basePrompt = PromptTemplates.GetActivityAnalysisPrompt();
            var sb = new StringBuilder();
            sb.AppendLine(basePrompt);
            sb.AppendLine($"开始: {startTime:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"结束: {endTime:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"时长: {durationMinutes:N1} 分钟");
            sb.AppendLine($"上下文: {contextPath} (等 {chunkCount} 个片段)");
            return sb.ToString();
        }

        private static string ExtractJsonObject(string text)
        {
            var json = (text ?? string.Empty).Trim();

            // Strip markdown fences if present.
            if (json.StartsWith("```", StringComparison.Ordinal))
            {
                var startBrace = json.IndexOf('{');
                var endBrace = json.LastIndexOf('}');
                if (startBrace >= 0 && endBrace > startBrace)
                {
                    return json.Substring(startBrace, endBrace - startBrace + 1);
                }
            }

            // Try to find JSON object in text.
            if (!json.StartsWith("{", StringComparison.Ordinal))
            {
                var start = json.IndexOf('{');
                var end = json.LastIndexOf('}');
                if (start >= 0 && end > start)
                {
                    json = json.Substring(start, end - start + 1);
                }
            }

            return json;
        }

        public void Dispose()
        {
            Stop();
            _gate.Dispose();
        }
    }
}
