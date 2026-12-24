using HBHT.Plugins;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// The pictures of scenes, actors, images and textures, for the list and for picking one. Whoever shows some says which are in sight (<see cref="Want"/>), asks for each as it draws (<see cref="Of"/>),
/// and hears as one comes (<see cref="Came"/>). What's kept on disk is read (<see cref="PictureFolder"/>) and the rest drawn (<see cref="PictureStudio"/>), in sight first and then the others of the list,
/// so that it's all there the next time. Larger ones (<see cref="PictureSizes.Large"/>) are drawn only as they're in sight, and the small one stands in until one comes.
/// </summary>
/// <remarks>
/// It's the main window's, for all the windows. Reading, posing and packing are done on other threads. What has to be done on the window's is for one model a frame at most, and none while a key or a
/// button of the mouse is held or something's playing (<see cref="IsBusy"/>).
/// </remarks>
public sealed partial class Pictures : Node
{
    // How many are read, and drawn, at once.
    private const int MostRead = 4, MostDrawn = 3;

    // How many pixels are held in memory besides those in sight, at 4 bytes each: 400 small pictures, or 100 large.
    private const int MostHeld = 400 * PictureSizes.Small * PictureSizes.Small;

    // How long a list is to have rested on what it shows before any is drawn, in seconds: going by fast leaves nothing half done.
    private const double Rests = 0.1;

    // How long the main window is to have been left alone before those that aren't in sight are drawn: the largest, a cinematic's whole set, hold a frame up.
    private const double Quiet = 0.5;

    private static readonly StringName Group = "pictures";

    private enum Step { Unknown, Missing, Kept, Found }

    private sealed class Entry(RecordId id, int size)
    {
        public RecordId Id { get; } = id;

        /// <summary>How large it's to be had (<see cref="PictureSizes.Had"/>).</summary>
        public int Size { get; } = size;

        /// <summary>How many pixels it holds.</summary>
        public int Held => Texture is null ? 0 : Texture.GetWidth() * Texture.GetHeight();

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

    private readonly Dictionary<(RecordId Id, int Size), Entry> _entries = [];
    private readonly Dictionary<object, (IReadOnlyList<RecordId> All, int First, int Count, int Size)> _wants = [];
    private readonly Queue<TaskCompletionSource> _turns = [];
    private readonly PictureStudio _studio;
    private PluginCatalog? _catalog;
    private PictureFolder? _folder;
    private int _reading, _drawing, _held;
    private long _frame;
    private double _rested, _quiet;
    private bool _isGoingOver;
    // Those of the rest of a list known to be on disk or drawn, small, and those that aren't.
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

    /// <summary>Whether each of these has come, to be shown at a size, or been found to have none.</summary>
    public bool Has(IReadOnlyList<RecordId> ids, int shown) => ids.All(id => _entries.TryGetValue((id, PictureSizes.Had(shown, IsModel(id))), out var entry) && entry is { Step: Step.Found, IsBusy: false });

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

    /// <summary>A picture to be shown at a size, or why there's none, or neither while it's coming. One of another size stands in until then.</summary>
    public (Texture2D? Picture, string? Why) Of(RecordId id, int shown)
    {
        if (_entries.TryGetValue((id, PictureSizes.Had(shown, IsModel(id))), out var entry) && (entry.Texture is not null || entry.Why is not null))
            return (entry.Texture, entry.Why);
        for (var i = PictureSizes.Shown.Count - 1; i >= 0; i--)
        {
            if (_entries.TryGetValue((id, PictureSizes.Shown[i]), out var other) && other.Texture is { } picture)
                return (picture, null);
        }
        return (null, null);
    }

    /// <summary>Says what's in sight of a list: <paramref name="count"/> of all from <paramref name="first"/>, shown at a size. Those come first, and then the others. One that has none to show says so by no ID.</summary>
    public void Want(object who, IReadOnlyList<RecordId> all, int first, int count, int shown)
    {
        if (all.Contains(default))
            (all, first, count) = ([.. all.Where(id => id != default)], all.Take(first).Count(id => id != default), all.Skip(first).Take(count).Count(id => id != default));
        _wants[who] = (all, first, count, shown);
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
            // While a large one is to be drawn, the small one stands in for it, if it's there.
            else if (entry is { Step: Step.Missing, Size: PictureSizes.Large } && EntryOf(entry.Id, PictureSizes.Small) is { IsBusy: false, Step: Step.Unknown or Step.Kept } small)
                _ = BackgroundTask.Report(ReadAsync(small, catalog, _folder));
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
        foreach (var (all, first, count, shown) in _wants.Values)
        {
            for (var i = 0; i < count * 3; i++)
            {
                // The ones before come last.
                var at = first + (i < count * 2 ? i : count - 1 - i + count);
                if (at < 0 || at >= all.Count)
                    continue;
                yield return EntryOf(all[at], PictureSizes.Had(shown, IsModel(all[at])));
            }
        }
    }

