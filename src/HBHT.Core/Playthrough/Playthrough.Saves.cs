using System.Text;
using HBHT.Core.Headless;
using HBHT.Plugins;
using HBHT.Plugins.Saves;

namespace HBHT.Core.Playthrough;

public sealed partial class Playthrough
{
    // Saves and the report.

    /// <summary>
    /// Keeps the game as it stands before a step, to write if the step has an entry (<see cref="ReportEntry.Save"/>): the player in
    /// trek with the controls, as a save from the menu is made.
    /// </summary>
    private void KeepSaveBefore()
    {
        _beforePath = null;
        _before = Host.PlayerHasControl && Host.Session.NotePlace() ? SaveFile.Serialize(Save()) : null;
    }

    private SaveGame Save()
    {
        Game.Label = null;
        return Game.Save();
    }

    /// <summary>The save before the step, written once its first entry needs it.</summary>
    private string? SaveBefore()
    {
        if (_beforePath is not null || _before is null || !Options.WriteSaves)
            return _beforePath;
        _beforePath = NextSavePath($"before-step-{_step}");
        File.WriteAllText(_beforePath, _before);
        return _beforePath;
    }

    /// <summary>With <see cref="RunOptions.SaveEveryStep"/>: the save before each step the player had the controls for, in order.</summary>
    public List<TrunkSave> StepSaves { get; } = [];

    /// <summary>
    /// With <see cref="RunOptions.SaveEveryStep"/> and a ledger on the host: every flag first seen, put down to the step it was seen in
    /// (what a trainer or shop visit after it sets included), with that step's save; step 0 is before the first step.
    /// </summary>
    public List<CoverSeen> StepSeen { get; } = [];

    private string? _stepSave;

    /// <summary>With <see cref="RunOptions.SaveEveryStep"/>, the save kept before this step written as the step's own, and listed.</summary>
    private void SaveStep(PlayerAction action)
    {
        _stepSave = null;
        if (!Options.SaveEveryStep || _before is null)
            return;
        var folder = Path.Combine(SavesFolder, "steps");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"t{_step:000}.sav");
        File.WriteAllText(path, _before);
        // An entry from this step names this save rather than writing another.
        _beforePath = _stepSave = path;
        var party = Game.Party.Members.Select(m => new MemberLevel(m.Entity.ToString(), m.Name, m.Level, m.SpendableExp)).ToList();
        StepSaves.Add(new TrunkSave(_step, action.Describe(), Host.Clock.Ticks, Spot.Of(Here()), party, path));
    }

    /// <summary>The flags a ledger saw first since the last step began, put down to that step (a cover run puts them down itself).</summary>
    private void TakeStepSeen()
    {
        if (!Options.SaveEveryStep || _cover is not null || Host.Ledger is not { } ledger)
            return;
        foreach (var h in ledger.TakeFresh())
            StepSeen.Add(new CoverSeen(Model.Flags.Id(h), _step, Host.Clock.Ticks, _step > 0 ? _stepSave : null));
    }

    private string NextSavePath(string slug)
    {
        Directory.CreateDirectory(SavesFolder);
        return Path.Combine(SavesFolder, $"{++_saves:00}-{Slug(slug)}.sav");
    }

    /// <summary>A file name's words: lower case, letters and digits, the rest dashes.</summary>
    public static string Slug(string text)
    {
        var slug = new StringBuilder();
        foreach (var c in text.ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c))
                slug.Append(c);
            else if (slug.Length > 0 && slug[^1] != '-')
                slug.Append('-');
        }
        return slug.ToString().Trim('-') is { Length: > 0 } s ? s[..Math.Min(s.Length, 48)].TrimEnd('-') : "milestone";
    }

    /// <summary>A milestone: a save written (the player in trek), the party's levels, and the member goal woken.</summary>
    private void Milestone(MilestoneKind kind, string what)
    {
        _memberResting = false;
        _hopeless.Clear();
        string? path = null;
        if (Options.WriteSaves && Host.End == HostEnd.None && Host.PlayerHasControl && Host.Session.NotePlace())
        {
            path = NextSavePath($"{kind}-{what}");
            SaveFile.Write(path, Save());
        }
        var party = Game.Party.Members.Select(m => new MemberLevel(m.Entity.ToString(), m.Name, m.Level, m.SpendableExp)).ToList();
        var milestone = new Milestone(Report.Milestones.Count + 1, kind, what, _step, Host.Clock.Ticks, Spot.Of(Here()), path, party);
        Report.Milestones.Add(milestone);
        Progress?.Invoke($"     milestone {milestone}");
    }

    private void Entry(EntryKind kind, PlayerAction? action, string expected, string happened, Place? where = null, bool fromStep = true) =>
        Report.Entries.Add(new ReportEntry(kind, fromStep ? _step : 0, action?.Describe(), expected, happened, Host.Clock.Ticks,
            Spot.Of(where ?? Here()), fromStep ? SaveBefore() : null));

    private void Summarise(bool reached, string? why)
    {
        var battles = Host.BattlesFought;
        Report.Summary = new RunSummary(
            Goal.Describe(),
            reached,
            reached ? null : why ?? "the run stopped",
            _step,
            Host.Clock.Ticks - _startTicks,
            _wall.Elapsed.TotalSeconds,
            battles.Count,
            battles.Count(b => b.LostFirst),
            battles.Count(b => b.Stalemate),
            battles.Where(b => b.Outcome != Plugins.Records.BattleOutcome.Lost && !b.Undone).Sum(b => b.Deaths.Count),
            Trainings,
            Report.Entries.GroupBy(e => e.Kind.ToString()).OrderBy(g => g.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count()))
        {
            Camps = Resting.Camps,
            DiedFirst = battles.Count(b => b.DiedFirst),
            OutOfWallTime = !reached && _outOfWallTime,
        };
    }
}
