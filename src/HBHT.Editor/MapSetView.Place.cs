using System.Globalization;
using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

// Where what's picked is, in numbers to type, with whether that's any good, over its fields.
public partial class MapSetView
{
    private static readonly Color Quiet = new(1, 1, 1, 0.65f);

    private readonly VBoxContainer _place = new() { Theme = EditorTheme.Form };
    private readonly LineEdit[] _numbers = [.. new[] { "Across its chunk, west to east", "Its height", "Along its chunk, north to south", "Which way it's turned, in degrees" }.Select(t => new LineEdit
    {
        TooltipText = $"{t}. Enter moves it there, with what goes with it.", SizeFlagsHorizontal = SizeFlags.ExpandFill, SelectAllOnFocus = true, CustomMinimumSize = new Vector2(48, 24),
    })];
    // What the numbers were filled with, and for what: only one that says something else has been typed.
    private readonly string[] _filled = ["", "", "", ""];
    private RecordId? _filledFor;
    private readonly Label _state = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    private readonly Label _found = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    private readonly Button _take = new() { Text = "Move it (M)" };
    private readonly Button _putBack = new() { Text = "Put back", TooltipText = "Where it is without the mod, facing and reaching as it does there" };
    private readonly Button _setDown = new() { Text = "Set down (F)", TooltipText = "On the ground under it" };
    private readonly Button _gateLook = new() { Text = "Have its look come and go with it", TooltipText = "It's there by a flag that its model isn't, so the model would be seen without it." };
    private readonly MapCheck _check = new();
    private bool _placeIsWrong;
    private (RecordId Id, Vector3 At, PluginSet Of)? _checked;

