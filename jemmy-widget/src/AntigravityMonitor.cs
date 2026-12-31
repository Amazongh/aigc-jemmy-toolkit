using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace JemmyWidget;

/// <summary>
/// 100% read-only, zero-token live monitor for local Antigravity conversations.
/// Reads ~/.gemini/*/brain/<uuid>/.system_generated/logs/transcript.jsonl and task logs.
/// </summary>
public sealed class AntigravityMonitor
{
    private static readonly Regex UuidRe = new(@"^[0-9a-f-]{8,}$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex UserReqRe = new(@"<USER_REQUEST>\s*([\s\S]*?)\s*</USER_REQUEST>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex AddMetaRe = new(@"<ADDITIONAL_METADATA>[\s\S]*$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex MdLinkRe = new(@"\[([^\]]+)\]\([^\)]+\)", RegexOptions.Compiled);
    private static readonly Regex ModelRe = new(@"^gemini-(\d+)-([a-z]+)-([a-z]+)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex BgTaskStartRe = new(@"background task with task id:\s*([^\s""']+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex BgTaskEndRe = new(@"Task id\s+""?([^\s""]+)""?\s+(?:finished|failed|cancelled|killed|stopped|exited)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex BgTaskSenderRe = new(@"sender=([^\s""']+/task-\d+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private sealed class CachedConv
    {
        public string Sig { get; set; } = "";
        public bool IsMain { get; set; } = true;
        public string Title { get; set; } = "";
        public string ModelName { get; set; } = "Gemini";
        public bool IsRunning { get; set; }
        public bool WaitingForUser { get; set; }
        public bool HasActiveBackgroundTask { get; set; }
        public string ActiveTaskTail { get; set; } = "";
        public string Focus { get; set; } = "";
        public List<StepItem> Steps { get; set; } = new();
        public ToolActivity? LatestTool { get; set; }
        public string LatestThought { get; set; } = "";
        public string LatestReplyPreview { get; set; } = "";
        public string ActivitySummary { get; set; } = "";
        public DateTime UpdatedAtUtc { get; set; }
        public bool EndedWithFinalReply { get; set; }
        public int TodayTurns { get; set; }
        public int TodayToolCalls { get; set; }
        public long TodayOutputTokens { get; set; }
    }

    private sealed class RunTracker
    {
        public bool WasRunning { get; set; }
        public DateTime StartedRunningUtc { get; set; }
        public DateTime LastNotifiedUtc { get; set; }
    }

    private readonly Dictionary<string, CachedConv> _cache = new();
    private readonly Dictionary<string, RunTracker> _runState = new();
    private bool _warmedUp;

    public List<CompletionNotice> PollAndCollectCompletions(string pinnedConversationId, out ConversationSnapshot snapshot)
    {
        var completions = new List<CompletionNotice>();
        var nowUtc = DateTime.UtcNow;

        var brainRoots = FindBrainRoots();
        var candidates = new List<(string Id, string ConvDir, string TranscriptPath, DateTime MtimeUtc, long Length)>();

        foreach (var root in brainRoots)
        {
            string[] dirs;
            try { dirs = Directory.GetDirectories(root); }
            catch { continue; }

            foreach (var dir in dirs)
            {
                var id = Path.GetFileName(dir);
                if (!UuidRe.IsMatch(id)) continue;
                var tp = Path.Combine(dir, ".system_generated", "logs", "transcript.jsonl");
                if (!File.Exists(tp)) continue;
                try
                {
                    var fi = new FileInfo(tp);
                    candidates.Add((id, dir, tp, fi.LastWriteTimeUtc, fi.Length));
                }
                catch { }
            }
        }

        candidates.Sort((a, b) => b.MtimeUtc.CompareTo(a.MtimeUtc));
        var topCandidates = candidates.Take(22).ToList();

        var mainConvs = new List<(string Id, CachedConv Data)>();
        int activeSubagents = 0;

        foreach (var c in topCandidates)
        {
            var data = ParseOrGetCached(c.Id, c.ConvDir, c.TranscriptPath, c.MtimeUtc, c.Length, nowUtc);
            if (!data.IsMain)
            {
                if ((nowUtc - c.MtimeUtc).TotalSeconds < 120 && data.IsRunning)
                    activeSubagents++;
                continue;
            }

            mainConvs.Add((c.Id, data));

            // Edge-triggered completion detection: RUNNING (>= 2.5s) -> IDLE with final reply
            if (!_runState.TryGetValue(c.Id, out var tracker))
            {
                tracker = new RunTracker
                {
                    WasRunning = data.IsRunning,
                    StartedRunningUtc = data.IsRunning ? nowUtc : DateTime.MinValue,
                    LastNotifiedUtc = DateTime.MinValue,
                };
                _runState[c.Id] = tracker;
            }
            else if (_warmedUp)
            {
                if (data.IsRunning && !tracker.WasRunning)
                {
                    tracker.WasRunning = true;
                    tracker.StartedRunningUtc = nowUtc;
                }
                else if (!data.IsRunning && tracker.WasRunning)
                {
                    tracker.WasRunning = false;
                    var ranLongEnough = (nowUtc - tracker.StartedRunningUtc).TotalSeconds >= 2.2;
                    var cooldownOk = (nowUtc - tracker.LastNotifiedUtc).TotalSeconds >= 10.0;
                    if (ranLongEnough && cooldownOk && data.EndedWithFinalReply && !data.WaitingForUser)
                    {
                        tracker.LastNotifiedUtc = nowUtc;
                        completions.Add(new CompletionNotice
                        {
                            ConversationId = c.Id,
                            Title = data.Title,
                            Summary = !string.IsNullOrWhiteSpace(data.LatestReplyPreview)
                                ? data.LatestReplyPreview
                                : (!string.IsNullOrWhiteSpace(data.Focus) ? data.Focus : "刚刚的任务已经处理完毕啦~"),
                            CompletedAtLocal = DateTime.Now,
                        });
                    }
                }
            }
        }

        _warmedUp = true;

        int runningCount = mainConvs.Count(x => x.Data.IsRunning);

        var dailyStats = new DailyAiStats();
        foreach (var (_, d) in mainConvs)
        {
            if (d.TodayTurns > 0 || d.TodayToolCalls > 0)
            {
                dailyStats.TodayConversations++;
                dailyStats.TodayTurns += d.TodayTurns;
                dailyStats.TodayToolCalls += d.TodayToolCalls;
                dailyStats.TodayOutputTokens += d.TodayOutputTokens;
            }
        }

        // Pick target conversation:
        // 1) User-pinned conversation if it still exists
        // 2) Otherwise the most recently active RUNNING main conversation
        // 3) Otherwise the most recently modified main conversation
        (string Id, CachedConv Data)? chosen = null;
        if (!string.IsNullOrWhiteSpace(pinnedConversationId))
            chosen = mainConvs.FirstOrDefault(x => x.Id.Equals(pinnedConversationId, StringComparison.OrdinalIgnoreCase));

        if (chosen == null || string.IsNullOrEmpty(chosen.Value.Id))
        {
            var running = mainConvs.FirstOrDefault(x => x.Data.IsRunning);
            chosen = !string.IsNullOrEmpty(running.Id) ? running : mainConvs.FirstOrDefault();
        }

        var recentList = mainConvs.Take(6).Select(x => new ConversationSummary
        {
            Id = x.Id,
            Title = x.Data.Title,
            IsRunning = x.Data.IsRunning,
            WaitingForUser = x.Data.WaitingForUser,
            UpdatedAtUtc = x.Data.UpdatedAtUtc,
        }).ToList();

        if (chosen == null || string.IsNullOrEmpty(chosen.Value.Id))
        {
            snapshot = new ConversationSnapshot
            {
                Title = "等待连接 Antigravity 对话",
                ActivitySummary = "还没发现活跃对话，发一句话给我试试吧~",
                TodayStats = dailyStats,
                RecentConversations = recentList,
                Fingerprint = "empty",
            };
            return completions;
        }

        var sel = chosen.Value.Data;
        var selId = chosen.Value.Id;
        snapshot = new ConversationSnapshot
        {
            ConversationId = selId,
            Title = sel.Title,
            ModelName = sel.ModelName,
            IsRunning = sel.IsRunning,
            WaitingForUser = sel.WaitingForUser,
            HasActiveBackgroundTask = sel.HasActiveBackgroundTask,
            ActiveTaskTail = sel.ActiveTaskTail,
            Focus = sel.Focus,
            Steps = sel.Steps,
            LatestTool = sel.LatestTool,
            LatestThought = sel.LatestThought,
            LatestReplyPreview = sel.LatestReplyPreview,
            ActivitySummary = sel.ActivitySummary,
            ActiveSubagentCount = activeSubagents,
            RunningConversationsCount = runningCount,
            UpdatedAtUtc = sel.UpdatedAtUtc,
            TodayStats = dailyStats,
            RecentConversations = recentList,
            Fingerprint = $"{selId}|{sel.Sig}|{activeSubagents}|{runningCount}|{(sel.IsRunning ? 1 : 0)}|{dailyStats.TodayTurns}|{dailyStats.TodayToolCalls}",
        };
        return completions;
    }

    private CachedConv ParseOrGetCached(string convId, string convDir, string transcriptPath, DateTime mtimeUtc, long length, DateTime nowUtc)
    {
        var tasksDir = Path.Combine(convDir, ".system_generated", "tasks");
        var (taskSig, hasActiveTask, taskTail, latestTaskMtimeUtc) = InspectTasks(tasksDir, nowUtc);
        var ageSec = (nowUtc - mtimeUtc).TotalSeconds;
        var timeBucket = ageSec < 25 ? "hot"
            : (ageSec < 305 ? "warm"
                : (ageSec < 905 ? "bg" : "cold"));
        var sig = $"{length}:{mtimeUtc.Ticks}:{taskSig}:{(hasActiveTask ? 1 : 0)}:{timeBucket}";

        if (_cache.TryGetValue(convId, out var hit) && hit.Sig == sig)
            return hit;

        var parsed = ParseTranscript(convId, transcriptPath, mtimeUtc, nowUtc, hasActiveTask, taskTail, latestTaskMtimeUtc);
        parsed.Sig = sig;
        _cache[convId] = parsed;
        return parsed;
    }

    private static (string Sig, bool HasActive, string Tail, DateTime LatestMtimeUtc) InspectTasks(string tasksDir, DateTime nowUtc)
    {
        if (!Directory.Exists(tasksDir)) return ("none", false, "", DateTime.MinValue);
        try
        {
            var files = Directory.GetFiles(tasksDir, "*.log");
            if (files.Length == 0) return ("none", false, "", DateTime.MinValue);

            DateTime latestMtime = DateTime.MinValue;
            string latestFile = "";
            var sb = new StringBuilder();
            foreach (var f in files)
            {
                var fi = new FileInfo(f);
                sb.Append(fi.Name).Append(':').Append(fi.Length).Append('|');
                if (fi.LastWriteTimeUtc > latestMtime)
                {
                    latestMtime = fi.LastWriteTimeUtc;
                    latestFile = f;
                }
            }
            bool active = (nowUtc - latestMtime).TotalSeconds < 45;
            string tail = "";
            if (active && !string.IsNullOrEmpty(latestFile))
            {
                var raw = ReadTextShared(latestFile);
                if (raw.Length > 180) raw = raw[^180..];
                tail = raw.Replace("\r", " ").Replace("\n", " ").Trim();
            }
            return (sb.ToString(), active, tail, latestMtime);
        }
        catch { return ("err", false, "", DateTime.MinValue); }
    }

    private static CachedConv ParseTranscript(string convId, string path, DateTime mtimeUtc, DateTime nowUtc, bool hasActiveTask, string taskTail, DateTime latestTaskMtimeUtc)
    {
        var conv = new CachedConv
        {
            UpdatedAtUtc = mtimeUtc,
            HasActiveBackgroundTask = hasActiveTask,
            ActiveTaskTail = taskTail,
        };

        string raw;
        try { raw = ReadTextShared(path); }
        catch { conv.Title = $"对话 {convId[..8]}"; return conv; }

        var lines = raw.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length == 0)
        {
            conv.Title = $"对话 {convId[..8]}";
            return conv;
        }

        // Check first line to determine Main vs Subagent conversation
        try
        {
            using var firstDoc = JsonDocument.Parse(lines[0]);
            var r0 = firstDoc.RootElement;
            var type0 = GetStr(r0, "type");
            var src0 = GetStr(r0, "source");
            if (type0 == "SYSTEM_MESSAGE" && src0 == "SYSTEM")
                conv.IsMain = false;
        }
        catch { }

        string firstTitle = "";
        string latestFocus = "";
        var latestSteps = new List<StepItem>();
        string latestModel = "";
        string latestThought = "";
        string latestReply = "";
        ToolActivity? latestTool = null;

        bool hasRunningStep = false;
        bool waitingForUser = false;
        string lastType = "";
        bool lastPlannerHadToolCalls = false;
        bool lastPlannerHadContent = false;
        bool lastPlannerLaunchedDaemon = false;
        int pendingToolCallsFromLastPlanner = 0;
        int genericsAfterLastPlanner = 0;
        var activeTaskIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var todayLocal = DateTime.Today;
        int todayTurns = 0;
        int todayTools = 0;
        long todayOutTokens = 0;

        for (int i = 0; i < lines.Length; i++)
        {
            JsonDocument? doc = null;
            try { doc = JsonDocument.Parse(lines[i]); }
            catch { continue; }

            using (doc)
            {
                var root = doc.RootElement;
                var type = GetStr(root, "type");
                var status = GetStr(root, "status");
                lastType = type;

                bool isToday = false;
                var createdRaw = GetStr(root, "created_at");
                if (!string.IsNullOrEmpty(createdRaw) && DateTimeOffset.TryParse(createdRaw, out var createdDto))
                    isToday = createdDto.ToLocalTime().Date == todayLocal;

                if (type == "USER_INPUT")
                {
                    hasRunningStep = false;
                    pendingToolCallsFromLastPlanner = 0;
                    genericsAfterLastPlanner = 0;
                    waitingForUser = false;
                    if (string.IsNullOrEmpty(firstTitle))
                    {
                        var extracted = ExtractCleanTitle(GetStr(root, "content"));
                        if (!string.IsNullOrEmpty(extracted))
                            firstTitle = extracted;
                    }
                    continue;
                }

                if (type == "GENERIC")
                {
                    genericsAfterLastPlanner++;
                    var genContent = GetStr(root, "content");
                    if (!lastPlannerLaunchedDaemon && !string.IsNullOrEmpty(genContent))
                    {
                        var bgMatch = BgTaskStartRe.Match(genContent);
                        if (bgMatch.Success)
                            activeTaskIds.Add(bgMatch.Groups[1].Value.Trim());
                    }

                    if (status == "RUNNING")
                        hasRunningStep = true;
                    else if (genericsAfterLastPlanner >= pendingToolCallsFromLastPlanner)
                        hasRunningStep = false;

                    if (latestTool != null && genericsAfterLastPlanner <= Math.Max(1, pendingToolCallsFromLastPlanner))
                    {
                        latestTool.Status = string.IsNullOrEmpty(status) ? "DONE" : status;
                        latestTool.DurationMs = ParseDurationMs(genContent);
                        if (latestTool.ToolName == "ask_question" && latestTool.Status == "RUNNING")
                            waitingForUser = true;
                        else if (latestTool.ToolName == "ask_question" && latestTool.Status == "DONE")
                            waitingForUser = false;
                    }
                    continue;
                }

                if (type == "SYSTEM_MESSAGE")
                {
                    var sysContent = GetStr(root, "content");
                    if (!string.IsNullOrEmpty(sysContent))
                    {
                        foreach (Match m in BgTaskEndRe.Matches(sysContent))
                            activeTaskIds.Remove(m.Groups[1].Value.Trim());
                        if (sysContent.Contains("finished", StringComparison.OrdinalIgnoreCase)
                            || sysContent.Contains("cancelled", StringComparison.OrdinalIgnoreCase)
                            || sysContent.Contains("killed", StringComparison.OrdinalIgnoreCase))
                        {
                            foreach (Match m in BgTaskSenderRe.Matches(sysContent))
                                activeTaskIds.Remove(m.Groups[1].Value.Trim());
                        }
                    }
                    continue;
                }

                if (type == "PLANNER_RESPONSE")
                {
                    hasRunningStep = status == "RUNNING";
                    if (isToday)
                    {
                        todayTurns++;
                        if (root.TryGetProperty("output_tokens", out var ot) && ot.ValueKind == JsonValueKind.Number && ot.TryGetInt64(out var otVal))
                            todayOutTokens += otVal;
                    }
                    var m = GetStr(root, "model");
                    if (!string.IsNullOrEmpty(m)) latestModel = m;

                    var th = GetStr(root, "thinking").Trim();
                    if (!string.IsNullOrEmpty(th)) latestThought = CleanSnippet(th, 150);

                    var content = GetStr(root, "content").Trim();
                    lastPlannerHadContent = !string.IsNullOrEmpty(content);
                    if (lastPlannerHadContent)
                        latestReply = CleanSnippet(content, 110);

                    pendingToolCallsFromLastPlanner = 0;
                    genericsAfterLastPlanner = 0;
                    lastPlannerHadToolCalls = false;
                    lastPlannerLaunchedDaemon = false;
                    waitingForUser = false;

                    if (root.TryGetProperty("tool_calls", out var tcs) && tcs.ValueKind == JsonValueKind.Array && tcs.GetArrayLength() > 0)
                    {
                        lastPlannerHadToolCalls = true;
                        pendingToolCallsFromLastPlanner = tcs.GetArrayLength();
                        if (isToday) todayTools += pendingToolCallsFromLastPlanner;

                        foreach (var tc in tcs.EnumerateArray())
                        {
                            var name = GetStr(tc, "name");
                            tc.TryGetProperty("args", out var argsEl);

                            if (name == "schedule")
                                lastPlannerLaunchedDaemon = true;
                            else if (name == "run_command" && CleanArgString(GetArg(argsEl, "IsDaemon")).Equals("true", StringComparison.OrdinalIgnoreCase))
                                lastPlannerLaunchedDaemon = true;
                            else if (name == "manage_task" && CleanArgString(GetArg(argsEl, "Action")).Equals("kill", StringComparison.OrdinalIgnoreCase))
                            {
                                var killedId = CleanArgString(GetArg(argsEl, "TaskId"));
                                if (!string.IsNullOrEmpty(killedId)) activeTaskIds.Remove(killedId);
                            }

                            if (name == "update_focus")
                            {
                                var f = CleanArgString(GetArg(argsEl, "focus"));
                                if (!string.IsNullOrEmpty(f)) latestFocus = f;
                                continue;
                            }
                            if (name == "update_steps")
                            {
                                var parsedSteps = ParseStepsArg(GetArg(argsEl, "steps"));
                                if (parsedSteps.Count > 0) latestSteps = parsedSteps;
                                continue;
                            }
                            if (name == "ask_question")
                            {
                                waitingForUser = true;
                            }

                            latestTool = SummarizeTool(name, argsEl);
                            latestTool.Status = "RUNNING";
                        }
                    }
                }
            }
        }

        double ageSec = (nowUtc - mtimeUtc).TotalSeconds;
        double taskLogAgeSec = latestTaskMtimeUtc != DateTime.MinValue ? (nowUtc - latestTaskMtimeUtc).TotalSeconds : double.MaxValue;
        double effectiveAgeSec = Math.Min(ageSec, taskLogAgeSec);
        bool hasUnfinishedBgTask = activeTaskIds.Count > 0 && effectiveAgeSec < 900;
        bool effectiveHasActiveTask = hasActiveTask || hasUnfinishedBgTask;
        conv.HasActiveBackgroundTask = effectiveHasActiveTask;

        bool hasUnfinishedTools = lastPlannerHadToolCalls && genericsAfterLastPlanner < pendingToolCallsFromLastPlanner;
        bool endedWithFinalReply = lastType == "PLANNER_RESPONSE" && !lastPlannerHadToolCalls && lastPlannerHadContent;

        bool isRunning;
        if (waitingForUser && ageSec < 300)
        {
            isRunning = false;
        }
        else if (effectiveHasActiveTask)
        {
            isRunning = true;
        }
        else if (endedWithFinalReply)
        {
            isRunning = false;
        }
        else if (hasRunningStep && ageSec < 300)
        {
            isRunning = true;
        }
        else if (hasUnfinishedTools && ageSec < 300)
        {
            isRunning = true;
        }
        else if ((lastType == "USER_INPUT" || lastType == "GENERIC" || lastType == "SYSTEM_MESSAGE") && ageSec < 300)
        {
            // Just received user input, tool output, or background task/subagent wakeup; model is actively thinking (up to 5 min for heavy xhigh turns)!
            isRunning = true;
        }
        else
        {
            isRunning = false;
            waitingForUser = false;
        }

        // If not running anymore, don't leave a stale RUNNING tool badge
        if (!isRunning && !waitingForUser && latestTool != null && latestTool.Status == "RUNNING")
            latestTool.Status = "DONE";

        conv.Title = !string.IsNullOrEmpty(firstTitle)
            ? firstTitle
            : (!string.IsNullOrEmpty(latestFocus) ? latestFocus : $"对话 {convId[..8]}");
        conv.ModelName = HumanModelName(latestModel);
        conv.IsRunning = isRunning;
        conv.WaitingForUser = waitingForUser;
        conv.EndedWithFinalReply = endedWithFinalReply;
        conv.Focus = latestFocus;
        conv.Steps = latestSteps;
        conv.LatestTool = latestTool;
        conv.LatestThought = latestThought;
        conv.LatestReplyPreview = latestReply;
        conv.TodayTurns = todayTurns;
        conv.TodayToolCalls = todayTools;
        conv.TodayOutputTokens = todayOutTokens;
        conv.ActivitySummary = BuildActivitySummary(conv, lastType, hasUnfinishedTools);
        return conv;
    }

    private static string BuildActivitySummary(CachedConv c, string lastType, bool hasUnfinishedTools)
    {
        if (c.WaitingForUser)
            return "抛了个选择题给你，正乖乖等你拍板呢~";

        if (c.HasActiveBackgroundTask)
            return "后台任务正在跑，我帮你盯着日志进度~";

        if (c.IsRunning)
        {
            if (hasUnfinishedTools && c.LatestTool != null)
                return $"正在 {c.LatestTool.Badge}：{c.LatestTool.Title}";
            if (lastType == "USER_INPUT")
                return "刚收到你的消息，正全速构思方案中...";
            if (lastType == "SYSTEM_MESSAGE")
                return "后台任务刚回报，正在汇总下一步操作...";
            if (lastType == "GENERIC")
                return "刚拿到工具结果，正在推理下一步...";
            if (!string.IsNullOrEmpty(c.Focus))
                return c.Focus;
            return "算力全开思考干活中...";
        }

        if (!string.IsNullOrEmpty(c.Focus))
            return $"刚才完成了：{c.Focus}";
        return "目前空闲待命中，随时听候差遣喵~";
    }

    private static ToolActivity SummarizeTool(string name, JsonElement args)
    {
        switch (name)
        {
            case "run_command":
            {
                var summary = CleanArgString(GetArg(args, "toolSummary"));
                var cmd = CleanArgString(GetArg(args, "CommandLine"));
                return new ToolActivity
                {
                    ToolName = name,
                    Badge = "终端执行",
                    Title = !string.IsNullOrEmpty(summary) ? summary : TrimText(cmd, 42),
                    NeedsTitleTranslation = !string.IsNullOrEmpty(summary),
                };
            }
            case "read_file":
                return new ToolActivity
                {
                    ToolName = name,
                    Badge = "读取文件",
                    Title = ShortFileName(CleanArgString(GetArg(args, "Path"))),
                };
            case "write_file":
                return new ToolActivity
                {
                    ToolName = name,
                    Badge = "写入文件",
                    Title = ShortFileName(CleanArgString(GetArg(args, "Path"))),
                };
            case "edit_file":
                return new ToolActivity
                {
                    ToolName = name,
                    Badge = "编辑文件",
                    Title = ShortFileName(CleanArgString(GetArg(args, "Path"))),
                };
            case "search_web":
                return new ToolActivity
                {
                    ToolName = name,
                    Badge = "网页检索",
                    Title = TrimText(CleanArgString(GetArg(args, "query")), 40),
                };
            case "invoke_subagent":
            {
                var role = CleanArgString(GetArg(args, "Role"));
                var type = CleanArgString(GetArg(args, "TypeName"));
                return new ToolActivity
                {
                    ToolName = name,
                    Badge = $"召唤分身({(string.IsNullOrEmpty(type) ? "agent" : type)})",
                    Title = !string.IsNullOrEmpty(role) ? role : "后台协同处理中",
                    NeedsTitleTranslation = !string.IsNullOrEmpty(role),
                };
            }
            case "ask_question":
                return new ToolActivity
                {
                    ToolName = name,
                    Badge = "等待确认",
                    Title = "等你选一下方案偏好~",
                };
            default:
                return new ToolActivity
                {
                    ToolName = name,
                    Badge = "调用工具",
                    Title = string.IsNullOrEmpty(name) ? "执行中" : name,
                };
        }
    }

    private static List<string> FindBrainRoots()
    {
        var results = new List<string>();
        var geminiDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".gemini");
        if (!Directory.Exists(geminiDir)) return results;

        var preferred = Path.Combine(geminiDir, "antigravity", "brain");
        if (Directory.Exists(preferred)) results.Add(preferred);

        try
        {
            foreach (var sub in Directory.GetDirectories(geminiDir))
            {
                var b = Path.Combine(sub, "brain");
                if (Directory.Exists(b) && !results.Contains(b, StringComparer.OrdinalIgnoreCase))
                    results.Add(b);
            }
        }
        catch { }
        return results;
    }

