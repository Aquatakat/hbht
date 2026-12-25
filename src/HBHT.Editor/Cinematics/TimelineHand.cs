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
    /// With semicolons between: <c>scrub TICK</c>, <c>cut SHOT</c>, the one before it on the music lane, <c>meet SHOT</c>, where it meets the one before it on the shots', <c>click WHAT</c>, <c>double WHAT</c>, <c>drag WHAT TICKS</c> and <c>hold WHAT TICKS</c>, by so many, <c>key Ctrl+Z</c>, <c>type WORDS</c>, <c>button WORDS</c>, by
    /// what's on it or the start of its tooltip, <c>menu WORDS</c>, of the menu that's up, or with <c>menu WHAT WORDS</c> of the one a right-click there brings, <c>pick WORDS</c>, from the list that's up, <c>play SECONDS</c>, <c>sweep TICKS</c>, which times showing one tick in so many, and
    /// <c>picture FILE</c>, of its window. Of a composed shot's camera: <c>look EYE AIM</c> flies the picture to a view, or the one from outside where that's large, by the shot's own coordinates, <c>turn X Y</c> drags the large view by so many
    /// pixels, or with a button or a key before them, <c>Right</c> or <c>Ctrl</c>, <c>wheel N</c> turns the wheel there, <c>lens DEGREES</c> and <c>lean DEGREES</c> type in their boxes, <c>carry X Y</c> drags the key that's picked from outside and <c>lift Y</c>
    /// its dot, <c>on TICK</c> clicks a key there, <c>press KEY</c> is a key to whatever has the keys, and <c>answer N</c> picks an answer to what's asked. <c>out FILE</c> writes the shot out for Blender, and <c>bring FILE</c> drops a file on the window. Of its cast: <c>person KEY</c> clicks someone in the large view, with <c>+</c> before it adding them, <c>on KEY.TICK</c> a mark of whoever's chosen, <c>carry</c> and <c>lift</c> move the
    /// mark that's picked and <c>spin X Y</c> its dot for turning, <c>call NAME</c> gives them another name, <c>find WORDS</c> has the list that's up come to something and <c>leave</c> leaves it, <c>wait SECONDS</c> waits, <c>tell</c> says what's on their rows, and <c>page FILE</c> is a picture
    /// of the page with a list up. On the lanes <c>effect:KEY</c>, <c>air:TICK</c> and <c>flash:TICK</c> are of the shot whose lanes are shown, and <c>burst KEY</c> clicks an effect from outside. The cast are <c>who:KEY</c>, <c>mark:KEY.TICK</c>, <c>cue:KEY.TICK</c> and <c>hold:KEY.TICK</c>. What's taken hold of is <c>shot:2</c>, <c>key:2.60</c>, by the shot and the key's tick, <c>move:2</c>, the move its camera goes by, <c>dissolve:2</c>, its dissolving in, <c>shake:2.30</c>, the shake of its camera that begins at tick 30, or <c>caption:2.1</c> or <c>fade:2.1</c>, by the shot and its place there, from 1, with <c>:start</c>, <c>:end</c> or <c>:full</c> after it for an edge.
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
            case "meet":
                var meets = new Vector2(Lanes.X(Lanes.Timeline!.Shots[Whole(what) - 1].First), Lanes.TopOf(CinematicLane.Shots) + CinematicLanes.MeetsAt);
                Press(meets, true);
                Press(meets, false);
                break;
            case "drag" or "hold":
                var words = what.Split(' ');
                await DragAsync(Of(words[0]), Whole(words[1]), step[0] == "drag");
                break;
            case "key":
                Push(what);
                break;
            case "out":
                await page.WriteOutAsync(Lanes.Camera!.Shot, what);
                break;
            case "bring":
                // As dropping it does, which may ask, so it isn't waited for.
                _ = main.DropAsync([what]);
                await Frames(20);
                break;
            case "press":
                Push(what);
                break;
            case "look":
                var (eye, aim) = (Place(what.Split(' ')[0]) + page.Origin, Place(what.Split(' ')[1]) + page.Origin);
                if (page.Pane.IsOutside)
                    page.Pane.Outside.LookFrom(eye.ToGodot(), aim.ToGodot());
                else
                    page.Pane.FlyFrom(new ShotView(eye, aim, page.Pane.Flight?.Fov ?? ShotPlay.UsualFov, page.Pane.Flight?.Roll ?? 0));
                break;
            case "turn":
                var turns = what.Split(' ');
                await DragAsync(page.Pane.Middle, page.Pane.Middle + new Vector2(Whole(turns[^2]), Whole(turns[^1])), true, turns[0] == "Right" ? MouseButton.Right : MouseButton.Left, turns[0] == "Ctrl");
                break;
            case "wheel":
                for (var i = 0; i < Math.Abs(Whole(what)); i++)
                {
                    PressAt(page.Pane.Middle, true, button: Whole(what) > 0 ? MouseButton.WheelUp : MouseButton.WheelDown);
                    PressAt(page.Pane.Middle, false, button: Whole(what) > 0 ? MouseButton.WheelUp : MouseButton.WheelDown);
                }
                break;
            case "lens" or "lean":
                Find<SpinBox>(page).First(b => b.Prefix.Equals(step[0], StringComparison.OrdinalIgnoreCase)).Value = double.Parse(what, CultureInfo.InvariantCulture);
                break;
            case "on":
                var handle = (what.Split('.') is [var whose, var when] ? page.Pane.Outside.ScreenOfMark(whose, Whole(when)) : page.Pane.Outside.ScreenOf(Whole(what))) ?? throw new ArgumentException($"There's no key at {what} in sight.");
                PressAt(handle, true);
                PressAt(handle, false);
                break;
            case "burst":
                var burst = page.Pane.Outside.ScreenOfEffect(what) ?? throw new ArgumentException($"{what} isn't in sight.");
                PressAt(burst, true);
                PressAt(burst, false);
                break;
            case "carry" or "lift" when page.Here is { Lane: CinematicLane.Effects }:
                var its = page.Pane.Outside.ScreenOfEffect(null, step[0] == "lift") ?? throw new ArgumentException("No effect's chosen.");
                var far = what.Split(' ').Select(Whole).ToList();
                await DragAsync(its, its + (step[0] == "lift" ? new Vector2(0, -far[0]) : new Vector2(far[0], far[1])), true);
                break;
            case "carry" or "lift" or "spin" when page.Here is { Lane: CinematicLane.Cast }:
                var mark = page.Pane.Outside.ScreenOfMark(null, 0, step[0] switch { "lift" => "lift", "spin" => "turn", _ => "" }) ?? throw new ArgumentException("No mark's picked.");
                var off = what.Split(' ').Select(Whole).ToList();
                await DragAsync(mark, mark + (step[0] == "lift" ? new Vector2(0, -off[0]) : new Vector2(off[0], off[1])), true);
                break;
            case "person":
                var person = page.Pane.ScreenOf(what.TrimStart('+')) ?? throw new ArgumentException($"{what} isn't in sight.");
                PressAt(person, true, shift: what.StartsWith('+'));
                PressAt(person, false, shift: what.StartsWith('+'));
                break;
            case "call":
                var box = Find<LineEdit>(page).First(l => l.IsVisibleInTree() && l.TooltipText.StartsWith("What the shot calls them", StringComparison.Ordinal));
                box.Text = what;
                box.EmitSignal(LineEdit.SignalName.TextSubmitted, what);
                break;
            case "find":
                // Has the list that's up come to what it finds, without picking it.
                var looked = Find<LineEdit>(Find<PickList>(page).Last(l => l.Visible)).First();
                looked.Text = what;
                looked.EmitSignal(LineEdit.SignalName.TextChanged, what);
                break;
            case "wait":
                await page.ToSignal(page.GetTree().CreateTimer(double.Parse(what, CultureInfo.InvariantCulture)), SceneTreeTimer.SignalName.Timeout);
                break;
            case "leave":
                Find<PickList>(page).Last(l => l.Visible).Hide();
                break;
            case "tell":
                GD.Print($"hand: cast: {string.Join(" | ", (Lanes.Cast?.Lanes ?? []).Select(l => $"{l.Key}: {string.Join(" ", l.All.Select(a => $"{a.Part} {a.Tick}"))}"))}");
                break;
            case "page":
                await Frames(6);
                page.GetViewport().GetTexture().GetImage().SavePng(what);
                break;
            case "carry" or "lift":
                var held = page.Pane.Outside.ScreenOf(step[0] == "lift" ? null : page.Pane.Outside.Picked) ?? throw new ArgumentException("No key's picked.");
                var by = what.Split(' ');
                await DragAsync(held, held + (step[0] == "lift" ? new Vector2(0, -Whole(by[0])) : new Vector2(Whole(by[0]), Whole(by[1]))), true);
                break;
            case "answer":
                var dialog = Find<AcceptDialog>(page.GetTree().Root).Last(d => d.Visible);
                GD.Print($"hand: asked: {dialog.DialogText}");
                Find<Button>(dialog, isInternal: true).Where(b => b.Visible && b.Text.Length > 0).ElementAt(Whole(what) - 1).EmitSignal(BaseButton.SignalName.Pressed);
                break;
            case "type":
                foreach (var c in what)
                    Canvas.GetViewport().PushInput(new InputEventKey { Unicode = c, Pressed = true });
                break;
            case "button":
                var button = Find<Button>(page).First(b => b.IsVisibleInTree() && !b.Disabled && (b.Text.StartsWith(what, StringComparison.Ordinal) || b.TooltipText.StartsWith(what, StringComparison.Ordinal)));
                if (button is MenuButton has)
                    has.ShowPopup();
                else
                    button.EmitSignal(BaseButton.SignalName.Pressed);
                break;
            case "menu":
                if (what.Split(' ', 2) is [var over, var line] && over.Contains(':', StringComparison.Ordinal))
                {
                    Press(Of(over), true, button: MouseButton.Right);
                    await Frames(4);
                    what = line;
                }
                var menu = Find<PopupMenu>(page, isInternal: true).Last(m => m.Visible);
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
                if (page.Tried is { } tried)
                    GD.Print($"hand: the list last played {tried}");
                break;
            case "play":
                var (from, began) = (page.Tick, System.Diagnostics.Stopwatch.StartNew());
                page.Play();
                var started = began.Elapsed.TotalMilliseconds;
                var (seconds, frames) = (double.Parse(what, CultureInfo.InvariantCulture), new List<double>());
                for (var last = began.Elapsed; last.TotalSeconds < seconds; last = began.Elapsed)
                {
                    await Frames(1);
                    frames.Add((began.Elapsed - last).TotalMilliseconds);
                }
                var (heard, many) = (page.Sounds, page.Heard);
                page.Hold();
                GD.Print(string.Create(CultureInfo.InvariantCulture, $"hand: {frames.Count} frames, {frames.Average():0.0} ms on average, {string.Join(", ", frames.OrderDescending().Take(4).Select(f => $"{f:0.0}"))} at most"));
                GD.Print(string.Create(CultureInfo.InvariantCulture, $"hand: {page.Tick - from} ticks in {began.Elapsed.TotalSeconds:0.00} s, begun in {started:0} ms, sounding {heard?.ToString() ?? "nothing"} and {many} sounds, {page.Heard} once held"));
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
        from += Canvas.GlobalPosition;
        await DragAsync(from, from + new Vector2((float)(ticks * Lanes.Zoom), 0), letsGo);
    }

    /// <summary>Drags from a place in the window to another, and says how long the page took over each move and over letting go.</summary>
    private async Task DragAsync(Vector2 from, Vector2 to, bool letsGo, MouseButton button = MouseButton.Left, bool ctrl = false)
    {
        PressAt(from, true, button: button);
        const int Parts = 24;
        var (took, watch) = (new List<double>(), new System.Diagnostics.Stopwatch());
        for (var i = 1; i <= Parts; i++)
        {
            var at = from.Lerp(to, (float)i / Parts);
            watch.Restart();
            Canvas.GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at, Relative = (to - from) / Parts, ButtonMask = button == MouseButton.Right ? MouseButtonMask.Right : MouseButtonMask.Left, CtrlPressed = ctrl });
            took.Add(watch.Elapsed.TotalMilliseconds);
            await Frames(1);
        }
        took.Sort();
        watch.Restart();
        if (letsGo)
            PressAt(to, false, button: button);
        GD.Print(string.Create(CultureInfo.InvariantCulture, $"hand: {took[took.Count / 2]:0.0} ms a move, {took[^1]:0.0} at most, and {watch.Elapsed.TotalMilliseconds:0.0} to let go"));
    }

    private void Push(string what)
    {
        var names = what.Split('+');
        Canvas.GetViewport().PushInput(new InputEventKey { Keycode = Enum.Parse<Key>(names[^1]), Pressed = true, ShiftPressed = names.Contains("Shift"), CtrlPressed = names.Contains("Ctrl"), AltPressed = names.Contains("Alt") });
    }

    private static System.Numerics.Vector3 Place(string text) => CommandLine.Floats(text) is [var x, var y, var z] ? new System.Numerics.Vector3(x, y, z) : throw new ArgumentException($"{text} isn't a place.");

    private void Press(Vector2 at, bool isDown, bool twice = false, MouseButton button = MouseButton.Left) => PressAt(at + Canvas.GlobalPosition, isDown, twice, button);

    private void PressAt(Vector2 at, bool isDown, bool twice = false, MouseButton button = MouseButton.Left, bool shift = false)
    {
        Canvas.GetViewport().PushInput(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = button, Pressed = isDown, ShiftPressed = shift, DoubleClick = twice, ButtonMask = !isDown ? 0 : button == MouseButton.Right ? MouseButtonMask.Right : MouseButtonMask.Left });
    }

    /// <summary>Where something is on the timeline, scrolled to where it can be seen.</summary>
    private Vector2 Of(string what)
    {
        var parts = what.Split(':');
        if (parts[0] is "effect" or "air" or "flash")
            return OfAir(parts);
        if (parts[0] is "who" or "mark" or "cue" or "hold")
            return OfCast(parts[0], parts[1]);
        var place = parts[1].Split('.').Select(Whole).ToList();
        var lane = parts[0] switch { "shot" or "dissolve" => CinematicLane.Shots, "caption" => CinematicLane.Captions, "fade" => CinematicLane.Fades, "music" => CinematicLane.Music, "sound" => CinematicLane.Sounds, "key" or "move" => CinematicLane.Camera, "shake" => CinematicLane.Shakes, _ => throw new ArgumentException($"{parts[0]} isn't on a timeline.") };
        var bar = Lanes.BarOf(new CinematicPick(lane, place[0] - 1, place.Count > 1 ? lane is CinematicLane.Camera or CinematicLane.Shakes ? place[1] : place[1] - 1 : 0)) ?? (parts[0] == "move" ? default : throw new ArgumentException($"There's no {what}."));
        if (parts[0] == "move")
            bar = Lanes.BarOf(CinematicPick.MoveOf(place[0] - 1)) ?? throw new ArgumentException($"There's no {what}.");
        if (parts[0] == "dissolve")
            bar = Lanes.BarOf(CinematicPick.DissolveInto(place[0] - 1)) ?? throw new ArgumentException($"There's no {what}.");
        var edge = parts.ElementAtOrDefault(2);
        Canvas.Bring(edge == "end" ? bar.End : edge == "full" ? bar.Full : bar.First);
        var (x, y, width, height) = Lanes.PlaceOf(bar);
        return new Vector2(edge switch { "start" => x + 1, "end" => x + width - 1, "full" => Lanes.X(bar.Full), _ => x + Math.Min(width / 2, 60) }, y + height / 2);
    }

    /// <summary>Where one of the effects is on their lane, or a key of the weather's or lightning on theirs.</summary>
    private Vector2 OfAir(string[] parts)
    {
        // A key may have a mod's namespace, with a colon of its own.
        var edge = parts[^1] is "start" or "end" ? parts[^1] : "";
        var which = string.Join(':', parts[1..(edge.Length > 0 ? ^1 : ^0)]);
        var shot = Lanes.Camera!.Shot;
        var bar = Lanes.BarOf(parts[0] == "effect" ? CinematicPick.EffectOf(shot, which) : CinematicPick.AirOf(shot, Whole(which), parts[0] == "flash")) ?? throw new ArgumentException($"There's no {parts[0]} {which}.");
        Canvas.Bring(edge == "end" ? bar.End : bar.First);
        var (x, y, width, height) = Lanes.PlaceOf(bar);
        return new Vector2(edge switch { "start" => x + 1, "end" => x + width - 1, _ => x + width / 2 }, y + height / 2);
    }

    /// <summary>Where someone's row is, or something on it, which is opened and scrolled to.</summary>
    private Vector2 OfCast(string what, string which)
    {
        var (who, tick) = which.LastIndexOf('.') is > 0 and var dot ? (which[..dot], Whole(which[(dot + 1)..])) : (which, 0);
        Lanes.Open(who);
        Canvas.Moved();
        if (what == "who")
        {
            var row = Lanes.Rows.First(r => r.Who == who);
            return new Vector2(Lanes.X(page.Tick) + 1, row.Y + 3);
        }
        var bar = Lanes.BarOf(new CinematicPick(CinematicLane.Cast, Lanes.Cast!.Shot, tick, who, what switch { "mark" => ShotCastPart.Mark, "cue" => ShotCastPart.Cue, _ => ShotCastPart.Hold })) ?? throw new ArgumentException($"There's no {what} {which}.");
        Canvas.Bring(bar.First);
        var (x, y, width, height) = Lanes.PlaceOf(bar);
        return new Vector2(x + Math.Min(width / 2, 12), y + height / 2);
    }

    private static int Whole(string text) => int.Parse(text, CultureInfo.InvariantCulture);

    private async Task Frames(int many) => await CommandLine.Frames(page, many);

    private static IEnumerable<T> Find<T>(Node node, bool isInternal = false) where T : Node => node.GetChildren(isInternal).SelectMany(c => (c is T found ? new[] { found } : []).Concat(Find<T>(c, isInternal)));
}
