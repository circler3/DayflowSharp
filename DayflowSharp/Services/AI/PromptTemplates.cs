using System;
using System.Collections.Generic;

namespace DayflowSharp.Services.AI
{
    public static class PromptTemplates
    {
        public static string GetVideoAnalysisPrompt()
        {
            return @"请分析这段屏幕录制视频，识别其中发生的所有不同活动。只返回一个严格的 JSON 数组，不要包含Markdown标记或其他文本。数组中的每个对象应包含以下字段：

- start_minutes: 活动在视频中开始的分钟数（浮点数，从0开始）
- end_minutes: 活动在视频中结束的分钟数（浮点数，必须 > start_minutes）
- title: 简短的活动标题（中文，限 50 字符）
- summary: 对该活动的详细摘要（中文，2-3 句，限制在 200 字以内）
- category: 活动的分类，请从以下列表中选择：['工作','会议','休息','效率','学习','娱乐','其他']
- tags: 相关的标签或关键词列表（字符串数组，例如 ['C#', 'VS Code', 'Debugging']）
- productivity_score: 生产力评分（整数，1-10，10为最高效）
- project_name: 推测的项目名称（字符串，如果适用，例如 'DayflowSharp'）
- app_names: 使用的主要应用程序名称列表（字符串数组，例如 ['Visual Studio Code', 'Chrome']）

请合并连续的、属于同一活动的片段。
如果视频中包含无法识别的内容或静止画面，请忽略。

示例输出：
[
  {
    ""start_minutes"": 0,
    ""end_minutes"": 5.5,
    ""title"": ""在VS Code中进行代码调试"",
    ""summary"": ""打开了项目代码，设置了断点，并运行了调试器。分析了变量的值，修复了一个空引用异常。"",
    ""category"": ""工作"",
    ""tags"": [""C#"", ""Debugging"", ""VS Code""],
    ""productivity_score"": 8,
    ""project_name"": ""DayflowSharp"",
    ""app_names"": [""Visual Studio Code""]
  }
]
";
        }

        public static string GetFramesAnalysisPrompt()
        {
            return @"请根据按时间顺序提供的一组屏幕截图（Frame列表），识别其中发生的不同活动。只返回一个严格的 JSON 数组，不要包含Markdown标记或其他文本。数组中的每个对象应包含以下字段：

- start_index: 活动开始的截图索引（整数，从0开始）
- end_index: 活动结束的截图索引（整数，必须 >= start_index）
- title: 简短的活动标题（中文，限 50 字符）
- summary: 对该活动的详细摘要（中文，2-3 句，限制在 200 字以内）
- category: 活动的分类，请从以下列表中选择：['工作','会议','休息','效率','学习','娱乐','其他']
- tags: 相关的标签或关键词列表（字符串数组）
- productivity_score: 生产力评分（整数，1-10）
- project_name: 推测的项目名称（字符串，如果适用）
- app_names: 使用的主要应用程序名称列表（字符串数组）

请合并连续的、属于同一活动的截图。

示例输出：
[
  {
    ""start_index"": 0,
    ""end_index"": 3,
    ""title"": ""浏览技术文档"",
    ""summary"": ""在浏览器中打开了官方文档，阅读了关于API使用的部分。"",
    ""category"": ""学习"",
    ""tags"": [""API"", ""Documentation""],
    ""productivity_score"": 7,
    ""project_name"": null,
    ""app_names"": [""Chrome""]
  }
]
";
        }

        public static string GetAnalysisPrompt(bool isVideo = true)
        {
            if (isVideo)
            {
                return GetVideoAnalysisPrompt();
            }
            else
            {
                return GetFramesAnalysisPrompt();
            }
        }

        public static string GetSingleActivityPrompt(string start, string end, string durationSecondsOrMinutes, string? context = null)
        {
            var ctx = string.IsNullOrWhiteSpace(context) ? string.Empty : "\n上下文: " + context;
            return $"请为这段屏幕记录片段生成一个分析结果。片段信息如下：\n开始: {start}\n结束: {end}\n时长: {durationSecondsOrMinutes}{ctx}\n\n请返回一个 JSON 对象，包含 title, summary, category 字段。";
        }

        public static string GetDailySummaryPrompt(string activitiesList)
        {
            return $@"请根据以下活动清单生成一份每日总结。

请特别注意识别活动之间的关联性：
- 如果多个时间段的活动都属于同一个项目（例如程序或特定任务的开发、调试、文档编写等），请务必将它们视为一个整体工作块进行总结，不要碎片化描述。
- 识别并突出显示主要的工作流或专注时段。

总结应包含：
- 时间分配分析（工作/学习/娱乐占比）
- 主要成就和完成的任务（按项目或主题归类，而非按时间流水账）
- 对效率的简短评价和建议

请使用客观、正式的语气进行描述。

活动清单:
{activitiesList}";
        }

        public static string ParseCategory(string categoryStr)
        {
            if (string.IsNullOrWhiteSpace(categoryStr)) return "其他";

            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "工作", "工作" },
                { "work", "工作" },
                { "coding", "工作" },
                { "development", "工作" },
                { "meeting", "工作" },
                { "会议", "工作" },
                
                { "学习", "学习" },
                { "learning", "学习" },
                { "study", "学习" },
                { "reading", "学习" },
                { "research", "学习" },
                { "阅读", "学习" },
                { "研究", "学习" },

                { "娱乐", "娱乐" },
                { "entertainment", "娱乐" },
                { "game", "娱乐" },
                { "gaming", "娱乐" },
                { "video", "娱乐" },
                { "游戏", "娱乐" },
                { "视频", "娱乐" },

                { "休息", "休息" },
                { "break", "休息" },
                { "rest", "休息" },

                { "效率", "效率" },
                { "productivity", "效率" },
                { "planning", "效率" },
                { "计划", "效率" },
                
                { "其他", "其他" },
                { "other", "其他" }
            };

            var key = categoryStr.Trim();
            // Try exact match first
            if (map.TryGetValue(key, out var normalized)) return normalized;
            
            // Try partial match
            foreach (var kvp in map)
            {
                if (key.Contains(kvp.Key, StringComparison.OrdinalIgnoreCase)) return kvp.Value;
            }

            return "其他";
        }

        public static string GetActivityAnalysisPrompt()
        {
            return @"请为这段屏幕录制片段生成一个 JSON 分析结果。只返回 JSON，不要包含Markdown标记或其他文本。JSON 应包含以下字段：

- title: 简短的活动标题（中文，限 50 字符）
- summary: 对该片段的详细摘要（中文，2-3 句）
- category: 活动的分类，请从以下列表中选择：['工作','会议','休息','效率','学习','娱乐','其他']
- tags: 相关的标签或关键词列表（字符串数组）
- productivity_score: 生产力评分（整数，1-10）
- project_name: 推测的项目名称（字符串，如果适用）
- app_names: 使用的主要应用程序名称列表（字符串数组）

我将提供：开始时间、结束时间、时长（分钟）和可选的上下文（如文件名或窗口标题）。请基于这些信息生成合理的 title、summary 和 category。

示例输出：
{""title"": ""在Outlook撰写邮件并回复客户"", ""summary"": ""打开收件箱并回复了关于新项目进度的客户邮件，编写了详细的项目排期附件。"", ""category"": ""工作"", ""tags"": [""Email"", ""Outlook""], ""productivity_score"": 6, ""project_name"": ""Project X"", ""app_names"": [""Outlook""]}
";
        }
    }
}