    private static string ReadTextShared(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sr = new StreamReader(fs, Encoding.UTF8);
        return sr.ReadToEnd();
    }

    private static string GetStr(JsonElement el, string prop)
    {
        if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String)
            return v.GetString() ?? "";
        return "";
    }

    private static JsonElement GetArg(JsonElement args, string prop)
    {
        if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty(prop, out var v))
            return v;
        return default;
    }

    private static string CleanArgString(JsonElement el)
    {
        if (el.ValueKind == JsonValueKind.Undefined || el.ValueKind == JsonValueKind.Null) return "";
        var s = el.ValueKind == JsonValueKind.String ? (el.GetString() ?? "") : el.GetRawText();
        s = s.Trim();
        if (s.Length >= 2 && s.StartsWith('"') && s.EndsWith('"'))
        {
            try { s = JsonSerializer.Deserialize<string>(s) ?? s[1..^1]; }
            catch { s = s[1..^1]; }
        }
        return s.Trim();
    }

    private static List<StepItem> ParseStepsArg(JsonElement el)
    {
        var list = new List<StepItem>();
        try
        {
            JsonElement arr = el;
            JsonDocument? parsedDoc = null;
            if (el.ValueKind == JsonValueKind.String)
            {
                var raw = el.GetString();
                if (!string.IsNullOrWhiteSpace(raw))
                {
                    parsedDoc = JsonDocument.Parse(raw);
                    arr = parsedDoc.RootElement;
                }
            }
            using (parsedDoc)
            {
                if (arr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var st in arr.EnumerateArray())
                    {
                        var title = GetStr(st, "title");
                        var status = GetStr(st, "status");
                        if (!string.IsNullOrEmpty(title))
                            list.Add(new StepItem { Title = title, Status = string.IsNullOrEmpty(status) ? "pending" : status });
                    }
                }
            }
        }
        catch { }
        return list;
    }

    private static long? ParseDurationMs(string content)
    {
        if (string.IsNullOrEmpty(content)) return null;
        var lines = content.Split('\n');
        if (lines.Length < 2) return null;
        if (!lines[0].StartsWith("Created At:", StringComparison.Ordinal) ||
            !lines[1].StartsWith("Completed At:", StringComparison.Ordinal))
            return null;
        if (DateTimeOffset.TryParse(lines[0]["Created At:".Length..].Trim(), out var t1) &&
            DateTimeOffset.TryParse(lines[1]["Completed At:".Length..].Trim(), out var t2) &&
            t2 >= t1)
        {
            return (long)(t2 - t1).TotalMilliseconds;
        }
        return null;
    }

    private static string ExtractCleanTitle(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var m = UserReqRe.Match(raw);
        var body = m.Success ? m.Groups[1].Value : AddMetaRe.Replace(raw, "");
        body = MdLinkRe.Replace(body, "$1");
        foreach (var line in body.Split('\n'))
        {
            var t = line.Trim();
            if (string.IsNullOrEmpty(t)) continue;
            if (t.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || t.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                continue;
            return TrimText(t, 28);
        }
        return TrimText(body.Replace("\r", " ").Replace("\n", " ").Trim(), 28);
    }

    private static string CleanSnippet(string text, int maxLen)
    {
        var single = Regex.Replace(text.Replace("\r", " ").Replace("\n", " "), @"\s+", " ").Trim();
        return TrimText(single, maxLen);
    }

    private static string ShortFileName(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "文件";
        var norm = path.Replace('\\', '/').TrimEnd('/');
        var idx = norm.LastIndexOf('/');
        return idx >= 0 ? norm[(idx + 1)..] : norm;
    }

    private static string HumanModelName(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "Gemini";
        var m = ModelRe.Match(raw);
        if (m.Success)
        {
            var code = char.ToUpperInvariant(m.Groups[2].Value[0]) + m.Groups[2].Value[1..];
            var tier = char.ToUpperInvariant(m.Groups[3].Value[0]) + m.Groups[3].Value[1..];
            return $"Gemini {m.Groups[1].Value} {code} ({tier})";
        }
        return raw.Replace('-', ' ');
    }

    private static string TrimText(string s, int max)
    {
        if (string.IsNullOrEmpty(s)) return "";
        return s.Length <= max ? s : s[..(max - 1)] + "…";
    }
}