    /// <summary>One that's wanted now.</summary>
    private Entry EntryOf(RecordId id, int size)
    {
        if (!_entries.TryGetValue((id, size), out var entry))
            _entries[(id, size)] = entry = new Entry(id, size);
        entry.Wanted = _frame;
        return entry;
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
            var read = await Task.Run(() => ReadOne(entry.Id, entry.Size, catalog, folder, known));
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
    private static Read? ReadOne(RecordId id, int size, PluginCatalog catalog, PictureFolder folder, object? known)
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
                Fit(image, size);
                return new Read(Step.Found, source, image, image is null ? "Not a PNG" : null);
            }
            if (ModelPicture.Of(catalog, id) is not { } what)
                return new Read(Step.Found, null, null, "No model");
            var of = (what, what.File.Written);
            if (of.Equals(known))
                return null;
            var (scene, head) = FilesOf(what);
            if (folder.Find(what.Key(scene, head, size)) is not { } kept)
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

    private static (byte[] Scene, byte[]? Head) FilesOf(ModelPicture what) => (what.File.Read(), what.Head is { } head ? File.ReadAllBytes(head) : null);

    private static bool IsAboutTheFile(Exception e) => e is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException or FormatException or InvalidOperationException
        or KeyNotFoundException or IndexOutOfRangeException or ArgumentException;

    /// <summary>A picture that's larger than it'll be shown, brought down to it, so that it's as sharp as it can be there and a whole list takes little memory.</summary>
    private static void Fit(Image? image, int size)
    {
        if (image is null || Math.Max(image.GetWidth(), image.GetHeight()) is var longest && longest <= size)
            return;
        image.Resize(Math.Max(1, image.GetWidth() * size / longest), Math.Max(1, image.GetHeight() * size / longest), Image.Interpolation.Lanczos);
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
                var (of, files, key) = await Task.Run(() => ModelPicture.Of(catalog, entry.Id) is { } w && FilesOf(w) is var f ? (w, f, w.Key(f.Scene, f.Head, entry.Size)) : default);
                what = of;
                if (of is null)
                {
                    why = "No model";
                }
                else
                {
                    image = await _studio.DrawAsync(of, catalog.Plugins, files.Scene, files.Head, entry.Size);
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
            (entry.Source, entry.Catalog, entry.Step) = (what is null ? null : (what, what.File.Written), catalog, Step.Found);
            if (entry.Size == PictureSizes.Small)
            {
                _goneOver.Add(entry.Id);
                if (entry.Source is { } source)
                    _known[entry.Id] = source;
            }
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
        _held -= entry.Held;
        (entry.Texture, entry.Why) = (image is null ? null : ImageTexture.CreateFromImage(image), why);
        _held += entry.Held;
        LetGo();
        Came?.Invoke(entry.Id);
    }

    /// <summary>Lets go of those longest out of sight, once there are many. They're read again as they're wanted.</summary>
    private void LetGo()
    {
        if (_held <= MostHeld * 9L / 8)
            return;
        foreach (var entry in _entries.Values.Where(e => e is { Texture: not null, IsBusy: false } && e.Wanted < _frame - 2).OrderBy(e => e.Wanted))
        {
            if (_held <= MostHeld)
                break;
            _held -= entry.Held;
            (entry.Texture, entry.Step, entry.Source) = (null, Step.Kept, null);
        }
    }

    /// <summary>One that a list has further off and that isn't on disk yet, or null while that's being found out, or where there are none.</summary>
    private Entry? NextOfTheRest()
    {
        while (_missing.TryDequeue(out var id))
        {
            if (!_entries.TryGetValue((id, PictureSizes.Small), out var entry))
                _entries[(id, PictureSizes.Small)] = entry = new Entry(id, PictureSizes.Small);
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
        foreach (var (all, first, _, _) in _wants.Values)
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
                        if (ModelPicture.Of(catalog, id) is { } what && (what, what.File.Written) is var of && !(_known.TryGetValue(id, out var known) && of.Equals(known)))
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
