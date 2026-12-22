using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HBHT.Core;
using HBHT.Core.Combat;
using HBHT.Core.Controls;
using HBHT.Core.Headless;
using HBHT.Core.Recording;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// The camera recordings (docs/systems/cameras.md): a session recorded as it's played, here by the headless host, plays again from its tape
/// to the bit, and the camera log reads what the camera does.
/// </summary>
public sealed class SessionTapeTests(Na10Import fixture, ITestOutputHelper output)
{
    private Na10Import.Loaded Data => fixture.Data;

    /// <summary>
    /// Walks round in the camera's frame, the stick's way turning slowly, with now and then a turn of the camera by the second stick, sneaking,
    /// or the stick let go: the things a player does to a camera.
    /// </summary>
    private sealed class Wander : IInputPolicy
    {
        private int _tick;

        public TickInput Next(HeadlessHost host)
        {
            var t = _tick++;
            var phase = t / 240 % 4;
            if (phase == 3 && t % 240 > 180)
                return TickInput.None;
            var angle = t / 90f;
            var stick = new Vector2(MathF.Sin(angle), MathF.Cos(angle)) * (phase == 1 ? 0.5f : 1);
            var orbit = phase == 2 && t % 240 < 60;
            return new TickInput(new PlayerInput(stick, Sneak: phase == 1 && t % 240 > 200, Orbit: orbit,
                OrbitStick: orbit ? new Vector2(0.7f, -0.1f) : default, Free: orbit), []);
        }
    }

