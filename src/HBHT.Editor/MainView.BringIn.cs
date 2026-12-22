using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using Godot;

namespace HBHT.Editor;

// Pictures and models brought into the mod from anywhere (docs/systems/editor.md#bringing-in-pictures-and-models): picked, or dropped on the window.
public partial class MainView
{
    private FileDialog? _bringDialog;
    private RecordId? _bringTo;

    /// <summary>Whether a record is a picture or a model, which a file can be brought in for.</summary>
    private static bool TakesFile(RecordId id) => AssetCheck.IsReady(id.Type);

    /// <summary>Asks for files to bring in as new ones, or for the one to put in place of <paramref name="to"/>.</summary>
    private void PickFiles(RecordId? to)
    {
        if (_state?.Session is not { Mod: not null })
        {
            Say("Open a mod, or make one, to bring pictures and models into it.");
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
        _bringDialog.Title = to is { } id ? $"A file for {id}" : "Pictures and models to bring into the mod";
        _bringDialog.Filters = to is null ? ["*.png, *.glb, *.gltf;Pictures and models"] : to.Value.Type == RecordTypes.Scene ? ["*.glb, *.gltf;Models"] : ["*.png;Pictures"];
        _bringDialog.PopupCentered(new Vector2I(800, 500));
    }

    /// <summary>Files dropped on the window are new ones of the mod's, but for one dropped while a picture or a model that it could be is open, which is asked about.</summary>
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
            Say("Open a mod, or make one, to bring pictures and models into it.");
            return;
        }
        if (files.Length == 1 && Workspace.Record is { } open && TakesFile(open) && BringIn.TypesFor(files[0]).Contains(open.Type))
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
        IReadOnlyList<RecordId> made;
        var replaces = to is { } there && session.Catalog.Find(there) is not null;
        if (to is { } id)
        {
            BringIn.Bring(session, files[0], id);
            made = [id];
        }
        else
        {
            (_, made) = BringIn.BringAll(session, files);
        }
        await Workspace.Open(made[0], OpenIn.Kept);
        var notes = ModNotes.Of(session).Where(n => made.Contains(n.Record)).Select(n => n.Says).ToList();
        Say($"{(made.Count > 1 ? $"Brought in {made.Count} files" : replaces ? $"{Path.GetFileName(files[0])} is in place of {made[0]}" : $"Brought in {made[0]}")}. {string.Join(" ", notes)}".Trim());
    }
}
