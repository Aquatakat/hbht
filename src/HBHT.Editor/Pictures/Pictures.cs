using HBHT.Plugins;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// The pictures of scenes, actors, images and textures, for the list and for picking one. Whoever shows some says which are in sight (<see cref="Want"/>), asks for each as it draws (<see cref="Of"/>),
/// and hears as one comes (<see cref="Came"/>). What's kept on disk is read (<see cref="PictureFolder"/>) and the rest drawn (<see cref="PictureStudio"/>), in sight first and then the others of the list,
/// so that it's all there the next time.
/// </summary>
/// <remarks>
/// It's the main window's, for all the windows. Reading, posing and packing are done on other threads. What has to be done on the window's is for one model a frame at most, and none while a key or a
/// button of the mouse is held or something's playing (<see cref="IsBusy"/>).
/// </remarks>
public sealed partial class Pictures : Node
{
    // How many are read, and drawn, at once; and how many are held in memory, at 64 KB each, besides those in sight.
    private const int MostRead = 4, MostDrawn = 3, MostHeld = 400;

    // How long a list is to have rested on what it shows before any is drawn, in seconds: going by fast leaves nothing half done.
    private const double Rests = 0.1;

    // How long the main window is to have been left alone before those that aren't in sight are drawn: the largest, a cinematic's whole set, hold a frame up.
    private const double Quiet = 0.5;

    private static readonly StringName Group = "pictures";

    private enum Step { Unknown, Missing, Kept, Found }

    private sealed class Entry(RecordId id)
    {
        public RecordId Id { get; } = id;

        /// <summary>How far it's come: not looked for, to be drawn, on disk, or here.</summary>
        public Step Step { get; set; }

        public Texture2D? Texture { get; set; }
        public string? Why { get; set; }

        /// <summary>What it's a picture of, which tells whether a change to the mod is to it: a model's source, or an image's file.</summary>
        public object? Source { get; set; }

        /// <summary>The records as they were when it was looked for.</summary>
        public PluginCatalog? Catalog { get; set; }

        public bool IsBusy { get; set; }
        public long Wanted { get; set; }
    }

    private readonly Dictionary<RecordId, Entry> _entries = [];
    private readonly Dictionary<object, (IReadOnlyList<RecordId> All, int First, int Count)> _wants = [];
    private readonly Queue<TaskCompletionSource> _turns = [];
    private readonly PictureStudio _studio;
    private PluginCatalog? _catalog;
    private PictureFolder? _folder;
    private int _reading, _drawing, _held;
    private long _frame;
    private double _rested, _quiet;
    private bool _isGoingOver;
    // Those of the rest of a list known to be on disk or drawn, and those that aren't.
    private readonly HashSet<RecordId> _goneOver = [];
    // What each of those was of, so that after an edit only those it changed are looked for again.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<RecordId, object> _known = [];
    private readonly Queue<RecordId> _missing = [];

    public Pictures()
    {
        _studio = new PictureStudio(() =>
        {
            var turn = new TaskCompletionSource();
            _turns.Enqueue(turn);
            return turn.Task;
        });
        AddChild(_studio);
        AddToGroup(Group);
    }

    /// <summary>The main window's, for a control in any window, or null where there's none.</summary>
    public static Pictures? For(Node asking) => asking.IsInsideTree() ? asking.GetTree().GetFirstNodeInGroup(Group) as Pictures : null;

    /// <summary>Whether whoever's at the editor is in the middle of something that drawing would be felt in. <see cref="PictureGrid"/>s' own scrolling isn't such.</summary>
    public Func<bool> IsBusy { get; set; } = () => false;

    /// <summary>A picture came, or what's to be said in place of one.</summary>
    public event Action<RecordId>? Came;

    /// <summary>Whether each of these has come, or been found to have none.</summary>
    public bool Has(IReadOnlyList<RecordId> ids) => ids.All(id => _entries.TryGetValue(id, out var entry) && entry is { Step: Step.Found, IsBusy: false });

    /// <summary>Goes by these records from now on, in a plugins folder's data folder. What was found stays while it's of the same files.</summary>
    public void Follow(PluginCatalog? catalog, string pluginsDirectory)
    {
        if (catalog is not null && _folder is null)
        {
            var folder = _folder = PictureFolder.For(pluginsDirectory);
            _ = BackgroundTask.Report(Task.Run(folder.Clear));
        }
        if (catalog is null)
        {
            _folder = null;
            _known.Clear();
        }
        if (_catalog == catalog)
            return;
        _catalog = catalog;
        _goneOver.Clear();
        _missing.Clear();
    }

    /// <summary>A picture, or why there's none, or neither while it's coming.</summary>
    public (Texture2D? Picture, string? Why) Of(RecordId id) => _entries.TryGetValue(id, out var entry) ? (entry.Texture, entry.Why) : (null, null);

    /// <summary>Says what's in sight of a list: <paramref name="count"/> of all from <paramref name="first"/>. Those come first, and then the others.</summary>
    public void Want(object who, IReadOnlyList<RecordId> all, int first, int count)
    {
        _wants[who] = (all, first, count);
        _rested = 0;
    }

