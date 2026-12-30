using HBHT.Core.Cinematics;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

// Pictures, sounds, models, animations and fonts brought into the mod from anywhere (docs/systems/editor.md#bringing-in-pictures-models-and-sounds): picked, or dropped on the window. And the game's models written out to animate.
public partial class MainView
{
    private FileDialog? _bringDialog;
    private RecordId? _bringTo;

    /// <summary>Whether a record is a picture, a model, an animation, a sound or a font's outlines, which a file can be brought in for.</summary>
    private static bool TakesFile(RecordId id) => AssetCheck.IsReady(id.Type) && id.Type != RecordTypes.Sample || IsSomeones(id);

    /// <summary>Whether it's an actor, or an entity with the body of one, which a model that moves can be put in place of.</summary>
    private static bool IsSomeones(RecordId id) => id.Type is RecordTypes.Actor or RecordTypes.Entity;

    // The most animations of a file that are asked about, a button each.
    private const int MostToAsk = 8;

    private FileDialog? _writeDialog;
    private RecordId _writing;

    /// <summary>Whether a record has one of the game's models, which can be written out to animate.</summary>
    private bool HasModel(RecordId id) => _state is { } state && AnimatedModel.SceneOf(state.Plugins, id) is { } scene && SceneJoints.For(state.Plugins, scene) is { All.Count: > 0, HasBones: false };

    /// <summary>Asks where to put the model of what's open, for the author to animate.</summary>
    private void PickWhereToWrite(RecordId id)
    {
        if (_writeDialog is null)
        {
            _writeDialog = new FileDialog { Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = true, FileMode = FileDialog.FileModeEnum.SaveFile, Title = "Write the model out to animate", Filters = ["*.glb;glTF Binary"] };
            _writeDialog.FileSelected += file => _ = Report(WriteOutAsync(_writing, file));
            AddChild(_writeDialog);
        }
        _writing = id;
        _writeDialog.CurrentFile = _state is { } state ? $"{RecordNames.KeyOf(state.Catalog, id)}.glb" : "model.glb";
        _writeDialog.PopupCentered(new Vector2I(800, 500));
    }

    private async Task WriteOutAsync(RecordId id, string file)
    {
        if (_state is not { } state)
            return;
        var glb = AnimatedModel.Write(state.Plugins, id, r => RecordNames.Of(state.Catalog, r));
        await File.WriteAllBytesAsync(file, glb);
        Say($"Wrote {file}: animate it in Blender, and bring in what you export. It's the game's own model, so don't put it in a mod.");
    }

    /// <summary>Asks for files to bring in as new ones, or for the one to put in place of <paramref name="to"/>.</summary>
    private void PickFiles(RecordId? to)
    {
        if (_state?.Session is not { Mod: not null })
        {
            Say("Open a mod, or make one, to bring pictures, sounds, models, animations and fonts into it.");
            return;
        }
        if (_bringDialog is null)
        {
            _bringDialog = new FileDialog { Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = true };
            _bringDialog.FilesSelected += files => _ = Report(BringInAsync(files, _bringTo));
            _bringDialog.FileSelected += file => _ = Report(BringInAsync([file], _bringTo));
            AddChild(_bringDialog);
        }
        _bringTo = to;
        _bringDialog.FileMode = to is null ? FileDialog.FileModeEnum.OpenFiles : FileDialog.FileModeEnum.OpenFile;
        _bringDialog.Title = to is { } id ? $"A file for {id}" : "Pictures, sounds, models, animations and fonts to bring into the mod";
        _bringDialog.Filters = to is null ? ["*.png, *.ogg, *.wav, *.xm, *.glb, *.gltf, *.ttf, *.otf;Pictures, sounds, models, animations and fonts"] : to.Value.Type == RecordTypes.Scene || IsSomeones(to.Value) ? ["*.glb, *.gltf;Models"] : to.Value.Type is RecordTypes.Animation or RecordTypes.CameraMove ? ["*.glb, *.gltf;Animations"] : to.Value.Type == RecordTypes.Sequence ? ["*.ogg, *.wav, *.xm;Sounds and music"] : to.Value.Type == RecordTypes.Typeface ? ["*.ttf, *.otf;Fonts"] : ["*.png;Pictures"];
        _bringDialog.PopupCentered(new Vector2I(800, 500));
    }

    /// <summary>Files dropped on the window are new ones of the mod's, but for one dropped while a picture, a model or a sound that it could be is open, which is asked about.</summary>
    private void OnFilesDropped(string[] files)
    {
        if (_asking || ModDialogs.BringUp() || files.Length == 0)
            return;
        CommitTyping();
        _ = Report(DroppedAsync(files));
    }

    /// <summary>What dropping files on the window does, for a script (<c>--drop</c>).</summary>
    public Task DropAsync(string[] files) => Report(DroppedAsync(files));

