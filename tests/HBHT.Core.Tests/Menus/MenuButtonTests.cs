using HBHT.Core.Controls;
using HBHT.Core.Menus;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using static HBHT.Core.Tests.Menus.MenuWorld;

namespace HBHT.Core.Tests.Menus;

/// <summary>The buttons in a menu's text (docs/systems/menus.md#buttons-in-a-text). The test font has no capitals, so a button whose name is one is as wide as it's tall, 11.</summary>
public sealed class MenuButtonTests(MenuWorld world) : IClassFixture<MenuWorld>
{
    private readonly ControlBindings _bindings = Bound();

    // The font has no P, where Backspace, its own, has letters.
    private static ControlBindings Bound()
    {
        var bindings = new ControlBindings();
        bindings.Rebind(GameControls.Portraits, ControlDevice.Keyboard, "Key:P");
        return bindings;
    }

    private (MenuRun Run, ButtonPrompts Prompts) Run(MenuElement element, TestModel? model = null)
    {
        var prompts = new ButtonPrompts(() => _bindings);
        var run = new MenuRun(world.Set, model ?? new TestModel(), Menu(("a", element with { Look = Look })), prompts: prompts);
        run.Resize(320, 240);
        run.Update();
        return (run, prompts);
    }

    private static MenuElement Words(string text) => new(Text: text);

    private static string[] Shown(MenuRun run) => [.. run.Pieces[0].Text!.Insets.Select(i => run.Pieces[0].Buttons[i.Inset].Name)];

    [Fact]
    public void TheControlsATextCanNameAreTheGames() => Assert.Equal(GameControls.All.Select(c => (c.Id, c.Label)), MenuButtonNames.Actions);

    /// <summary>Whatever a control can be bound to on a controller or the mouse is among the names a look can give a picture.</summary>
    [Fact]
    public void EveryButtonHasAName()
    {
        string[] pads = ["A", "B", "X", "Y", "LB", "RB", "LS", "RS", "Start", "View", "Guide", "DPadUp", "DPadDown", "DPadLeft", "DPadRight"];
        string[] axes = ["LeftX-", "LeftX+", "LeftY-", "LeftY+", "RightX-", "RightX+", "RightY-", "RightY+", "LeftTrigger+", "RightTrigger+"];
        string[] sources = [InputSource.LeftStick, InputSource.RightStick, InputSource.DPad];
        string[] mouse = ["Left", "Right", "Middle", "X1", "X2", "WheelUp", "WheelDown"];
        var all = pads.Select(p => "Joy:" + p).Concat(axes.Select(a => "Axis:" + a)).Concat(sources).ToList();
        Assert.All(all.Concat(mouse.Select(m => "Mouse:" + m)), b => Assert.True(Binding.IsValid(b), b));
        Assert.Equal(MenuButtonNames.Pad.Order(), all.Select(Binding.ButtonOf).Order());
        Assert.Equal(MenuButtonNames.Mouse.Order(), mouse.Select(m => Binding.ButtonOf("Mouse:" + m)).Append(Binding.ButtonOf(InputSource.Mouse)).Order());
        Assert.Equal(["key.e", "key.1", "key.kp0", "key.bracketleft", "key.wasd", "key.arrows"], new[] { "Key:E", "Key:Key1", "Key:Kp0", "Key:Bracketleft", InputSource.Wasd, InputSource.Arrows }.Select(Binding.ButtonOf));
        Assert.All(GameControls.All.SelectMany(c => c.Keyboard.Concat(c.Controller)), b => Assert.Null(MenuButtonNames.Problem(Binding.ButtonOf(b))));
    }

    [Fact]
    public void AButtonStandsInItsWordAsALetterDoes()
    {
        var (run, _) = Run(Words("a {button.portraits}b"));
        var piece = Assert.Single(run.Pieces);
        // Both are 5 and 6 wide, and the space 3. The button is 11 tall, 2 more than the letters, so the line is 13.
        Assert.Equal([0, 19], piece.Text!.Glyphs.Select(g => g.X));
        Assert.Equal(new PlacedInset(0, 8, 0), Assert.Single(piece.Text.Insets));
        Assert.Equal((11, 11), (piece.Buttons[0].Width, piece.Buttons[0].Height));
        Assert.Equal((0, 0, 25, 13), (piece.Box.Left, piece.Box.Top, piece.Box.Right, piece.Box.Bottom));
    }

    /// <summary>The first that a control is bound to, on what was last used; the same button twice is one picture.</summary>
    [Fact]
    public void ItsTheFirstBoundOnWhatWasLastUsed()
    {
        var (run, prompts) = Run(Words("{button.use} {button.menu_accept} {button.move} {button.camera}"));
        Assert.Equal(["key.space", "key.space", "key.wasd", "mouse.move"], Shown(run));
        prompts.Device = ControlDevice.Controller;
        Assert.True(run.Update());
        // Both of the camera's sticks turn it, but the one that walks does only with Camera Hold.
        Assert.Equal(["pad.a", "pad.a", "pad.left_stick", "pad.right_stick"], Shown(run));
        Assert.Equal(3, run.Pieces[0].Buttons.Count);
    }

    [Fact]
    public void AControlBoundToNothingIsWhatItsCalled()
    {
        var (run, prompts) = Run(Words("{button.camera_left}"));
        Assert.Equal(["key.q"], Shown(run));
        prompts.Device = ControlDevice.Controller;
        run.Update();
        Assert.Empty(Shown(run));
        // "Camera Left" has two of the font's a and a space.
        Assert.Equal(5 + 5 + 3, run.Pieces[0].Box.Right);
        _bindings.Rebind(GameControls.CameraLeft, ControlDevice.Controller, "Joy:LS");
        Assert.True(run.Update());
        Assert.Equal(["pad.ls"], Shown(run));
    }

