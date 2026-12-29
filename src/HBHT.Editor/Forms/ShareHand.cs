using System.Globalization;
using HBHT.Plugins.Forms;
using HBHT.Views;
using Godot;

namespace HBHT.Editor;

/// <summary>Works the picture of a place in an animation (<see cref="SharePopup"/>) by its own mouse and keys, for a script that tries it unattended (<c>--field</c> with <c>--hand</c>, docs/systems/editor.md#the-command-line).</summary>
internal sealed class ShareHand(FieldsPage page, string field, MainView main)
{
    private SharePopup? _popup;

    /// <param name="steps">
    /// With semicolons between: <c>open</c>, <c>drag FROM TO</c>, each a share of the bar, <c>key Right</c>, <c>loop</c>, <c>play</c>, <c>wait SECONDS</c>, <c>picture FILE</c>, of the picture alone, and <c>close</c>.
    /// </param>
    public async Task DoAsync(string steps)
    {
        foreach (var step in steps.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var words = step.Split(' ');
            await StepAsync(words[0], words[1..]);
            await CommandLine.Frames(page, 4);
            GD.Print($"hand: {step}: {(_popup is { } up ? Find<Label>(up).Last().Text : page.Fields.Form.At(PathOf())?.Value?.ToJsonString() ?? "not set")}");
        }
    }

    private FieldPath PathOf() => FieldPath.Find(field, page.Fields.Form.Json!, page.Fields.Form.Type.Type);

    private async Task StepAsync(string does, string[] what)
    {
        switch (does)
        {
            case "open":
                _popup = (page.Fields.ShareAt(PathOf()) ?? throw new ArgumentException($"{field} isn't a place in an animation.")).Open();
                await page.ToSignal(page.GetTree().CreateTimer(1.5), SceneTreeTimer.SignalName.Timeout);
                break;
            case "drag":
                var bar = Find<ShareBar>(_popup!).First();
                var (from, to) = (At(bar, what[0]), At(bar, what[1]));
                _popup!.PushInput(new InputEventMouseButton { Position = from, GlobalPosition = from, ButtonIndex = MouseButton.Left, ButtonMask = MouseButtonMask.Left, Pressed = true }, true);
                _popup.PushInput(new InputEventMouseMotion { Position = to, GlobalPosition = to, ButtonMask = MouseButtonMask.Left }, true);
                _popup.PushInput(new InputEventMouseButton { Position = to, GlobalPosition = to, ButtonIndex = MouseButton.Left }, true);
                break;
            case "key":
                _popup!.PushInput(new InputEventKey { Keycode = Enum.Parse<Key>(what[0]), Pressed = true });
                break;
            case "loop":
                var loops = Find<CheckBox>(_popup!).First(b => b.Text == "Loop");
                loops.ButtonPressed = !loops.ButtonPressed;
                break;
            case "play":
                Find<Button>(_popup!).First(b => b.TooltipText.StartsWith("Play it", StringComparison.Ordinal)).EmitSignal(BaseButton.SignalName.Pressed);
                break;
            case "wait":
                await page.ToSignal(page.GetTree().CreateTimer(double.Parse(what[0], CultureInfo.InvariantCulture)), SceneTreeTimer.SignalName.Timeout);
                break;
            case "picture":
                await CommandLine.Frames(page, 6);
                _popup!.GetTexture().GetImage().SavePng(what[0]);
                break;
            case "close":
                _popup!.Hide();
                _popup = null;
                await main.SettledAsync();
                break;
            default:
                throw new ArgumentException($"{does} isn't something the hand does.");
        }
    }

    private static Vector2 At(ShareBar bar, string share) => bar.GlobalPosition + new Vector2(bar.Size.X * float.Parse(share, CultureInfo.InvariantCulture), bar.Size.Y / 2);

    private static IEnumerable<T> Find<T>(Node node) where T : Node => node.GetChildren(true).SelectMany(c => (c is T found ? new[] { found } : []).Concat(Find<T>(c)));
}
