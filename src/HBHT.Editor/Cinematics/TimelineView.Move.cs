using HBHT.Core;
using HBHT.Core.Cinematics;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

// A composed shot's camera's move made in Blender (docs/systems/editor.md#a-move-from-blender): writing the shot out to make one in, bringing one in, and going back to keys.
public sealed partial class TimelineView
{
    // The most cameras or animations of a file that are asked about, a button each.
    private const int MostToAsk = 8;

    private readonly MenuButton _blender = new() { Text = "Blender…", Flat = false, FocusMode = FocusModeEnum.None, TooltipText = "Move the camera in Blender instead: write the shot out, with its place and its cast, and bring the camera's move back in" };
    private FileDialog? _outDialog, _inDialog;
    // The shot that a file is being asked for.
    private int _outOf, _inTo;

    /// <summary>The move that the shot that's worked on goes by, or null where it goes by keys.</summary>
    private ShotMoveMark? MoveHere => _canvas.Lanes.Camera?.Move;

    private void MakeMove()
    {
        var menu = _blender.GetPopup();
        menu.IndexPressed += i => _moveLines[(int)i].Act();
        _blender.AboutToPopup += () =>
        {
            menu.Clear();
            _moveLines.Clear();
            if (_now is { } now)
                AddMoveLines(now.Shot, (text, act, _, _) =>
                {
                    menu.AddItem(text);
                    _moveLines.Add((text, act));
                });
        };
    }

    private readonly List<(string Text, Action Act)> _moveLines = [];

    /// <summary>What can be done with Blender for a shot, for a menu.</summary>
    private void AddMoveLines(int shot, Action<string, Action, Key, KeyModifierMask> add)
    {
        var move = _tab.State.Plugins.TryGet<ShotRecord>(ComposedAt(shot) ?? default)?.Camera.Move;
        add("Write the shot out for Blender…", () => PickOut(shot), Key.None, 0);
        if (_of?.WhyNot is not null)
            return;
        add(move is null ? "Bring in a camera's move…" : $"Bring in a newer {ShotEdits.NameOf(move.Value)}…", () => PickIn(shot), Key.None, 0);
        if (move is not null)
            add("Go back to keys", () => BackToKeys(shot), Key.Delete, 0);
    }

    /// <summary>Says why something that's for the camera's keys does nothing, where it goes by a move. Whether it does.</summary>
    private bool HasNoKeys()
    {
        if (MoveHere is not { } move)
            return false;
        _tab.Say(ShotEdits.WhyNoKeys(move.Id));
        return true;
    }

    private void PickOut(int shot)
    {
        if (ComposedAt(shot) is not { } id)
            return;
        Hold();
        if (_outDialog is null)
        {
            _outDialog = new FileDialog { Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = true, FileMode = FileDialog.FileModeEnum.SaveFile, Title = "Write the shot out for Blender, outside your mod: it has the game's own models in it", Filters = ["*.glb;glTF Binary"] };
            _outDialog.FileSelected += file => _ = BackgroundTask.Report(WriteOutAsync(_outOf, file));
            AddChild(_outDialog);
        }
        _outOf = shot;
        _outDialog.CurrentFile = $"{RecordNames.KeyOf(_tab.State.Catalog, id)}.glb";
        _outDialog.PopupCentered(new Vector2I(800, 500));
    }

    /// <summary>Writes a shot out: the place as it's drawn, the cast as they go through it, and the camera as it goes now.</summary>
    public async Task WriteOutAsync(int shot, string file)
    {
        var plugins = _tab.State.Plugins;
        if (_timeline is not { } timeline || ComposedAt(shot) is not { } id || plugins.TryGet<ShotRecord>(id) is not { } record)
        {
            _tab.Say("The shot at the playhead isn't one of your own, so there's no camera of it to move.");
            return;
        }
        if (!file.EndsWith(".glb", StringComparison.OrdinalIgnoreCase))
            file += ".glb";
        if (BringIn.WhyNotThere(file, DataPaths.Plugins) is { } why)
        {
            _tab.Say(why);
            return;
        }
        // One of its own, made afresh, as the one that's shown is this thread's.
        var (game, last, catalog) = ((_tab.State.Game?.Game ?? GameState.NewGame(plugins)).Save(), Math.Max(1, timeline.Shots[shot].Drawn), _tab.State.Catalog);
        _tab.Say("Writing the shot out…");
        try
        {
            await Task.Run(() => File.WriteAllBytes(file, ShotOut.Write(plugins, new ShotPlay(plugins, new ShotStage(plugins, game, record), record), last, key => ShotCast.NameOf(catalog, record.Cast, key))));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _tab.Say($"{file} can't be written: {e.Message}");
            return;
        }
        _tab.Say($"Wrote {file}. Set Blender to 60 frames a second, open it there, and move “{ShotModel.Camera}”. It has the game's own models in it, so don't put it in a mod: bringing it back takes the camera alone.");
    }

    private void PickIn(int shot)
    {
        if (!CanChange())
            return;
        Hold();
        if (_inDialog is null)
        {
            _inDialog = new FileDialog { Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = true, FileMode = FileDialog.FileModeEnum.OpenFile, Title = "A camera's move, as Blender exported it", Filters = ["*.glb, *.gltf;glTF"] };
            _inDialog.FileSelected += file => _ = BackgroundTask.Report(BringMoveAsync(file, _inTo, asks: false));
            AddChild(_inDialog);
        }
        _inTo = shot;
        _inDialog.PopupCentered(new Vector2I(800, 500));
    }

