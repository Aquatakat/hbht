using System.Numerics;
using HBHT.Core.Cinematics;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>A composed shot's effects and weather on the timeline (docs/systems/editor.md#a-shots-effects-and-weather): each edit, their lanes, which aren't there while they'd be empty, and dragging. What they look like is in Rom.Tests.</summary>
public sealed class ShotAirEditsTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    private static readonly RecordId Reel = RecordId.Parse("aidyn:cinematic/0"), Pier = RecordId.Parse("aidyn:shot/7"), Bare = RecordId.Parse("aidyn:shot/8"), Blast = RecordId.Parse("aidyn:explosion/0");

    private const string Records = """
        [
          { "id": "aidyn:flag/1", "label": "one" },
          { "id": "aidyn:cinematic/0", "name": "The Reel", "done": "aidyn:flag/1", "shots": [ { "shot": "aidyn:shot/8", "length": 101 }, { "shot": "aidyn:shot/7", "length": 303 } ] },
          { "id": "aidyn:shot/8", "label": "Bare", "place": { "scene": "aidyn:scene/0x0001" }, "camera": { "path": [ { "tick": 1, "position": [0, 2, 9], "aim": [0, 0, 0] } ] } },
          { "id": "aidyn:shot/7", "label": "Pier", "place": { "chunk": "aidyn:chunk/0/I08", "weather": "Clear" },
            "cast": [ { "key": "ada", "entity": "aidyn:entity/0x0001", "path": [ { "tick": 0, "position": [0, 0, 0] } ] }, { "key": "bob", "entity": "aidyn:entity/0x0002", "path": [ { "tick": 0, "position": [1, 0, 0] } ] } ],
            "camera": { "path": [ { "tick": 1, "position": [0, 2, 9], "aim": [0, 0, 0] } ] },
            "effects": [ { "key": "fire", "effect": "aidyn:explosion/0", "part": "Fire", "tick": 50, "length": 100, "position": [1, 2, 3] }, { "key": "flash", "effect": "aidyn:actor/0x0010", "tick": 80, "on": "ada", "toward": "bob" } ],
            "weather": { "path": [ { "tick": 100, "weather": "Rain", "hard": 0.5, "wind": 0.4 } ], "lightning": [ { "tick": 120 } ] } }
        ]
        """;

    public ShotAirEditsTests()
    {
        _temp.Add(BasePlugin.Folder, null, ("base.json", Records));
        _temp.AddRaw(BasePlugin.Folder, """{ "id": "aidyn", "name": "Base", "version": "1.0.0" }""");
    }

    public void Dispose() => _temp.Dispose();

    private ModSession Session() => ModSession.New(_temp.Root, new PluginManifest("mm", "My Mod", "1.0.0", ["aidyn"]));

    private static ShotRecord Shot(ModSession s) => s.Plugins.Get<ShotRecord>(Pier);

    private static string Says(ModSession s) => string.Join(' ', (Shot(s).Effects ?? []).OrderBy(e => e.Tick).ThenBy(e => e.Key, StringComparer.Ordinal).Select(e =>
        $"{e.Key}@{e.Tick}{(e.Length is { } l ? $"+{l}" : "")}{(e.Part is { } p ? $"/{p}" : "")}{(e.Position is { } at ? $"({at.X},{at.Y},{at.Z})" : "")}{(e.On is { } on ? $" on {on}" : "")}{(e.Toward is { } to ? $" to {to}" : "")}{(e.Scale is { } x ? $" x{x}" : "")}"));

    private static string Air(ModSession s) => Shot(s).Weather is not { } w ? "none" :
        $"{string.Join(' ', w.Path.OrderBy(k => k.Tick).Select(k => $"{k.Tick}:{k.Weather}{(k.Hard is { } h ? $",{h}" : "")}{(k.Wind is { } wind ? $",w{wind}" : "")}{(k.Cut ? ",cut" : "")}"))}|{string.Join(' ', (w.Lightning ?? []).Select(l => l.Tick).Order())}";

    /// <summary>An edit is one step, and undoing it leaves the shot as it was.</summary>
    private static void IsOneStep(ModSession s, Func<ModSession, string> of, string then, Action<ShotEdits> edit)
    {
        var (was, steps) = (s.Plugins.GetJson(Pier)!.ToJsonString(), 0);
        void Count(SessionChange change) => steps += change.Event == SessionEvent.Edited ? 1 : 0;
        s.Changed += Count;
        edit(new ShotEdits(s, Pier));
        s.Changed -= Count;
        Assert.Equal((1, then), (steps, of(s)));
        s.Undo();
        Assert.Equal(was, s.Plugins.GetJson(Pier)!.ToJsonString());
    }

    private const string Fire = "fire@50+100/Fire(1,2,3)", Flash = "flash@80 on ada to bob";

    [Fact]
    public void EachEditOfAnEffectIsOneStep()
    {
        var s = Session();
        Assert.Equal($"{Fire} {Flash}", Says(s));
        void Is(string then, Action<ShotEdits> edit) => IsOneStep(s, Says, then, edit);
        // In another's shot it has the mod's own name before it.
        Is($"{Fire} mm:fireball@60(4,5,6) {Flash}", e => Assert.Equal("mm:fireball", e.AddEffect(new ShotEffect("", Blast, 60, Position: new Vector3(4, 5, 6)), "Fireball")));
        Is($"fire@20+70/Fire(1,2,3) {Flash}", e => e.TimeEffect("fire", 20, 70));
        Is($"fire@50/Fire(1,2,3) {Flash}", e => e.TimeEffect("fire", 50, null));
        Is($"fire@50+100/Fire(7,8,9) {Flash}", e => e.PutEffect("fire", new Vector3(7, 8, 9)));
        Is($"fire@50+100/Fire on bob {Flash}", e => e.GiveEffect("fire", "bob", null));
        Is($"{Fire} flash@80(1,1,1) to bob", e => e.GiveEffect("flash", null, Vector3.One));
        Is($"{Fire} flash@80 on ada", e => e.SendEffect("flash", null));
        Is($"fire@50+100/Fire(1,2,3) x1.44 {Flash}", e => e.ScaleEffect("fire", 1.44f));
        Is($"fire@50/Burst(1,2,3) {Flash}", e => e.ChangeEffect("fire", Blast, ShotEffectPart.Burst, null));
        Is($"{Fire} {Flash} mm:flash@90 on ada to bob", e => Assert.Equal("mm:flash", e.CopyEffect("flash", 90)));
        Is(Flash, e => e.RemoveEffect("fire"));
        // Whoever has one is called something else, or taken out.
        Is($"{Fire} flash@80(2,2,2) to bob", e => e.TakeOut(["ada"], (_, _) => default, key => new Vector3(2)));
        Is($"{Fire} flash@80 on ada", e => e.TakeOut(["bob"], (_, _) => default, _ => default));
        Is(Fire, e => e.TakeOut(["ada", "bob"], (_, _) => default));

        new ShotEdits(s, Pier).RemoveEffect("fire");
        new ShotEdits(s, Pier).RemoveEffect("flash");
        Assert.False(s.Plugins.GetJson(Pier)!.ContainsKey("effects"));
        Assert.Throws<ModEditException>(() => new ShotEdits(s, Pier).RemoveEffect("fire"));
    }

    [Fact]
    public void WhoeverItsOnIsCalledSomethingElse()
    {
        var own = Session();
        own.SetJson(RecordId.Parse("mm:shot/mine"), Shot2(own));
        var edits = new ShotEdits(own, RecordId.Parse("mm:shot/mine"));
        edits.Rename("ada", "Eve");
        edits.Rename("bob", "Rob");
        var flash = own.Plugins.Get<ShotRecord>(RecordId.Parse("mm:shot/mine")).Effects!.Single(e => e.Key == "flash");
        Assert.Equal(("eve", "rob"), (flash.On, flash.Toward));

        static string Shot2(ModSession s)
        {
            var json = s.Plugins.GetJson(Pier)!.DeepClone();
            json["id"] = "mm:shot/mine";
            return json.ToJsonString();
        }
    }

    [Fact]
    public void EachEditOfTheWeatherIsOneStep()
    {
        var s = Session();
        Assert.Equal("100:Rain,0.5,w0.4|120", Air(s));
        void Is(string then, Action<ShotEdits> edit) => IsOneStep(s, Air, then, edit);
        var now = new ShotAir(new WeatherRecord(RecordId.Parse("aidyn:weather/0"), [], 0, 0, 0, new(0.1f, 0.3f), new(0.1f, 0.7f), 0, 0, new(0, 0), 0, 0.2f, 0, 0, 0, 0, 0, null!), new Vector3(0, 0, 0), Shot(s));
        ShotAirKind Kind(string name) => ShotAirKind.All.Single(k => k.Name == name);
        // It's as it was till it begins to turn.
        Is("100:Rain,0.5,w0.4 150:Rain,0.5 250:Snow,1|120", e => Assert.Equal(250, e.TurnAir(150, Kind("Snow"), 100, now)));
        Is("100:Rain,0.5,w0.4 150:Snow,1,cut|120", e => Assert.Equal(150, e.TurnAir(150, Kind("Snow"), 0, now)));
        Is("1:Fog 100:Rain,0.5,w0.4|120", e => Assert.Equal(1, e.TurnAir(1, Kind("Fog"), 180, now)));
        Is("100:Rain,0.5,w0.4 150:,w0.4 250:,w0.8|120", e => e.TurnAir(150, Kind("A strong wind"), 100, now, Vector3.UnitX));
        Is("100:Clear,w0.4,cut|120", e => e.TurnAir(100, Kind("Clear"), 0, now));
        Is("100:Rain,0.6,w0.4|120", e => e.StepAir(100, 1));
        Is("100:Rain,0.5,w0.4,cut|120", e => e.SetAirCut(100, true));
        Is("100:Rain,0.5,w0.4|40 120", e => e.AddLightning(40));
        Is("100:Rain,0.5,w0.4|60", e => e.MoveAir(120, 60, true));
        Is("60:Rain,0.5,w0.4|120", e => e.MoveAir(100, 60, false));
        Is("100:Rain,0.5,w0.4 200:Rain,0.5,w0.4|120", e => e.CopyAir(100, 200, false));
        Is("100:Rain,0.5,w0.4|", e => e.RemoveAir(120, true));
        Is("|120", e => e.RemoveAir(100, false));
        Assert.Throws<ModEditException>(() => new ShotEdits(s, Pier).AddLightning(120));

        new ShotEdits(s, Pier).RemoveAir(120, true);
        new ShotEdits(s, Pier).RemoveAir(100, false);
        Assert.False(s.Plugins.GetJson(Pier)!.ContainsKey("weather"));
    }

    // ---- Their lanes -----------------------------------------------------------------------------------------------------------------

    private static int EndOf(ShotEffect effect) => effect.Tick + (effect.Length ?? 90);

    private static CinematicLanes Lanes(ModSession s, int shot = 1)
    {
        var timeline = new CinematicTimeline(s.Plugins.Get<CinematicRecord>(Reel), "Brian");
        var lanes = new CinematicLanes();
        lanes.SetWidth(1200);
        var shots = timeline.Cinematic.Shots.Select(c => s.Plugins.Get<ShotRecord>(c.Shot!.Value)).ToList();
        lanes.Show(timeline, new ShotKeys(shots[shot], shot, timeline.Shots[shot].Drawn, _ => true), extras: CinematicExtras.Of(shots, EndOf));
        return lanes;
    }

    /// <summary>A lane is there where any of the shots has something for it, whichever is worked on, and takes nothing where none has.</summary>
    [Fact]
    public void AnEmptyLaneIsntThere()
    {
        var s = Session();
        Assert.Equal((0, CinematicLanes.WeatherHigh, 2 * CinematicLanes.EffectHigh), Heights(1));
        Assert.Equal(Heights(1), Heights(0));
        Assert.Equal(Lanes(s, 0).Height, Lanes(s, 1).Height);
        var full = Lanes(s).Height;

        var edits = new ShotEdits(s, Pier);
        edits.RemoveAir(120, true);
        Assert.Equal(CinematicLanes.WeatherHigh, Heights(1).Item2);
        edits.RemoveAir(100, false);
        edits.RemoveEffect("fire");
        Assert.Equal((0, 0, CinematicLanes.EffectHigh), Heights(1));
        edits.RemoveEffect("flash");
        Assert.Equal((0, 0, 0), Heights(1));
        Assert.Equal(full - CinematicLanes.WeatherHigh - 2 * CinematicLanes.EffectHigh - 2 * CinematicLanes.Gap, Lanes(s).Height);
        edits.AddShake(new ShotShake(10, 20, 1));
        Assert.Equal((CinematicLanes.ShakesHigh, 0, 0), Heights(0));

        (float, float, float) Heights(int shot) => Lanes(s, shot) is var l ? (l.HeightOf(CinematicLane.Shakes), l.HeightOf(CinematicLane.Weather), l.HeightOf(CinematicLane.Effects)) : default;
    }

    /// <summary>Those that go on at once have rows of their own, up to three, and one that comes after another is on its row.</summary>
    [Fact]
    public void EffectsHaveRowsWhileTheresRoom()
    {
        static ShotEffect At(string key, int tick, int length) => new(key, Blast, tick, length, Position: Vector3.Zero);
        var shot = Shot(Session()) with { Effects = [At("a", 0, 100), At("b", 50, 20), At("c", 100, 10), At("d", 60, 100), At("e", 65, 10)] };
        var rows = CinematicExtras.RowsOf(shot, EndOf);
        Assert.Equal([0, 1, 0, 2, 1], new[] { "a", "b", "c", "d", "e" }.Select(k => rows[k]));
        Assert.Equal(3, CinematicExtras.Of([shot], EndOf).Effects);
    }

    [Fact]
    public void ABarIsMovedAndStretched()
    {
        var s = Session();
        var lanes = Lanes(s);
        CinematicBar Bar(string key) => lanes.BarOf(CinematicPick.EffectOf(1, key))!.Value;
        // The first shot has 98 pictures, and the tick after them.
        Assert.Equal((99 + 49, 99 + 149, 0), (Bar("fire").First, Bar("fire").End, Bar("fire").Row));
        Assert.Equal((99 + 79, 99 + 169, 1), (Bar("flash").First, Bar("flash").End, Bar("flash").Row));
        var (x, y, width, height) = lanes.PlaceOf(Bar("flash"));
        Assert.Equal([CinematicPart.Start, CinematicPart.Body, CinematicPart.End], new[] { 0.005f, 0.5f, 0.995f }.Select(at => lanes.At(x + width * at, y + height / 2).Part));

        (int, int?) Dragged(string key, CinematicPart part, int by)
        {
            var drag = new CinematicDrag(lanes, new CinematicHit(CinematicLane.Effects, part, Bar(key), 0), lanes.X(300), 0);
            drag.To(lanes, lanes.X(300 + by), false);
            Assert.Equal(by != 0, drag.IsChange);
            return (drag.KeyTick, drag.EffectLength);
        }
        Assert.Equal((70, 100), Dragged("fire", CinematicPart.Body, 20));
        // Two may begin at once.
        Assert.Equal((80, 100), Dragged("fire", CinematicPart.Body, 30));
        Assert.Equal((60, 90), Dragged("fire", CinematicPart.Start, 10));
        // One that plays once still does wherever it's put, and goes on for as long as its end's drawn out to.
        Assert.Equal((100, null), Dragged("flash", CinematicPart.Body, 20));
        Assert.Equal((80, 120), Dragged("flash", CinematicPart.End, 30));
    }

    [Fact]
    public void AKeyOfTheWeathersIsDragged()
    {
        var s = Session();
        new ShotEdits(s, Pier).AddLightning(150);
        var lanes = Lanes(s);

        int Dragged(int tick, bool isLightning, int by)
        {
            var bar = lanes.BarOf(CinematicPick.AirOf(1, tick, isLightning))!.Value;
            var (x, y, width, height) = lanes.PlaceOf(bar);
            Assert.Equal(bar, lanes.At(x + width / 2, y + height / 2).Bar);
            var drag = new CinematicDrag(lanes, new CinematicHit(CinematicLane.Weather, CinematicPart.Body, bar, 0), lanes.X(300), 0);
            drag.To(lanes, lanes.X(300 + by), false);
            return drag.KeyTick;
        }
        Assert.Equal(130, Dragged(120, true, 10));
        // Beside the one that's there; a key of the weather's is in no stroke's way.
        Assert.Equal(149, Dragged(120, true, 30));
        Assert.Equal(120, Dragged(100, false, 20));
        Assert.Equal(1, Dragged(100, false, -290));
        Assert.Equal(300, Dragged(100, false, 290));
    }
}
