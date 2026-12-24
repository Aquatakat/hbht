using System.Text.Json.Nodes;
using HBHT.Core.Cinematics;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>Shots that dissolve into each other (docs/systems/cinematics.md#dissolves): when each is seen and how much of it, with the captions, fades and music over them, and what's done to them on the timeline.</summary>
public sealed class CinematicDissolveTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    private static readonly RecordId Film = RecordId.Parse("aidyn:cinematic/0"), Tune = RecordId.Hex(RecordTypes.Sequence, 1), Other = RecordId.Hex(RecordTypes.Sequence, 2);

    // Shots of 97, 197, 97 and 47 pictures.
    private const string Records = """
        [
          { "id": "aidyn:flag/1", "label": "one" },
          { "id": "aidyn:cinematic/0", "name": "Film", "done": "aidyn:flag/1", "shots": [
            { "scene": "aidyn:scene/0x0001", "animation": "aidyn:animation/0x0002", "length": 100, "near": 0.1, "far": 30 },
            { "scene": "aidyn:scene/0x0003", "animation": "aidyn:animation/0x0004", "length": 200, "near": 0.1, "far": 30, "dissolve": 40, "captions": [ { "start": 20, "end": 60, "text": "Second." } ] },
            { "scene": "aidyn:scene/0x0005", "animation": "aidyn:animation/0x0006", "length": 100, "near": 1, "far": 60, "dissolve": 60 },
            { "scene": "aidyn:scene/0x0007", "animation": "aidyn:animation/0x0008", "length": 50, "near": 1, "far": 60 } ] }
        ]
        """;

    public CinematicDissolveTests()
    {
        _temp.Add(BasePlugin.Folder, null, ("base.json", Records));
        _temp.AddRaw(BasePlugin.Folder, """{ "id": "aidyn", "name": "Base", "version": "1.0.0" }""");
    }

    public void Dispose() => _temp.Dispose();

    private static CinematicShot Shot(int length, int dissolve = 0, IReadOnlyList<CinematicCaption>? captions = null, IReadOnlyList<CinematicFade>? fades = null, RecordId? music = null, bool goesOn = false) =>
        new(RecordId.Hex(RecordTypes.Scene, 1), RecordId.Hex(RecordTypes.Animation, 2), length, music, 0.1f, 35, captions ?? [], fades ?? [], goesOn, null, dissolve);

    private static CinematicTimeline Play(params CinematicShot[] shots) => new(new CinematicRecord(Film, "Film", shots, RecordId.Decimal(RecordTypes.Flag, 1)), "Brian");

    // ---- When each is seen -----------------------------------------------------------------------------------------------------

    [Fact]
    public void TheNextStartsWhileTheLastHasAsManyPicturesLeft()
    {
        // 17 pictures each, times 2 to 18.
        var t = Play(Shot(20), Shot(20, 4));

        Assert.Equal([new CinematicSpan(0, 17, 17), new CinematicSpan(13, 31, 17, 4)], t.Shots);
        Assert.Equal((0, 14, null), (t.At(12)!.Value.Shot, t.At(12)!.Value.Time, t.At(12)!.Value.Leaving));
        for (var i = 0; i < 4; i++)
        {
            var now = t.At(13 + i)!.Value;
            Assert.Equal((1, 2 + i, true), (now.Shot, now.Time, now.Drew));
            Assert.Equal((0, 15 + i), (now.Leaving!.Value.Shot, now.Leaving.Value.Time));
            // By even steps, of which the ticks on either side are the first and the last.
            Assert.Equal(1 - (i + 1) / 5f, now.Leaving.Value.Seen, 5);
        }
        // There's no tick between them with nothing drawn, and none is held.
        Assert.Equal((1, 6, true, null), (t.At(17)!.Value.Shot, t.At(17)!.Value.Time, t.At(17)!.Value.Drew, t.At(17)!.Value.Leaving));
        // As many ticks shorter as it's long, and the one between them.
        Assert.Equal(Play(Shot(20), Shot(20)).Length - 5, t.Length);
        // The tick's shot is the one that's more to be seen.
        Assert.Equal([0, 0, 0, 1, 1, 1], Enumerable.Range(12, 6).Select(t.ShotAt));
        Assert.Equal([(17, null), (18, 5), (null, 6)], new[] { 15, 16, 17 }.Select(i => (t.PosedAt(0, i), i == 15 ? null : t.PosedAt(1, i))));
    }

    [Fact]
    public void ItsPlayedOverNoMoreThanThereArePicturesFor()
    {
        static int[] Over(params CinematicShot[] shots) => [.. CinematicShot.Dissolves(shots)];

        Assert.Equal([0, 97], Over(Shot(300), Shot(100, 500)));
        // One that's dissolved from is seen by itself first, if only for a picture.
        Assert.Equal([0, 96], Over(Shot(100), Shot(300, 500)));
        // Never three at once: what's left of the second is the third's.
        Assert.Equal([0, 60, 37], Over(Shot(100), Shot(100, 60), Shot(100, 50)));
        Assert.Equal([0, 0, 0], Over(Shot(3), Shot(100, 20), Shot(100, -5)));
        Assert.Equal([30, 20], Over(Shot(100, 30), Shot(100, 20)));
        Assert.Empty(Over());
    }

    /// <summary>Cinematics of all sorts, each worked out by arithmetic and played: every picture of every shot is drawn once, in order, and the music is what's worked out for each tick.</summary>
    [Fact]
    public void EveryTickIsAsItsWorkedOut()
    {
        var random = new Random(7);
        for (var n = 0; n < 400; n++)
        {
            var shots = Enumerable.Range(0, random.Next(1, 6)).Select(i => random.Next(0, 30)).Select(length =>
                Shot(length, random.Next(3) == 0 ? 0 : random.Next(0, 25), music: random.Next(3) == 0 ? Tune : null, goesOn: random.Next(3) == 0)).ToArray();
            var (over, starts) = (CinematicShot.Dissolves(shots), new int[shots.Length]);
            for (var i = 1; i < shots.Length; i++)
                starts[i] = starts[i - 1] + shots[i - 1].Pictures() + (over[i] > 0 ? -over[i] : 1);
            var t = Play(shots);
            Assert.Equal(starts, t.Shots.Select(s => s.First));
            Assert.Equal(shots.Select(s => s.Pictures()), t.Shots.Select(s => s.Drawn));
            var player = new CinematicPlayer(t.Cinematic, "Brian");
            var began = 0;
            for (var tick = 0; tick < t.Length; tick++)
            {
                var now = t.At(tick)!.Value;
                var drawn = Enumerable.Range(0, shots.Length).Where(i => tick >= starts[i] && tick < starts[i] + shots[i].Pictures()).ToList();
                Assert.Equal(drawn.Count > 0, now.Drew);
                Assert.InRange(drawn.Count, 0, 2);
                if (drawn.Count > 0)
                    Assert.Equal((drawn[^1], tick - starts[drawn[^1]] + 2), (now.Shot, now.Time));
                if (drawn.Count == 2)
                    Assert.Equal(new CinematicLeaving(drawn[0], tick - starts[drawn[0]] + 2, 1 - (tick - starts[drawn[1]] + 1) / (over[drawn[1]] + 1f)), now.Leaving);
                else if (now.Drew)
                    Assert.Null(now.Leaving);
                player.Step();
                began = player.MusicStarted ? tick : began;
                // The timeline doesn't tell the tick of a shot with no pictures from the undrawn one before it.
                Assert.True(shots.Any(s => s.Pictures() == 0) || new CinematicMusic(player.Music, player.Music is null ? 0 : tick - began) == t.MusicAt(tick), $"{n} tick {tick} {t.MusicAt(tick)} {player.Music} in {string.Join<CinematicShot>(" | ", shots)}");
            }
        }
    }

    [Fact]
    public void TheFirstDissolvesInFromTheGameAsItWas()
    {
        var t = Play(Shot(20, 3), Shot(20));

        Assert.Equal([0.75f, 0.5f, 0.25f, 0, 0], Enumerable.Range(0, 5).Select(i => t.At(i)!.Value.GameSeen));
        Assert.Equal(Play(Shot(20), Shot(20)).Length, t.Length);
        Assert.All(t.Moments, m => Assert.Null(m.Leaving));
    }

    [Fact]
    public void ASkipInTheMiddleOfOneEndsBoth()
    {
        var player = new CinematicPlayer(Play(Shot(20, music: Tune), Shot(20, 6)).Cinematic, "Brian");
        while (player.Leaving is null)
            player.Step();
        player.Skip();
        player.Step();
        Assert.Equal((null, null, null, false), (player.Shot, player.Leaving, player.Music, player.Drew));
        player.Step();
        Assert.True(player.Ended);
    }

    // ---- What's over it ----------------------------------------------------------------------------------------------------------

    private static string Said(CinematicTimeline t, int from, int to) => string.Concat(Enumerable.Range(from, to - from).Select(i => t.At(i)!.Value.Caption?[0] ?? '-'));

    [Fact]
    public void WhatEitherShotHasToSayComesByItsOwnClock()
    {
        // The dissolve is ticks 27 to 36.
        var first = Shot(40, captions: [new(10, 20, "A"), new(30, 33, "B"), new(36, 60, "C")]);

        // The first's own come till it's gone, and then those of its list that haven't are never seen.
        Assert.Equal("--BBB---CCCCCCCC", Said(Play(first, Shot(40, 10)), 27, 43));
        var t = Play(first, Shot(40, 10, [new(4, 5, "x"), new(12, 20, "y")]));
        Assert.Equal("--Bx----CCCyyyyy", Said(t, 27, 43));
        Assert.Equal([CinematicFault.None, CinematicFault.Cut, CinematicFault.Cut, CinematicFault.None, CinematicFault.None], t.Captions.Select(c => c.Fault));
        // One that's due once its shot has gone never is.
        Assert.Equal(CinematicFault.Never, Play(Shot(40, captions: [new(39, 50, "A")]), Shot(40, 10, [new(20, 25, "y")])).Captions[0].Fault);
        // Each is on the tick that its shot's clock says.
        Assert.All(t.Captions, c => Assert.Equal(c.First, t.TickAt(c.Shot, t.Cinematic.Shots[c.Shot].Captions[c.At].Start)));
        Assert.All(t.Captions, c => Assert.Equal(t.Cinematic.Shots[c.Shot].Captions[c.At].Start, t.TimeAt(c.Shot, c.First)));
    }

    [Fact]
    public void AFadeIsOverBothAndComesByItsOwnShotsClock()
    {
        // The dissolve is ticks 57 to 96.
        var t = Play(Shot(100, fades: [new(CinematicFadeColor.White, 70, 8, 0)]), Shot(100, 40, fades: [new(CinematicFadeColor.Red, 20, 8, 0)]));

        // As it is with no dissolve.
        var alone = Play(Shot(100, fades: [new(CinematicFadeColor.White, 70, 8, 0)]));
        Assert.Equal(Enumerable.Range(0, 70).Select(i => alone.At(i)!.Value.Fade), Enumerable.Range(0, 70).Select(i => t.At(i)!.Value.Fade));
        Assert.Equal((69, 77), (t.Fades[0].First, alone.Fades[0].End));
        // The second's comes in the first's place.
        Assert.Equal((76, 57 + 19), (t.Fades[0].End, t.Fades[1].First));
        Assert.Equal(new Rgba(255, 0, 0, 63), t.At(77)!.Value.Fade with { A = 63 });
        Assert.Equal((1, 0), t.At(77)!.Value.FadePlace);
    }

    private static string Heard(CinematicTimeline t, int from, int to) => string.Concat(Enumerable.Range(from, to - from).Select(i => t.MusicAt(i).Sequence is not { } s ? '-' : s == Tune ? 'T' : 'O'));

    [Fact]
    public void MusicChangesAsTheNextShotStartsAndElseGoesWithItsOwn()
    {
        // The dissolve is ticks 12 to 16.
        var first = Shot(20, music: Tune);
        Assert.Equal("TTOOOOOOO", Heard(Play(first, Shot(20, 5, music: Other)), 10, 19));
        Assert.Equal("TTTTTTT--", Heard(Play(first, Shot(20, 5)), 10, 19));
        Assert.Equal("TTTTTTTTT", Heard(Play(first, Shot(20, 5, goesOn: true)), 10, 19));
        // Going on, it isn't started again.
        Assert.Single(Play(first, Shot(20, 5, goesOn: true)).Music);
        Assert.Equal(17, Play(first, Shot(20, 5)).Music.Single().End);
        Assert.Equal((Other, 0), Play(first, Shot(20, 5, music: Other)).MusicAt(12) is var m ? (m.Sequence!.Value, m.Ticks) : default);
    }

    // ---- On the timeline -----------------------------------------------------------------------------------------------------------

    private ModSession Session() => ModSession.New(_temp.Root, new PluginManifest("mm", "My Mod", "1.0.0", ["aidyn"]));

    private static IReadOnlyList<CinematicShot> Shots(ModSession s) => CinematicEdits.Read(s.Plugins.GetJson(Film))!.Shots;

    /// <summary>The shots by their scenes, each with what it dissolves in over: "1 3~40".</summary>
    private static string Says(ModSession s) => string.Join(' ', Shots(s).Select(x => $"{x.Scene!.Value.Key[^1..]}{(x.Dissolve == 0 ? "" : $"~{x.Dissolve}")}"));

    private static void IsOneStep(ModSession s, string then, Action edit)
    {
        var (was, steps) = (s.Plugins.GetJson(Film)!.ToJsonString(), 0);
        void Count(SessionChange change) => steps += change.Event == SessionEvent.Edited ? 1 : 0;
        s.Changed += Count;
        edit();
        s.Changed -= Count;
        Assert.Equal((1, then), (steps, Says(s)));
        s.Undo();
        Assert.Equal(was, s.Plugins.GetJson(Film)!.ToJsonString());
    }

    [Fact]
    public void ADissolveIsMadeMadeLongerAndTakenOut()
    {
        var s = Session();
        var edits = new CinematicEdits(s, Film);

        IsOneStep(s, "1 3~40 5~60 7~37", () => Assert.Equal(37, edits.SetDissolve(3, 60)));
        IsOneStep(s, "1 3~40 5~25 7", () => edits.SetDissolve(2, 25));
        IsOneStep(s, "1 3~96 5~60 7", () => Assert.Equal(96, edits.SetDissolve(1, 5000)));
        IsOneStep(s, "1 3 5~60 7", () => edits.SetDissolve(1, 0));
        IsOneStep(s, "1 3 5~60 7", () => edits.Remove(CinematicPick.DissolveInto(1)));
        IsOneStep(s, "1~57 3~40 5~60 7", () => Assert.Equal(57, edits.SetDissolve(0, 90)));
        Assert.True(CinematicEdits.Has(edits.Try(_ => { })!, CinematicPick.DissolveInto(1)));
        Assert.False(CinematicEdits.Has(edits.Try(_ => { })!, CinematicPick.DissolveInto(3)));
        // Nothing left of the third to dissolve from, once all of it is dissolving in.
        s.Edit("Shorter", mod => mod.Change(Film, r => r["shots"]![2]!["length"] = 63));
        Assert.Contains("aren't the pictures", Assert.Throws<ModEditException>(() => edits.SetDissolve(3, 30)).Message);
    }

    [Fact]
    public void ADissolveGoesWithTheShotItBringsIn()
    {
        var s = Session();
        var edits = new CinematicEdits(s, Film);

        // The second goes to the end and dissolves in from the last there, over as much as that has.
        IsOneStep(s, "1 5~60 7 3~40", () => edits.MoveShot(1, 4));
        IsOneStep(s, "1 3~40 7 5~46", () => edits.MoveShot(2, 4));
        // The first has none before it.
        IsOneStep(s, "3 1 5~60 7", () => edits.MoveShot(1, 0));
        IsOneStep(s, "3 1 5~60 7", () => edits.MoveShot(0, 2));
        // The one after what's taken out dissolves in from the one before that.
        IsOneStep(s, "1 5~60 7", () => edits.RemoveShot(1));
        IsOneStep(s, "3 5~60 7", () => edits.RemoveShot(0));
        // A copy cuts in, and the next dissolves in from that.
        IsOneStep(s, "1 3~40 3 5~60 7", () => edits.CopyShot(1));
        var source = CinematicEdits.Sources(s.Catalog).First(x => x.Shot == 1);
        IsOneStep(s, "1 3 3~40 5~60 7", () => edits.AddShot(1, source));
        // Taking the long one out leaves the next more than there's room for beside its own.
        s.Edit("Longer", mod => mod.Change(Film, r => r["shots"]![3]!["dissolve"] = 30));
        IsOneStep(s, "1 5~60 7~30", () => edits.RemoveShot(1));
    }

    [Fact]
    public void TheOneFromTheGameStaysTheBeginnings()
    {
        var s = Session();
        var edits = new CinematicEdits(s, Film);
        edits.SetDissolve(0, 20);

        IsOneStep(s, "3~20 1 5~60 7", () => edits.MoveShot(0, 2));
        IsOneStep(s, "3~20 5~60 7", () => edits.RemoveShot(0));
        IsOneStep(s, "7~20 1 3~40 5~60", () => edits.MoveShot(3, 0));
        IsOneStep(s, "1~20 1 3~40 5~60 7", () => edits.CopyShot(0));
    }

    private static CinematicLanes Lanes(ModSession s)
    {
        var lanes = new CinematicLanes();
        lanes.SetWidth(1200);
        lanes.Show(new CinematicTimeline(CinematicEdits.Read(s.Plugins.GetJson(Film))!, "Brian"));
        return lanes;
    }

    [Fact]
    public void ItsBarIsWhereTheTwoMeetAndIsStretchedByEitherEnd()
    {
        var s = Session();
        var lanes = Lanes(s);
        var bar = lanes.BarOf(CinematicPick.DissolveInto(1))!.Value;
        Assert.Equal((57, 97), (bar.First, bar.End));
        Assert.Equal(97, lanes.BarOf(new CinematicPick(CinematicLane.Shots, 0))!.Value.End);

        var (x, y, width, height) = lanes.PlaceOf(bar);
        CinematicPart? At(float across) => lanes.At(x + width * across, y + 10) is { Bar: { } hit } on && hit.Pick == bar.Pick ? on.Part : null;
        Assert.Equal([CinematicPart.Start, CinematicPart.Body, CinematicPart.End], new[] { 0.01f, 0.5f, 0.99f }.Select(At));
        Assert.Equal(new CinematicPick(CinematicLane.Shots, 0), lanes.At(x - 20, y + 10).Bar!.Value.Pick);

        int Dragged(CinematicPart part, int by, bool snaps = false, int playhead = 0)
        {
            var drag = new CinematicDrag(lanes, new CinematicHit(CinematicLane.Shots, part, bar, 57), lanes.X(57), playhead);
            drag.To(lanes, lanes.X(57 + by), snaps);
            Assert.Equal(drag.Dissolve != 40, drag.IsChange);
            return drag.Dissolve;
        }
        // Away from its middle is longer, whichever end it is; closed it's a cut, and there's no more than there are pictures for.
        Assert.Equal([50, 30, 0, 96], new[] { -10, 10, 200, -900 }.Select(by => Dragged(CinematicPart.Start, by)));
        Assert.Equal([50, 30, 40], new[] { 10, -10, 0 }.Select(by => Dragged(CinematicPart.End, by)));
        Assert.Equal(52, Dragged(CinematicPart.Start, -10, snaps: true, playhead: 45));

        // Where there's none is somewhere to press for one.
        var meet = lanes.Meets().Single();
        Assert.Equal(3, meet.Shot);
        Assert.Equal(3, lanes.MeetAt(lanes.X(meet.Tick) + 2, lanes.TopOf(CinematicLane.Shots) + CinematicLanes.MeetsAt));
        Assert.Null(lanes.MeetAt(lanes.X(bar.First), lanes.TopOf(CinematicLane.Shots) + CinematicLanes.MeetsAt));
    }

    [Fact]
    public void ACaptionPutInADissolveIsTheShotsThatsMoreToBeSeen()
    {
        var t = new CinematicTimeline(CinematicEdits.Read(Session().Plugins.GetJson(Film))!, "Brian");
        // Ticks 57 to 96 are both the first's and the second's.
        Assert.Equal([(0, 77), (1, 21)], new[] { 76, 77 }.Select(i => (t.ShotAt(i), t.TimeAt(t.ShotAt(i), i))));
        foreach (var tick in new[] { 57, 76, 77, 96 })
            Assert.Equal(tick, t.TickAt(t.ShotAt(tick), Math.Max(1, t.TimeAt(t.ShotAt(tick), tick))));
    }

    [Fact]
    public void ItsLeftOutOfTheRecordWhereItsACut()
    {
        var s = Session();
        new CinematicEdits(s, Film).SetDissolve(1, 0);
        Assert.False(((JsonObject)s.Plugins.GetJson(Film)!["shots"]![1]!).ContainsKey("dissolve"));
    }
}
