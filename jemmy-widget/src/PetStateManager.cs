using System;
using System.IO;
using System.Text.Json;

namespace JemmyWidget;

public sealed class PetState
{
    public int Affection { get; set; } = 10;
    public int TotalPets { get; set; }
    public int TotalFishesFed { get; set; }
    public int TodayFishesFed { get; set; }
    public string TodayDate { get; set; } = DateTime.Now.ToString("yyyy-MM-dd");
    public string QuickNote { get; set; } = "";
}

public readonly record struct PetLevelInfo(
    int Level,
    string Title,
    int CurrentInLevel,
    int NextLevelSpan,
    double ProgressRatio
);

public sealed class PetStateManager
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
    private static readonly (int MinXp, int Lv, string Title)[] Levels =
    {
        (0,   1, "新晋老大"),
        (25,  2, "默契小搭子"),
        (70,  3, "算力好战友"),
        (150, 4, "捷咪头号老大"),
        (280, 5, "百万上下文灵魂拍档"),
    };

    private string StateFile => Path.Combine(AppPaths.ConfigDir, "pet_state.json");
    public PetState State { get; private set; } = new();

    public PetStateManager()
    {
        Load();
    }

    public void Load()
    {
        try
        {
            if (File.Exists(StateFile))
            {
                var loaded = JsonSerializer.Deserialize<PetState>(File.ReadAllText(StateFile), JsonOpts);
                if (loaded != null) State = loaded;
            }
        }
        catch { }
        EnsureTodayDate();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.ConfigDir);
            var tmp = StateFile + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(State, JsonOpts));
            File.Move(tmp, StateFile, overwrite: true);
        }
        catch { }
    }

    private void EnsureTodayDate()
    {
        var today = DateTime.Now.ToString("yyyy-MM-dd");
        if (State.TodayDate != today)
        {
            State.TodayDate = today;
            State.TodayFishesFed = 0;
        }
    }

    public (bool LeveledUp, PetLevelInfo Info) AddPet(int xp = 2)
    {
        EnsureTodayDate();
        int oldLv = GetLevelInfo().Level;
        State.Affection += xp;
        State.TotalPets++;
        Save();
        var next = GetLevelInfo();
        return (next.Level > oldLv, next);
    }

    public (bool LeveledUp, PetLevelInfo Info, int TodayCount) FeedFish()
    {
        EnsureTodayDate();
        int oldLv = GetLevelInfo().Level;
        State.TotalFishesFed++;
        State.TodayFishesFed++;
        // Diminishing returns after 8 fish/day so she doesn't get overfed instantly
        int gain = State.TodayFishesFed <= 5 ? 6 : (State.TodayFishesFed <= 10 ? 3 : 1);
        State.Affection += gain;
        Save();
        var next = GetLevelInfo();
        return (next.Level > oldLv, next, State.TodayFishesFed);
    }

    public void SetQuickNote(string note)
    {
        State.QuickNote = (note ?? "").Trim();
        Save();
    }

    public PetLevelInfo GetLevelInfo()
    {
        int xp = Math.Max(0, State.Affection);
        int idx = 0;
        for (int i = 0; i < Levels.Length; i++)
        {
            if (xp >= Levels[i].MinXp) idx = i;
        }

        var cur = Levels[idx];
        if (idx == Levels.Length - 1)
            return new PetLevelInfo(cur.Lv, cur.Title, xp - cur.MinXp, 100, 1.0);

        var next = Levels[idx + 1];
        int span = Math.Max(1, next.MinXp - cur.MinXp);
        int inLv = xp - cur.MinXp;
        return new PetLevelInfo(cur.Lv, cur.Title, inLv, span, Math.Clamp((double)inLv / span, 0.04, 1.0));
    }
}