    /// <summary>A list is out of sight, and wants none.</summary>
    public void Leave(object who)
    {
        _wants.Remove(who);
        _missing.Clear();
    }

    public override void _Process(double delta)
    {
        _frame++;
        _rested += delta;
        _quiet += delta;
        var isBusy = IsBusy();
        if (_turns.Count > 0 && !isBusy)
            _turns.Dequeue().SetResult();
        if (_catalog is not { } catalog || _folder is null || _wants.Count == 0)
            return;
        foreach (var entry in InSight())
        {
            if (_reading >= MostRead)
                break;
            if (!entry.IsBusy && (entry.Step is Step.Unknown or Step.Kept || entry.Catalog != catalog))
                _ = BackgroundTask.Report(ReadAsync(entry, catalog, _folder));
        }
        if (isBusy || _rested < Rests || _drawing >= MostDrawn)
            return;
        if ((InSight().FirstOrDefault(e => e is { IsBusy: false, Step: Step.Missing }) ?? (_quiet < Quiet ? null : NextOfTheRest())) is { } next)
            _ = BackgroundTask.Report(DrawAsync(next, catalog, _folder));
    }

    public override void _Input(InputEvent e) => _quiet = 0;

    /// <summary>Those in sight, and then those a screen further either way, which are read ahead.</summary>
    private IEnumerable<Entry> InSight()
    {
        foreach (var (all, first, count) in _wants.Values)
        {
            for (var i = 0; i < count * 3; i++)
            {
                // The ones before come last.
                var at = first + (i < count * 2 ? i : count - 1 - i + count);
                if (at < 0 || at >= all.Count)
                    continue;
                if (!_entries.TryGetValue(all[at], out var entry))
                    _entries[all[at]] = entry = new Entry(all[at]);
                entry.Wanted = _frame;
                yield return entry;
            }
        }
    }

    private static bool IsModel(RecordId id) => id.Type is RecordTypes.Scene or RecordTypes.Actor;

    // ---- Reading what's kept ---------------------------------------------------------------------------------------------

    private readonly record struct Read(Step Step, object? Source, Image? Image, string? Why);

    private async Task ReadAsync(Entry entry, PluginCatalog catalog, PictureFolder folder)
    {
        (_reading, entry.IsBusy) = (_reading + 1, true);
        try
        {
            var known = entry.Step == Step.Found ? entry.Source : null;
            var read = await Task.Run(() => ReadOne(entry.Id, catalog, folder, known));
            entry.Catalog = catalog;
            // As it was: the change was to something else.
            if (read is not { } now)
                return;
            (entry.Source, entry.Step) = (now.Source, now.Step);
            // What's out of date is better than nothing while the new one's drawn.
            if (now.Step == Step.Found)
                Put(entry, now.Image, now.Why);
        }
        finally
        {
            (_reading, entry.IsBusy) = (_reading - 1, false);
        }
    }

    /// <summary>Looks one up, on another thread. Null for one that's still of what it was of.</summary>
    private static Read? ReadOne(RecordId id, PluginCatalog catalog, PictureFolder folder, object? known)
    {
        try
        {
            if (!IsModel(id))
            {
                if (catalog.Plugins.FindAsset(id, "png") is not { } file)
                    return new Read(Step.Found, null, null, "No file");
                var source = (file, File.GetLastWriteTimeUtc(file));
                if (source.Equals(known))
                    return null;
                var image = Png.Load(file);
                Fit(image);
                return new Read(Step.Found, source, image, image is null ? "Not a PNG" : null);
            }
            if (ModelPicture.Of(catalog, id) is not { } what)
                return new Read(Step.Found, null, null, "No model");
            var of = (what, File.GetLastWriteTimeUtc(what.File));
            if (of.Equals(known))
                return null;
            var (scene, head) = FilesOf(what);
            if (folder.Find(what.Key(scene, head)) is not { } kept)
                return new Read(Step.Missing, of, null, null);
            if (kept.Png is not { } png)
                return new Read(Step.Found, of, null, kept.Why);
            var picture = new Image();
            return picture.LoadPngFromBuffer(png) == Error.Ok ? new Read(Step.Found, of, picture, null) : new Read(Step.Missing, of, null, null);
        }
        catch (Exception e) when (IsAboutTheFile(e))
        {
            return new Read(Step.Found, null, null, "Can't be read");
        }
    }

    private static (byte[] Scene, byte[]? Head) FilesOf(ModelPicture what) => (File.ReadAllBytes(what.File), what.Head is { } head ? File.ReadAllBytes(head) : null);

    private static bool IsAboutTheFile(Exception e) => e is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException or FormatException or InvalidOperationException
        or KeyNotFoundException or IndexOutOfRangeException or ArgumentException;

    /// <summary>A picture that's larger than it'll be shown, brought down to it, so that a whole list takes little memory.</summary>
    private static void Fit(Image? image)
    {
        if (image is null || Math.Max(image.GetWidth(), image.GetHeight()) is var longest && longest <= PictureStudio.Size)
            return;
        image.Resize(Math.Max(1, image.GetWidth() * PictureStudio.Size / longest), Math.Max(1, image.GetHeight() * PictureStudio.Size / longest), Image.Interpolation.Lanczos);
    }