    [Fact]
    public void ANewGamePlayedUnderEnhancedAndRecordedPlaysAgainFromItsTapeToTheBit()
    {
        var root = Path.Combine(Path.GetTempPath(), "hbht-tape-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var recording = SessionRecording.Start(root);
            var playing = SessionSettings.From(new Settings());
            Assert.Equal(Core.Cameras.CameraStyle.Enhanced, playing.TrekCamera);
            var host = HeadlessHost.NewGame(Data.Set, HeadlessOptions.Default with { Settings = playing }, recording);
            Assert.Equal(HostRun.Done, host.RunUntilControl(10_000));
            host.Input = new Wander();
            Assert.Equal(HostRun.OutOfTicks, host.RunUntil(_ => false, 3_000));
            recording.Note(host.Session, "bad", "a note for the replay", null);
            host.RunUntil(_ => false, 60);
            recording.Dispose();

            var tape = Assert.Single(SessionTape.Segments(recording.Folder));
            using var log = new StringWriter();
            var result = TapeReplay.Run(Data.Set, tape, log, logEvery: 60);
            output.WriteLine(result.ToString());
            Assert.True(result.Matched, result.ToString());
            Assert.Empty(result.Problems);
            Assert.Equal(result.OnTape, result.Played);
            Assert.Equal(host.Clock.Ticks, result.Played);

            // The log has a line a second, the note among them, each a JSON object of what the camera did.
            var lines = log.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
            Assert.Contains(lines, l => l.Contains("a note for the replay"));
            var trek = lines.Select(l => JsonDocument.Parse(l).RootElement).Where(e => e.TryGetProperty("trek", out _)).ToList();
            Assert.NotEmpty(trek);
            var last = trek[^1];
            output.WriteLine(last.ToString());
            Assert.Equal("trek", last.GetProperty("cam").GetProperty("source").GetString());
            Assert.True(last.GetProperty("trek").TryGetProperty("enhanced", out _));
            Assert.Equal(8, last.GetProperty("cam").GetProperty("walls").GetProperty("room").GetArrayLength());

            // The live log the recording wrote as it played, ten lines a second.
            var live = File.ReadAllLines(SessionTape.File(recording.Folder, 1, SessionTape.LogSuffix));
            Assert.InRange(live.Length, host.Clock.Ticks / SessionRecording.LogEvery, host.Clock.Ticks / SessionRecording.LogEvery + 3);
            Assert.Single(File.ReadAllLines(Path.Combine(recording.Folder, SessionRecording.NotesFile)));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// Plays the party's turns as a player does, by the stick and presses alone, which go on the tape: each turn he walks forward and a
    /// little aside for 40 ticks (if he <paramref name="walks"/>), lets go, then attacks whoever A picks, skipping a turn whose attack is
    /// refused; and now and then A hurries an AI's walk. Before each tick it sets the drawing's two budgets
    /// (<see cref="BattleDrawing.Budget"/>, <see cref="BattleComposer.SearchBudget"/>) to nothing, a little, the game's own or no
    /// limit, by the tick, as <paramref name="jitter"/> says: a machine whose speed changes from tick to tick, so the clock cuts the
    /// work short at places no replay could guess. No limit on some ticks keeps the battle well ahead whatever the machine's load, so
    /// there are actions settled for the composer to search starts for.
    /// </summary>
    private sealed class Fighter(bool walks, bool jitter) : IBattlePolicy
    {
        private Combatant? _turn;
        private bool _refused;
        private int _ticks;

        public PlayerInput Tick(HeadlessHost host, Battle battle)
        {
            var still = new PlayerInput(Vector2.Zero);
            var drawing = host.Session.Drawing!;
            if (jitter)
            {
                var roll = (uint)host.Clock.Ticks * 2654435761u >> 24;
                drawing.Budget = (roll % 7) switch { < 2 => TimeSpan.Zero, < 4 => TimeSpan.FromMicroseconds(40), < 5 => TimeSpan.FromMilliseconds(3), _ => null };
                drawing.Composer.SearchBudget = (roll / 7 % 5) switch { < 4 => TimeSpan.Zero, _ => TimeSpan.FromMilliseconds(2) };
            }
            if (battle.Over || battle.Fade.Fading)
                return still;
            if (!drawing.TakesPresses || !battle.WaitsOnPlayer)
            {
                if (drawing.Walking && host.Clock.Ticks % 97 == 0)
                    host.Press(MenuAction.Accept);
                return still;
            }
            if (_turn != battle.Current)
                (_turn, _refused, _ticks) = (battle.Current, false, 0);
            switch (battle.State)
            {
                case CombatState.Turn when walks && _ticks < 42:
                    return ++_ticks <= 40 ? new PlayerInput(new Vector2(0.3f, 1)) : still;
                case CombatState.Turn when _refused || host.Press(MenuAction.Accept) != PressOutcome.Taken:
                    host.Press(MenuAction.TabPrevious);
                    break;
                case CombatState.TargetAttack or CombatState.TargetThrown when host.Press(MenuAction.Accept) != PressOutcome.Taken:
                    host.Press(MenuAction.Back);
                    _refused = true;
                    break;
            }
            return still;
        }
    }

    /// <summary>The four Chaos Scouts of Overworld O17 (object 4), fought where the player stands, as trek fights an encounter used there.</summary>
    private BattleSetup Scouts(HeadlessHost host)
    {
        var (objectId, _, party) = Data.Of<PartyObject>().Single(p => p.Id == RecordId.Parse("aidyn:mapobject/0/O17/4"));
        var (place, terrain) = host.Session.Trek.Here();
        return BattleSetup.WithParty(BattleSource.Encounter, objectId, party, place, terrain, ambush: false);
    }

    /// <summary>What a tick drew of a battle: the camera, and every body where and how it's drawn, to the bit.</summary>
    private static string Drawn(HeadlessHost host)
    {
        if (host.Session.Drawing is not { } drawing)
            return "-";
        var f = drawing.Frame;
        var s = new StringBuilder();
        s.Append(CultureInfo.InvariantCulture, $"{f.Tick} {f.State} {f.Current?.Slot} {Bits(f.Camera.Position)} {Bits(f.Camera.Aim)}");
        foreach (var b in f.Bodies)
            s.Append(CultureInfo.InvariantCulture, $" [{b.Combatant.Slot} {Bits(b.Centre)} a{b.Alpha} s{b.ActorState} c{b.ActorClock}]");
        foreach (var n in f.Numbers)
            s.Append(CultureInfo.InvariantCulture, $" [{n.Number.Slot} {n.Number.Amount} {n.Ticks}]");
        return s.ToString();

        static string Bits(Vector3 v) => $"{BitConverter.SingleToInt32Bits(v.X):x8}{BitConverter.SingleToInt32Bits(v.Y):x8}{BitConverter.SingleToInt32Bits(v.Z):x8}";
    }

    /// <summary>
    /// A recording of the party before Rooughah (story save C) fighting the Chaos Scouts under Combat Turns: Start Early, played by
    /// <see cref="Fighter"/> till the battle is over and trek has the player again: its tape, the ticks after which each battle was cued
    /// (by the test, as the runtime's <c>--battle</c> cues one, so the replay's <c>visit</c> cues it there too), and what each tick drew.
    /// With <paramref name="cutsWanted"/>, the Scouts are fought again, a second of trek between, till the composer's searches and the
    /// running ahead have each been cut short that many times, within <see cref="MostBattles"/> battles, failing past it. Whether a
    /// search is cut short hangs on how often actions' starts collide, which hangs on how the fight plays out: one fight's coverage went
    /// from 14 cut searches to 1 with a camera change that touched nothing here (the director's pacing moves the schedule). So the
    /// scenario plays on until it has the coverage, by construction rather than by the length of one fight.
    /// </summary>
    /// <param name="atOnce">Whether the camera's plans are searched at once, not on the worker (<see cref="CameraTuning.PlannerThread"/> 2), so
    /// the tape keeps no landings of the worker's: for a replay under another camera, whose plans begin on other ticks than the tape's,
    /// which a replay reports as a problem where the tape has landings to keep to, and whether it has hangs on this machine's clock.</param>
    private (string Tape, List<long> Cues, List<string> Drew, long Ticks) RecordBattle(SessionRecording recording, bool walks, bool jitter, int cutsWanted = 0,
        bool atOnce = false, BattleAi ai = BattleAi.Original)
    {
        var playing = SessionSettings.From(new Settings { CombatTurns = CombatTurns.StartEarly, BattleAi = ai });
        if (atOnce)
            playing = playing with { CameraTuning = CameraTuning.Default with { PlannerThread = 2 } };
        var host = HeadlessHost.From(StorySaves.Game(Data.Set, 'C'), HeadlessOptions.Default with { Settings = playing }, opening: false,
            recording: recording);
        host.Battles = new Fighter(walks, jitter);
        Assert.Equal(HostRun.Done, host.RunUntilControl(10_000));
        // A second of trek first, so the cue falls after a tick on the tape.
        Assert.Equal(HostRun.OutOfTicks, host.RunUntil(_ => false, 60));
        var cues = new List<long> { recording.Tick - 1 };
        host.Session.CueBattle(Scouts(host));
        var drew = Enumerable.Repeat("-", (int)recording.Tick).ToList();
        var (searches, aheads, trek) = (0, 0, -1);
        for (var i = 0; i < 60_000 * MostBattles && host.End == HostEnd.None; i++)
        {
            if (trek < 0 && host.BattlesFought is [.., { Ended: not null }] && host.PlayerHasControl)
            {
                if (searches >= cutsWanted && aheads >= cutsWanted)
                    break;
                Assert.True(host.BattlesFought.Count < MostBattles,
                    $"{host.BattlesFought.Count} battles cut the composer's searches short {searches} times and the running ahead {aheads}, short of {cutsWanted}");
                trek = 60;
            }
            if (trek == 0)
            {
                cues.Add(recording.Tick - 1);
                host.Session.CueBattle(Scouts(host));
                trek = -1;
            }
            else if (trek > 0)
            {
                trek--;
            }
            if (host.Step() is null)
                break;
            if (host.Session.BattleBudgets is { } spent)
                (searches, aheads) = (searches + (spent.Search > 0 ? 1 : 0), aheads + (spent.Ahead > 0 ? 1 : 0));
            drew.Add(Drawn(host));
        }
        Assert.Equal(cues.Count, host.BattlesFought.Count);
        foreach (var fought in host.BattlesFought)
        {
            output.WriteLine($"{fought}; {host.Clock.Ticks} ticks, ended {host.End}");
            Assert.NotNull(fought.Ended);
        }
        recording.Dispose();
        return (Assert.Single(SessionTape.Segments(recording.Folder)), cues, drew, host.Clock.Ticks);
    }

    private const int MostBattles = 4;

    [Fact]
    public void ABattleByTheEnhancedAiPlaysAgainFromItsTapeToTheBit()
    {
        var root = Path.Combine(Path.GetTempPath(), "hbht-tape-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var recording = SessionRecording.Start(root);
            var (tape, cues, drew, _) = RecordBattle(recording, walks: true, jitter: true, ai: BattleAi.Enhanced);

            // The tape says whose rules the AI played by.
            var modes = new HashSet<BattleAi>();
            var again = new List<string>();
            var result = TapeReplay.Run(Data.Set, tape, visit: (host, tick) =>
            {
                again.Add(Drawn(host));
                if (host.Session.Battle is { } battle)
                    modes.Add(battle.AiMode);
                if (cues.Contains(tick.Tick))
                    host.Session.CueBattle(Scouts(host));
            });
            Assert.True(result.Matched, result.ToString());
            Assert.Equal([BattleAi.Enhanced], modes);
            Assert.Equal(drew, again);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ABattleUnderStartEarlyRecordedPlaysAgainFromItsTapeToTheBit()
    {
        var root = Path.Combine(Path.GetTempPath(), "hbht-tape-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var recording = SessionRecording.Start(root);
            var (tape, cues, drew, ticks) = RecordBattle(recording, walks: true, jitter: true, cutsWanted: 5);

            // The clock cut both kinds of work short as it was played, many times and at different places: running the battle ahead, and
            // the composer's searches. RecordBattle fights on till each has been cut short five times (see there for why).
            var battle = SessionTape.Read(tape).Ticks.Where(t => t.Battle is not null).Select(t => t.Battle!.Value).ToList();
            output.WriteLine($"{battle.Count} ticks of battle; run ahead cut short on {battle.Count(b => b.Ahead > 0)} "
                + $"(at {string.Join(",", battle.Where(b => b.Ahead > 0).Select(b => b.Ahead).Distinct().Order().Take(12))}…), "
                + $"searches on {battle.Count(b => b.Search > 0)} (at {string.Join(",", battle.Where(b => b.Search > 0).Select(b => b.Search).Distinct().Order().Take(12))}…)");
            Assert.True(battle.Count > 600, "the battle is too short to say much");
            Assert.True(battle.Count(b => b.Ahead > 0) >= 5, "running ahead was hardly cut short");
            Assert.True(battle.Count(b => b.Search > 0) >= 5, "the composer's searches were hardly cut short");

            // Played again, with the budgets as the tape has them in place of the clock: the camera, the battle's rules and schedule and
            // every body drawn, each tick, to the bit.
            var again = new List<string>();
            var result = TapeReplay.Run(Data.Set, tape, visit: (host, tick) =>
            {
                again.Add(Drawn(host));
                if (cues.Contains(tick.Tick))
                    host.Session.CueBattle(Scouts(host));
            });
            output.WriteLine(result.ToString());
            Assert.True(result.Matched, result.ToString());
            Assert.Empty(result.Problems);
            Assert.Equal((ticks, ticks), (result.OnTape, result.Played));
            Assert.Equal(battle.Count, result.BattleTicks);
            Assert.Equal(drew.Count, again.Count);
            for (var i = 0; i < drew.Count; i++)
                Assert.True(drew[i] == again[i], $"tick {i} drew\n{again[i]}\nwhere it drew as played\n{drew[i]}");

            // The same tape as one from before the budgets were kept (format 1, no battle's ticks): the replay goes by this machine's
            // clock, and says so at the battle's first tick the clock decided.
            var old = Path.Combine(root, "old");
            Directory.CreateDirectory(old);
            File.Copy(SessionTape.File(recording.Folder, 1, SessionTape.StartSuffix), SessionTape.File(old, 1, SessionTape.StartSuffix));
            using (var from = new StreamReader(new GZipStream(File.OpenRead(tape), CompressionMode.Decompress)))
            using (var to = new StreamWriter(new GZipStream(File.Create(SessionTape.File(old, 1, SessionTape.TapeSuffix)), CompressionLevel.Fastest)))
            {
                var header = true;
                while (from.ReadLine() is { } line)
                {
                    to.Write(header ? line.Replace($"\"format\":{TapeHeader.CurrentFormat}", "\"format\":1") : Regex.Replace(line, ",\"b\":\\[[^\\]]*\\]", ""));
                    to.Write('\n');
                    header = false;
                }
            }
            var (oldHeader, oldTicks) = SessionTape.Read(SessionTape.File(old, 1, SessionTape.TapeSuffix));
            Assert.Equal(1, oldHeader.Format);
            Assert.DoesNotContain(oldTicks, t => t.Battle is not null);
            var parted = TapeReplay.Run(Data.Set, SessionTape.File(old, 1, SessionTape.TapeSuffix), visit: (host, tick) =>
            {
                if (cues.Contains(tick.Tick))
                    host.Session.CueBattle(Scouts(host));
            });
            output.WriteLine(parted.ToString());
            // It says so whether or not the clock happens to cut the work where the tape's did: on a quiet machine the replay can match
            // throughout, so parting isn't asserted, only that it parts no earlier than the battle if it does.
            Assert.Contains(parted.Problems, p => p.Contains("by this machine's clock") && p.Contains("format 1"));
            Assert.True(parted.PartedAt is null || parted.PartedAt > cues[0]);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ABattleRecordedKeepsItsRulesAndScheduleUnderAnotherCameraWhereTheStickIsNotUsed()
    {
        var root = Path.Combine(Path.GetTempPath(), "hbht-tape-" + Guid.NewGuid().ToString("N"));
        try
        {
            // The party attacks and never walks, so nothing of its turns is read against the camera.
            using var recording = SessionRecording.Start(root);
            var (tape, cues, _, ticks) = RecordBattle(recording, walks: false, jitter: true, atOnce: true);

            // The same path under openings higher and farther back: numbers the composer's shot question
            // doesn't ask (BeatShots), so the battle and when each action is drawn are the tape's, and only the camera differs.
            var result = TapeReplay.Run(Data.Set, tape, samePath: true,
                retune: s => s with { CameraTuning = (s.CameraTuning ?? CameraTuning.Default) with { PlannerOpenPitch = 24, PlannerOpenDistance = 10 } },
                visit: (host, tick) =>
                {
                    if (cues.Contains(tick.Tick))
                        host.Session.CueBattle(Scouts(host));
                });
            output.WriteLine(result.ToString());
            Assert.Equal((ticks, ticks), (result.OnTape, result.Played));
            Assert.True(result.BattleTicks > 600);
            Assert.Null(result.BattlePartedAt);
            Assert.Empty(result.Problems);
            Assert.Equal(0, result.PlayerOff);
            // The camera did differ: the numbers changed are ones it goes by.
            Assert.NotNull(result.PartedAt);
            Assert.True(result.TicksOff > 100, $"the camera differed on only {result.TicksOff} ticks");
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ABattleRecordedWithItsWalksKeepsItsRulesAndScheduleUnderAnotherCamera()
    {
        var root = Path.Combine(Path.GetTempPath(), "hbht-tape-" + Guid.NewGuid().ToString("N"));
        try
        {
            // The party walks each turn, so its stick is read against the camera: the tape keeps the look it read it against
            // (TapeBattle.Look), and a replay on its path reads the stick against that, not the camera it has now.
            using var recording = SessionRecording.Start(root);
            var (tape, cues, _, ticks) = RecordBattle(recording, walks: true, jitter: true, atOnce: true);

            // Openings higher and farther back.
            var result = TapeReplay.Run(Data.Set, tape, samePath: true,
                retune: s => s with
                {
                    CameraTuning = (s.CameraTuning ?? CameraTuning.Default) with { PlannerOpenPitch = 24, PlannerOpenDistance = 10 },
                },
                visit: (host, tick) =>
                {
                    if (cues.Contains(tick.Tick))
                        host.Session.CueBattle(Scouts(host));
                });
            output.WriteLine(result.ToString());
            Assert.Equal((ticks, ticks), (result.OnTape, result.Played));
            Assert.True(result.BattleTicks > 600);
            Assert.Null(result.BattlePartedAt);
            Assert.Empty(result.Problems);
            Assert.NotNull(result.PartedAt);
            Assert.True(result.TicksOff > 100, $"the camera differed on only {result.TicksOff} ticks");
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// The pause menu rolls up by the scroll actor's clock, which the runtime's view keeps and the replay has none of: the tape keeps what
    /// the session read, so a replay closes the menu on the tick it closed as played; a tape without it (older ones) closes it at once.
    /// </summary>
    [Fact]
    public void AMenuThatRollsUpByTheScrollsClockClosesOnTheSameTickWhenTheTapeKeepsIt()
    {
        var root = Path.Combine(Path.GetTempPath(), "hbht-tape-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var recording = SessionRecording.Start(root);
            var host = HeadlessHost.NewGame(Data.Set, HeadlessOptions.Default, recording);
            Assert.Equal(HostRun.Done, host.RunUntilControl(10_000));
            // A clock as the scroll actor's: from 1 in each phase, 53 frames long.
            var session = host.Session;
            var (phase, frame) = (PauseScrollPhase.Closed, 0);
            session.ScrollClock = () =>
            {
                if (session.Menu.Scroll.Phase != phase)
                    (phase, frame) = (session.Menu.Scroll.Phase, 0);
                return (Math.Min(++frame, 53), 53);
            };
            Assert.Equal(PressOutcome.MenuOpened, host.Press(MenuAction.Start));
            Assert.Equal(HostRun.Done, host.RunUntil(h => h.Session.Menu.Taking, 500));
            host.RunUntil(_ => false, 20);
            Assert.Equal(PressOutcome.Taken, host.Press(MenuAction.Back));
            Assert.Equal(HostRun.Done, host.RunUntil(h => !h.Session.Menu.IsOpen, 500));
            var closedAt = host.Clock.Ticks;
            host.RunUntil(_ => false, 30);
            recording.Dispose();

            var tape = Assert.Single(SessionTape.Segments(recording.Folder));
            var ticks = SessionTape.Read(tape).Ticks.ToList();
            var press = ticks.Last(t => t.Events.Any(e => e.Kind == TapeEventKind.Press && e.Text == "Back")).Tick;
            Assert.True(closedAt - press > 40, $"the menu rolled up in {closedAt - press} ticks");
            Assert.Contains(ticks, t => t.Scroll is { Length: 53 });

            var result = TapeReplay.Run(Data.Set, tape);
            output.WriteLine(result.ToString());
            Assert.True(result.Matched, result.ToString());
            Assert.Empty(result.Problems);

            // The same tape without the field closes the menu sooner, as every tape did before it was kept.
            var bare = Path.Combine(root, "bare");
            Directory.CreateDirectory(bare);
            foreach (var file in Directory.GetFiles(recording.Folder, "segment-01*"))
                if (!file.EndsWith(SessionTape.TapeSuffix, StringComparison.Ordinal))
                    File.Copy(file, Path.Combine(bare, Path.GetFileName(file)));
            string text;
            using (var read = new StreamReader(new GZipStream(File.OpenRead(tape), CompressionMode.Decompress)))
                text = ReadToEndLenient(read);
            using (var write = new GZipStream(File.Create(Path.Combine(bare, Path.GetFileName(tape))), CompressionLevel.Fastest))
                write.Write(Encoding.UTF8.GetBytes(Regex.Replace(text, @",""m"":\[[-0-9,]*\]", "")));
            var stripped = TapeReplay.Run(Data.Set, Assert.Single(SessionTape.Segments(bare)));
            output.WriteLine(stripped.ToString());
            Assert.NotNull(stripped.PartedAt);
            Assert.True(stripped.PartedAt < closedAt, "the menu, opening and closing by the default clock, takes no time");
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>A tape's gzip may end without its trailer: what could be read.</summary>
    private static string ReadToEndLenient(StreamReader reader)
    {
        var text = new StringBuilder();
        var buffer = new char[8192];
        try
        {
            int n;
            while ((n = reader.Read(buffer, 0, buffer.Length)) > 0)
                text.Append(buffer, 0, n);
        }
        catch (InvalidDataException)
        {
        }
        return text.ToString();
    }
}
