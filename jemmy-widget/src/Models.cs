using System;
using System.Collections.Generic;

namespace JemmyWidget;

public sealed class WidgetSettings
{
    public bool FollowAntigravity { get; set; } = false;
    public double Scale { get; set; } = 1.0;
    public string AnchorSide { get; set; } = "Right"; // "Right" or "Left"
    public double OffsetFromEdgeX { get; set; } = 18.0;
    public double OffsetFromBottomY { get; set; } = 22.0;
    public double? FreeScreenX { get; set; }
    public double? FreeScreenY { get; set; }
    public bool SnapEnabled { get; set; } = true;
    public bool SoundEnabled { get; set; } = true;
    public double SoundVolume { get; set; } = 0.75; // 0.0 - 1.0
    public bool DoneAlertEnabled { get; set; } = true;
    public bool DoneAlertSoundWhenHidden { get; set; } = true;
    public int BubbleAutoCloseSeconds { get; set; } = 18; // 0 = manual close only
    public bool ShowHoverControls { get; set; } = true;
    public bool AutonomousWalkEnabled { get; set; } = true;
    public bool SleepyEnabled { get; set; } = true;
    public bool HotkeyEnabled { get; set; } = true;
    public int WaterReminderMinutes { get; set; } = 0; // 0 = off, else 30/45/60
    public string PinnedConversationId { get; set; } = "";

    // Optional custom user avatars (PNG / GIF / JPG / WebP)
    public string CustomIdlePath { get; set; } = "";
    public string CustomWorkingPath { get; set; } = "";
    public string CustomHappyPath { get; set; } = "";
    public string CustomDragPath { get; set; } = "";
    public string CustomSleepyPath { get; set; } = "";
    public string CustomShyPath { get; set; } = "";

    // Optional custom sounds (WAV / MP3)
    public string CustomPokeSound { get; set; } = "";
    public string CustomPetSound { get; set; } = "";
    public string CustomDoneSound { get; set; } = "";
}

public sealed class StepItem
{
    public string Title { get; set; } = "";
    public string Status { get; set; } = "pending"; // done, in_progress, pending, skipped, failed
}

public sealed class ToolActivity
{
    public string ToolName { get; set; } = "";
    public string Badge { get; set; } = "";
    public string Title { get; set; } = "";
    public string Status { get; set; } = "DONE";
    public long? DurationMs { get; set; }
    public bool NeedsTitleTranslation { get; set; }
}

public sealed class ConversationSummary
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public bool IsRunning { get; set; }
    public bool WaitingForUser { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}

public sealed class DailyAiStats
{
    public int TodayConversations { get; set; }
    public int TodayTurns { get; set; }
    public int TodayToolCalls { get; set; }
    public long TodayOutputTokens { get; set; }
}

public sealed class ConversationSnapshot
{
    public string ConversationId { get; set; } = "";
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
    public int ActiveSubagentCount { get; set; }
    public int RunningConversationsCount { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public DailyAiStats TodayStats { get; set; } = new();
    public List<ConversationSummary> RecentConversations { get; set; } = new();
    public string Fingerprint { get; set; } = "";
}

public sealed class CompletionNotice
{
    public string ConversationId { get; set; } = "";
    public string Title { get; set; } = "";
    public string Summary { get; set; } = "";
    public DateTime CompletedAtLocal { get; set; } = DateTime.Now;
}
