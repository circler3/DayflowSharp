using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using STimer = System.Timers.Timer;

namespace DayflowSharp.Services
{
    public sealed class AnalysisSchedulerService : IDisposable
    {
        private readonly StorageService _storage;
        private readonly IMemoryMediaStore? _memory;

        private STimer? _analysisTimer;
        private DateTimeOffset? _lastAnalysisRun;
        private DateTimeOffset? _lastDailySummaryRunDate;

        private readonly SemaphoreSlim _runGate = new(1, 1);
        private CancellationTokenSource? _cts;

        public AnalysisSchedulerService(StorageService storage, IMemoryMediaStore? memory = null)
        {
            _storage = storage;
            _memory = memory;
        }

        public void Start()
        {
            if (_analysisTimer != null) return;

            _cts = new CancellationTokenSource();

            // Run check every 30 seconds
            _analysisTimer = new STimer(30_000);
            _analysisTimer.AutoReset = true;
            _analysisTimer.Elapsed += (_, __) => TryStartTick();
            _analysisTimer.Start();
        }

        private void TryStartTick()
        {
            var cts = _cts;
            if (cts == null || cts.IsCancellationRequested) return;

            // Avoid overlapping timer ticks.
            if (!_runGate.Wait(0)) return;

            _ = Task.Run(async () =>
            {
                try
                {
                    await TickAsync(cts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    // expected on shutdown
                }
                catch (Exception ex)
                {
                    Logger.Error("Analysis timer error: " + ex);
                }
                finally
                {
                    _runGate.Release();
                }
            }, CancellationToken.None);
        }

        private async Task TickAsync(CancellationToken cancellationToken)
        {
            if (cancellationToken.IsCancellationRequested) return;

            var cfg = SafeLoadConfig();
            if (cfg.Analysis == null) return;

            var now = DateTimeOffset.Now;

            // 1. Regular Activity Analysis
            var interval = cfg.Analysis.AnalysisIntervalMinutes;
            if (interval > 0)
            {
                if (_lastAnalysisRun == null || (now - _lastAnalysisRun.Value).TotalMinutes >= interval)
                {
                    Logger.Info($"Scheduled analysis triggered at {now:yyyy-MM-dd HH:mm:ss}");
                    await GenerateAndSaveAnalysisAsync(cfg, cancellationToken).ConfigureAwait(false);
                    _lastAnalysisRun = DateTimeOffset.Now;
                }
            }

            // 2. Daily Summary Check
            await CheckAndRunDailySummaryAsync(cfg, cancellationToken).ConfigureAwait(false);
        }

        private static Config SafeLoadConfig()
        {
            try { return Config.Load(); }
            catch { return new Config(); }
        }

        private async Task GenerateAndSaveAnalysisAsync(Config cfg, CancellationToken cancellationToken)
        {
            try
            {
                if (cancellationToken.IsCancellationRequested) return;

                try
                {
                    _storage.FlushPendingWrites();
                }
                catch (Exception ex)
                {
                    Logger.Warn($"[Scheduled Analysis] Failed to flush pending chunks: {ex.Message}");
                }

                var date = DateTime.Today;
                var unanalyzedChunks = _storage.GetUnanalyzedChunks(date);
                Logger.Info($"[Scheduled Analysis] Found {unanalyzedChunks.Count} unanalyzed chunks for {date:yyyy-MM-dd}");

                if (!unanalyzedChunks.Any()) return;

                if (cancellationToken.IsCancellationRequested) return;

                var providerName = cfg.Analysis.Provider;
                var provider = Services.AI.ProviderFactory.Create(providerName);
                var model = cfg.Analysis.ModelName;
                var timeout = cfg.Analysis.LlmTimeoutSeconds;
                var analysisFrameCount = cfg.Analysis.MemImgAnalysisFrameCount;
                var representativeFrameCount = cfg.Data.MemImgRepresentativeFrameCount;
                var enableEmptyResultRetry = cfg.Analysis.EnableEmptyResultRetry;
                var retryWithoutImagesOnEmptyResult = cfg.Analysis.RetryWithoutImagesOnEmptyResult;
                var enableEmptyResultDiagnosticsLog = cfg.Analysis.EnableEmptyResultDiagnosticsLog;

                var gapMinutes = cfg.Analysis.SessionGapMinutes;
                if (gapMinutes <= 0) gapMinutes = 5;
                var maxSessionMinutes = cfg.Analysis.SessionMaxMinutes;

                // Group chunks into sessions (e.g. max 15 minutes or break > 1 min)
                var sessions = new List<List<Models.RecordingChunkEntity>>();
                var currentSession = new List<Models.RecordingChunkEntity>();

                foreach (var chunk in unanalyzedChunks)
                {
                    if (currentSession.Count == 0)
                    {
                        currentSession.Add(chunk);
                    }
                    else
                    {
                        var last = currentSession.Last();
                        var gap = (chunk.StartTime - last.EndTime).TotalMinutes;
                        var sessionDuration = (last.EndTime - currentSession.First().StartTime).TotalMinutes;

                        var overMax = maxSessionMinutes > 0 && sessionDuration >= maxSessionMinutes;
                        if (gap > gapMinutes || overMax)
                        {
                            sessions.Add(currentSession);
                            currentSession = new List<Models.RecordingChunkEntity>();
                        }
                        currentSession.Add(chunk);
                    }
                }
                if (currentSession.Count > 0) sessions.Add(currentSession);

                Logger.Info($"[Scheduled Analysis] Grouped into {sessions.Count} sessions for analysis.");

                foreach (var session in sessions)
                {
                    if (cancellationToken.IsCancellationRequested) return;
                    await AnalyzeSessionAsync(session, provider, providerName, model, timeout, representativeFrameCount, analysisFrameCount, enableEmptyResultRetry, retryWithoutImagesOnEmptyResult, enableEmptyResultDiagnosticsLog, cancellationToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                // expected on shutdown
            }
            catch (Exception ex)
            {
                Logger.Error($"[Scheduled Analysis] Error: {ex}");
            }
        }

        private async Task AnalyzeSessionAsync(
            List<Models.RecordingChunkEntity> session,
            Services.AI.IAIProvider provider,
            string providerName,
            string model,
            int timeout,
            int representativeFrameCount,
            int analysisFrameCount,
            bool enableEmptyResultRetry,
            bool retryWithoutImagesOnEmptyResult,
            bool enableEmptyResultDiagnosticsLog,
            CancellationToken cancellationToken)
        {
            try
            {
                if (cancellationToken.IsCancellationRequested) return;

                var firstChunk = session.First();
                var lastChunk = session.Last();
                var startTime = firstChunk.StartTime;
                var endTime = lastChunk.EndTime;
                var duration = (endTime - startTime).TotalMinutes;

                var selectedChunks = new List<Models.RecordingChunkEntity>();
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

                // Treat analysisFrameCount as a total per-session budget.
                // (Previously it was effectively per selected chunk, resulting in up to 3 chunks * 3 frames = 9.)
                var totalFrameBudget = ClampMinMax(analysisFrameCount, 1, 3);
                var perChunkBudget = new int[selectedChunks.Count];
                for (int i = 0; i < totalFrameBudget; i++)
                {
                    perChunkBudget[i % perChunkBudget.Length]++;
                }

                var imagesBase64 = new List<string>();
                for (int chunkIndex = 0; chunkIndex < selectedChunks.Count; chunkIndex++)
                {
                    var chunk = selectedChunks[chunkIndex];
                    var chunkBudget = perChunkBudget[chunkIndex];

                    if (cancellationToken.IsCancellationRequested) return;
                    if (chunkBudget <= 0) continue;

                    if (!chunk.FilePath.StartsWith("memimg://", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (cancellationToken.IsCancellationRequested) return;
                    var id = chunk.FilePath.Substring("memimg://".Length);
                    if (_memory != null && _memory.TryGetJpegFrames(id, out var jpegs) && jpegs.Length > 0)
                    {
                        AddSelectedFrames(imagesBase64, jpegs, chunkBudget, cancellationToken);
                    }
                }

                var basePrompt = Services.AI.PromptTemplates.GetActivityAnalysisPrompt();
                var sb = new System.Text.StringBuilder();
                sb.AppendLine(basePrompt);
                sb.AppendLine($"开始: {startTime:yyyy-MM-dd HH:mm:ss}");
                sb.AppendLine($"结束: {endTime:yyyy-MM-dd HH:mm:ss}");
                sb.AppendLine($"时长: {duration:N1} 分钟");
                sb.AppendLine($"上下文: {firstChunk.FilePath} (等 {session.Count} 个片段)");
                
                // Add window context
                if (!string.IsNullOrWhiteSpace(firstChunk.WindowTitle) || !string.IsNullOrWhiteSpace(firstChunk.ProcessName))
                {
                     sb.AppendLine("监测到的窗口信息 (供参考):");
                     sb.AppendLine($"- 窗口标题: {firstChunk.WindowTitle}");
                     sb.AppendLine($"- 进程名称: {firstChunk.ProcessName}");
                }

                var prompt = sb.ToString();
                // Log using local time for clarity
                var sLocal = startTime.ToLocalTime();
                var eLocal = endTime.ToLocalTime();
                Logger.Info($"[Scheduled Analysis] Analyzing session {sLocal:HH:mm}-{eLocal:HH:mm} ({session.Count} chunks, {imagesBase64.Count}/{totalFrameBudget} frames, provider '{providerName}', model '{model}')");

                string? result = null;
                var maxAttempts = enableEmptyResultRetry ? 2 : 1;
                var useImages = true;
                var lastSentFrameCount = imagesBase64.Count;

                for (var attempt = 1; attempt <= maxAttempts; attempt++)
                {
                    if (cancellationToken.IsCancellationRequested) return;

                    IEnumerable<string>? attemptImages = null;
                    if (useImages && imagesBase64.Count > 0)
                    {
                        attemptImages = imagesBase64;
                        lastSentFrameCount = imagesBase64.Count;
                    }
                    else
                    {
                        lastSentFrameCount = 0;
                    }

                    Logger.Info($"[Scheduled Analysis] Attempt {attempt}/{maxAttempts} for session {startTime:HH:mm} (frames sent: {lastSentFrameCount})");

                    var task = provider.GenerateTextAsync(prompt, model, timeout, attemptImages, cancellationToken);
                    var delayTask = Task.Delay(TimeSpan.FromSeconds(timeout + 5), cancellationToken);

                    var completedTask = await Task.WhenAny(task, delayTask).ConfigureAwait(false);
                    if (completedTask == delayTask)
                    {
                        Logger.Warn($"[Scheduled Analysis] Analysis timed out for session {startTime:HH:mm} on attempt {attempt}/{maxAttempts} (Timeout: {timeout}s)");
                        _storage.SaveActivityAnalysis(firstChunk.FilePath, "分析超时", "AI响应超时", "其他", startTime, endTime);
                        return;
                    }

                    result = await task.ConfigureAwait(false);
                    if (!string.IsNullOrWhiteSpace(result))
                    {
                        break;
                    }

                    if (enableEmptyResultDiagnosticsLog)
                    {
                        Logger.Warn($"[Scheduled Analysis] Empty result diagnostics: session {startTime:HH:mm}-{endTime:HH:mm}, attempt {attempt}/{maxAttempts}, provider '{providerName}', model '{model}', frames sent {lastSentFrameCount}, prompt chars {prompt.Length}, process '{firstChunk.ProcessName}', window '{firstChunk.WindowTitle}'");
                    }

                    if (attempt >= maxAttempts)
                    {
                        break;
                    }

                    if (retryWithoutImagesOnEmptyResult && useImages && imagesBase64.Count > 0)
                    {
                        useImages = false;
                        Logger.Warn($"[Scheduled Analysis] Retrying session {startTime:HH:mm} without images due to empty result.");
                    }
                }

                if (string.IsNullOrWhiteSpace(result))
                {
                    Logger.Warn($"[Scheduled Analysis] Empty result for session {startTime:HH:mm} (provider '{providerName}', model '{model}', frames {lastSentFrameCount}/{totalFrameBudget}, attempts {maxAttempts})");
                    return;
                }

                    try
                    {
                        var json = ExtractJsonObject(result);

                        using var doc = JsonDocument.Parse(json);
                        var root = doc.RootElement;

                        string title = "";
                        string summary = "";
                        string categoryRaw = "";
                        string? tags = null;
                        int? productivityScore = null;
                        string? projectName = null;
                        string? appNames = null;

                        if (root.ValueKind == JsonValueKind.Object)
                        {
                            if (root.TryGetProperty("title", out var t)) title = t.GetString() ?? "";
                            if (root.TryGetProperty("summary", out var s)) summary = s.GetString() ?? "";
                            if (root.TryGetProperty("category", out var c)) categoryRaw = c.GetString() ?? "";

                            if (root.TryGetProperty("tags", out var tg) && tg.ValueKind == JsonValueKind.Array)
                                tags = tg.GetRawText();

                            if (root.TryGetProperty("productivity_score", out var ps)
                                && ps.ValueKind == JsonValueKind.Number
                                && ps.TryGetInt32(out var score))
                                productivityScore = score;

                            if (root.TryGetProperty("project_name", out var pn)) projectName = pn.GetString();

                            if (root.TryGetProperty("app_names", out var an) && an.ValueKind == JsonValueKind.Array)
                                appNames = an.GetRawText();
                        }

                        // Fallback to captured metadata if AI didn't return app names or project name
                        if (string.IsNullOrWhiteSpace(appNames) && !string.IsNullOrWhiteSpace(firstChunk.ProcessName))
                        {
                            try 
                            { 
                                appNames = System.Text.Json.JsonSerializer.Serialize(new[] { firstChunk.ProcessName }); 
                            } catch { }
                        }

                        if (string.IsNullOrWhiteSpace(title)) title = "未命名活动";

                        var category = Services.AI.PromptTemplates.ParseCategory(categoryRaw);

                        _storage.SaveActivityAnalysis(firstChunk.FilePath, title, summary, category, startTime, endTime, tags, productivityScore, projectName, appNames, firstChunk.WindowTitle);
                        Logger.Info($"[Scheduled Analysis] Saved analysis for session {startTime:HH:mm}");
                    }
                    catch (Exception parseEx)
                    {
                        Logger.Error($"[Scheduled Analysis] Failed to parse JSON: {parseEx.Message}");
                        var fallback = ParseLooseAnalysisResult(result);
                        var title = !string.IsNullOrWhiteSpace(fallback.Title) ? fallback.Title : "分析结果(非JSON)";
                        var summary = !string.IsNullOrWhiteSpace(fallback.Summary) ? fallback.Summary : fallback.RawText;
                        var category = Services.AI.PromptTemplates.ParseCategory(fallback.Category ?? "其他");
                        if (string.IsNullOrWhiteSpace(summary)) summary = fallback.RawText;
                        _storage.SaveActivityAnalysis(firstChunk.FilePath, title, summary, category, startTime, endTime, fallback.Tags, fallback.ProductivityScore, fallback.ProjectName, fallback.AppNames, firstChunk.WindowTitle);
                        Logger.Info($"[Scheduled Analysis] Saved loose analysis for session {startTime:HH:mm}");
                    }
            }
            catch (Exception ex)
            {
                Logger.Error($"[Scheduled Analysis] Failed to analyze session: {ex.Message}");
            }
        }

        private static int ClampMinMax(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        private static int[] SelectIndices(int count, int take)
        {
            if (count <= 0) return Array.Empty<int>();
            if (take <= 1) return new[] { count / 2 };
            if (take == 2) return count == 1 ? new[] { 0 } : new[] { 0, count - 1 };

            if (count <= 3)
            {
                // take all
                var all = new int[count];
                for (int i = 0; i < count; i++) all[i] = i;
                return all;
            }

            return new[] { 0, count / 2, count - 1 }.Distinct().ToArray();
        }

        private static void AddSelectedFrames(List<string> target, byte[][] frames, int takeCount, CancellationToken cancellationToken)
        {
            if (takeCount <= 0) return;

            var take = ClampMinMax(takeCount, 1, 3);
            var indices = SelectIndices(frames.Length, take);
            foreach (var idx in indices)
            {
                if (cancellationToken.IsCancellationRequested) return;
                if (idx < 0 || idx >= frames.Length) continue;
                var jpg = frames[idx];
                if (jpg == null || jpg.Length == 0) continue;
                target.Add(Convert.ToBase64String(jpg));
            }
        }

        private static string ExtractJsonObject(string text)
        {
            var json = text.Trim();

            // Handle markdown code fences
            if (json.StartsWith("```"))
            {
                var lines = json.Split('\n');
                if (lines.Length > 1)
                {
                    if (lines[0].Trim().StartsWith("```"))
                    {
                        json = string.Join("\n", lines.Skip(1));
                    }

                    var endTrimmed = json.TrimEnd();
                    if (endTrimmed.EndsWith("```"))
                    {
                        json = endTrimmed.Substring(0, endTrimmed.Length - 3);
                    }
                }
            }

            // Find first JSON object
            if (!json.StartsWith("{") && json.Contains("{"))
            {
                var start = json.IndexOf("{", StringComparison.Ordinal);
                var end = json.LastIndexOf("}", StringComparison.Ordinal);
                if (start >= 0 && end > start)
                    json = json.Substring(start, end - start + 1);
            }

            if (json.StartsWith("{")) return json;

            // last resort: attempt to extract braces even if starts with fence removal artifacts
            var s2 = json.IndexOf("{", StringComparison.Ordinal);
            var e2 = json.LastIndexOf("}", StringComparison.Ordinal);
            if (s2 >= 0 && e2 > s2) return json.Substring(s2, e2 - s2 + 1);

            return json;
        }

        private static LooseAnalysisResult ParseLooseAnalysisResult(string text)
        {
            var result = new LooseAnalysisResult { RawText = text?.Trim() ?? string.Empty };
            if (string.IsNullOrWhiteSpace(result.RawText)) return result;

            var lines = result.RawText.Replace("\r", string.Empty).Split('\n');
            foreach (var line in lines)
            {
                var trimmed = line.Trim();
                if (string.IsNullOrEmpty(trimmed)) continue;

                var delimiterIndex = trimmed.IndexOf(':');
                if (delimiterIndex <= 0)
                {
                    delimiterIndex = trimmed.IndexOf('=');
                }

                if (delimiterIndex <= 0) continue;

                var key = trimmed.Substring(0, delimiterIndex).Trim().Trim('"', '\'', ' ');
                var value = trimmed.Substring(delimiterIndex + 1).Trim().Trim('"', '\'', ' ');
                if (string.IsNullOrEmpty(value)) continue;

                switch (key.ToLowerInvariant())
                {
                    case "title":
                        if (string.IsNullOrEmpty(result.Title)) result.Title = value;
                        break;
                    case "summary":
                        if (string.IsNullOrEmpty(result.Summary)) result.Summary = value;
                        break;
                    case "category":
                        if (string.IsNullOrEmpty(result.Category)) result.Category = value;
                        break;
                    case "tags":
                        if (string.IsNullOrEmpty(result.Tags)) result.Tags = value;
                        break;
                    case "project_name":
                    case "project":
                        if (string.IsNullOrEmpty(result.ProjectName)) result.ProjectName = value;
                        break;
                    case "app_names":
                    case "apps":
                        if (string.IsNullOrEmpty(result.AppNames)) result.AppNames = value;
                        break;
                    case "productivity_score":
                    case "productivity":
                        if (!result.ProductivityScore.HasValue && int.TryParse(value, out var score))
                        {
                            result.ProductivityScore = score;
                        }
                        break;
                }
            }

            return result;
        }

        private sealed class LooseAnalysisResult
        {
            public string RawText { get; init; } = string.Empty;
            public string? Title { get; set; }
            public string? Summary { get; set; }
            public string? Category { get; set; }
            public string? Tags { get; set; }
            public int? ProductivityScore { get; set; }
            public string? ProjectName { get; set; }
            public string? AppNames { get; set; }
        }

        private async Task CheckAndRunDailySummaryAsync(Config cfg, CancellationToken cancellationToken)
        {
            if (!cfg.Analysis.AutoDailySummary) return;

            var now = DateTimeOffset.Now;
            var today = now.Date;

            // Parse configured time
            if (!TimeSpan.TryParse(cfg.Analysis.DailySummaryTime, out var timeOfDay))
            {
                timeOfDay = new TimeSpan(22, 0, 0); // Default 22:00
            }

            // If it's too early, don't run
            if (now.TimeOfDay < timeOfDay) return;

            // If we already ran it this session for today, don't run
            if (_lastDailySummaryRunDate.HasValue && _lastDailySummaryRunDate.Value.Date == today) return;

            // Check database to see if it already exists (persisted state)
            var todayDto = new DateTimeOffset(today, now.Offset);
            var existing = _storage.GetDailySummary(todayDto);
            if (existing != null && !string.IsNullOrWhiteSpace(existing.AiSummary))
            {
                // Mark as run for today (using local midnight offset)
                _lastDailySummaryRunDate = todayDto;
                return;
            }

            Logger.Info($"[Daily Summary] Triggered at {now:HH:mm:ss} (Configured: {timeOfDay})");
            await GenerateDailySummaryForDateAsync(todayDto, null, cancellationToken).ConfigureAwait(false);
            _lastDailySummaryRunDate = todayDto;
        }

        public async Task<string?> GenerateDailySummaryForDateAsync(DateTimeOffset date, string? userNotes = null, CancellationToken cancellationToken = default)
        {
            try
            {
                var cfg = SafeLoadConfig();
                var activities = _storage.GetActivitiesForDate(date.Date).ToList();
                if (activities.Count == 0) return null;

                // 1. Calculate Statistics
                double totalMinutes = activities.Sum(c => (c.End - c.Start).TotalMinutes);
                double totalHours = totalMinutes / 60.0;
                int activityCount = activities.Count;

                // Use ProductivityScore >= 6 as productive threshold
                var productiveMinutes = activities.Where(a => a.ProductivityScore >= 6).Sum(a => (a.End - a.Start).TotalMinutes);
                var productiveHours = productiveMinutes / 60.0;

                // Category breakdown
                var categoryBreakdown = activities.GroupBy(c => !string.IsNullOrEmpty(c.CategoryName) ? c.CategoryName : "未分类")
                    .Select(g => new { Category = g.Key, Minutes = g.Sum(c => (c.End - c.Start).TotalMinutes) })
                    .OrderByDescending(x => x.Minutes)
                    .ToList();
                
                var topCategory = categoryBreakdown.FirstOrDefault()?.Category ?? "未分类";

                // 2. Build Prompt
                // Build activities text
                var activitiesTextList = activities.Select((c, i) =>
                {
                    var idx = i + 1;
                    var startStr = c.Start.ToString("HH:mm");
                    var durationMinutes = (c.End - c.Start).TotalMinutes;
                    var categoryName = !string.IsNullOrEmpty(c.CategoryName) ? c.CategoryName : "未分类";
                    var title = !string.IsNullOrEmpty(c.Title) ? c.Title : (System.IO.Path.GetFileNameWithoutExtension(c.Path) ?? c.Path);
                    var summary = !string.IsNullOrEmpty(c.Summary) ? c.Summary : "无详情";
                    
                    return $"{idx}. {startStr} - {categoryName}: {title} ({durationMinutes:0}分钟)\n   {summary}";
                }).ToList();

                var activities_list = string.Join("\n\n", activitiesTextList);

                // Build category text
                var categoryLines = categoryBreakdown.Select(cb =>
                {
                    var hours = cb.Minutes / 60.0;
                    var percentage = totalMinutes > 0 ? (cb.Minutes / totalMinutes * 100.0) : 0.0;
                    return $"  • {cb.Category}: {hours:0.0}小时 ({percentage:0}%)";
                });
                var category_text = string.Join("\n", categoryLines);

                // Task-level time allocation (merge adjacent same-task blocks)
                var taskMergeGapMinutes = cfg.Analysis.SummaryMergeGapMinutes;
                var mergedTasks = MergeForSummary(activities, taskMergeGapMinutes);
                var taskBreakdown = mergedTasks
                    .GroupBy(t => new
                    {
                        Category = string.IsNullOrWhiteSpace(t.CategoryName) ? "未分类" : t.CategoryName,
                        Project = string.IsNullOrWhiteSpace(t.ProjectName) ? "" : t.ProjectName,
                        MainApp = string.IsNullOrWhiteSpace(AppNameHelper.GetMainApp(t.AppNames)) ? "" : AppNameHelper.GetMainApp(t.AppNames)
                    })
                    .Select(g => new
                    {
                        g.Key.Category,
                        g.Key.Project,
                        g.Key.MainApp,
                        Minutes = g.Sum(x => (x.End - x.Start).TotalMinutes)
                    })
                    .OrderByDescending(x => x.Minutes)
                    .ToList();

                var taskLines = taskBreakdown.Take(12).Select(tb =>
                {
                    var percentage = totalMinutes > 0 ? (tb.Minutes / totalMinutes * 100.0) : 0.0;
                    var proj = string.IsNullOrWhiteSpace(tb.Project) ? "" : $" / {tb.Project}";
                    var app = string.IsNullOrWhiteSpace(tb.MainApp) ? "" : $" / {tb.MainApp}";
                    return $"  • {tb.Category}{proj}{app}: {tb.Minutes:0}分钟 ({percentage:0}%)";
                });
                var task_text = string.Join("\n", taskLines);

                var user_notes_section = "";
                if (!string.IsNullOrWhiteSpace(userNotes))
                {
                    user_notes_section = $"\n\n用户今天记录的总结：\n{userNotes}\n";
                }

                var prompt = $@"请为以下一天的活动生成一份富有洞察力和鼓励性的每日总结。

日期：{date:yyyy年MM月dd日}

活动列表：
{activities_list}

统计数据：
• 总追踪时间：{totalHours:0.1}小时
• 生产时间：{productiveHours:0.1}小时
• 活动数量：{activityCount}个
• 主要分类：{topCategory}

分类时间分布：
{category_text}

合并后的任务时间分布（按 同类+项目+主App 合并连续片段，便于时间分配分析）：
{task_text}
{user_notes_section}

请生成一份每日总结，包括：
1. **今日概览**：用2-3句话总结今天的主要成就和完成的任务
2. **时间分配分析**：分析时间如何分配在不同类别的活动中，指出重点领域
3. **生产力洞察**：提供关于工作模式、专注度和效率的洞察
4. **简短评价**：用温暖、鼓励的语气给出一句话评价，肯定今天的努力或提出改进建议

要求：
- 使用友好、温暖、鼓励的中文语气
- 保持简洁但富有洞察力
- 如果用户提供了笔记，要结合用户的反思进行分析
- 适当使用emoji增加亲和力
- 总结长度控制在4-6段话之内
";

                var providerName = cfg.Analysis.Provider;
                // Use specific summary model if available, else general model
                var modelName = !string.IsNullOrWhiteSpace(cfg.Analysis.DailySummaryModelName)
                    ? cfg.Analysis.DailySummaryModelName
                    : cfg.Analysis.ModelName;

                var provider = Services.AI.ProviderFactory.Create(providerName);
                var timeout = cfg.Analysis.LlmTimeoutSeconds;

                Logger.Info($"[Daily Summary] Generating summary for {date:yyyy-MM-dd} using model {modelName}...");
                var result = await provider.GenerateTextAsync(prompt, modelName, timeout, null, cancellationToken).ConfigureAwait(false);

                if (string.IsNullOrWhiteSpace(result))
                {
                    Logger.Warn("[Daily Summary] AI returned empty result.");
                    return null;
                }

                _storage.SaveDailySummary(date, result, userNotes, (int)totalMinutes, (int)productiveMinutes, activityCount, topCategory);
                Logger.Info($"[Daily Summary] Completed and saved for {date:yyyy-MM-dd}.");
                return result;
            }
            catch (Exception ex)
            {
                Logger.Error($"[Daily Summary] Failed: {ex.Message}");
                return null;
            }
        }

        private static List<Models.TimelineActivity> MergeForSummary(List<Models.TimelineActivity> activities, int gapMinutes)
        {
            if (activities.Count <= 1) return activities;
            if (gapMinutes < 0) gapMinutes = 5;
            if (gapMinutes == 0) gapMinutes = int.MaxValue;

            static string Norm(string? s) => (s ?? string.Empty).Trim();

            static bool SameTask(Models.TimelineActivity a, Models.TimelineActivity b)
            {
                if (!string.Equals(Norm(a.CategoryName), Norm(b.CategoryName), StringComparison.OrdinalIgnoreCase)) return false;
                if (!string.Equals(Norm(a.ProjectName), Norm(b.ProjectName), StringComparison.OrdinalIgnoreCase)) return false;
                if (!string.Equals(Norm(AppNameHelper.GetMainApp(a.AppNames)), Norm(AppNameHelper.GetMainApp(b.AppNames)), StringComparison.OrdinalIgnoreCase)) return false;
                return true;
            }

            var ordered = activities.OrderBy(a => a.Start).ToList();
            var merged = new List<Models.TimelineActivity>(ordered.Count);

            var current = new Models.TimelineActivity
            {
                Path = ordered[0].Path,
                Start = ordered[0].Start,
                End = ordered[0].End,
                Title = ordered[0].Title,
                Summary = ordered[0].Summary,
                Category = ordered[0].Category,
                CategoryName = ordered[0].CategoryName,
                Tags = ordered[0].Tags,
                ProductivityScore = ordered[0].ProductivityScore,
                ProjectName = ordered[0].ProjectName,
                AppNames = ordered[0].AppNames,
                CategoryColor = ordered[0].CategoryColor
            };

            for (int i = 1; i < ordered.Count; i++)
            {
                var next = ordered[i];
                var gap = next.Start - current.End;
                var canMerge = gap <= TimeSpan.FromMinutes(gapMinutes) && gap >= TimeSpan.FromMinutes(-5) && SameTask(current, next);

                if (canMerge)
                {
                    if (next.End > current.End) current.End = next.End;
                    continue;
                }

                merged.Add(current);
                current = new Models.TimelineActivity
                {
                    Path = next.Path,
                    Start = next.Start,
                    End = next.End,
                    Title = next.Title,
                    Summary = next.Summary,
                    Category = next.Category,
                    CategoryName = next.CategoryName,
                    Tags = next.Tags,
                    ProductivityScore = next.ProductivityScore,
                    ProjectName = next.ProjectName,
                    AppNames = next.AppNames,
                    CategoryColor = next.CategoryColor
                };
            }

            merged.Add(current);
            return merged;
        }

        public void Dispose()
        {
            try { _analysisTimer?.Stop(); } catch { }
            try { _analysisTimer?.Dispose(); } catch { }
            _analysisTimer = null;

            try { _cts?.Cancel(); } catch { }
            try { _cts?.Dispose(); } catch { }
            _cts = null;
        }
    }
}
