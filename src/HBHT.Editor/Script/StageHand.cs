using System.Globalization;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// Works a cut-scene's page by its own mouse and keys, for a script that tries it unattended (<c>--hand</c>, docs/systems/editor.md#the-command-line): each step is the events that a person's would be.
/// Places are in the chunk that it's staged in.
/// </summary>
internal sealed class StageHand(ScriptView page, MainView main)
{
    private StageOutside View => page.Stage.Outside;

    private Viewport Window => page.GetViewport();

    /// <param name="steps">
    /// With semicolons between: <c>look FROM AT</c>, <c>line KEY</c>, <c>click WHAT</c>, <c>double WHAT</c>, <c>drag WHAT PLACE</c>, <c>hold WHAT PLACE</c>, <c>lift PIXELS</c>, <c>key F4</c>,
    /// <c>button TEXT</c>, <c>frame NAME</c> and <c>focus NAME</c>, which tick someone in the gallery of shots, <c>keep LEFT RIGHT</c> and <c>cross</c>, for its 180° line, <c>move N SECONDS</c>, what its shots do, <c>aim mark</c> and <c>aim person</c>, what they point at, <c>tilt DEGREES TIMES</c>, how high and how far off they are, <c>stop TRACK LINE</c>, <c>give FROM TO</c> and <c>copy FROM TO</c>, which drag a side track's ✕ or a line's shot on the cards, and with <c>hold</c> after them don't let go, <c>wait FRAMES</c>, <c>point N</c> and <c>shot N</c>, which point at one of its pictures and pick it, <c>stage N</c>, the one it's staged by, <c>spot CHUNK PLACE</c>, on the map that asks for one, <c>answer N</c>, the button of what's asked, and <c>picture FILE</c>, of its window. What's taken hold of is someone by name, with _ for a space, a mark by its number, or <c>dot</c>.
    /// </param>
    public async Task DoAsync(string steps)
    {
        foreach (var step in steps.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            await StepAsync(step.Split(' ', StringSplitOptions.RemoveEmptyEntries));
            await Frames(4);
            await main.SettledAsync();
            await Frames(2);
            GD.Print($"hand: {step}: {main.LastSaid}");
        }
    }