    /// <summary>Which of the cinematic's shots a file with a camera is for: the one it was written out of, or else the one that's worked on; or null for none.</summary>
    public int? ShotFor(RecordId? written)
    {
        if (_timeline is not { } timeline)
            return null;
        if (written is { } id && Plays(id))
            return ComposedAt(ShotOfLanes(timeline, Here)) == id ? ShotOfLanes(timeline, Here) : timeline.Cinematic.Shots.ToList().FindIndex(s => s.Shot == id);
        return _now?.Shot;
    }

    /// <summary>Brings a camera's move in from an artist's file, and has the shot's camera go by it, as one step.</summary>
    /// <param name="shot">Which of the cinematic's shots, or null for the one that the file or the playhead says.</param>
    /// <param name="asks">Whether it's asked if it goes in place of the move there is, rather than taken to.</param>
    public async Task BringMoveAsync(string file, int? shot, bool asks)
    {
        if (!CanChange() || _of is null)
            return;
        Hold();
        Leave();
        ReadMove move;
        string? camera = null, animation = null;
        while (true)
        {
            try
            {
                move = BringIn.Move(file, animation, camera);
                break;
            }
            catch (WhichCameraException e) when (camera is null && e.Names.Count <= MostToAsk)
            {
                camera = await ModDialogs.Ask(GetWindow(), "Bring in a camera's move", $"{Path.GetFileName(file)} has several cameras. Which one?", [.. e.Names]);
                if (camera is null || !IsInstanceValid(this))
                    return;
            }
            catch (WhichAnimationException e) when (animation is null && e.Names.Count <= MostToAsk)
            {
                animation = await ModDialogs.Ask(GetWindow(), "Bring in a camera's move", $"{Path.GetFileName(file)} has several animations that move the camera. Which one?", [.. e.Names]);
                if (animation is null || !IsInstanceValid(this))
                    return;
            }
            catch (Exception e) when (e is WhichCameraException or WhichAnimationException)
            {
                _tab.Say($"{Path.GetFileName(file)} can't be used. {e.Message}");
                return;
            }
            catch (ModEditException e)
            {
                _tab.Say(e.Message);
                return;
            }
        }
        if ((shot ?? ShotFor(move.Shot)) is not { } to || ComposedAt(to) is not { } id || _tab.State.Plugins.TryGet<ShotRecord>(id) is not { } record)
        {
            _tab.Say("It's a camera's move, and the shot at the playhead has its camera in its animation. Put the playhead in a shot of your own first.");
            return;
        }
        var (session, mod) = (_of.Session, _of.Session.Mod!);
        // One of another mod's can't be written over: this has its own instead.
        var had = record.Camera.Move is { } was && was.Namespace == mod.Id && mod.Asset(was) is not null ? was : null as RecordId?;
        if (had is { } there && asks)
        {
            const string Instead = "Put it in its place", New = "Keep both";
            var answer = await ModDialogs.Ask(GetWindow(), "Bring in a camera's move", $"The camera of this shot goes by {ShotEdits.NameOf(there)} already. Put {Path.GetFileName(file)} in its place, or have it be another move, with the old one kept in the mod?", Instead, New);
            if (answer is null || !IsInstanceValid(this) || _of?.Session != session)
                return;
            if (answer == New)
                had = null;
        }
        var name = had ?? ShotEdits.SuggestMove(session, file);
        var last = _timeline!.Shots[to].Drawn;
        IReadOnlyList<string> says = [];
        EditKeys(to, e =>
        {
            says = e.Bring(name, move, last);
            return CinematicPick.MoveOf(to);
        }, () =>
        {
            _pane.Return();
            var notes = CameraMove.Read(move.File).Notes;
            _tab.Say($"{(had is null ? $"Brought in {name}" : $"{Path.GetFileName(file)} is in place of {name}")}, which the camera goes by now. {string.Join(" ", says.Concat(notes))} Ctrl+Z takes it back.");
        });
    }

    private void BackToKeys(int shot)
    {
        var made = 0;
        EditKeys(shot, e =>
        {
            made = e.BackToKeys();
            return new CinematicPick(CinematicLane.Shots, shot);
        }, () => _tab.Say(made == 0 ? "The camera goes by its keys again. The move is still in the mod, and Ctrl+Z has the camera go by it."
            : $"The camera goes by {made} keys, made along the move, as it had none of its own. The move is still in the mod, and Ctrl+Z has the camera go by it."));
    }

    private void DropMove(CinematicDrag drag) => EditKeys(drag.Bar.Pick.Shot, e =>
    {
        e.StartMove(drag.KeyTick);
        return drag.Bar.Pick;
    });

    private void NudgeMove(CinematicPick pick, int by)
    {
        if (MoveHere is not { Length: > 0 } move || _canvas.Lanes.Camera is not { } camera)
            return;
        var to = Math.Clamp(move.Start + by, Math.Min(move.Start, 2 - move.Length), Math.Max(move.Start, camera.Last));
        if (to == move.Start)
            return;
        EditKeys(pick.Shot, e =>
        {
            e.StartMove(to);
            return pick;
        });
    }
}
