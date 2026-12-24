using System.Globalization;
using HBHT.Core.Cinematics;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// Works a cinematic's timeline by its own mouse and keys, for a script that tries it unattended (<c>--hand</c>, docs/systems/editor.md#the-command-line): each step is the events that a person's would be.
/// </summary>
internal sealed class TimelineHand(TimelineView page, MainView main)
{
    private TimelineCanvas Canvas => page.Canvas;

    private CinematicLanes Lanes => Canvas.Lanes;

    /// <param name="steps">
    /// With semicolons between: <c>scrub TICK</c>, <c>cut SHOT</c>, the one before it on the music lane, <c>click WHAT</c>, <c>double WHAT</c>, <c>drag WHAT TICKS</c> and <c>hold WHAT TICKS</c>, by so many, <c>key Ctrl+Z</c>, <c>type WORDS</c>, <c>button WORDS</c>, by
    /// what's on it or the start of its tooltip, <c>menu WORDS</c>, of the menu that's up, or with <c>menu WHAT WORDS</c> of the one a right-click there brings, <c>pick WORDS</c>, from the list that's up, <c>play SECONDS</c>, <c>sweep TICKS</c>, which times showing one tick in so many, and
    /// <c>picture FILE</c>, of its window. What's taken hold of is <c>shot:2</c>, or <c>caption:2.1</c> or <c>fade:2.1</c>, by the shot and its place there, from 1, with <c>:start</c>, <c>:end</c> or <c>:full</c> after it for an edge.
    /// </param>
    public async Task DoAsync(string steps)
    {
        foreach (var step in steps.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var said = main.LastSaid;
            await StepAsync(step.Split(' ', 2));
            await Frames(4);
            await main.SettledAsync();
            await Frames(2);
            GD.Print($"hand: {step}: at {page.Tick}, on {page.Here?.ToString() ?? "nothing"}{(main.LastSaid == said ? "" : $", said: {main.LastSaid}")}");
        }
    }

    private async Task StepAsync(string[] step)
    {
        var what = step.Length > 1 ? step[1] : "";
        switch (step[0])
        {
            case "scrub":
                Lanes.Bring(Whole(what));
                var ruler = new Vector2(Lanes.X(Whole(what)) + (float)Lanes.Zoom / 2, CinematicLanes.RulerHigh / 2);
                Press(ruler, true);
                Press(ruler, false);
                break;
            case "click" or "double":
                var at = Of(what);
                Press(at, true);
                Press(at, false);
                if (step[0] == "double")
                {
                    Press(at, true, twice: true);
                    Press(at, false);
                }
                break;
            case "cut":
                var cut = Lanes.Cuts().First(c => c.Shot == Whole(what) - 1);
                var on = new Vector2(Lanes.X(cut.Tick), Lanes.TopOf(CinematicLane.Music) + CinematicLanes.MusicHigh / 2);
                Press(on, true);
                Press(on, false);
                break;
            case "drag" or "hold":
                var words = what.Split(' ');
                await DragAsync(Of(words[0]), Whole(words[1]), step[0] == "drag");
                break;
            case "key":
                var names = what.Split('+');
                Canvas.GetViewport().PushInput(new InputEventKey { Keycode = Enum.Parse<Key>(names[^1]), Pressed = true, ShiftPressed = names.Contains("Shift"), CtrlPressed = names.Contains("Ctrl"), AltPressed = names.Contains("Alt") });
                break;
            case "type":
                foreach (var c in what)
                    Canvas.GetViewport().PushInput(new InputEventKey { Unicode = c, Pressed = true });
                break;
            case "button":
                Find<Button>(page).First(b => b.IsVisibleInTree() && !b.Disabled && (b.Text.StartsWith(what, StringComparison.Ordinal) || b.TooltipText.StartsWith(what, StringComparison.Ordinal))).EmitSignal(BaseButton.SignalName.Pressed);
                break;
            case "menu":
                if (what.Split(' ', 2) is [var over, var line] && over.Contains(':', StringComparison.Ordinal))
                {
                    Press(Of(over), true, button: MouseButton.Right);
                    await Frames(4);
                    what = line;
                }
                var menu = Find<PopupMenu>(page).Last(m => m.Visible);
                var item = Enumerable.Range(0, menu.ItemCount).First(i => menu.GetItemText(i).StartsWith(what, StringComparison.Ordinal));
                menu.EmitSignal(PopupMenu.SignalName.IdPressed, menu.GetItemId(item));
                menu.Hide();
                break;
            case "pick":
                var list = Find<PickList>(page).Last(l => l.Visible);
                var search = Find<LineEdit>(list).First();
                search.Text = what;
                search.EmitSignal(LineEdit.SignalName.TextChanged, what);
                await Frames(4);
                search.EmitSignal(LineEdit.SignalName.TextSubmitted, what);
                break;
            case "play":
                var (from, began) = (page.Tick, System.Diagnostics.Stopwatch.StartNew());
                page.Play();
                var started = began.Elapsed.TotalMilliseconds;
                await page.ToSignal(page.GetTree().CreateTimer(double.Parse(what, CultureInfo.InvariantCulture)), SceneTreeTimer.SignalName.Timeout);
                var heard = page.Sounds;
                page.Hold();
                GD.Print(string.Create(CultureInfo.InvariantCulture, $"hand: {page.Tick - from} ticks in {began.Elapsed.TotalSeconds:0.00} s, begun in {started:0} ms, sounding {heard?.ToString() ?? "nothing"}"));
                break;
            case "sweep":
                // How long each tick's picture takes, over all of it.
                var took = new List<double>();
                for (var tick = 0; tick < Lanes.Timeline!.Length; tick += Whole(what))
                {
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    page.GoToTick(tick);
                    took.Add(watch.Elapsed.TotalMilliseconds);
                    await Frames(1);
                }
                took.Sort();
                GD.Print(string.Create(CultureInfo.InvariantCulture, $"hand: {took.Count} ticks shown, {took[took.Count / 2]:0.0} ms in the middle, {took[took.Count * 99 / 100]:0.0} ms for one in a hundred, {took[^1]:0.0} ms at most"));
                break;
            case "picture":
                await Frames(6);
                (Find<PickList>(page).LastOrDefault(l => l.Visible)?.GetViewport() ?? page.GetViewport()).GetTexture().GetImage().SavePng(what);
                break;
            default:
                throw new ArgumentException($"{step[0]} isn't something the hand does.");
        }
    }

