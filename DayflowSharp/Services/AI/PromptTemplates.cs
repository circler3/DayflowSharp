using System;
using System.Collections.Generic;

namespace DayflowSharp.Services.AI
{
    public static class PromptTemplates
    {
        public static string GetVideoAnalysisPrompt()
        {
            return @"请分析这段屏幕录制（或由视频抽帧拼接得到的连续时间序列）并识别其中发生的有意义活动。只返回严格的 JSON 数组，不要输出其它文字或解释。数组中每个对象必须包含下列字段并满足约束：

- start_minutes: 活动相对于视频开始的分钟数（数值或整数）
- end_minutes: 活动相对于视频开始的结束分钟数（数值或整数），必须 > start_minutes
- title: 简短描述性标题，中文，最多 50 字符
- summary: 针对该活动的详尽摘要，中文，2–3 句，尽量不超过 200 字
- category: 建议的分类，必须从下列列表中选择：['工作','会议','休息','效率','学习','娱乐','其他']

组合规则与关注点：
- 忽略瞬时无意义操作（例如短暂切换窗口 < 5 秒），只标注有意义的连续活动。
- 将语义上相近且连续的操作合并为一个活动段。
- 如果不能确定确切分钟数，给出合理的近似值（保留 1 位小数即可）。
- 不要包含无法解析的日期/时区信息。所有时间相对于视频开始（以分钟计）。

请使用中文回复，并将响应格式化为 JSON 数组。例如：
[
  {
    ""start_minutes"": 0,
    ""end_minutes"": 5,
    ""title"": ""在VS Code中进行代码审查"",
    ""summary"": ""审查新功能的拉取请求。检查代码更改，在特定行留下评论。在验证测试通过后批准了PR。标题部分应该简短，尽量不超过 50 个字符。"",
    ""category"": ""工作""
  }
]
";
        }

        public static string GetFramesAnalysisPrompt()
        {
            return @"请分析按时间顺序的一组屏幕截图（frame 列表），识别出不同的活动段。只返回严格的 JSON 数组，不要输出其它文字或解释。数组中每个对象必须包含下列字段并满足约束：

- start_index: 活动开始的截图索引（整数，0 起）
- end_index: 活动结束的截图索引（整数），必须 >= start_index
- title: 简短描述性标题，中文，最多 50 字符
- summary: 针对该活动的详尽摘要，中文，2–3 句，尽量不超过 200 字
- category: 建议的分类，必须从下列列表中选择：['工作','会议','休息','效率','学习','娱乐','其他']

组合规则与视频分析相同。";
        }

        // New: unified analysis prompt similar to original Python example
        public static string GetAnalysisPrompt(bool isVideo = true)
        {
            if (isVideo)
            {
                return @"请分析这段屏幕录制，识别出发生的不同活动。

对于每个活动，请提供：
1. 大致的开始和结束时间（相对于视频）
2. 简短的描述性标题（最多50个字符）
3. 对正在做什么的详细摘要（2-3句话）
4. 建议的分类：工作、会议、休息、效率、学习、娱乐 或 其他

请专注于有意义的活动（而不仅仅是切换标签或瞬时操作）。
将相似的连续活动组合在一起。

请使用中文回复，并将响应格式化为JSON数组：
[
  {
    ""start_minutes"": 0,
    ""end_minutes"": 5,
    ""title"": ""在VS Code中进行代码审查"",
    ""summary"": ""审查新功能的拉取请求。检查代码更改，在特定行留下评论。在验证测试通过后批准了PR。标题部分应该简短，尽量不超过 50 个字符。"",
    ""category"": ""工作""
  }
]
";
            }
            else
            {
                return @"请分析这些随时间拍摄的屏幕截图，识别出发生了什么活动。

对于每个不同的活动，请提供：
1. 基于屏幕截图序列的大致时间范围
2. 简短的描述性标题（最多50个字符）
3. 对正在做什么的详细摘要（2-3句话）
4. 建议的分类：工作、会议、休息、效率、学习、娱乐 或 其他

请专注于有意义的活动。将相似的连续屏幕截图组合在一起。

请使用中文回复，并将响应格式化为JSON数组：
[
  {
    ""start_index"": 0,
    ""end_index"": 3,
    ""title"": ""邮件管理"",
    ""summary"": ""处理收件箱，回复电子邮件，整理文件夹。整理邮件、回复同事的询问、归档旧邮件。花费时间大约从第 0 张截图到第 3 张截图。"",
    ""category"": ""工作""
  }
]
";
            }
        }

        public static string GetSingleActivityPrompt(string start, string end, string durationSecondsOrMinutes, string context = null)
        {
            var ctx = string.IsNullOrWhiteSpace(context) ? string.Empty : "\n上下文: " + context;
            return $"请为下面的单个录屏片段生成一句或两句的中文简短描述（用于时间线列表显示）。不要多于 120 個字符。只返回纯文本（不要 JSON、不要额外注释）。\n开始: {start}\n结束: {end}\n时长: {durationSecondsOrMinutes}{ctx}";
        }

        public static string GetDailySummaryPrompt(string activitiesList)
        {
            return $@"请基于给定的活动清单生成一段中文的「每日总结」，长度约 3–6 句（150–400 字）。总结应包含：
- 当日总体活动概览（例如学习/工作/会议占比）
- 重要事件或高亮（若有）
- 建议或改进项（1-2 条，简短）
仅返回纯文本（不要 JSON、不要额外注释）。\n\n活动清单:\n{activitiesList}";
        }

        public static string ParseCategory(string categoryStr)
        {
            if (string.IsNullOrWhiteSpace(categoryStr)) return "其他";

            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "工作", "工作" },
                { "会议", "会议" },
                { "休息", "休息" },
                { "效率", "效率" },
                { "学习", "学习" },
                { "娱乐", "娱乐" },
                { "编程", "工作" },
                { "开发", "工作" },
                { "研究", "学习" },
                { "阅读", "学习" },
                { "视频", "娱乐" },
                { "游戏", "娱乐" },
                { "work", "工作" },
                { "meeting", "会议" },
                { "break", "休息" },
                { "productivity", "效率" },
                { "learning", "学习" },
                { "entertainment", "娱乐" },
                { "coding", "工作" },
                { "development", "工作" },
                { "research", "学习" },
                { "reading", "学习" },
                { "video", "娱乐" },
                { "gaming", "娱乐" }
            };

            var key = categoryStr.Trim();
            if (map.TryGetValue(key, out var normalized)) return normalized;
            return "其他";
        }

        public static string GetActivityAnalysisPrompt()
        {
            return @"请为下面的单个录屏片段生成一个 JSON 对象，严格只输出 JSON（不要额外的注释或文本）。JSON 必须包含以下字段：

- title: 简短的描述性标题（中文，最多 50 字符）
- summary: 对该片段的详细摘要（中文，2-3 句）
- category: 建议的分类，必须从下列列表中选择：['工作','会议','休息','效率','学习','娱乐','其他']

输入会提供：开始时间、结束时间、时长（分钟）和可选的上下文（如文件名或窗口标题）。请基于该信息生成合理的 title、summary 和 category。

示例输出：
{""title"": ""在浏览器中处理邮件并回复两封用户请求"", ""summary"": ""整理收件箱并回复两封用户请求，保存了相关附件。期间浏览了项目文档并标记后续任务。"", ""category"": ""工作""}
";
        }
    }
}
