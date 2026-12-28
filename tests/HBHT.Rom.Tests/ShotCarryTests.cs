using System.Numerics;
using System.Text.Json.Nodes;
using HBHT.Core;
using HBHT.Core.Actors;
using HBHT.Core.Cinematics;
using HBHT.Core.Rng;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// Animations that carry whoever plays them in a composed shot (docs/systems/cinematics.md#carried-by-an-animation), over NA 1.0's import: a step back made for the town guard as an author's file would have it (<see cref="GuardStep"/>),
/// brought into a mod, given to his actor for a request of the mod's own, and used.
/// </summary>
public sealed class ShotCarryTests(Na10Import fixture) : IDisposable
{
    private const int Last = 397, Ticks = GuardStep.Ticks;
    private const float Back = GuardStep.Back;

    private static readonly RecordId Hut = Of("aidyn:chunk/6/E03"), Road = Of("aidyn:chunk/0/I08"), Guard = Of("aidyn:entity/0x0206"), Actor = Of("aidyn:actor/0x2A58"), Scene = Of("aidyn:scene/0x2A46"),
        StepBack = Of("carry:request/step_back"), Aside = Of("carry:request/aside"), Turning = Of("carry:request/turning"), Talk = Of("aidyn:request/4"), Alaron = Of("hbht:who/leader");

    private static readonly Vector3 Door = new(4.6f, 0, 7.5f), Table = new(4.4f, 0, 6.2f), Floor = new(4.4f, 0, 6.8f);

    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private static RecordId Of(string id) => RecordId.Parse(id);

    /// <summary>A mod with the step back in it, and a sideways one and one that turns, each brought in from a file and given to the guard for a request.</summary>
    private ModSession Session()
    {
        var s = ModSession.New(Path.GetDirectoryName(fixture.Data.Dir)!, new PluginManifest("carry", "Carry", "1.0.0", ["aidyn"]));
        Give(s, "Step back", StepBack);
        return s;
    }

    private IReadOnlyList<string> Give(ModSession s, string label, RecordId request, float across = 0, float turn = 0)
    {
        var file = new BlenderFile(AnimatedModel.Write(s.Plugins, Actor, r => s.Plugins.Get<RequestRecord>(r).Label)).Without();
        file.Animate(label, GuardStep.Channels(file, across, turn));
        Directory.CreateDirectory(_temp.Root);
        var path = Path.Combine(_temp.Root, $"{request.Key}.glb");
        File.WriteAllBytes(path, file.Save());
        var clip = Of($"carry:animation/{request.Key}");
        BringIn.Bring(s, path, clip);
        s.SetJson(request, $$"""{ "id": "{{request}}", "label": "{{label}}" }""");
        var actor = s.GetJson(Actor)!;
        var states = actor["states"]!.AsArray();
        states.Single(n => (string?)n!["index"]?.ToString() == "0")!["branches"]!.AsArray().Insert(0, new JsonObject { ["request"] = request.ToString(), ["chance"] = 100, ["interrupts"] = true, ["state"] = $"carry:{request.Key}" });
        states.Add((JsonNode)new JsonObject { ["index"] = $"carry:{request.Key}", ["animation"] = clip.ToString(), ["branches"] = new JsonArray(new JsonObject { ["chance"] = 100, ["state"] = 0 }) });
        s.SetJson(Actor, actor.ToJsonString());
        return ModClip.For(s.Plugins, clip)!.Notes;
    }

    private static ShotPlay Play(PluginSet set, ShotRecord shot) => new(set, new ShotStage(set, GameState.NewGame(set).Save(), shot), shot);

    private static ShotRecord Shot(RecordId place, params ShotMember[] cast) =>
        new(Of("carry:shot/try"), new ShotPlace(place), cast, new ShotCamera([new ShotCameraKey(0, new Vector3(2, 2, 2), AimAt: cast[0].Key)]));

    private static ShotMember Someone(IReadOnlyList<ShotPathKey> path, params ShotCue[] cues) => new("guard", path, Guard, Cues: cues);

