using System.Numerics;
using HBHT.Core;
using HBHT.Core.Calendar;
using HBHT.Core.Controls;
using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;
using HBHT.Rom.Engine;

namespace HBHT.Rom.Tests;

/// <summary>Trek's HUD, a menu of the base game's (<see cref="Menus.TrekHudMenu"/>), against 1.0's own arithmetic (docs/systems/ui.md#treks-hud) and the user's captures.</summary>
public sealed class TrekHudMenuTests(Na10Import fixture) : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    /// <summary>A HUD that's up, in a map set, with a camera to turn.</summary>
    private sealed class Hud
    {
        private readonly MapSetRecord _set;

        public Hud(PluginSet plugins, int mapSet = 0, string? style = null, int width = 320, bool isOutdoors = true)
        {
            Game = GameState.NewGame(plugins);
            _set = plugins.Get<MapSetRecord>(RecordId.Decimal(RecordTypes.MapSet, mapSet));
            Chunk = plugins.All<ChunkRecord>(RecordTypes.Chunk).First(c => c.MapSet == _set.Id && (_set.Minimap is not { } plan || plan.Sections.Any(s => (s.Row, s.Column) == (c.Row, c.Column))));
            Rules = new TrekHud(Game);
            Rules.Arrive(isOutdoors);
            Rules.Start();
            var picked = MenuStyles.For(plugins).Offered.First(s => style is null || s.Name == style);
            Run = new MenuRun(plugins, new TrekHudModel(Game, Rules, () => Look, () => true), style: picked);
            Run.Resize(width, Run.Height);
            Run.Update();
        }

        public GameState Game { get; }
        public TrekHud Rules { get; }
        public MenuRun Run { get; }
        public ChunkRecord Chunk { get; set; }
        public Vector3 Look { get; set; } = -Vector3.UnitZ;

        public void Tick(int ticks = 1)
        {
            for (var i = 0; i < ticks; i++)
            {
                Rules.Tick(_set, Chunk, default, Game.Flags);
                Run.Update();
            }
        }

        public MenuDrawn this[string element, int row = -1] => Run.DrawnOf(Run.Pieces.Select(p => (p.Element, p.Row)).ToList().IndexOf((element, row)));

        public bool Has(string element) => Run.Pieces.Any(p => p.Element == element);

        public IReadOnlyList<MenuMapPiece> Map => [.. Run.Pieces.SelectMany(MenuRun.MapOf)];
    }

    private static (float X, float Y) At(MenuDrawn drawn) => (drawn.Image.Left, drawn.Image.Top);

    private static void Alike(Rgba expected, Rgba actual) =>
        Assert.True(Math.Abs(expected.R - actual.R) <= 1 && Math.Abs(expected.G - actual.G) <= 1 && Math.Abs(expected.B - actual.B) <= 1 && Math.Abs(expected.A - actual.A) <= 1, $"{expected} and {actual}");

    [Fact]
    public void EveryMinuteOfTheDayTheSunIsWhere10HasItAndInItsColour()
    {
        var hud = new Hud(fixture.Data.Set);
        for (var minute = 0; minute < 24 * 60; minute++)
        {
            hud.Game.Clock.SetTimeOfDay(minute / 60f);
            hud.Tick();
            // Sundial::Draw: 720° a day from the top, in whole degrees, on quarters of a pixel.
            var degrees = (int)(hud.Game.Clock.TimeOfDay * 720) % 720;
            var (sin, cos) = (MathF.Sin(degrees * 0.0174532924f), MathF.Cos(degrees * 0.0174532924f));
            Assert.Equal(((int)((49 + 25 * sin - 10) * 4) / 4f, (int)((199 - 25 * cos - 10) * 4) / 4f), At(hud["sun"]));
            var (color, glow, dot) = Light(degrees / 30f);
            Alike(color with { A = glow }, hud["sun"].Tint);
            Alike(color with { A = dot }, hud["sun_by_night"].Tint);
            Alike(color with { A = 80 }, hud["rays"].Tint);
        }
        Assert.Equal((19f, 169f), At(hud["sundial"]));
        Assert.Equal((24f, 174f), At(hud["rays"]));
        Assert.Equal((39f, 189f), At(hud["moon"]));
        Alike(new Rgba(255, 255, 255, 80), hud["sundial"].Tint);
    }

    /// <summary>1.0's colour of the sun and the rays by the hour, and how solid the sun is by day and by night.</summary>
    private static (Rgba Color, byte Glow, byte Dot) Light(float hour)
    {
        if (hour is > 7 and < 21)
            return (new Rgba(255, 190, 150, 0), 160, 0);
        if (hour is > 23 or < 5)
            return (new Rgba(120, 100, 190, 0), 0, 160);
        var day = hour <= 7 ? hour - 5 : 23 - hour;
        return (new Rgba((byte)(120 + 67.5f * day), (byte)(100 + 45 * day), (byte)(190 - 20 * day), 0), (byte)(80 * day), (byte)(160 - 80 * day));
    }

    [Fact]
    public void TheMoonIsAsItsPhaseIsAndHidesWithTheSunInACave()
    {
        var hud = new Hud(fixture.Data.Set);
        var moons = new HashSet<RecordId>();
        for (var day = 0; day < 28; day++)
        {
            hud.Game.Clock.Time += GameClock.Day;
            hud.Tick();
            var shown = hud.Run.Pieces.Single(p => p.Element == "moon").Image!.Value;
            Assert.Equal(TrekHudModel.PictureOf(hud.Game.Clock.Moon), shown);
            moons.Add(shown);
        }
        Assert.Equal(6, moons.Count);

        hud.Rules.Arrive(false);
        hud.Tick();
        Assert.Equal((false, false, false, false), (hud.Has("moon"), hud.Has("sun"), hud.Has("sun_by_night"), hud.Has("compass")));
        Assert.True(hud.Has("sundial") && hud.Has("rays"));
    }

    [Fact]
    public void TheWayTheCameraLooksIsAtTheTopOfTheCompassAndBrightest()
    {
        var hud = new Hud(fixture.Data.Set);
        // The capture: W at the top, its top left about (266, 166), N on the right and S on the left.
        hud.Look = new Vector3(-1, -0.5f, 0.11f);
        hud.Tick();
        Assert.InRange(hud["west"].Image.Left, 265, 268);
        Assert.InRange(hud["west"].Image.Top, 165, 167);
        Assert.InRange(hud["west"].Tint.A, 250, 255);
        Assert.True(hud["north"].Image.Left > 285 && hud["south"].Image.Left < 250);
        Assert.InRange(hud["east"].Tint.A, 65, 70);

        for (var i = 0; i < 720; i++)
        {
            var (x, z) = (MathF.Sin(i * MathF.PI / 360), -MathF.Cos(i * MathF.PI / 360));
            hud.Look = new Vector3(x, 0, z);
            hud.Tick();
            // Compass::Draw's centres and alphas.
            foreach (var (letter, dx, dy) in new[] { ("north", -x, z), ("south", x, -z), ("west", z, x), ("east", -z, -x) })
            {
                Assert.InRange(hud[letter].Image.Left - (271 + 25 * dx - 8), -0.26f, 0.01f);
                Assert.InRange(hud[letter].Image.Top - (199 + 25 * dy - 8), -0.26f, 0.01f);
                Alike(new Rgba(160, 160, 220, (byte)(160 - 95 * dy)), hud[letter].Tint);
            }
        }
        // Looking straight down is as looking north.
        Assert.Equal((0f, 0f), (TrekHudModel.HeadingOf(-Vector3.UnitY), TrekHudModel.HeadingOf(-Vector3.UnitZ)));
    }

    [Fact]
    public void ThePortraitsComeUpIn28TicksWithAFrameForEveryPlace()
    {
        var hud = new Hud(fixture.Data.Set);
        var tops = new List<float>();
        for (var i = 0; i < 30; i++)
        {
            hud.Tick();
            tops.Add(hud["frame", 0].Image.Top);
        }
        Assert.Equal(238, tops[0]);
        Assert.Equal(212, tops[13]);
        Assert.Equal([184, 184, 184], tops[27..]);
        // Four frames, 38 apart, and the one portrait, 30 square at (90, 190), as the capture has it.
        Assert.Equal([84, 122, 160, 198], Enumerable.Range(0, 4).Select(i => hud["frame", i].Image.Left));
        Assert.Equal(52 * 0.8f, hud["frame", 0].Image.Width, 0.001f);
        Assert.Equal(new MenuRect(90, 190, 120, 220), hud["portrait", 0].Image);
        Assert.Equal(new Rgba(255, 255, 255, 128), hud["portrait", 0].Tint);
        Assert.Single(hud.Run.Pieces, p => p.Element == "portrait");

        hud.Rules.PressB();
        hud.Tick(28);
        Assert.Equal(240, hud["frame", 0].Image.Top);

        // Turned back on their way, they keep their pace: up for 10 ticks, and down again in 10.
        hud.Rules.PressB();
        hud.Tick(10);
        Assert.Equal(220, hud["frame", 0].Image.Top);
        hud.Rules.PressB();
        hud.Tick(5);
        Assert.Equal(230, hud["frame", 0].Image.Top);
        hud.Tick(5);
        Assert.Equal(240, hud["frame", 0].Image.Top);
    }

    /// <summary>The minimap's box and the plan in it turn back together.</summary>
    [Fact]
    public void AMinimapTurnedBackHalfWayKeepsItsPieceInItsBox()
    {
        var hud = new Hud(fixture.Data.Set, 4, isOutdoors: false);
        hud.Tick(80);
        Assert.True(hud.Rules.Minimap.Showing);
        var there = Now();
        hud.Rules.PressB();
        List<string> ways = [there];
        for (var i = 0; i < 12; i++)
        {
            hud.Tick();
            ways.Add(Now());
        }
        Assert.Equal(13, ways.Distinct().Count());
        hud.Rules.PressB();
        for (var i = 11; i >= 0; i--)
        {
            hud.Tick();
            Assert.Equal(ways[i], Now());
        }

        string Now() => $"{hud["minimap"].Image} {hud["plan"].Inside} {string.Join(' ', hud.Map.Select(p => p.Place))}";
    }

    /// <summary>In every map set that has a minimap, whole and small, from each of its chunks: where the box and the player's piece are.</summary>
    [Fact]
    public void TheMinimapIsWhere10HasItWholeAndSmall()
    {
        var (plugins, shown) = (fixture.Data.Set, 0);
        foreach (var set in plugins.All<MapSetRecord>(RecordTypes.MapSet).Where(s => s.Minimap is not null))
        {
            var hud = new Hud(plugins, int.Parse(set.Id.Key), isOutdoors: false);
            foreach (var chunk in plugins.All<ChunkRecord>(RecordTypes.Chunk).Where(c => c.MapSet == set.Id && set.Minimap!.Sections.Any(s => (s.Row, s.Column) == (c.Row, c.Column))))
            {
                hud.Chunk = chunk;
                foreach (var isWhole in new[] { true, false })
                {
                    hud.Rules.Raise(isWhole);
                    hud.Tick(80);
                    // A rule may have none for where he stands.
                    if (!hud.Rules.Minimap.Showing)
                        continue;
                    shown++;
                    var (left, top, size) = isWhole ? (177, 52, 120) : (237, 163, 60);
                    var border = isWhole ? 16 : 8;
                    Assert.Equal(new MenuRect(left - border, top - border, left + size + border, top + size + border), hud["minimap"].Image);
                    // The plan's last row and column are in it.
                    Assert.Equal(new MenuRect(left, top, left + size + 1, top + size + 1), hud["plan"].Inside);
                    Assert.Equal(hud["plan"].Inside, hud["plan_edges"].Image);
                    var section = set.Minimap!.Sections[hud.Rules.Minimap.Section!.Value];
                    var (width, height) = plugins.ImageSize(section.Image);
                    var (x, y) = isWhole ? (left + section.X, top + section.Y) : (left + size / 2 - (width >> 1), top + size / 2 - (height >> 1));
                    Assert.Contains(hud.Map, p => p == new MenuMapPiece(section.Image, new MenuRect(x, y, x + width, y + height), new Rgba(155, 155, 155, 255)));
                }
            }
        }
        Assert.True(shown > 250, $"{shown}");
    }

    [Theory]
    [InlineData("Original", 427, 240)]
    [InlineData("Smaller", 640, 360)]
    [InlineData("Smallest", 853, 480)]
    public void OnAnotherScreenEachKeepsToItsCorner(string style, int width, int height)
    {
        var hud = new Hud(fixture.Data.Set, style: style, width: width);
        hud.Tick(30);
        Assert.Equal((19f, height - 71f), At(hud["sundial"]));
        Assert.Equal((width - 79f, height - 71f), At(hud["compass"]));
        Assert.Equal(((width - 320) / 2 + 84f, height - 56f), At(hud["frame", 0]));
    }

    /// <summary>With the camera turning and the sun going round, a frame of the HUD neither lays out nor allocates.</summary>
    [Fact]
    public void AFrameOfItAllocatesNothingAsTheCameraTurns()
    {
        var hud = new Hud(fixture.Data.Set);
        hud.Tick(200);
        Turn(100);
        var (layouts, before) = (hud.Run.Layouts, GC.GetAllocatedBytesForCurrentThread());
        Turn(5000);
        Assert.Equal((layouts, 0), (hud.Run.Layouts, GC.GetAllocatedBytesForCurrentThread() - before));

        void Turn(int frames)
        {
            for (var i = 0; i < frames; i++)
            {
                hud.Look = Vector3.Transform(hud.Look, Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.01f));
                hud.Game.Clock.Step();
                hud.Run.Update();
            }
        }
    }

    /// <summary>What the party has seen is the rules', whatever the menu shows of it.</summary>
    [Fact]
    public void AModThatHidesTheMinimapLeavesItsPiecesSeen()
    {
        var hidden = PluginSet.Load([fixture.Data.Dir, _temp.Mod("mymod", """{ "patch": "aidyn:menu/trek_hud", "elements": { "minimap": null, "plan": null, "plan_edges": null } }""")]);
        Assert.Empty(hidden.ValidateHeld().Problems);
        Assert.Equal(Seen(fixture.Data.Set, isShown: true), Seen(hidden, isShown: false));

        static string Seen(PluginSet plugins, bool isShown)
        {
            var hud = new Hud(plugins, 4, isOutdoors: false);
            foreach (var chunk in plugins.All<ChunkRecord>(RecordTypes.Chunk).Where(c => c.MapSet == hud.Chunk.MapSet).Take(12))
            {
                hud.Chunk = chunk;
                hud.Tick(4);
                Assert.Equal(isShown && hud.Rules.Minimap.Showing, hud.Map.Count > 0);
            }
            var seen = hud.Game.Save().Minimaps;
            Assert.NotEmpty(seen.SelectMany(m => m.Seen));
            return string.Join("; ", seen.Select(m => $"{m.MapSet}: {string.Join(",", m.Seen)}"));
        }
    }

    // ---- docs/modding.md's own HUD -------------------------------------------------------------------------------------------

    private static string Guide(string heading)
    {
        var guide = File.ReadAllText(Path.Combine(TestRoms.RepoRoot(), "docs", "modding.md")).ReplaceLineEndings("\n");
        var from = guide.IndexOf($"\n### {heading}\n", StringComparison.Ordinal);
        return guide[from..guide.IndexOf("\n### ", from + 1, StringComparison.Ordinal)];
    }

    private PluginSet Own()
    {
        var section = Guide("A HUD of your own");
        var from = section.IndexOf("```jsonc\n", StringComparison.Ordinal) + 9;
        var set = PluginSet.Load([fixture.Data.Dir, _temp.Mod("mymod", section[from..section.IndexOf("\n```", from, StringComparison.Ordinal)])]);
        Assert.Empty(set.ValidateHeld().Problems);
        return set;
    }

    private static string[] Buttons(MenuPiece piece) => [.. piece.Text!.Insets.Select(i => piece.Buttons[i.Inset].Name)];

    [Fact]
    public void TheGuidesHudHasThePartyInOneFrameAndTheButtonsInItsHints()
    {
        var hud = new Hud(Own(), width: 640);
        hud.Tick(40);
        // 360 tall whichever style is picked: the first, here.
        Assert.Equal((360, 1.0f), (hud.Run.Height, hud.Run.Scale));
        var frame = hud["party"].Box;
        // Alaron alone: 48 of portrait, 6 of margins and 10 of padding, in the middle, 10 off the foot.
        Assert.Equal(new MenuRect(288, 270, 352, 350), new MenuRect(frame.Left, 270, frame.Right, frame.Bottom));
        var face = Assert.Single(hud.Run.Pieces, p => p.Element == "face");
        Assert.Equal((296f, 344f), (hud["face", 0].Box.Left, hud["face", 0].Box.Right));
        Assert.Equal(new MenuRect(hud["face", 0].Box.Left + 2, hud["face", 0].Box.Top + 2, hud["face", 0].Box.Right - 2, hud["face", 0].Box.Bottom - 2), hud["face", 0].Image);
        Assert.NotNull(face.Image);
        Assert.Equal(46, hud["health", 0].Box.Width);
        Assert.Equal(["key.wasd", "mouse.move", "key.space", "key.backspace", "key.ctrl", "key.wasd", "key.enter"], Buttons(hud.Run.Pieces.First(p => p.Element == "hints")));

        hud.Run.Prompts.Device = ControlDevice.Controller;
        hud.Tick();
        var hints = hud.Run.Pieces.First(p => p.Element == "hints");
        Assert.Equal(["pad.left_stick", "pad.right_stick", "pad.a", "pad.b", "pad.lt", "pad.left_stick", "pad.start"], Buttons(hints));
        Assert.Equal(new Rgba(130, 230, 120, 255), hints.Buttons.First(b => b.Name == "pad.a").Color);
        Assert.All(hints.Buttons, b => Assert.NotNull(b.Cap?.Box));

        hud.Rules.PressB();
        hud.Tick(28);
        Assert.True(hud["party"].Box.Top >= 360);
    }

    [Fact]
    public void TheGuidesHudHasTheSunAtItsTopAtNoonAndTheLettersGoRound()
    {
        var hud = new Hud(Own(), width: 640);
        hud.Tick();
        Assert.False(hud.Has("minimap"));
        var (ring, north, south) = (hud["compass"].Image, hud["north"], hud["south"]);
        Assert.Equal((ring.Left + ring.Right) / 2, (north.Image.Left + north.Image.Right) / 2, 0.01f);
        Assert.True(north.Image.Top < ring.Top && south.Image.Bottom > ring.Bottom);
        Assert.Equal((255, 60), (north.Tint.A, south.Tint.A));
        hud.Look = Vector3.UnitX;
        hud.Run.Update();
        Assert.True(hud["north"].Image.Left < ring.Left && hud["east"].Tint.A == 255);

        foreach (var (hour, x, y) in new[] { (0, 0, 26), (6, -26, 0), (12, 0, -26), (18, 26, 0) })
        {
            hud.Game.Clock.SetTimeOfDay(hour);
            hud.Run.Update();
            var (sun, dial) = (hud["sun"].Image, hud["sundial"].Image);
            Assert.Equal((dial.Left + dial.Right) / 2 + x, (sun.Left + sun.Right) / 2, 0.1f);
            Assert.Equal((dial.Top + dial.Bottom) / 2 + y, (sun.Top + sun.Bottom) / 2, 0.1f);
        }
    }

    [Fact]
    public void TheGuidesHudHasTheMinimapWhereThereIsOneAndAllocatesNothing()
    {
        var hud = new Hud(Own(), 4, width: 640, isOutdoors: false);
        hud.Tick(200);
        Assert.True(hud.Has("minimap") && !hud.Has("compass") && hud.Map.Count > 0);

        hud = new Hud(Own(), width: 640);
        hud.Tick(200);
        Turn(100);
        var (layouts, before) = (hud.Run.Layouts, GC.GetAllocatedBytesForCurrentThread());
        Turn(5000);
        Assert.Equal((layouts, 0), (hud.Run.Layouts, GC.GetAllocatedBytesForCurrentThread() - before));

        void Turn(int frames)
        {
            for (var i = 0; i < frames; i++)
            {
                hud.Look = Vector3.Transform(hud.Look, Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.01f));
                hud.Game.Clock.Step();
                hud.Run.Update();
            }
        }
    }

    /// <summary>The guide's table of buttons has every control there is, once.</summary>
    [Fact]
    public void TheGuideNamesEveryButton()
    {
        var rows = Guide("Buttons in a text").Split('\n').Where(l => l.StartsWith("| ", StringComparison.Ordinal)).Skip(2);
        var named = rows.SelectMany(r => r.Split('|')[2].Split(',')).Select(n => n.Trim().Trim('`')).ToList();
        Assert.Equal(MenuButtonNames.Actions.Select(a => a.Id), named);
    }
}