    private async Task DroppedAsync(string[] files)
    {
        if (_state?.Session is not { Mod: { } mod } session)
        {
            Say("Open a mod, or make one, to bring pictures, sounds, models, animations and fonts into it.");
            return;
        }
        // A camera's move is for the shot that's worked on, or the one it was written out of.
        if (files.Length == 1 && BringIn.TypesFor(files[0])[0] == RecordTypes.CameraMove && Page<TimelinePage>()?.View is { } timeline)
        {
            await timeline.BringMoveAsync(files[0], null, asks: true);
            return;
        }
        // With the actor of a model of the mod's open, it's the model that another file is for.
        var shown = Workspace.Record is { Type: RecordTypes.Actor } actor && session.Plugins.ActorAsWritten(actor) is { } made && BringIn.ActorOf(made.Scene) == actor ? made.Scene : Workspace.Record;
        // Theirs is put on whoever of the game's is open, or on one of the mod's own that was made of a model.
        if (files.Length == 1 && shown is { } someone && IsSomeones(someone) && BringIn.IsSomeone(files[0]))
        {
            var body = someone.Type == RecordTypes.Actor ? someone : session.Plugins.TryGet<DbRecord>(someone)?.Body?.Actor;
            if (body is { } its && its.Namespace != mod.Id)
            {
                const string Theirs = "Put it in their place", Own = "Bring it in as a new one";
                var who = RecordNames.Of(session.Catalog, someone);
                var answer = await AskAsync(null, "Bring in a model", $"{Path.GetFileName(files[0])} moves, so it can be a new model for {(someone == its ? its.ToString() : $"{who}, and everyone else with {its}")}, wherever the game has them. Or bring it in as someone new.", Theirs, Own);
                if (answer is null)
                    return;
                await BringInAsync(files, answer == Theirs ? its : null);
                return;
            }
        }
        if (files.Length == 1 && shown is { } open && TakesFile(open) && BringIn.TypesFor(files[0]).Contains(open.Type))
        {
            const string Instead = "Put it in its place", New = "Bring it in as a new one";
            var answer = await AskAsync(null, "Bring in a file", $"{Path.GetFileName(files[0])}: put it in place of {open}, which is open, or bring it in as a new one of {mod.Manifest.Name}'s?", Instead, New);
            if (answer is null)
                return;
            // Beside a texture it's a texture, which a picture's name can't say by itself.
            await BringInAsync(files, answer == Instead ? open : BringIn.Suggest(session, files[0], open.Type));
            return;
        }
        await BringInAsync(files, null);
    }

    /// <summary>Brings files in, as one step, and opens the first.</summary>
    private async Task BringInAsync(string[] files, RecordId? to)
    {
        if (_state?.Session is not { Mod: not null } session || files.Length == 0)
            return;
        Brought brought;
        var replaces = to is { } there && session.Catalog.Find(there) is not null;
        string? animation = null, camera = null;
        while (true)
        {
            try
            {
                brought = to is { } id ? BringIn.Bring(session, files[0], id, animation, camera) : BringIn.BringAll(session, files, animation, camera);
                break;
            }
            catch (WhichAnimationException e) when (files.Length == 1 && animation is null && e.Names.Count <= MostToAsk)
            {
                // Told here, where there's someone to ask.
                animation = await AskAsync(null, "Bring in an animation", $"{Path.GetFileName(files[0])} has several animations. Which one?", [.. e.Names]);
                if (animation is null)
                    return;
            }
            catch (WhichCameraException e) when (files.Length == 1 && camera is null && e.Names.Count <= MostToAsk)
            {
                camera = await AskAsync(null, "Bring in a camera's move", $"{Path.GetFileName(files[0])} has several cameras. Which one?", [.. e.Names]);
                if (camera is null)
                    return;
            }
            catch (Exception e) when (e is WhichAnimationException or WhichCameraException)
            {
                throw new ModEditException($"{Path.GetFileName(files[0])} can't be used. {e.Message}", e);
            }
        }
        var made = brought.Made;
        if (made[0].Type == RecordTypes.CameraMove && !replaces)
            brought = brought with { Says = [.. brought.Says, "Drop it on a cinematic's timeline to have a shot's camera go by it, or name it in the shot, as its camera's move."] };
        // Someone who moves is seen as their actor, which can be driven there, and one of the game's as they are now.
        await Workspace.Open(to is { } whose && IsSomeones(whose) ? whose : files.Length == 1 && made.FirstOrDefault(m => m.Type == RecordTypes.Actor) is { Type: RecordTypes.Actor } actor ? actor : made[0], OpenIn.Kept);
        var notes = ModNotes.Of(session).Where(n => made.Contains(n.Record)).Select(n => n.Says).Concat(brought.Says).ToList();
        Say($"{(files.Length > 1 ? $"Brought in {files.Length} files" : to is { } put && replaces ? $"{Path.GetFileName(files[0])} is in place of {put}" : $"Brought in {made[0]}")}. {string.Join(" ", notes)}".Trim());
    }
}