    private static ShotActor Played(PluginSet set, IReadOnlyList<ShotPathKey> path, params ShotCue[] cues) => Play(set, Shot(Hut, Someone(path, cues))).Cast[0];

    private static ShotPathKey Key(int tick, Vector3 at, Vector3? facing = null, bool cut = false) => new(tick, at, facing, cut);

    private static ShotCastLane Lane(PluginSet set, ShotActor actor) => new ShotCast(set, Shot(Hut, actor.Member), 0, Last, ScriptCast.Of(GameState.NewGame(set))).Lanes[0];

    private static Vector3 Local(ShotActor actor, int tick) => actor.At(tick).Feet - Origin(actor);

    private static Vector3 Origin(ShotActor actor) => actor.PlaceOf(actor.Member.Path[0]) - actor.Member.Path[0].Position!.Value;

    private static float Apart(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length();

    private static void IsAt(Vector3 at, ShotActor actor, int tick, float within = 0.01f) => Assert.True(Apart(at, Local(actor, tick)) <= within, $"at {tick}: {Local(actor, tick)} for {at}");

    /// <summary>How far his step takes him as he goes about it, a tick after it began: his model's own, at his size.</summary>
    private static float SizeOf(PluginSet set) => set.Get<DbRecord>(Guard).Body!.Scale;

    // ---- From a file to a shot --------------------------------------------------------------------------------------------------

    /// <summary>
    /// The whole way: what's animated is offered in Do… by the name its author gave it, saying how far it goes, and takes him back facing as he did, over feet that stay where they're put down; and he stays there.
    /// </summary>
    [Fact]
    public void AStepBackIsBroughtInAndCarriesHim()
    {
        var s = Session();
        Assert.Empty(ModClip.For(s.Plugins, Of("carry:animation/step_back"))!.Notes);
        s.Create(Of("carry:cinematic/try"), name: "Try");
        var (_, id) = new CinematicEdits(s, Of("carry:cinematic/try")).NewShot(0, Hut, ShotOpening.Of(s.Plugins, Hut));
        var edits = new ShotEdits(s, id);
        var who = edits.Add(Guard, Floor, Vector2.UnitY);
        ShotRecord Now() => s.Plugins.Get<ShotRecord>(id);
        ShotCastLane Row() => new ShotCast(s.Plugins, Now(), 0, Last, ScriptCast.Of(GameState.NewGame(s.Plugins))).Of(who)!;

        var choice = ShotCues.Of(s.Catalog, Row())[0];
        Assert.Equal((StepBack, "Step back", ShotCueMode.Once, Ticks), (choice.Id, choice.Name, choice.Mode, choice.Length));
        Assert.Equal(-Back * SizeOf(s.Plugins), choice.Goes!.Value, 1e-3f);
        Assert.EndsWith("goes 0.54 back", ShotCues.Says(choice), StringComparison.Ordinal);
        edits.SetCue(who, 50, choice.Id, choice.Mode);
        Assert.Equal("", string.Join("\n", s.Plugins.ValidateHeld(unread: false).Problems.Where(p => p.Record.Namespace == "carry" && p.Record.Type != RecordTypes.Cinematic || p.Record == Actor)));

        var play = Play(s.Plugins, Now());
        var guard = play.Cast[0];
        var joints = SceneJoints.For(s.Plugins, Scene)!;
        var feet = GuardStep.Feet.Select(f => (f.Up, f.Down, On: new List<Vector3>())).ToList();
        var turned = MathF.Atan2(guard.At(1).Heading.X, guard.At(1).Heading.Y);
        var steps = guard.Motion!.Machine.Actor.StateFor(Requests.Number(StepBack));
        // A tick at a time, as his model's posed as it was last played to.
        for (var tick = 1; tick <= Last; tick++)
        {
            var pose = guard.At(tick);
            Assert.Equal(guard.At(1).Heading, pose.Heading);
            if (tick < 50 || pose.State != steps)
                continue;
            for (var i = 0; i < 2; i++)
            {
                var ankle = guard.Motion!.At(new HandPlace(GuardStep.Feet[i].Ankle, joints.All[GuardStep.Feet[i].Ankle].Pivot, Quaternion.Identity, Vector3.One))!.Value.Translation;
                var time = (pose.Clock - 1) / 60f;
                if (time <= feet[i].Up || time >= feet[i].Down)
                    feet[i].On.Add(pose.Feet + Vector3.Transform(ankle * guard.Scale, Quaternion.CreateFromAxisAngle(Vector3.UnitY, turned)));
            }
        }
        IsAt(Floor, guard, 50);
        for (var tick = 51; tick <= 50 + Ticks; tick++)
            Assert.True(Local(guard, tick).Z <= Local(guard, tick - 1).Z + 1e-5f);
        foreach (var tick in new[] { 50 + Ticks, 200, Last })
            IsAt(Floor - new Vector3(0, 0, Back * guard.Scale), guard, tick);
        // Each foot is down in two places, a step apart, and slides in neither.
        foreach (var (_, _, on) in feet)
        {
            var (before, after) = (on.Where(p => Apart(p, on[0]) < 0.2f).ToList(), on.Where(p => Apart(p, on[0]) >= 0.2f).ToList());
            Assert.True(before.Count > 5 && after.Count > 5);
            Assert.True(before.Max(p => Vector3.Distance(p, before[0])) < 0.01f && after.Max(p => Vector3.Distance(p, after[0])) < 0.01f, $"{before.Max(p => Vector3.Distance(p, before[0]))} {after.Max(p => Vector3.Distance(p, after[0]))}");
            Assert.Equal(Back * guard.Scale, Apart(before[0], after[0]), 0.01f);
        }
        var bar = Assert.Single(Row().Cues);
        Assert.Equal((50, ShotCueFault.None), (bar.Carry!.From, bar.Fault));
        Assert.InRange(bar.Carry.To, 50 + Ticks - 1, 50 + Ticks);
        Assert.Contains("It takes Him 0.54 back.", Row().Says(ShotCastPart.Cue, 50, "Him", _ => "Step back").Text, StringComparison.Ordinal);

        // Sent off after, he goes from where he is, and no sooner is he otherwise.
        var plan = ShotGo.PlanOf(play, who, 150, Door + play.Stage.Origin, ShotGoWay.SetOff, Last);
        edits.Go([plan]);
        var sent = Play(s.Plugins, Now()).Cast[0];
        for (var tick = 1; tick <= 150; tick++)
            Assert.True(Vector3.Distance(guard.At(tick).Feet, sent.At(tick).Feet) < 1e-4f);
        IsAt(Door, sent, plan.Mark);
        Assert.Equal(ShotPace.Own, plan.Walk!.Fit);
        Assert.Equal(Apart(Door, Local(guard, 150)), Assert.Single(Row().Walks).Length, 0.01f);
        // His mark at the playhead is where he stands, and moving it moves where he was first of all, so that he's carried there.
        var diagram = new ShotDiagram(Play(s.Plugins, Now()), new ShotKeys(Now(), 0, Last, _ => true));
        var marks = diagram.Of(who).Handles;
        Assert.Equal([1, 150, plan.Mark], marks.Select(m => m.Tick));
        Assert.True(Vector3.Distance(marks[1].At, sent.At(150).Feet) < 1e-4f);
        Assert.Single(diagram.CarriesOf(who));
        Assert.Equal([1, 150], new ShotCast(s.Plugins, Now(), 0, Last, ScriptCast.Of(GameState.NewGame(s.Plugins))).MovedWith(who, 150, []).Select(m => m.Tick).Append(150).Order());
        var move = new ShotCastMove(null, [marks[1], marks[0]], _ => true);
        move.Across(Vector3.UnitZ, 0, 0.2f);
        edits.Put(move.Puts(play.Stage.Origin));
        var path = Now().Cast[0].Path.OrderBy(k => k.Tick).ToList();
        Assert.Equal(path[0].Position, path[1].Position);
        IsAt(Local(sent, 150) + new Vector3(0, 0, 0.2f), Play(s.Plugins, Now()).Cast[0], 150);
        s.Undo();
        IsAt(Local(sent, 150), Play(s.Plugins, Now()).Cast[0], 150);

        // On the spot, and back.
        edits.SetCarries(who, 50, ShotCarries.Never);
        var still = Play(s.Plugins, Now()).Cast[0];
        Assert.All(Enumerable.Range(1, 149), t => IsAt(Floor, still, t, 1e-3f));
        Assert.Equal(guard.At(80).Clock, still.At(80).Clock);
        s.Undo();
        IsAt(Local(sent, 150), Play(s.Plugins, Now()).Cast[0], 150);
    }

    /// <summary>The guide's step back, given to the guard as docs/modding.md has it, is right, and is what he's offered.</summary>
    [Fact]
    public void TheGuidesStepBackIsRight()
    {
        var guide = File.ReadAllText(Path.Combine(TestRoms.RepoRoot(), "docs", "modding.md")).ReplaceLineEndings("\n");
        var from = guide.IndexOf("```json\n", guide.IndexOf("#### A step back", StringComparison.Ordinal), StringComparison.Ordinal) + "```json\n".Length;
        var mod = _temp.Add("mymod", ["aidyn"], ("step.json", guide[from..guide.IndexOf("```", from, StringComparison.Ordinal)]));
        var file = new BlenderFile(AnimatedModel.Write(fixture.Data.Set, Actor, _ => "")).Without();
        file.Animate("Step back", GuardStep.Channels(file));
        var folder = Path.Combine(mod, "assets", "mymod", "animation");
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "step_back.glb"), AnimationReader.Read(file.Save(), null, s => SceneJoints.For(fixture.Data.Set, s)).Clip);
        var set = PluginSet.Load([fixture.Data.Dir, mod]);
        Assert.Equal("", set.ValidateHeld(unread: false) is { IsClean: false } report ? report.Describe() : "");
        Assert.Equal("Step back", ShotCues.Of(PluginCatalog.Build(set), Lane(set, Played(set, [Key(1, Floor)])))[0].Name);
    }

    // ---- What becomes of the rest of what they do ------------------------------------------------------------------------------------

    /// <summary>What burns on someone goes along with a step that carries them, and stays by them after.</summary>
    [Fact]
    public void AnEffectOnThemIsCarried()
    {
        var set = Session().Plugins;
        var fire = new ShotEffect("fire", Of("aidyn:explosion/0"), 0, 600, ShotEffectPart.Fire, new Vector3(0, 0.5f, 0), "guard");
        var play = Play(set, Shot(Hut, Someone([Key(1, Floor, Vector3.UnitZ)], new ShotCue(50, StepBack))) with { Effects = [fire] });
        var step = Back * SizeOf(set);
        foreach (var (tick, back) in new[] { (40, 0f), (50 + Ticks, step), (300, step) })
        {
            play.Show(tick);
            var at = play.Stage.Origin + Floor + new Vector3(0, 0.5f, -back);
            var its = play.Particles.Effects[0].PlaceAt(tick).At;
            Assert.True(Vector2.Distance(new(at.X, at.Z), new(its.X, its.Z)) < 0.02f, $"{tick}: {its}, not {at}");
            Assert.InRange(play.Particles.Effects[0].Sprites.Min(s => Vector3.Distance(s.Position, its)), 0, 0.8f);
        }
    }

    [Fact]
    public void WhatFallsWhileTheyreCarried()
    {
        var set = Session().Plugins;
        var step = Back * SizeOf(set);
        var cue = new ShotCue(50, StepBack);

        // A key that turns them does, and they go the way they were.
        var turned = Played(set, [Key(1, Floor, Vector3.UnitZ), new ShotPathKey(69, Facing: Vector3.UnitZ), new ShotPathKey(70, Facing: Vector3.UnitX)], cue);
        Assert.True(Vector2.Distance(Vector2.UnitX, turned.At(90).Heading) < 1e-3f);
        IsAt(Floor - new Vector3(0, 0, step), turned, 200);

        // Setting off waits till it's over, facing as they did, and they're there by the same tick.
        var waits = Played(set, [Key(1, Floor, Vector3.UnitZ), Key(70, Floor), Key(260, Door)], cue);
        Assert.Equal(waits.At(50).Heading, waits.At(50 + Ticks - 1).Heading);
        IsAt(Floor - new Vector3(0, 0, step), waits, 50 + Ticks);
        IsAt(Door, waits, 260);
        var walk = Assert.Single(Lane(set, waits).Walks);
        Assert.InRange(walk.From, 50 + Ticks - 1, 50 + Ticks);
        Assert.Contains("before setting off", Lane(set, waits).Says(ShotCastPart.Cue, 50, "Him", _ => "").Text, StringComparison.Ordinal);

        // On the way somewhere, they stop where they've got to, are carried from there, and go on.
        var stops = Played(set, [Key(1, Door), Key(200, Floor)], cue);
        var walking = Played(set, [Key(1, Door), Key(200, Floor)]);
        for (var tick = 1; tick <= 50; tick++)
            Assert.Equal(walking.At(tick).Feet, stops.At(tick).Feet);
        Assert.Equal(stops.At(50).Heading, stops.At(100).Heading);
        IsAt(Local(stops, 50) - new Vector3(stops.At(50).Heading.X, 0, stops.At(50).Heading.Y) * step, stops, 50 + Ticks - 1, 0.02f);
        IsAt(Floor, stops, 200);
        Assert.Equal(2, Lane(set, stops).Walks.Count);
        Assert.Contains("stopping on the way", Lane(set, stops).Says(ShotCastPart.Cue, 50, "Him", _ => "").Text, StringComparison.Ordinal);

        // A mark that they were to be at meanwhile is let go by, and what's after it is gone to from where they are.
        var misses = Played(set, [Key(1, Door), Key(70, Floor), Key(160, Floor), Key(330, Table)], cue);
        Assert.True(Apart(Floor, Local(misses, 70)) > 0.1f);
        Assert.Equal(Local(misses, 130), Local(misses, 160));
        IsAt(Table, misses, 330);
        var lane = Lane(set, misses);
        Assert.Equal((50, ShotCueFault.Misses, 70), (lane.Mark(70)!.Missed, lane.Cue(50)!.Fault, lane.Cue(50)!.By));
        Assert.True(lane.Says(ShotCastPart.Mark, 70, "Him", _ => "").IsWrong);

        // One that has them there at once does, and they go on from there, the way they face there.
        var put = Played(set, [Key(1, Floor, Vector3.UnitZ), Key(75, Door, Vector3.UnitX, cut: true)], cue);
        IsAt(Door, put, 75);
        var left = step - Apart(Floor, Local(put, 74));
        IsAt(Door - new Vector3(left, 0, 0), put, 200, 0.03f);
        // And one that does so after has them there.
        IsAt(Door, Played(set, [Key(1, Floor, Vector3.UnitZ), Key(150, Door, cut: true)], cue), 150);
    }

    [Fact]
    public void WhatComesAfterACarry()
    {
        var set = Session().Plugins;
        var step = Back * SizeOf(set);
        IReadOnlyList<ShotPathKey> stands = [Key(1, Floor, Vector3.UnitZ)];

        // Cut short by another, they stay where they've got to.
        var whole = Played(set, stands, new ShotCue(50, StepBack));
        var brief = Played(set, stands, new ShotCue(50, StepBack), new ShotCue(80, Talk));
        Assert.Equal(whole.At(79).Feet, brief.At(200).Feet);
        Assert.InRange(Apart(Floor, Local(brief, 200)), 0.1f, step - 0.1f);
        Assert.Equal(ShotCueFault.Short, Lane(set, brief).Cue(50)!.Fault);

        // One after another, each from where the last left them; and over and over, the same, till another.
        var twice = Played(set, stands, new ShotCue(50, StepBack), new ShotCue(130, StepBack));
        IsAt(Floor - new Vector3(0, 0, 2 * step), twice, 220);
        var over = Played(set, stands, new ShotCue(50, StepBack, Mode: ShotCueMode.Repeated), new ShotCue(50 + 2 * Ticks + 10, RecordId.Parse("aidyn:request/0")));
        IsAt(Floor - new Vector3(0, 0, 2 * step), over, 390, 0.03f);

        // Held, they stay where and as it ends.
        var held = Played(set, stands, new ShotCue(50, StepBack, Mode: ShotCueMode.Held));
        IsAt(Floor - new Vector3(0, 0, step), held, 390);
        Assert.Equal((held.At(150).State, Ticks), (held.At(390).State, held.At(390).Clock));

        // Over and over till they've somewhere to go: they walk once they've done with the one they're at, and don't glide.
        var goes = Played(set, [Key(1, Floor, Vector3.UnitZ), Key(150, Floor), Key(390, Door)], new ShotCue(50, StepBack, Mode: ShotCueMode.Repeated));
        IsAt(Door, goes, 390);
        var walk = Assert.Single(Lane(set, goes).Walks);
        Assert.InRange(walk.From, 150, 150 + Ticks);
        Assert.NotEqual(goes.At(100).State, goes.At(walk.From + 30).State);
        Assert.Equal(ShotCueFault.None, Lane(set, goes).Cue(50)!.Fault);
    }

    /// <summary>Whatever they do and whenever, any tick gone straight to is what playing to it shows.</summary>
    [Fact]
    public void AnyTickIsWhatPlayingToItShows()
    {
        var set = Session().Plugins;
        var random = new Random(11);
        for (var i = 0; i < 25; i++)
        {
            var (path, cues) = AtRandom(random);
            var played = Played(set, path, cues);
            var ticks = Enumerable.Range(0, Last).Select(played.At).ToList();
            var to = Played(set, path, cues);
            // Asking where they go plays them no other way.
            if (i % 2 == 0)
                _ = (to.Walks, to.Carries(Last), to.Ways(Last), to.FreeAt(60));
            foreach (var tick in random.GetItems(Enumerable.Range(0, Last).ToArray(), 30))
                Assert.Equal(ticks[tick], to.At(tick));
            // Nobody's anywhere all at once but by a cut.
            var walks = played.Walks;
            for (var t = 1; t < Last; t++)
                Assert.True(walks.Any(w => w.From < t && t <= w.To && w.Pace > 6) || path.Any(k => k.Cut && k.Tick == t) || Apart(ticks[t].Feet, ticks[t - 1].Feet) < 0.25f, $"{i} at {t}: {ticks[t - 1].Feet} to {ticks[t].Feet}: {string.Join(" ", path)} {string.Join<ShotCue>(" ", cues)}");
        }
    }

    private static (IReadOnlyList<ShotPathKey> Path, ShotCue[] Cues) AtRandom(Random random)
    {
        var ticks = random.GetItems(Enumerable.Range(2, 380).ToArray(), 5).Distinct().Order().ToList();
        var places = new[] { Door, Table, Floor, Floor };
        List<ShotPathKey> path = [Key(1, Floor, Vector3.UnitZ), .. ticks.Select(t => random.Next(5) == 0 ? new ShotPathKey(t, Facing: Vector3.UnitX) : Key(t, places[random.Next(4)], cut: random.Next(6) == 0))];
        return (path, [.. random.GetItems(Enumerable.Range(1, 380).ToArray(), 3).Distinct().Order().Select(t => new ShotCue(t, random.Next(4) == 0 ? Talk : StepBack, Mode: (ShotCueMode)random.Next(3)))]);
    }

    /// <summary>Wherever and whenever he's sent about his steps, each plan does what it says, and leaves what's before it be.</summary>
    [Fact]
    public void EachPlanDoesWhatItSays()
    {
        var s = Session();
        s.Create(Of("carry:cinematic/try"), name: "Try");
        var (_, id) = new CinematicEdits(s, Of("carry:cinematic/try")).NewShot(0, Hut, ShotOpening.Of(s.Plugins, Hut));
        var edits = new ShotEdits(s, id);
        var random = new Random(5);
        var who = edits.Add(Guard, Floor, Vector2.UnitY);
        foreach (var tick in new[] { 40, 160, 270 })
            edits.SetCue(who, tick, StepBack, ShotCueMode.Once);
        for (var i = 0; i < 60; i++)
        {
            var play = Play(s.Plugins, s.Plugins.Get<ShotRecord>(id));
            var (tick, to, way) = (random.Next(2, Last), new Vector3(3.6f + random.NextSingle() * 1.6f, 0, 5.8f + random.NextSingle() * 2), (ShotGoWay)random.Next(3));
            var plan = ShotGo.PlanOf(play, who, tick, to + play.Stage.Origin, way, Last);
            var says = $"{i}: {way} at {tick}: {plan.Says("He")}";
            if (!plan.IsChange)
                continue;
            edits.Go([plan]);
            var now = Play(s.Plugins, s.Plugins.Get<ShotRecord>(id));
            var (was, his) = (play.Cast[0], now.Cast[0]);
            // Something he does later may have carried him off as he was to be there, which his mark says.
            var lane = new ShotCast(s.Plugins, now.Shot, 0, 2000, ScriptCast.Of(GameState.NewGame(s.Plugins))).Of(who)!;
            if (lane.Mark(plan.Mark)!.Missed is null)
                Assert.True(Apart(his.At(plan.Mark).Feet - now.Stage.Origin, to) < 0.01f, says);
            else
                Assert.True(way == ShotGoWay.SetOff, says);
            // As near as he'd have been: a mark that he went on from without a rest may be one he stops at now, and he eases up to it. One that was there on the tick is another now, and so's the way to it.
            if (way == ShotGoWay.ThereBy || plan.IsStart || play.Shot.Cast[0].Path.Any(k => k.Tick == tick))
                continue;
            for (var t = 1; t < tick; t++)
                Assert.True(Apart(his.At(t).Feet, was.At(t).Feet) < 0.3f, $"{says} before it, at {t}: {his.At(t).Feet} for {was.At(t).Feet}, by {string.Join(" ", plan.Keys)} into {string.Join(" ", play.Shot.Cast[0].Path)}");
        }
    }

    // ---- How far, and over what --------------------------------------------------------------------------------------------------------

    [Fact]
    public void ItGoesAsFarAsTheirSizeAndOverTheLieOfTheLand()
    {
        var set = Session().Plugins;
        var step = Back * SizeOf(set);
        var large = Play(set, Shot(Hut, Someone([Key(1, Floor, Vector3.UnitZ)], new ShotCue(50, StepBack)) with { Scale = 1.5f })).Cast[0];
        IsAt(Floor - new Vector3(0, 0, 1.5f * step), large, 200);

        // Down the bank by the road, step after step.
        var play = Play(set, Shot(Road, Someone([Key(1, new Vector3(36, -19.4f, 63), Vector3.UnitX)], new ShotCue(30, StepBack, Mode: ShotCueMode.Repeated))));
        var guard = play.Cast[0];
        var heights = Enumerable.Range(1, Last).Select(t => guard.At(t).Feet).ToList();
        Assert.True(heights.Max(f => f.Y) - heights.Min(f => f.Y) > 0.3f, "It's level there");
        Assert.All(heights, f => Assert.InRange(f.Y - play.Stage.GroundAt(f)!.Value, -0.03f, 0.03f));
        Assert.True(Apart(heights[0], heights[^1]) > 4 * step);

        // In the air they're carried off their way, and are back on it by the next place they go to. They face as they did.
        var flies = Play(set, Shot(Hut, Someone([Key(1, Floor with { Y = 1 }), Key(150, Floor with { Y = 1 }), Key(300, Door with { Y = 2 })], new ShotCue(50, StepBack)) with { Flies = true })).Cast[0];
        var way = Vector2.Normalize(new Vector2(Door.X - Floor.X, Door.Z - Floor.Z));
        var off = flies.At(140).Feet - flies.At(1).Feet;
        Assert.True(Vector2.Distance(new Vector2(off.X, off.Z), -flies.At(50).Heading * step) < 1e-3f && off.Y == 0, $"{off} {way}");
        Assert.True(Vector3.Distance(flies.At(300).Feet - flies.At(1).Feet, Door - Floor + Vector3.UnitY) < 1e-3f);
        Assert.Equal(flies.At(1).Heading, flies.At(90).Heading);
    }

    /// <summary>
    /// What an animation is by itself: one that ends where it began, as every talk and nearly every gesture and blow of the game's does, is played on the spot, a walk too, and a fall that goes somewhere takes them there. A cue can
    /// say otherwise.
    /// </summary>
    [Fact]
    public void WhatGoesNowhereCarriesNobody()
    {
        var set = fixture.Data.Set;
        ShotActor Of_(RecordId who, params ShotCue[] cues) => Play(set, Shot(Hut, new ShotMember("one", [Key(1, Floor, Vector3.UnitZ)], who, Cues: cues))).Cast[0];
        var count = 0;
        foreach (var request in new[] { 2, 4, 5, 6, 7, 8, 10, 11, 12, 13, 15, 19, 20, 25 })
        {
            var actor = Of_(Alaron, new ShotCue(20, Requests.Id(request)));
            if (actor.LengthOf(actor.Member.Cues![0]) is null)
                continue;
            count++;
            Assert.Null(actor.GoesBy(actor.Member.Cues[0]));
            Assert.All(Enumerable.Range(1, 300), t => IsAt(Floor, actor, t, 1e-3f));
        }
        Assert.True(count > 10);
        // Nobody drifts by talking or gesturing, whoever it is.
        foreach (var entity in set.All<DbRecord>(RecordTypes.Entity).Where(e => e.Body is not null).DistinctBy(e => e.Body!.Actor))
            Assert.All(new[] { 0, 4, 5, 6, 10, 19, 20, 21 }, r => Assert.Null(new ShotActor(set, new ShotMember("one", [Key(1, Floor)], entity.Id), ScriptCast.Of(GameState.NewGame(set)), _ => null, default, 1).GoesBy(new ShotCue(0, Requests.Id(r)))));

        // Struck, he goes back and comes again if he's to be carried all the way through.
        var struck = Of_(Alaron, new ShotCue(20, Requests.Id(7), Carries: ShotCarries.Always));
        Assert.True(Enumerable.Range(20, 200).Max(t => Apart(Floor, Local(struck, t))) > 0.4f);
        IsAt(Floor, struck, 300, 0.02f);
        // A death takes him where his body falls, as in a battle.
        var falls = Of_(Alaron, new ShotCue(20, Requests.Id(9), Mode: ShotCueMode.Held));
        Assert.InRange(Floor.Z - Local(falls, 390).Z, 0.6f, 1.1f);
    }

    /// <summary>
    /// What a stagger to the side and one that turns come to, as they're brought in: only going ahead and back is the root's, so what's to the side is only how he's drawn, and he's back over where he stands once it's over; and he
    /// turns only as he's drawn.
    /// </summary>
    [Fact]
    public void OnlyAheadAndBackIsCarried()
    {
        var s = Session();
        Give(s, "Aside", Aside, across: 0.5f);
        Give(s, "Turning", Turning, turn: 1);
        var step = Back * SizeOf(s.Plugins);
        foreach (var request in new[] { Aside, Turning })
        {
            var guard = Played(s.Plugins, [Key(1, Floor, Vector3.UnitZ)], new ShotCue(50, request));
            IsAt(Floor - new Vector3(0, 0, step), guard, 200);
            Assert.Equal(guard.At(1).Heading, guard.At(200).Heading);
        }
        // The hips have what went to the side.
        var motion = ActorMotion.AsDrawn(s.Plugins, s.Plugins.Get<ActorRecord>(Actor), new Lcg(1))!;
        var hips = new HandPlace(3, SceneJoints.For(s.Plugins, Scene)!.All[3].Pivot, Quaternion.Identity, Vector3.One);
        motion.Enter(motion.Machine.Actor.StateFor(Requests.Number(Aside))!.Value);
        var from = motion.At(hips)!.Value.Translation.X;
        while (motion.Frame < motion.StateLength)
            motion.TickMotion(0);
        Assert.Equal(0.5f, motion.At(hips)!.Value.Translation.X - from, 0.01f);
    }
}
