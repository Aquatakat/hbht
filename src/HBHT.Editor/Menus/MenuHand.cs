using System.Globalization;
using HBHT.Views;
using Godot;

namespace HBHT.Editor;

/// <summary>Works a menu's page by its own mouse and keys, for a script that tries it unattended (<c>--hand</c>, docs/systems/editor.md#the-command-line). Places are in the menus' pixels.</summary>
internal sealed class MenuHand(MenuPage page, MainView main)
{
    /// <param name="steps">
    /// With semicolons between: <c>point 160,210</c>, <c>click 160,210</c>, <c>wheel 160,210,2</c>, notches down, <c>pick NAME</c>, in the list, <c>situation KEY</c>, <c>pad</c>, <c>field PATH</c>, gone to, <c>type TEXT</c>, <c>key Ctrl+Z</c>,
    /// <c>choose WORDS</c>, in the drop-down that has the keys, <c>button WORDS</c>, by what's on it, <c>wait SECONDS</c> and <c>picture FILE</c>, of the window or the list that's open over it.
    /// </param>
    public async Task DoAsync(string steps)
    {
        foreach (var step in steps.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var (said, words) = (main.LastSaid, step.Split(' ', 2));
            await StepAsync(words[0], words.Length > 1 ? words[1] : "");
            await CommandLine.Frames(page, 4);
            await main.SettledAsync();
            GD.Print($"hand: {step}: {page.Says}{(main.LastSaid == said ? "" : $" Said: {main.LastSaid}")}");
        }
    }

    private async Task StepAsync(string does, string what)
    {
        switch (does)
        {
            case "point" or "click":
                var at = page.Preview.GlobalPosition + page.Preview.Here(CommandLine.Floats(what) is [var x, var y] ? new Vector2(x, y) : throw new ArgumentException($"{what} isn't a place."));
                page.GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, true);
                foreach (var isDown in does == "click" ? new[] { true, false } : [])
                    page.GetViewport().PushInput(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = isDown }, true);
                break;
            case "wheel":
                if (CommandLine.Floats(what) is not [var over, var down, var notches])
                    throw new ArgumentException($"{what} isn't a place and how many notches.");
                var there = page.Preview.GlobalPosition + page.Preview.Here(new Vector2(over, down));
                for (var i = Math.Abs(notches); i > 0; i--)
                    page.GetViewport().PushInput(new InputEventMouseButton { Position = there, GlobalPosition = there, ButtonIndex = notches > 0 ? MouseButton.WheelDown : MouseButton.WheelUp, Pressed = true, Factor = 1 }, true);
                break;
            case "pick":
                page.Pick(what);
                break;
            case "situation":
                if (!page.Situate(what))
                    throw new ArgumentException($"There's no situation {what}.");
                break;
            case "pad":
                page.ShowPad();
                break;
            case "field":
                page.PointAt(what);
                break;
            case "type":
                foreach (var letter in what)
                    Focused.PushInput(new InputEventKey { Unicode = letter, Pressed = true });
                break;
            case "key":
                var parts = what.Split('+');
                var to = Focused;
                foreach (var isDown in new[] { true, false })
                {
                    // The list it went to may be gone by the time it's let go of.
                    if (GodotObject.IsInstanceValid(to) && to.IsInsideTree())
                        to.PushInput(new InputEventKey { Keycode = Enum.Parse<Key>(parts[^1]), Pressed = isDown, CtrlPressed = parts.Contains("Ctrl"), ShiftPressed = parts.Contains("Shift") });
                }
                break;
            case "choose":
                // Picked as the drop-down's own list tells of it, as that hears no key that's not its window's.
                var choice = page.GetViewport().GuiGetFocusOwner() as OptionButton ?? throw new ArgumentException("The keys aren't on a drop-down.");
                choice.Select(Enumerable.Range(0, choice.ItemCount).First(i => choice.GetItemText(i) == what));
                choice.EmitSignal(OptionButton.SignalName.ItemSelected, choice.Selected);
                break;
            case "button":
                Nodes.FindAll<Button>(page).Where(b => b.IsVisibleInTree() && !b.Disabled).OrderBy(b => b.GlobalPosition.Y).First(b => b.Text.StartsWith(what, StringComparison.Ordinal))
                    .EmitSignal(BaseButton.SignalName.Pressed);
                break;
            case "wait":
                await page.ToSignal(page.GetTree().CreateTimer(double.Parse(what, CultureInfo.InvariantCulture)), SceneTreeTimer.SignalName.Timeout);
                break;
            case "picture":
                await CommandLine.Frames(page, 6);
                Focused.GetTexture().GetImage().SavePng(what);
                break;
            default:
                throw new ArgumentException($"{does} isn't something the hand does.");
        }
    }

    /// <summary>What the keys go to: a list that's open over the page, or its window.</summary>
    private Viewport Focused => Nodes.FindAll<Popup>(page.GetTree().Root).LastOrDefault(p => p.Visible) ?? page.GetViewport();
}