    [Fact]
    public void ItsLaidOutAgainOnlyAsAButtonMayHaveChanged()
    {
        var (run, prompts) = Run(Words("{button.use}"));
        var (plain, others) = Run(Words("a"));
        Assert.False(run.Update());
        _bindings.Rebind(GameControls.Use, ControlDevice.Keyboard, "Key:F");
        Assert.True(run.Update());
        Assert.Equal(["key.f"], Shown(run));
        prompts.Device = others.Device = ControlDevice.Controller;
        Assert.True(run.Update());
        Assert.False(plain.Update());
        Assert.Equal((3, 1), (run.Layouts, plain.Layouts));
        prompts.Device = ControlDevice.Controller;
        for (var i = 0; i < 100; i++)
            run.Update();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
            run.Update();
        Assert.Equal((3, 0), (run.Layouts, GC.GetAllocatedBytesForCurrentThread() - before));
    }

    [Fact]
    public void ItWrapsWithItsWord()
    {
        // 5 + 3 + the word's 5 and 11, which is 24.
        var (run, _) = Run(Words("a a{button.portraits}") with { Width = MenuSize.Pixels(23), Wrap = true });
        Assert.Equal(new PlacedInset(0, 5, 13), Assert.Single(run.Pieces[0].Text!.Insets));
        Assert.Equal(26, run.Pieces[0].Box.Bottom);
        (run, _) = Run(Words("a a{button.portraits}") with { Width = MenuSize.Pixels(24), Wrap = true });
        Assert.Equal(new PlacedInset(0, 13, 0), Assert.Single(run.Pieces[0].Text!.Insets));
    }

    [Fact]
    public void ItsCutShortWholeAndLinedUp()
    {
        var (run, _) = Run(Words("a{button.portraits}aaaa") with { Width = MenuSize.Pixels(22), Ellipsis = true });
        // The font has no full stop, so what's left is what fits.
        Assert.Equal((1, 2), (run.Pieces[0].Text!.Insets.Count, run.Pieces[0].Text!.Glyphs.Count));
        (run, _) = Run(Words("a{button.portraits}") with { Width = MenuSize.Pixels(15), Ellipsis = true });
        Assert.Empty(run.Pieces[0].Text!.Insets);
        foreach (var (align, at) in new[] { (MenuTextAlign.Center, 42), (MenuTextAlign.Right, 84) })
        {
            (run, _) = Run(Words("aaa\na{button.portraits}") with { Width = MenuSize.Pixels(100), TextAlign = align });
            Assert.Equal(new PlacedInset(0, at + 5, 13), Assert.Single(run.Pieces[0].Text!.Insets));
            Assert.Equal(at, run.Pieces[0].Text!.Glyphs.Last().X);
        }
        (run, _) = Run(Words("{button.portraits}") with { Width = MenuSize.Pixels(100), TextAlign = MenuTextAlign.Right });
        Assert.Equal(89, Assert.Single(run.Pieces[0].Text!.Insets).X);
    }

    /// <summary>A long key's name is as wide as it needs, with a quarter of the height by it on either side.</summary>
    [Fact]
    public void ALongKeysNameWidensIt()
    {
        _bindings.Rebind(GameControls.Use, ControlDevice.Keyboard, "Key:Scrolllock");
        var button = Assert.Single(Run(Words("{button.use}")).Run.Pieces[0].Buttons);
        // Of "Scroll Lock" the font has the c, twice, and the space.
        Assert.Equal((4 + 3 + 4 + 6, 11, 3, 1), (button.Width, button.Height, button.TextX, button.TextY));
        Assert.Equal((null, null), (button.Image, button.Cap));
    }

    [Fact]
    public void ALookSaysHowTheyreDrawn()
    {
        using var temp = new TempPlugins();
        var set = PluginSet.Load([world.Folder, temp.Mod("mymod", """
            [{ "id": "mymod:menulook/hint", "color": [9, 9, 9, 255], "buttons": { "cap": "mymod:menulook/cap", "height": 20, "pictures": { "pad.a": "aidyn:image/0x0001" }, "colors": { "pad.b": [255, 0, 0, 255] } } },
             { "id": "mymod:menulook/cap", "color": [1, 2, 3, 255], "box": { "fill": [0, 0, 0, 255] } }]
            """)]);
        Assert.DoesNotContain(set.ValidateHeld().Problems, p => p.Record.Namespace == "mymod");
        var run = new MenuRun(set, new TestModel(), Menu(("a", Words("a{button.use}\n{button.portraits}{button.pause}") with { Look = RecordId.Parse("mymod:menulook/hint") })),
            prompts: new ButtonPrompts { Device = ControlDevice.Controller });
        run.Resize(320, 240);
        run.Update();
        var piece = run.Pieces[0];
        // The picture is 40 by 30, so 27 by 20 here, and the lines are 22 apart, 11 more than without, with their letters in the middle.
        Assert.Equal([(27, 20, Big), (20, 20, null), (20, 20, (RecordId?)null)], piece.Buttons.Select(b => (b.Width, b.Height, b.Image)));
        Assert.Equal([new PlacedInset(0, 5, 0), new PlacedInset(1, 0, 22), new PlacedInset(2, 20, 22)], piece.Text!.Insets);
        Assert.Equal((6, 44), (Assert.Single(piece.Text.Glyphs).Y, piece.Text.Height));
        Assert.Equal([null, new Rgba(255, 0, 0, 255), new Rgba(1, 2, 3, 255)], piece.Buttons.Select(b => b.Color));
        Assert.Equal([false, true, true], piece.Buttons.Select(b => b.Cap is not null));
    }
}