    private async Task StepAsync(string[] words)
    {
        switch (words[0])
        {
            case "look":
                View.LookFrom(Place(words[1]) + View.Origin, Place(words[2]) + View.Origin);
                break;
            case "line":
                page.ChooseLine(words[1]);
                break;
            case "click" or "double":
                var at = Of(words[1]);
                Press(at, true);
                Press(at, false);
                if (words[0] == "double")
                {
                    Press(at, true, twice: true);
                    Press(at, false);
                }
                break;
            case "drag" or "hold":
                await DragAsync(Of(words[1]), View.ScreenOf(Place(words[2])), words[0] == "drag");
                break;
            case "lift":
                await DragAsync(Of("dot"), Of("dot") - new Vector2(0, float.Parse(words[1], CultureInfo.InvariantCulture)), true);
                break;
            case "key":
                var names = words[1].Split('+');
                var key = new InputEventKey { Keycode = Enum.Parse<Key>(names[^1]), Pressed = true, ShiftPressed = names.Contains("Shift"), CtrlPressed = names.Contains("Ctrl") };
                View.GrabFocus();
                Window.PushInput(key);
                break;
            case "button":
                Find<Button>(page).First(b => b.IsVisibleInTree() && b.Text.StartsWith(string.Join(' ', words[1..]), StringComparison.Ordinal)).EmitSignal(BaseButton.SignalName.Pressed);
                break;
            case "stage":
                // The one under the picture that says which stage it's on.
                var stages = Find<OptionButton>(page.Stage.Strip).First();
                stages.Select(int.Parse(words[1], CultureInfo.InvariantCulture) - 1);
                stages.EmitSignal(OptionButton.SignalName.ItemSelected, stages.Selected);
                break;
            case "spot":
                // On the map that asks where the scene happens: it's looked at, clicked, and taken by "answer 1".
                var picker = Find<SpotPicker>(page.GetTree().Root).Last(d => d.Visible);
                await picker.Loaded;
                var spot = Place(words[2]);
                picker.Map.LookAt(HBHT.Plugins.RecordId.Parse(words[1]), spot);
                await Frames(3);
                var on = picker.Map.ScreenOf(HBHT.Plugins.RecordId.Parse(words[1]), spot);
                foreach (var isDown in new[] { true, false })
                    picker.PushInput(new InputEventMouseButton { Position = on, GlobalPosition = on, ButtonIndex = MouseButton.Left, Pressed = isDown, ButtonMask = isDown ? MouseButtonMask.Left : 0 });
                break;
            case "frame" or "focus":
                Gallery.Tick(string.Join(' ', words[1..]), words[0] == "focus");
                await Gallery.Taken;
                break;
            case "keep":
                Gallery.Keep(words.ElementAtOrDefault(1)?.Replace('_', ' '), words.ElementAtOrDefault(2)?.Replace('_', ' '));
                await Gallery.Taken;
                break;
            case "move":
                Gallery.Move(int.Parse(words[1], CultureInfo.InvariantCulture) - 1, double.Parse(words[2], CultureInfo.InvariantCulture));
                await Gallery.Taken;
                break;
            case "wait":
                await Frames(int.Parse(words[1], CultureInfo.InvariantCulture));
                break;
            case "cross":
                Gallery.Crosses.ButtonPressed = !Gallery.Crosses.ButtonPressed;
                await Gallery.Taken;
                break;
            case "point" or "shot":
                await Gallery.Taken;
                Gallery.Cells[int.Parse(words[1], CultureInfo.InvariantCulture) - 1].EmitSignal(words[0] == "point" ? Control.SignalName.MouseEntered : BaseButton.SignalName.Pressed);
                break;
            case "aim":
                Gallery.Aim(words[1] == "mark");
                await Gallery.Taken;
                break;
            case "tilt":
                Gallery.Wish(words[1] == "-" ? null : float.Parse(words[1], CultureInfo.InvariantCulture), float.Parse(words[2], CultureInfo.InvariantCulture));
                await Gallery.Taken;
                break;
            case "stop" or "give" or "copy":
                // By the cards: a side track's ✕, or a line's shot, to another line.
                await Frames(20);
                var canvas = page.Canvas;
                var (taken, onto) = (canvas.HoldOf(words[1], words[0] == "stop") ?? throw new ArgumentException($"{words[1]} has nothing to take hold of."), canvas.ScreenOf(words[2], PieceKind.Text)!.Value.GetCenter());
                _copies = words[0] == "copy";
                await DragAsync(canvas.GlobalPosition + taken, canvas.GlobalPosition + onto, words.Length < 4);
                _copies = false;
                break;
            case "picture":
                if (Asked is ShotGallery gallery)
                    await gallery.Taken;
                await Frames(6);
                Asked.GetTexture().GetImage().SavePng(words[1]);
                break;
            case "answer":
                var dialog = Asked;
                GD.Print($"hand: asked: {dialog.DialogText}");
                if (dialog is SpotPicker)
                    dialog.GetOkButton().EmitSignal(BaseButton.SignalName.Pressed);
                else
                    Find<Button>(dialog, isInternal: true).Where(b => b.Visible && b.Text.Length > 0).ElementAt(int.Parse(words[1], CultureInfo.InvariantCulture) - 1).EmitSignal(BaseButton.SignalName.Pressed);
                break;
            default:
                throw new ArgumentException($"{words[0]} isn't something the hand does.");
        }
    }

    private bool _copies;

    private ShotGallery Gallery => (ShotGallery)Asked;

    private AcceptDialog Asked => Find<AcceptDialog>(page.GetTree().Root).Last(d => d.Visible);

    private async Task DragAsync(Vector2 from, Vector2 to, bool letsGo)
    {
        Press(from, true);
        const int Parts = 12;
        for (var i = 1; i <= Parts; i++)
        {
            var at = from.Lerp(to, (float)i / Parts);
            Window.PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at, Relative = (to - from) / Parts, ButtonMask = MouseButtonMask.Left, CtrlPressed = _copies });
            await Frames(1);
        }
        if (letsGo)
            Press(to, false);
    }

    private void Press(Vector2 at, bool isDown, bool twice = false) =>
        Window.PushInput(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = isDown, DoubleClick = twice, ButtonMask = isDown ? MouseButtonMask.Left : 0, CtrlPressed = _copies });

    private Vector2 Of(string what) => View.ScreenOf(what.Replace('_', ' ')) ?? throw new ArgumentException($"There's no {what} on the stage.");

    private static Vector3 Place(string text) => CommandLine.Floats(text) is [var x, var y, var z] ? new Vector3(x, y, z) : throw new ArgumentException($"{text} isn't a place.");

    private async Task Frames(int many) => await CommandLine.Frames(page, many);

    private static IEnumerable<T> Find<T>(Node node, bool isInternal = false) where T : Node => node.GetChildren(isInternal).SelectMany(c => (c is T found ? new[] { found } : []).Concat(Find<T>(c, isInternal)));
}