    private async Task DragAsync(Vector2 from, int ticks, bool letsGo)
    {
        var to = from + new Vector2((float)(ticks * Lanes.Zoom), 0);
        Press(from, true);
        const int Parts = 12;
        for (var i = 1; i <= Parts; i++)
        {
            var at = Canvas.GlobalPosition + from.Lerp(to, (float)i / Parts);
            Canvas.GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at, Relative = (to - from) / Parts, ButtonMask = MouseButtonMask.Left });
            await Frames(1);
        }
        if (letsGo)
            Press(to, false);
    }

    private void Press(Vector2 at, bool isDown, bool twice = false, MouseButton button = MouseButton.Left)
    {
        at += Canvas.GlobalPosition;
        Canvas.GetViewport().PushInput(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = button, Pressed = isDown, DoubleClick = twice, ButtonMask = isDown ? MouseButtonMask.Left : 0 });
    }

    /// <summary>Where something is on the timeline, scrolled to where it can be seen.</summary>
    private Vector2 Of(string what)
    {
        var parts = what.Split(':');
        var place = parts[1].Split('.').Select(Whole).ToList();
        var lane = parts[0] switch { "shot" => CinematicLane.Shots, "caption" => CinematicLane.Captions, "fade" => CinematicLane.Fades, "music" => CinematicLane.Music, _ => throw new ArgumentException($"{parts[0]} isn't on a timeline.") };
        var bar = Lanes.BarOf(new CinematicPick(lane, place[0] - 1, place.Count > 1 ? place[1] - 1 : 0)) ?? throw new ArgumentException($"There's no {what}.");
        var edge = parts.ElementAtOrDefault(2);
        Canvas.Bring(edge == "end" ? bar.End : edge == "full" ? bar.Full : bar.First);
        var (x, y, width, height) = Lanes.PlaceOf(bar);
        return new Vector2(edge switch { "start" => x + 1, "end" => x + width - 1, "full" => Lanes.X(bar.Full), _ => x + Math.Min(width / 2, 60) }, y + height / 2);
    }

    private static int Whole(string text) => int.Parse(text, CultureInfo.InvariantCulture);

    private async Task Frames(int many) => await CommandLine.Frames(page, many);

    private static IEnumerable<T> Find<T>(Node node) where T : Node => node.GetChildren().SelectMany(c => (c is T found ? new[] { found } : []).Concat(Find<T>(c)));
}
