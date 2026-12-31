using System.Globalization;
using HBHT.Core.Menus;
using HBHT.Views;
using Godot;

namespace HBHT.Editor;

/// <summary>Works a menu's page by its own mouse and keys, for a script that tries it unattended (<c>--hand</c>, docs/systems/editor.md#the-command-line). Places are in the menus' pixels.</summary>
internal sealed class MenuHand(MenuPage page, MainView main)
{
    /// <param name="steps">
    /// With semicolons between: <c>point 160,210</c>, <c>click 160,210</c>, <c>pick NAME</c>, in the list, <c>situation KEY</c>, <c>pad</c>, <c>use</c>, to have clicks press what is on the menu, <c>hit NAME</c>, an element pressed, <c>set NAME=VALUE</c>, <c>field PATH</c>, gone to, <c>type TEXT</c>, <c>key Ctrl+Z</c>,
    /// <c>drag 160,210 172,210</c>, with the left button, <c>grab Right 12,0</c>, a handle of what's picked, by its sides, <c>Padding.Left</c> or <c>Gap</c>, each with <c>free</c> after it for Alt and <c>stay</c> to go on holding it, <c>letgo</c>,
    /// <c>over NAME ON SECTION</c>, in the list, before it, on it or after it by −1, 0 or 1, and <c>drop</c> to let go there, <c>wheel 160,210,2</c>, notches down, or up for less than 0, with <c>ctrl</c> after it for that, <c>pan 12,0</c>, <c>nine 0 1,0.5</c>, one of nine points on the first square of them, <c>write TEXT</c>, in the window that asks something, and <c>ok</c>, <c>press Left</c> and <c>release Left</c>, a key,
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
            GD.Print($"hand: {step}: {page.Says}{(page.Why.Length == 0 ? "" : $" Under it: {page.Why}")}{(main.LastSaid == said ? "" : $" Said: {main.LastSaid}")}");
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
            case "drag" or "grab":
                var parts2 = what.Split(' ');
                var from = does == "drag" ? Place(parts2[0]) : page.Hand.Handles().First(h => Named(h.Grip) == parts2[0]).At;
                var to2 = does == "drag" ? Place(parts2[1]) : from + (Place(parts2[1]) - Place("0,0"));
                _isFree = parts2.Contains("free");
                Mouse(from, null);
                Mouse(from, true);
                // Some way at a time, as a hand does.
                var (slowest, all) = (TimeSpan.Zero, System.Diagnostics.Stopwatch.StartNew());
                for (var i = 1; i <= Steps; i++)
                {
                    var one = System.Diagnostics.Stopwatch.StartNew();
                    Mouse(from.Lerp(to2, i / (float)Steps), null);
                    // The first makes ready for the rest.
                    if (i > 2 && one.Elapsed > slowest)
                        slowest = one.Elapsed;
                    await CommandLine.Frames(page, 1);
                }
                GD.Print(string.Create(CultureInfo.InvariantCulture, $"hand: a step took {slowest.TotalMilliseconds:0.0} ms at most, and with the frame it's drawn in {all.Elapsed.TotalMilliseconds / Steps:0.0} on average"));
                if (!parts2.Contains("stay"))
                    Mouse(to2, false);
                _held = to2;
                break;
            case "letgo":
                Mouse(_held, false);
                break;
            case "over":
                var over = what.Split(' ');
                // Handed to the list as Godot would, which goes by where the real pointer is in what it asks as something's dragged.
                _carried = (page.OnList(over[1] == "-" ? "" : over[1], int.Parse(over[2], CultureInfo.InvariantCulture)), page.Carried(over[0]));
                page.CanDrop(_carried.At, _carried.What);
                break;
            case "drop":
                page.Drop(_carried.At, _carried.What);
                break;
            case "nine":
                var nine = what.Split(' ');
                var points = Nodes.FindAll<NinePoints>(page).Where(p => p.IsVisibleInTree()).ElementAt(int.Parse(nine[0], CultureInfo.InvariantCulture));
                var share = CommandLine.Floats(nine[1])!;
                var press = points.GlobalPosition + points.Size * (new Vector2(share[0], share[1]) * 0.8f + new Vector2(0.1f, 0.1f));
                foreach (var isDown in new[] { true, false })
                    page.GetViewport().PushInput(new InputEventMouseButton { Position = press, GlobalPosition = press, ButtonIndex = MouseButton.Left, Pressed = isDown }, true);
                break;
            case "write":
                _asks = ModDialogs.Type(what) as AcceptDialog ?? throw new ArgumentException("Nothing's being asked.");
                break;
            case "ok":
                _asks!.GetOkButton().EmitSignal(BaseButton.SignalName.Pressed);
                break;
            case "wheel":
                var turns = what.Split(' ');
                if (CommandLine.Floats(turns[0]) is not [var across, var below, var notches])
                    throw new ArgumentException($"{turns[0]} isn't a place and how many notches.");
                for (var i = Math.Abs(notches); i > 0; i--)
                    Push(new InputEventMouseButton { ButtonIndex = notches > 0 ? MouseButton.WheelDown : MouseButton.WheelUp, Pressed = true, Factor = 1, CtrlPressed = turns.Contains("ctrl") }, page.Preview.Here(new Vector2(across, below)));
                break;
            case "pan":
                var pan = Place(what) - Place("0,0");
                Push(new InputEventMouseButton { ButtonIndex = MouseButton.Middle, Pressed = true }, page.Preview.Size / 2);
                Push(new InputEventMouseMotion { Relative = pan }, page.Preview.Size / 2 + pan);
                Push(new InputEventMouseButton { ButtonIndex = MouseButton.Middle }, page.Preview.Size / 2 + pan);
                break;
            case "press" or "release":
                Focused.PushInput(new InputEventKey { Keycode = Enum.Parse<Key>(what), Pressed = does == "press" });
                break;
            case "pick":
                page.Pick(what);
                break;
            case "situation":
                if (!page.Situate(what))
                    throw new ArgumentException($"There's no situation {what}.");
                break;
            case "use":
                page.Play();
                break;
            case "hit":
                if (!page.Press(what))
                    throw new ArgumentException($"There's no {what} to press.");
                break;
            case "set":
                if (!page.Set(what))
                    throw new ArgumentException($"{what} can't be.");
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
                var button = Nodes.FindAll<Button>(page).Where(b => b.IsVisibleInTree() && !b.Disabled).OrderBy(b => b.GlobalPosition.Y).First(b => b.Text.StartsWith(what, StringComparison.Ordinal));
                if (button.ToggleMode)
                    button.ButtonPressed = !button.ButtonPressed;
                else
                    button.EmitSignal(BaseButton.SignalName.Pressed);
                break;
            case "wait":
                await page.ToSignal(page.GetTree().CreateTimer(double.Parse(what, CultureInfo.InvariantCulture)), SceneTreeTimer.SignalName.Timeout);
                break;
            case "picture":
                await CommandLine.Frames(page, 6);
                (_asks is not null && GodotObject.IsInstanceValid(_asks) && _asks.Visible ? _asks : Focused).GetTexture().GetImage().SavePng(what);
                break;
            default:
                throw new ArgumentException($"{does} isn't something the hand does.");
        }
    }

    private const int Steps = 12;

    private bool _isFree;
    private (Vector2 At, Variant What) _carried;
    private AcceptDialog? _asks;
    private Vector2 _held;

    private Vector2 Place(string what) => page.Preview.Here(CommandLine.Floats(what) is [var x, var y] ? new Vector2(x, y) : throw new ArgumentException($"{what} isn't a place."));

    private static string Named(MenuGrip grip) => grip.Kind switch { MenuGripKind.Side => grip.Sides.ToString().Replace(", ", "+", StringComparison.Ordinal), MenuGripKind.Gap => "Gap", var kind => $"{kind}.{grip.Sides}" };

    /// <summary>The left button, on the preview: pressed, let go of, or with null, only somewhere else.</summary>
    private void Mouse(Vector2 at, bool? isDown) =>
        Push(isDown is { } down ? new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down } : new InputEventMouseMotion { AltPressed = _isFree }, at);

    private void Push(InputEventMouse e, Vector2 at)
    {
        e.Position = e.GlobalPosition = page.Preview.GlobalPosition + at;
        page.GetViewport().PushInput(e, true);
    }

    /// <summary>What the keys go to: a list that's open over the page, or its window.</summary>
    private Viewport Focused => Nodes.FindAll<Popup>(page.GetTree().Root).LastOrDefault(p => p.Visible) ?? page.GetViewport();
}