    // ---- Drawing the rest ------------------------------------------------------------------------------------------------

    private async Task DrawAsync(Entry entry, PluginCatalog catalog, PictureFolder folder)
    {
        (_drawing, entry.IsBusy) = (_drawing + 1, true);
        Image? image = null;
        string? why = null;
        ModelPicture? what = null;
        try
        {
            try
            {
                // Read again, as a file may have changed since it was looked for.
                var (of, files, key) = await Task.Run(() => ModelPicture.Of(catalog, entry.Id) is { } w && FilesOf(w) is var f ? (w, f, w.Key(f.Scene, f.Head)) : default);
                what = of;
                if (of is null)
                {
                    why = "No model";
                }
                else
                {
                    image = await _studio.DrawAsync(of, catalog.Plugins, files.Scene, files.Head);
                    why = image is null ? "Nothing to see" : null;
                    var kept = image;
                    await Task.Run(() => folder.Keep(key, new KeptPicture(kept?.SavePngToBuffer(), kept is null ? "Nothing to see" : null)));
                }
            }
            catch (Exception e) when (IsAboutTheFile(e))
            {
                GD.PushWarning($"{entry.Id} has no picture: {e.Message}");
                why = "Can't be drawn";
            }
            (entry.Source, entry.Catalog, entry.Step) = (what is null ? null : (what, File.GetLastWriteTimeUtc(what.File)), catalog, Step.Found);
            _goneOver.Add(entry.Id);
            if (entry.Source is { } source)
                _known[entry.Id] = source;
            if (entry.Wanted >= _frame - 2)
                Put(entry, image, why);
            else
                entry.Step = Step.Kept;
        }
        finally
        {
            (_drawing, entry.IsBusy) = (_drawing - 1, false);
        }
    }

    private void Put(Entry entry, Image? image, string? why)
    {
        if (!IsInstanceValid(this))
            return;
        if (entry.Texture is not null)
            _held--;
        (entry.Texture, entry.Why) = (image is null ? null : ImageTexture.CreateFromImage(image), why);
        if (entry.Texture is not null)
            _held++;
        LetGo();
        Came?.Invoke(entry.Id);
    }

    /// <summary>Lets go of those longest out of sight, once there are many. They're read again as they're wanted.</summary>
    private void LetGo()
    {
        if (_held <= MostHeld + 50)
            return;
        foreach (var entry in _entries.Values.Where(e => e is { Texture: not null, IsBusy: false } && e.Wanted < _frame - 2).OrderBy(e => e.Wanted).Take(_held - MostHeld))
        {
            (entry.Texture, entry.Step, entry.Source) = (null, Step.Kept, null);
            _held--;
        }
    }

    /// <summary>One that a list has further off and that isn't on disk yet, or null while that's being found out, or where there are none.</summary>
    private Entry? NextOfTheRest()
    {
        while (_missing.TryDequeue(out var id))
        {
            if (!_entries.TryGetValue(id, out var entry))
                _entries[id] = entry = new Entry(id);
            if (entry is { IsBusy: false, Step: Step.Unknown or Step.Missing })
                return entry;
        }
        if (!_isGoingOver && _catalog is { } catalog && _folder is { } folder)
            _ = BackgroundTask.Report(GoOverAsync(catalog, folder));
        return null;
    }

    /// <summary>Finds some that aren't on disk, on another thread, from those in sight on. Those that are, are noted as looked at.</summary>
    private async Task GoOverAsync(PluginCatalog catalog, PictureFolder folder)
    {
        const int Some = 24;
        var ids = new List<RecordId>();
        foreach (var (all, first, _) in _wants.Values)
            ids.AddRange(all.Skip(first).Concat(all.Take(first)).Where(id => IsModel(id) && !_goneOver.Contains(id)));
        if (ids.Count == 0)
            return;
        _isGoingOver = true;
        try
        {
            var (kept, missing) = await Task.Run(() =>
            {
                var (kept, missing) = (new List<RecordId>(), new List<RecordId>());
                foreach (var id in ids)
                {
                    if (missing.Count >= Some)
                        break;
                    var isThere = true;
                    try
                    {
                        if (ModelPicture.Of(catalog, id) is { } what && (what, File.GetLastWriteTimeUtc(what.File)) is var of && !(_known.TryGetValue(id, out var known) && of.Equals(known)))
                        {
                            var (scene, head) = FilesOf(what);
                            if (isThere = folder.Has(what.Key(scene, head)))
                                _known[id] = of;
                        }
                    }
                    catch (Exception e) when (IsAboutTheFile(e))
                    {
                        // It says so once it's in sight.
                    }
                    (isThere ? kept : missing).Add(id);
                }
                return (kept, missing);
            });
            if (_catalog != catalog)
                return;
            _goneOver.UnionWith(kept);
            foreach (var id in missing)
                _missing.Enqueue(id);
        }
        finally
        {
            _isGoingOver = false;
        }
    }
}