    private void MakePlace()
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 4);
        foreach (var (name, box) in new[] { "X", "Up", "Z", "Turn" }.Zip(_numbers))
        {
            row.AddChild(new Label { Text = name, Modulate = Quiet });
            row.AddChild(box);
            box.TextSubmitted += _ => TakeNumbers();
            box.FocusExited += TakeNumbers;
            box.GuiInput += e =>
            {
                if (e is not InputEventKey { Pressed: true, Keycode: Key.Escape })
                    return;
                FillNumbers();
                _container.GrabFocus();
                box.AcceptEvent();
            };
        }
        _place.AddChild(row);
        _place.AddChild(_state);
        _place.AddChild(_found);
        var buttons = new HFlowContainer();
        _take.Pressed += Take;
        _putBack.Pressed += PutBack;
        _setDown.Pressed += () =>
        {
            Nudge(d => d.Drop());
            FinishNudging();
        };
        _gateLook.Pressed += () => Try(() => MapEdits.GateLook(Session!, _selected!.Id));
        foreach (var button in new[] { _take, _setDown, _putBack, _gateLook })
            buttons.AddChild(button);
        _place.AddChild(buttons);
        _panel.AddChild(_place);
    }

    /// <summary>Makes an edit, or says why it can't be.</summary>
    private bool Try(Action edit)
    {
        try
        {
            edit();
            return true;
        }
        catch (HBHT.Plugins.Editing.ModEditException e)
        {
            Said?.Invoke(e.Message);
            return false;
        }
    }

    /// <summary>Fills the panel's place from where the thing is, or is being moved to.</summary>
    private void ShowPlace()
    {
        if (_selected is not { } marked || _catalog is not { } catalog)
        {
            _check.Forget();
            _checked = null;
            return;
        }
        var isLocked = _picks.Any(IsLocked);
        var hasMod = Session?.Mod is not null;
        foreach (var box in _numbers)
            box.Editable = hasMod && !isLocked;
        _numbers[3].Editable &= Facing(marked) is not null;
        FillNumbers(keepsTyped: _filledFor == marked.Id);
        _take.Visible = hasMod && isLocked;
        if (isLocked)
            _take.TooltipText = $"It's {MapEdits.OwnerOf(catalog, _picks.First(IsLocked))}'s, so it stays where it is until you say otherwise: then the mod moves it.";
        _putBack.Visible = hasMod && _picks.Any(p => !MapEdits.IsOwn(Mod, p) && MapEdits.IsMoved(Session!, p));
        _gateLook.Visible = hasMod && MapEdits.LookIsLeft(catalog.Plugins, Mod, marked.Id);

        var (text, isWrong, floats) = StateOf(marked);
        if (_live.Count > 0 && Ground.ChunkAt(_live.GetValueOrDefault(marked.Id, (marked.Position, 0)).At.ToNumerics()) is { } into && into.Id != marked.Chunk.Id)
            text += $" It goes into {_set!.Label} {into.Name}.";
        if ((_live.Count > 0 || hasMod && MapEdits.IsElsewhere(Session!, marked.Id)) && _collisionLayer.TriggerCentre(marked.Chunk, marked.Object.Index) is not null)
            text += " The ground that sets it off stays where it is.";
        _setDown.Visible = hasMod && !isLocked && floats;
        _state.Text = text;
        _state.Modulate = isWrong ? Wrong : Quiet;
        if (_placeIsWrong != isWrong)
            (_placeIsWrong, _overlayIsOld) = (isWrong, true);
        if (_live.Count > 0)
        {
            _check.Forget();
            (_checked, _found.Text) = (null, "");
            _found.Visible = false;
            return;
        }
        var now = (marked.Id, marked.Position, catalog.Plugins);
        if (_checked == now)
            return;
        // What was found stays up while the same place is looked at again, as after an edit to something else.
        if (_checked is not { } was || (was.Id, was.At) != (marked.Id, marked.Position))
            (_found.Text, _found.Visible) = ("", false);
        _checked = now;
        _ = BackgroundTask.Report(CheckAsync(marked));
    }

    private async Task CheckAsync(Marked marked)
    {
        var found = await _check.AskAsync(_catalog!, _set!, marked.Id, marked.Object, marked.Position.ToNumerics());
        if (!IsInstanceValid(this) || _selected?.Id != marked.Id || _live.Count > 0)
            return;
        if (found is null && _checked?.At == marked.Position && _found.Visible)
            return;
        _found.Text = found?.Text ?? "";
        _found.Visible = _found.Text.Length > 0;
        _found.Modulate = found?.IsWrong == true ? Locked : Quiet;
    }

    /// <summary>How a thing stands on the ground, in words, whether that's a mistake, and whether it could be set down.</summary>
    private (string Text, bool IsWrong, bool Floats) StateOf(Marked marked)
    {
        var at = (_live.TryGetValue(marked.Id, out var live) ? live.At : marked.Position).ToNumerics();
        var o = marked.Object;
        if (_standing.GetValueOrDefault(marked.Id) is { } person)
        {
            var off = at.Y - person.Feet.Y;
            // Someone whose home is others' too has been moved without it.
            var home = _live.Count == 0 && o is PartyObject { Home: { } h } && _objects.GetValueOrDefault(h) is { Object: WanderNodeObject node } there
                && new Vector2(there.Position.X - person.Feet.X, there.Position.Z - person.Feet.Z).Length() is var far && far > node.WanderRadius + node.Scatter + 1
                ? string.Create(CultureInfo.InvariantCulture, $" They make for their home from there, {far:0} away.") : "";
            return !person.IsGrounded ? ("There's no ground under them: the game has them fall.", true, false)
                : Math.Abs(off) > 0.3f ? (string.Create(CultureInfo.InvariantCulture, $"The game sets them down on the ground, {Math.Abs(off):0.#} {(off > 0 ? "lower" : "higher")}.{home}"), false, true)
                : ($"On the ground{Slope(at with { Y = person.Feet.Y })}.{home}", false, false);
        }
        if (o is PartyObject)
            return ("They have no body, so nobody's there.", true, false);
        var itself = NotUnder(marked);
        if (Ground.FloorUnder(at, itself) is not { } floor)
            return ("There's no ground under it.", o is ContainerObject or TeleporterObject or SavePointObject, false);
        var over = at.Y - floor;
        var matters = o is ContainerObject && Math.Abs(over) > 0.75f;
        return Math.Abs(over) < 0.05f ? ($"On the ground{Slope(at, itself)}.", false, false)
            : (string.Create(CultureInfo.InvariantCulture, $"{Math.Abs(over):0.0#} {(over > 0 ? "over" : "under")} the ground."), matters, true);
    }

    private string Slope(System.Numerics.Vector3 at, IReadOnlySet<RecordId>? but = null) => Ground.SlopeAt(at, but) is > 10 and var slope
        ? string.Create(CultureInfo.InvariantCulture, $", which slopes {slope:0}°") : "";

    private (float X, float Y, float Z, float Turn) NumbersOf(Marked marked)
    {
        var (at, turn) = _live.TryGetValue(marked.Id, out var live) ? live : (marked.Position, 0);
        // In the chunk it'd be in, if it's being moved into another.
        var chunk = _live.Count > 0 ? Ground.ChunkAt(at.ToNumerics()) ?? marked.Chunk : marked.Chunk;
        var local = at - _set!.Origin(chunk).ToGodot();
        return (local.X, local.Y, local.Z, Mathf.RadToDeg(Mathf.Wrap(HeadingOf(marked) + turn, -Mathf.Pi, Mathf.Pi)));
    }

    private bool IsTyped(int number) => _numbers[number].Text != _filled[number];

    /// <summary>Has the numbers say where the thing is.</summary>
    /// <param name="keepsTyped">Leaves one that's being typed as it is.</param>
    private void FillNumbers(bool keepsTyped = false)
    {
        if (_selected is not { } marked)
            return;
        var (x, y, z, turn) = NumbersOf(marked);
        foreach (var (i, value) in new[] { x, y, z, turn }.Index())
        {
            var isTyping = keepsTyped && _numbers[i].HasFocus() && _numbers[i].Editable && IsTyped(i);
            _filled[i] = i == 3 && Facing(marked) is null ? "–" : (Math.Round(value, 2) + 0.0).ToString("0.##", CultureInfo.InvariantCulture);
            // Set only where it differs, as setting it moves the caret.
            if (!isTyping && IsTyped(i))
                _numbers[i].Text = _filled[i];
        }
        _filledFor = marked.Id;
    }

    /// <summary>Moves what's picked to where the numbers that were typed say. The rest are only shown to the hundredth, and it stays as it is by those.</summary>
    private void TakeNumbers()
    {
        if (_selected is not { } marked || _filledFor != marked.Id || !_numbers[0].Editable || _live.Count > 0 || !Enumerable.Range(0, 4).Any(IsTyped))
            return;
        var now = NumbersOf(marked);
        var said = new[] { now.X, now.Y, now.Z, now.Turn }.Select((n, i) => !IsTyped(i) ? n
            : float.TryParse(_numbers[i].Text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? (float?)v : null).ToList();
        if (said.Take(3).Any(v => v is null))
        {
            Said?.Invoke("A place is three numbers.");
            FillNumbers();
            return;
        }
        var to = new Vector3(said[0]!.Value, said[1]!.Value, said[2]!.Value);
        var turn = said[3] is { } degrees ? Mathf.DegToRad(degrees - now.Turn) : 0;
        // The same place typed another way isn't a move.
        var isMoved = to.DistanceTo(new Vector3(now.X, now.Y, now.Z)) > 0.006f;
        if (!isMoved && Math.Abs(turn) < 0.001f || Begin(By.Ground) is not { } hold)
        {
            FillNumbers();
            return;
        }
        hold.IsMoving = true;
        StartLive(hold);
        // A place typed as it's to be written, whatever is there.
        if (isMoved && !hold.Drag.Place(_set!.Origin(marked.Chunk) + to.ToNumerics()) && hold.Drag.Held is { } held)
        {
            LetGo();
            FillNumbers();
            Said?.Invoke(held);
            return;
        }
        hold.WentAcross = isMoved && new Vector2(to.X, to.Z).DistanceTo(new Vector2(now.X, now.Z)) > 0.006f;
        hold.Turn = Math.Abs(turn) < 0.001f ? 0 : turn;
        ShowLive(hold);
        Commit(hold);
        FillNumbers();
    }
}
