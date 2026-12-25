using System.Globalization;
using HBHT.Views;
using Godot;

namespace HBHT.Editor;

/// <summary>Works a sound's page by its own mouse and keys, for a script that tries it unattended (<c>--hand</c>, docs/systems/editor.md#the-command-line).</summary>
internal sealed class SoundHand(SoundPage page, MainView main)
{
    /// <param name="steps">
    /// With semicolons between: <c>click SHARE</c>, so far along its shape, from 0 to 1, <c>button WORDS</c>, by what's on it, <c>key Ctrl+Z</c>, <c>drop FILE</c>, <c>answer N</c>, of what's asked, <c>wait SECONDS</c> and <c>picture FILE</c>.
    /// </param>
    public async Task DoAsync(string steps)
    {
        foreach (var step in steps.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var (said, words) = (main.LastSaid, step.Split(' ', 2));
            await StepAsync(words[0], words.Length > 1 ? words[1] : "");
            await CommandLine.Frames(page, 4);
            await main.SettledAsync();
            GD.Print(string.Create(CultureInfo.InvariantCulture, $"hand: {step}: at {page.Now:0.00}, {(page.IsPlaying ? "playing" : "still")}{(main.LastSaid == said ? "" : $", said: {main.LastSaid}")}"));
        }
    }

    private async Task StepAsync(string does, string what)
    {
        switch (does)
        {
            case "click":
                var canvas = Find<SoundCanvas>(page).First();
                var at = canvas.GlobalPosition + new Vector2(canvas.Size.X * float.Parse(what, CultureInfo.InvariantCulture), canvas.Size.Y / 2);
                foreach (var isDown in new[] { true, false })
                    page.GetViewport().PushInput(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = isDown }, true);
                break;
            case "button":
                var button = Find<Button>(page).First(b => b.IsVisibleInTree() && !b.Disabled && (b.Text.StartsWith(what, StringComparison.Ordinal) || b.TooltipText.StartsWith(what, StringComparison.Ordinal)));
                if (button.ToggleMode)
                    button.ButtonPressed = !button.ButtonPressed;
                else
                    button.EmitSignal(BaseButton.SignalName.Pressed);
                break;
            case "key":
                var parts = what.Split('+');
                page.GetViewport().PushInput(new InputEventKey { Keycode = Enum.Parse<Key>(parts[^1]), Pressed = true, CtrlPressed = parts.Contains("Ctrl"), ShiftPressed = parts.Contains("Shift") });
                break;
            case "drop":
                // It may ask, so it isn't waited for.
                _ = main.DropAsync([what]);
                await CommandLine.Frames(page, 20);
                break;
            case "answer":
                var dialog = Find<AcceptDialog>(page.GetTree().Root).Last(d => d.Visible);
                GD.Print($"hand: asked: {dialog.DialogText}");
                Find<Button>(dialog).Where(b => b.Visible && b.Text.Length > 0).ElementAt(int.Parse(what, CultureInfo.InvariantCulture) - 1).EmitSignal(BaseButton.SignalName.Pressed);
                break;
            case "wait":
                await page.ToSignal(page.GetTree().CreateTimer(double.Parse(what, CultureInfo.InvariantCulture)), SceneTreeTimer.SignalName.Timeout);
                break;
            case "picture":
                await CommandLine.Frames(page, 6);
                page.GetViewport().GetTexture().GetImage().SavePng(what);
                break;
            default:
                throw new ArgumentException($"{does} isn't something the hand does.");
        }
    }

    private static IEnumerable<T> Find<T>(Node node) where T : Node => node.GetChildren(true).SelectMany(c => (c is T found ? new[] { found } : []).Concat(Find<T>(c)));
}
