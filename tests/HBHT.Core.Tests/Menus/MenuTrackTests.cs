using System.Numerics;
using HBHT.Core.Menus;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using static HBHT.Core.Tests.Menus.MenuWorld;

namespace HBHT.Core.Tests.Menus;

/// <summary>A menu's tracks and what goes by them, the edges things are cut off at, and its 3D scenes as far as they need no drawing (docs/systems/menus.md#tracks).</summary>
public sealed class MenuTrackTests(MenuWorld world) : IClassFixture<MenuWorld>, IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private static readonly RecordId Low = Requests.Id(10), Mid = Requests.Id(22), Shut = Requests.Id(11), Down = Requests.Id(19);

    /// <summary>The scroll's own line.</summary>
    private static MenuTrack Unroll { get; } = new(new Dictionary<string, int> { ["below"] = 1, ["shut"] = 45, ["beside"] = 55, ["open"] = 84 }, [new(1, Low), new(45, Mid)], [new(83, Shut), new(45, Down, From: 9)]);

    private static MenuRecord Tracked(Dictionary<string, MenuTransition> transitions, params (string, MenuElement)[] elements) =>
        Menu(elements) with { Tracks = new Dictionary<string, MenuTrack> { ["unroll"] = Unroll }, Transitions = transitions };

    private MenuTracks Tracks(Dictionary<string, MenuTransition> transitions) => new(world.Set, Tracked(transitions, ("a", new())));

    [Fact]
    public void ATrackWaitsGoesAStepATickAndPlaysWhatsThere()
    {
        var tracks = Tracks(new() { ["opening"] = new([new("unroll", "open", "below", 1)], Input: 54), ["closing"] = new([new("unroll", "below")]) });
        Assert.Equal((1, null), (tracks.Position("unroll"), tracks.Toward("unroll")));
        tracks.Begin(false, "opening_party", "opening");
        Assert.Equal(("opening", 1f, false), (tracks.Transition, tracks.Position("unroll"), tracks.Takes));
        tracks.Step();
        Assert.Equal(1, tracks.Position("unroll"));
        Assert.Equal((Low, 1f), Playing(null));
        Step(44);
        Assert.Equal((45f, Mid, 1f), (tracks.Position("unroll"), Playing(null).Request, Playing(null).Frame));
        Step(8);
        Assert.False(tracks.Takes);
        Step(1);
        // It takes presses at 54, though there are 30 more to go, and is held where it's told.
        Assert.Equal((true, false, 54f), (tracks.Takes, tracks.HasArrived, tracks.Position("unroll")));
        Step(30);
        Assert.Equal((true, 84f), (tracks.HasArrived, tracks.Position("unroll")));
        Assert.Equal((Mid, 11f), Playing("beside"));
        tracks.Begin(true, "closing");
        Assert.False(tracks.Takes);
        // The closing's own animations, the highest first, though it's a step past that.
        Assert.Equal((Shut, 1f), Playing(null));
        Step(1);
        Assert.Equal((Shut, 1f), Playing(null));
        Step(38);
        Assert.Equal((45f, Down, 9f), (tracks.Position("unroll"), Playing(null).Request, Playing(null).Frame));
        Step(44);
        Assert.Equal((true, false), (tracks.HasArrived, tracks.Takes));

        void Step(int ticks)
        {
            for (var i = 0; i < ticks; i++)
                tracks.Step();
        }

        (RecordId? Request, float Frame) Playing(string? most) => tracks.Plays("unroll", most) is var (piece, frame) ? (piece.Request, frame) : default;
    }

    /// <summary>Whatever a mod says, or doesn't, a menu opens and closes.</summary>
    [Fact]
    public void AnyTransitionIsOverInTenSecondsAndOneThatIsntThereAtOnce()
    {
        var none = Tracks([]);
        none.Begin(false, "opening");
        Assert.Equal((true, true, null), (none.Takes, none.HasArrived, none.Transition));
        none.Begin(true, "closing");
        Assert.True(none.HasArrived);
        foreach (var broken in new MenuTransition[]
        {
            new([new("unroll", "open", "below", 100_000)]), new([new("unroll", "nowhere")]), new([new("gone", "open")]), new([new(null!, null!)]), new(null, Input: -5), new([new("unroll", "open", Wait: -9), new("unroll", "below", "open", 599)]),
        })
        {
            var tracks = Tracks(new() { ["opening"] = broken, ["closing"] = broken });
            foreach (var isClosing in new[] { false, true })
            {
                tracks.Begin(isClosing, isClosing ? "closing" : "opening");
                for (var i = 0; i < MenuTransition.Longest; i++)
                    tracks.Step();
                Assert.True(tracks.HasArrived, broken.ToString());
                Assert.Equal(!isClosing, tracks.Takes);
            }
        }
    }

    /// <summary>A menu of any kind has tracks of its own, which its coming up and going send along, and it's there until its closing is done.</summary>
    [Fact]
    public void AMenuThatGoesIsThereUntilItsClosingIsDone()
    {
        var solid = new MenuValue<float>("unroll", null, [new(45, 0), new(55, 1)], new Dictionary<string, IReadOnlyList<MenuStop<float>>> { ["shut"] = [new(45, 0.5f), new(55, 1)] });
        var model = new TestModel { Shown = false, Version = 0 };
        var run = world.Run(model, Tracked(new() { ["opening"] = new([new("unroll", "beside", "shut")]), ["closing"] = new([new("unroll", "shut")]) }, ("a", new(Look: Look, Width: MenuSize.Pixels(10), Height: MenuSize.Pixels(10), Opacity: solid))));
        (model.Shown, model.Version) = (true, 1);
        run.Update();
        Assert.Equal((1, 0), (run.Opacity, run.DrawnOf(0).Opacity));
        Tick(5);
        Assert.Equal(0.5f, run.DrawnOf(0).Opacity);
        Tick(20);
        Assert.Equal(1, run.DrawnOf(0).Opacity);
        (model.Shown, model.ShownFrom) = (false, model.Ticks);
        run.Update();
        Tick(5);
        Assert.Equal((1, 0.75f), (run.Opacity, run.DrawnOf(0).Opacity));
        Tick(5);
        Assert.Equal(0, run.Opacity);

        void Tick(int ticks)
        {
            for (; ticks > 0; ticks--)
            {
                model.Ticks++;
                run.Update();
            }
        }
    }

    /// <summary>Stands in for what poses the scenes: every part is where it's told.</summary>
    private sealed class Posed : IMenuScenes
    {
        public Dictionary<string, Vector2> Parts { get; } = [];
        public List<(string Element, RecordId? Animation, float Frame)> Asked { get; } = [];

        public Vector2? PlaceOf(MenuShownScene scene, string part)
        {
            Asked.Add((scene.Element, scene.Animation, scene.Frame));
            return Parts.TryGetValue(scene.PartOf(part), out var at) ? at : null;
        }
    }

    [Fact]
    public void AnEdgeGoesInByANumberOrByAPartOfASceneInThePartItsIn()
    {
        var actor = """
            { "id": "m:actor/scroll", "scene": "aidyn:scene/0x0001", "rootTransform": 0, "initialState": 0, "parts": { "left": "transform 5" }, "states": [
              { "index": 0, "animation": "aidyn:animation/0x0001", "branches": [{ "request": "aidyn:request/10", "chance": 100, "interrupts": true, "state": 1 }] }, { "index": 1, "animation": "aidyn:animation/0x0002", "branches": [] }] }
            """;
        var set = PluginSet.LoadWithProblems([world.Folder, _temp.Mod("m", $$"""
            [{{actor}}, { "id": "m:menu/frame", "kind": "Part", "resolution": "Lines", "parameters": { "in": { "kind": "Measure", "moves": true } }, "tracks": { "go": { "stops": { "a": 0, "b": 10 }, "out": [{ "at": 0, "request": "aidyn:request/10" }] } },
              "elements": {
                "paper": { "width": 100, "height": 100, "clip": { "right": { "bind": "in" }, "top": 5, "follow": { "left": "end.left", "bottom": "end.gone" } }, "slot": true },
                "end": { "width": 100, "height": 100, "scene": { "of": "m:actor/scroll", "track": "go", "x": { "bind": "go" } } } } }]
            """)]);
        var hud = new HudModel { Heading = 10 };
        var run = new MenuRun(set, hud, Menu(("holder", new(Menu: RecordId.Parse("m:menu/frame"), X: 20, With: new Dictionary<string, MenuValue<MenuGiven>> { ["in"] = new("heading", null) })),
            ("in", new("holder", Look: Look, Width: MenuSize.Pixels(300), Height: MenuSize.Pixels(300)))) with
        {
            Kind = MenuKind.TrekHud, Transitions = new Dictionary<string, MenuTransition> { ["opening"] = new([new("holder.go", "b")]) },
        });
        run.Update();
        // With nothing posing it, what follows a part is at its own edge.
        Assert.Equal(new MenuRect(20, 5, 110, 100), Clip());
        var posed = new Posed { Parts = { ["transform 5"] = new(41.6f, 0) } };
        run.Scenes = posed;
        (hud.Heading, hud.Ticks) = (30, 4);
        Assert.True(run.Update());
        Assert.Equal(new MenuRect(42, 5, 90, 100), Clip());
        var scene = run.Pieces.Single(p => p.Scene is not null).Scene!;
        Assert.Equal(("holder.end", RecordId.Parse("aidyn:animation/0x0002"), 5f, 4f), (scene.Element, scene.Animation, scene.Frame, scene.X));
        Assert.Equal(("holder.end", scene.Animation, 5f), posed.Asked[^1]);
        Assert.Equal(1, run.Layouts);

        MenuRect? Clip() => run.DrawnOf(run.Pieces.ToList().FindIndex(p => p.Element == "in")).Clip;
    }
}
