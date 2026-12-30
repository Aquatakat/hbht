using System.Globalization;
using System.Text.Json.Nodes;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Music;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Editing;

/// <summary>What was brought in: the assets, each with its file, and the actor of a model that moves.</summary>
/// <param name="Made">Its assets' and its actor's IDs, what was brought in first.</param>
/// <param name="Says">What was made of it, a sentence each.</param>
public sealed record Brought(SessionChange Change, IReadOnlyList<RecordId> Made, IReadOnlyList<string> Says)
{
    public void Deconstruct(out SessionChange change, out IReadOnlyList<RecordId> made) => (change, made) = (Change, Made);
}

/// <summary>Brings a picture, a model, an animation or a sound from anywhere on the computer into the mod that's open (docs/systems/mod-writer.md#assets), for the editor and the command line.</summary>
public static class BringIn
{
    /// <summary>The kinds of file that can be brought in, by extension, without the point.</summary>
    public static IReadOnlyList<string> Extensions { get; } = ["png", "glb", "gltf", "ogg", "wav", "xm", "ttf", "otf"];

    /// <summary>
    /// The types an asset from a file may be, its first the usual one, or a <see cref="ModEditException"/> that says why there's none. A glTF with the parts of one of the game's models in it, as
    /// <see cref="AnimatedModel"/> wrote it out, is an animation and never a model, as the model in it isn't the mod's to have; and so is one with a shot's place in it, as <see cref="ShotModel"/> wrote that, a camera's move.
    /// </summary>
    public static IReadOnlyList<string> TypesFor(string path) => Path.GetExtension(path).TrimStart('.').ToLowerInvariant() switch
    {
        "png" => [RecordTypes.Image, RecordTypes.Texture],
        "glb" or "gltf" => IsMove(path) ? [RecordTypes.CameraMove] : IsAnimation(path) ? [RecordTypes.Animation] : [RecordTypes.Scene],
        "jpg" or "jpeg" or "webp" or "gif" or "bmp" or "tga" or "psd" or "kra" or "xcf" or "svg" => throw new ModEditException($"{Path.GetFileName(path)} isn't a PNG, which a mod's pictures are. Save it as one in an image editor."),
        "blend" or "obj" or "fbx" or "dae" or "stl" or "ply" or "usd" or "usdz" => throw new ModEditException($"{Path.GetFileName(path)} isn't a glTF, which a mod's models are. Open it in Blender and export it as glTF 2.0 (.glb)."),
        "wav" or "ogg" or "xm" => [RecordTypes.Sequence],
        "ttf" or "otf" => [RecordTypes.Typeface],
        "ttc" or "otc" or "woff" or "woff2" or "fon" or "fnt" or "pfb" or "bdf" => throw new ModEditException($"{Path.GetFileName(path)} isn't a TTF or an OTF, which a mod's fonts are. Get it as one, or save it as one in a font editor."),
        "mp3" or "flac" or "m4a" or "aac" or "wma" or "opus" or "oga" or "aif" or "aiff" => throw new ModEditException($"{Path.GetFileName(path)} isn't a WAV or an OGG, which a mod's sounds and music are. {RecordingFile.SaveAs}"),
        "mid" or "midi" or "mod" or "it" or "s3m" or "mptm" => throw new ModEditException($"{Path.GetFileName(path)} is notes to be played, of a kind a mod can't have. Open it in OpenMPT and save it as an XM, or export it as OGG Vorbis or WAV from the program it was made in."),
        _ => throw new ModEditException($"{Path.GetFileName(path)} is nothing a mod can use: a picture is a .png, a model a .glb or .gltf, a sound or music an .ogg, a .wav or an .xm, and a font a .ttf or an .otf."),
    };

    private static bool IsAnimation(string path) => Whole(path) is { } file && AnimationReader.SceneIn(Packed(path, file, isWhole: false)) is not null;

    private static bool IsMove(string path) => Whole(path) is { } file && CameraMoveReader.IsFor(Packed(path, file, isWhole: false));

    // Of a .gltf that's only looked into, the files beside it needn't be there.
    private static byte[] Packed(string path, byte[] file, bool isWhole = true)
    {
        try
        {
            return OrdinaryModel.Pack(file, beside => Whole(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, beside)) ?? (isWhole ? null : []));
        }
        catch (InvalidDataException) when (!isWhole)
        {
            return file;
        }
    }

    /// <summary>What an asset is called by the name of its file, <c>straw_hat</c> for "Straw Hat.png".</summary>
    public static string NameFor(string path, string type) =>
        ModSession.IdFor(Path.GetFileNameWithoutExtension(path)) is { Length: > 0 } name && !ModPaths.IsReserved(name) ? name : type;

    /// <summary>An ID of the mod's own for a file, by its name, which nothing has yet.</summary>
    public static RecordId Suggest(ModSession session, string path, string type) => Suggest(session, path, type, []);

    private static RecordId Suggest(ModSession session, string path, string type, IReadOnlyCollection<RecordId> taken)
    {
        var name = NameFor(path, type);
        var mod = session.Mod ?? throw new InvalidOperationException("No mod is open.");
        for (var n = 1; ; n++)
        {
            var id = RecordId.Parse($"{mod.Id}:{type}/{name}{(n == 1 ? "" : $"_{n}")}");
            if (mod.Asset(id) is null && !mod.Contains(id) && !taken.Contains(id))
                return id;
        }
    }

    /// <summary>
    /// A file's bytes as the mod keeps them: a model with every file it needs put inside it, or an animation by itself. One that can't be used is a <see cref="ModEditException"/>.
    /// </summary>
    /// <param name="plugins">What has the model that an animation is of.</param>
    /// <param name="animation">Which of a file's animations, by its name, or null for the one that's new. Where that can't be told it's a <see cref="WhichAnimationException"/>.</param>
    /// <param name="camera">Which of a file's cameras, by its name, or null for the only one. Where there are more it's a <see cref="WhichCameraException"/>.</param>
    public static byte[] Read(string path, string type, PluginSet plugins, string? animation = null, string? camera = null)
    {
        if (type == RecordTypes.CameraMove)
            return Move(path, animation, camera).File;
        if (!TypesFor(path).Contains(type))
            throw new ModEditException($"{Path.GetFileName(path)} can't be {FileOf(type)}.");
        var content = Whole(path) ?? throw new ModEditException($"There's no {path}.");
        try
        {
            if (type is RecordTypes.Scene or RecordTypes.Animation)
                content = Packed(path, content);
            if (type == RecordTypes.Animation)
                content = AnimationReader.Read(content, animation, scene => SceneJoints.For(plugins, scene)).Clip;
        }
        catch (InvalidDataException e)
        {
            throw new ModEditException($"{Path.GetFileName(path)} can't be used. {e.Message}", e);
        }
        return AssetCheck.Of(type, content).Problem is { } problem ? throw new ModEditException($"{Path.GetFileName(path)} can't be used. {problem}") : content;
    }

    /// <summary>A camera's move, by itself, out of a file. One that has none is a <see cref="ModEditException"/>.</summary>
    public static ReadMove Move(string path, string? animation = null, string? camera = null)
    {
        var content = Whole(path) ?? throw new ModEditException($"There's no {path}.");
        try
        {
            return CameraMoveReader.Read(Packed(path, content), camera, animation);
        }
        catch (InvalidDataException e)
        {
            throw new ModEditException($"{Path.GetFileName(path)} can't be used. {e.Message}", e);
        }
    }

    /// <summary>Brings a file in as an asset, new or in place of another, as one step. A model that moves comes with its animations and an actor of them.</summary>
    public static Brought Bring(ModSession session, string path, RecordId id, string? animation = null, string? camera = null)
    {
        var one = Take(session, path, id, animation, camera);
        return new Brought(session.Edit($"{(id.Namespace == session.Mod?.Id ? "Bring in" : "Replace")} {id}", one.Put), one.Made, one.Says);
    }

    /// <summary>Brings several files in, each by the name it has, as one step. Where one can't be, none is.</summary>
    public static Brought BringAll(ModSession session, IReadOnlyList<string> paths, string? animation = null, string? camera = null)
    {
        var files = new List<Taken>();
        foreach (var path in paths)
        {
            var id = Suggest(session, path, TypesFor(path)[0], [.. files.SelectMany(f => f.Made)]);
            files.Add(Take(session, path, id, animation, camera));
        }
        return new Brought(session.Edit(files.Count == 1 ? $"Bring in {files[0].Made[0]}" : $"Bring in {files.Count} files", mod =>
        {
            foreach (var file in files)
                file.Put(mod);
        }), [.. files.Select(f => f.Made[0]), .. files.SelectMany(f => f.Made.Skip(1))], [.. files.SelectMany(f => f.Says)]);
    }

    /// <summary>A file as it's to be put in the mod.</summary>
    private sealed record Taken(IReadOnlyList<RecordId> Made, IReadOnlyList<string> Says, Action<ModProject> Put);

    /// <summary>Whether a file can be brought in for an actor or for someone's body: whether it's a model that moves.</summary>
    public static bool IsSomeone(string path) => TypesFor(path).Contains(RecordTypes.Scene) && Whole(path) is { } file && MovingModel.Moves(Packed(path, file, isWhole: false));

    private static Taken Take(ModSession session, string path, RecordId id, string? animation, string? camera)
    {
        if (id.Type is RecordTypes.Actor or RecordTypes.Entity)
            return TakeInPlace(session, path, id);
        if (id.Type == RecordTypes.CameraMove)
        {
            var move = Move(path, animation, camera);
            return new Taken([id], [move.Says], mod => mod.SetAsset(id, move.File));
        }
        if (id.Type == RecordTypes.Scene && TypesFor(path).Contains(id.Type) && Whole(path) is { } file && Packed(path, file, isWhole: false) is var packed && MovingModel.Moves(packed))
            return TakeMoving(session, path, id);
        if (id.Type == RecordTypes.Sequence)
            return Path.GetExtension(path).Equals(".xm", StringComparison.OrdinalIgnoreCase) ? TakeSong(session, path, id) : TakeSound(session, path, id);
        if (id.Type == RecordTypes.Typeface)
            return TakeFont(session, path, id);
        var content = Read(path, id.Type, session.Plugins, animation);
        return new Taken([id], [], mod => mod.SetAsset(id, content));
    }

    /// <summary>How long a file is, in seconds, from which it's taken for music where nothing says which it is.</summary>
    public const double MusicFrom = 30;

    /// <summary>
    /// A sound or a piece of music, with the record that says how it's played: it's heard through for how loud it is, and what its author has said of one that's there already is kept (docs/systems/audio.md#a-mods-own-sounds).
    /// </summary>
    private static Taken TakeSound(ModSession session, string path, RecordId id)
    {
        var (mod, name) = (session.Mod ?? throw new InvalidOperationException("No mod is open."), Path.GetFileName(path));
        var content = Read(path, id.Type, session.Plugins);
        RecordingFile file;
        RecordingMeasure measure;
        SampleLoop? own;
        try
        {
            file = RecordingFile.Parse(content);
            (measure, own) = (RecordingMeasure.Of(file), file.OwnLoop());
        }
        catch (InvalidDataException e)
        {
            throw new ModEditException($"{name} can't be used. {e.Message}", e);
        }
        if (measure.IsSilent)
            throw new ModEditException($"{name} can't be used. There's nothing to be heard in it: it's silent from beginning to end.");

        var record = mod.GetJson(id);
        var isNew = record is null;
        record ??= new JsonObject { ["id"] = id.ToString(), ["label"] = LabelFor(path) };
        var had = record["recording"] as JsonObject;
        var says = had ?? new JsonObject { ["volume"] = 1 };
        var length = string.Create(CultureInfo.InvariantCulture, $"{(file.Seconds < 60 ? $"{file.Seconds:0.##} seconds" : $"{(int)file.Seconds / 60}:{(int)file.Seconds % 60:00}")} long, {(file.Channels == 2 ? "stereo" : "mono")}, at {file.Rate:N0} Hz");
        var told = new List<string>();
        if (had is null)
        {
            var isMusic = own is not null || file.Seconds >= MusicFrom;
            if (isMusic)
                says["music"] = true;
            told.Add(isMusic ? $"It's {length}. It's taken for music{(own is not null ? ", as it says where it loops" : $", as it's {MusicFrom:0} seconds or more")}: if it's a sound, turn off recording.music."
                : $"It's {length}. It's taken for a sound: if it's music, turn on recording.music.");
        }
        else
            told.Add($"It's {length}.");
        says["loudness"] = measure.PlayedBy;
        // What the file says itself goes, and one that was put in by hand stays if there's still that much of it.
        var was = Loop(says["loop"]);
        var before = mod.Asset(id) is { } earlier && RecordingFile.ExtensionFor(earlier) != "dcm" ? FactsOf(earlier) : null;
        var loop = own;
        if (loop is null && was is not null)
        {
            // It's in samples, of which another rate has more or fewer.
            var scale = before is { } b ? (double)file.Rate / b.Rate : 1;
            var (start, end) = ((int)Math.Round(was.Start * scale), (int)Math.Round(was.End * scale));
            if (before is not null && was.End == before.Frames)
                end = file.Frames;
            loop = end <= file.Frames && start < end ? new SampleLoop(start, end) : null;
            if (loop is null)
                told.Add("It's over before the loop you had set is, so it goes round all of it now.");
        }
        if (loop is null)
            says.Remove("loop");
        else
            says["loop"] = new JsonObject { ["start"] = loop.Start, ["end"] = loop.End };
        if (own is not null)
            told.Add(string.Create(CultureInfo.InvariantCulture, $"It says it goes round from {(double)own.Start / file.Rate:0.##} to {(double)own.End / file.Rate:0.##} seconds, and does."));
        if (measure.SilentFor > 0.15 && says["music"] is null)
            told.Add(string.Create(CultureInfo.InvariantCulture, $"It begins with {measure.SilentFor:0.0#} seconds of silence, so it's heard that much late: cut them off, if it's to be heard at once."));
        record["recording"] ??= says;
        if (isNew)
            told.Add($"Name it where a sound is named, such as a script's: {{ \"op\": \"sound.play\", \"sound\": \"{id}\" }}.");
        return new Taken([id], told, to =>
        {
            to.SetAsset(id, content);
            to.Set(id, record);
        });

        static SampleLoop? Loop(JsonNode? node) => node is JsonObject o && o["start"] is JsonValue s && o["end"] is JsonValue e && s.TryGetValue(out int start) && e.TryGetValue(out int end) ? new SampleLoop(start, end) : null;

        static RecordingFacts? FactsOf(byte[] file)
        {
            try
            {
                return RecordingFile.Parse(file).Facts;
            }
            catch (InvalidDataException)
            {
                return null;
            }
        }
    }

    /// <summary>
    /// A tracker's module, as a sequence of the game's own kind: its notes, its instruments, and those of its samples that aren't the game's (docs/systems/audio.md#music-from-a-tracker).
    /// </summary>
    private static Taken TakeSong(ModSession session, string path, RecordId id)
    {
        var (mod, name) = (session.Mod ?? throw new InvalidOperationException("No mod is open."), Path.GetFileName(path));
        ReadSong song;
        try
        {
            song = ModuleSong.Read(Whole(path) ?? throw new ModEditException($"There's no {path}."), session.Plugins, id, mod.Id);
        }
        catch (InvalidDataException e)
        {
            throw new ModEditException($"{name} can't be used. {e.Message}", e);
        }
        var record = mod.GetJson(id);
        var isNew = record is null;
        record ??= new JsonObject { ["id"] = id.ToString(), ["label"] = LabelFor(path) };
        // The samples that came with it before and aren't in it now go.
        var kept = song.Samples.Select(s => s.Id).ToHashSet();
        var gone = (mod.TryGet<SequenceRecord>(id)?.Instruments ?? []).Select(i => i.Sample).Distinct()
            .Where(s => s.Namespace == mod.Id && s.Key.StartsWith(ModuleSong.Prefix(id), StringComparison.Ordinal) && !kept.Contains(s) && mod.Asset(s) is not null).ToList();
        record["tracks"] = song.Tracks;
        record["instruments"] = new JsonArray([.. song.Instruments.Select(i =>
        {
            var instrument = new JsonObject { ["sample"] = i.Sample.ToString() };
            if (i.Loop is { } loop)
                instrument["loop"] = new JsonObject { ["start"] = loop.Start, ["end"] = loop.End };
            return instrument;
        })]);
        record["loopPosition"] = song.LoopPosition;
        if (song.HighNotes)
            record["highNotes"] = true;
        else
            record.Remove("highNotes");
        record.Remove("recording");
        var says = song.Says.ToList();
        if (isNew)
            says.Add($"Name it where a sound is named, such as a map set's music: {{ \"music\": \"{id}\" }}.");
        return new Taken([id, .. song.Samples.Select(s => s.Id)], says, to =>
        {
            foreach (var sample in gone)
                to.SetAsset(sample, null);
            foreach (var (sample, pcm) in song.Samples)
                to.SetAsset(sample, Wav.Encode(pcm, 22050));
            to.SetAsset(id, song.Stream);
            to.Set(id, record);
        });
    }

    /// <summary>The game's fonts' lines are this far apart, and the menus' lists are laid out for it.</summary>
    private const int LineOfGames = 11;

    /// <summary>
    /// A TTF or an OTF, with a font of it that fits the menus as they are, where nothing in the mod is one yet (docs/formats/text.md#a-font-from-a-ttf-or-an-otf).
    /// </summary>
    private static Taken TakeFont(ModSession session, string path, RecordId id)
    {
        var mod = session.Mod ?? throw new InvalidOperationException("No mod is open.");
        var content = Read(path, id.Type, session.Plugins);
        var notes = AssetCheck.Of(id.Type, content).Notes;
        var font = RecordId.Parse($"{mod.Id}:{RecordTypes.Font}/{id.Key}");
        if (id.Namespace != mod.Id || mod.Contains(font) || mod.Records.Any(r => r.Type == RecordTypes.Font && mod.GetJson(r)?["outline"]?["file"]?.ToString() == id.ToString()))
            return new Taken([id], notes, to => to.SetAsset(id, content));

        var size = FontFace.SizeFor(OutlineFont.Parse(content), LineOfGames - FontFace.LineGap);
        var record = new JsonObject
        {
            ["id"] = font.ToString(), ["label"] = LabelFor(path),
            ["outline"] = new JsonObject { ["file"] = id.ToString(), ["size"] = size, ["lineHeight"] = LineOfGames, ["without"] = "<>|^_\\`~" },
            ["fallback"] = RecordId.Decimal(RecordTypes.Font, 0).ToString(),
        };
        return new Taken([id, font], [
            $"Made {font} of it, {size} pixels in size with lines {LineOfGames} apart, as the game's are. If it was drawn pixel by pixel, set outline.size to the size it was drawn for.",
            "The controller's buttons and the menus' signs, such as the skull and the heart, are drawn in the game's own font, which is its fallback.",
            $"For the game to write in it, patch {session.Plugins.TrySingleton<GameRecord>()?.Id ?? RecordId.Decimal(RecordTypes.Game, 0)}: {{ \"mainFont\": \"{font}\" }}, or slimFont for the lists and details of the Party tab.",
            .. notes], to =>
        {
            to.SetAsset(id, content);
            to.Set(font, record);
        });
    }

    /// <summary>What a sound is called by the name of its file, "Horn of kynon" for <c>horn_of_kynon.ogg</c>.</summary>
    private static string LabelFor(string path) =>
        Path.GetFileNameWithoutExtension(path).Replace('_', ' ').Trim() is { Length: > 0 } name ? char.ToUpperInvariant(name[0]) + name[1..] : "Sound";

    /// <summary>The actor of a model that moves, by the model.</summary>
    public static RecordId ActorOf(RecordId scene) => RecordId.Parse($"{scene.Namespace}:{RecordTypes.Actor}/{scene.Key}");

    /// <summary>
    /// A model of someone the game has, in place of theirs (docs/formats/actors.md#one-in-place-of-another): it's brought in as one of the mod's own with an actor of its own, and theirs is given that in its place.
    /// </summary>
    /// <param name="id">The actor, or an entity, whose body's it is. One of the mod's own that was made of a model is that model, to be brought in again.</param>
    private static Taken TakeInPlace(ModSession session, string path, RecordId id)
    {
        var (mod, name) = (session.Mod ?? throw new InvalidOperationException("No mod is open."), Path.GetFileName(path));
        var actor = id;
        if (id.Type == RecordTypes.Entity)
        {
            var body = mod.GetJson(id) is { } who ? who["body"]?["actor"]?.ToString() : throw new ModEditException($"There's no {id}.");
            if (body is null || !RecordId.TryParse(body, out actor) || actor.Type != RecordTypes.Actor)
                throw new ModEditException($"{id} has no body to put {name} on.");
            // Whoever is a copy of someone would change them as well.
            if (id.Namespace == mod.Id && actor.Namespace != mod.Id)
                throw new ModEditException($"{id} has the body of everyone with {actor}. For {name} to be theirs alone, bring it in by itself and give them its actor, as their body's. For it to be everyone's, bring it in for {actor}.");
        }
        var record = mod.GetJson(actor) ?? throw new ModEditException($"There's no {actor}{(session.Plugins.Contains(actor) ? $" in what {mod.Id} needs: add {actor.Namespace} to its dependencies" : "")}.");
        if (!TypesFor(path).Contains(RecordTypes.Scene))
            throw new ModEditException($"{name} is no model, which is what takes {actor}'s place.{(TypesFor(path)[0] == RecordTypes.Animation ? " It's an animation: bring it in without an ID, and name it in the actor's states." : "")}");
        if (Whole(path) is not { } file)
            throw new ModEditException($"There's no {path}.");
        if (!MovingModel.Moves(Packed(path, file, isWhole: false)))
            throw new ModEditException($"{name} doesn't move, so it can't take {actor}'s place: whoever has it would be a statue. Put it on an armature, give it an Idle and a Walk, and export it with its animations.");

        if (actor.Namespace == mod.Id)
        {
            return RecordId.TryParse(record["scene"]?.ToString() ?? "", out var own) && ActorOf(own) == actor ? TakeMoving(session, path, own)
                : throw new ModEditException($"{actor} wasn't made of a model that was brought in. Bring {name} in by itself, and use the actor it makes.");
        }
        // Again, it's the one that's there already, whatever the file is called now.
        RecordId? before = record["replacedBy"] is { } by && RecordId.TryParse(by.ToString(), out var last) && last.Namespace == mod.Id ? last : null;
        var scene = before is { } b && RecordId.TryParse(mod.GetJson(b)?["scene"]?.ToString() ?? "", out var its) && ActorOf(its) == b ? its : RecordId.Parse($"{mod.Id}:{RecordTypes.Scene}/{NameFor(path, RecordTypes.Scene)}");
        // A model that's in the mod already may be for several, but not one of something else.
        if (mod.Asset(scene) is not null && mod.GetJson(ActorOf(scene))?["scene"]?.ToString() != scene.ToString())
            scene = Suggest(session, path, RecordTypes.Scene);
        var had = session.Plugins.All<DbRecord>(RecordTypes.Entity).Where(e => e.Body?.Actor == actor).ToList();
        var whose = had.Select(e => e.Name).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct()
            // Those the game's makers only numbered come last.
            .OrderBy(n => n.Any(char.IsDigit)).ThenBy(n => n, StringComparer.Ordinal).ToList();
        const int Told = 6;
        List<string> says = [$"It's in place of {actor}{(whose.Count == 0 ? "" : $", which is the body of {string.Join(", ", whose.Take(Told))}{(whose.Count > Told ? $" and {whose.Count - Told} more" : "")}")}. Reverting {actor} gives {(whose.Count == 1 ? "them" : "it")} the old one back."];
        if (had.Any(e => session.Plugins.GetJson(e.Id)?["body"]?["weaponsModelled"]?.ToString() == "true"))
            says.Add($"The old one has its weapon in its hand already, and this one is given what it fights with to hold. If yours has one too, turn on inPlace.weaponsModelled in {ActorOf(scene)}.");
        if (before is null && had.Select(e => e.Portrait).OfType<RecordId>().Distinct().ToList() is [var portrait])
            says.Add($"Their portrait is still the old one's: bring a picture in for {portrait} to change that as well.");
        var taken = TakeMoving(session, path, scene, isInPlace: true);
        return taken with
        {
            Made = [.. taken.Made, actor], Says = [says[0], .. taken.Says, .. says.Skip(1)], Put = to =>
            {
                taken.Put(to);
                record["replacedBy"] = ActorOf(scene).ToString();
                to.Set(actor, record);
            },
        };
    }

    /// <param name="isInPlace">Whether it's to be in place of one of the game's.</param>
    private static Taken TakeMoving(ModSession session, string path, RecordId id, bool isInPlace = false)
    {
        var name = Path.GetFileName(path);
        var mod = session.Mod ?? throw new InvalidOperationException("No mod is open.");
        if (id.Namespace != mod.Id)
        {
            // The animations are the actor's, and go with the model.
            var whose = session.Plugins.All<ActorRecord>(RecordTypes.Actor).Select(a => session.Plugins.ActorAsWritten(a.Id)).OfType<ActorRecord>().FirstOrDefault(a => a.Scene == id);
            throw new ModEditException($"{name} moves, and {id} is a model alone. {(whose is null ? "Bring it in as one of the mod's own, and give its actor to whoever is to have it, as their body's actor." : $"To put it in place of the one that moves by that, animations and all, bring it in for its actor, {whose.Id}.")}");
        }
        ReadModel model;
        try
        {
            model = MovingModel.Read(Packed(path, Whole(path)!), id, [.. session.Plugins.All<RequestRecord>(RecordTypes.Request).Select(r => (r.Id, r.Label)), .. session.Plugins.All<ExpressionRecord>(RecordTypes.Expression).Select(e => (e.Id, e.Label))], [.. session.Plugins.All<GripRecord>(RecordTypes.Grip).Select(g => (g.Id, g.Label))]);
        }
        catch (InvalidDataException e)
        {
            throw new ModEditException($"{name} can't be used. {e.Message}", e);
        }
        if (AssetCheck.Of(RecordTypes.Scene, model.Scene).Problem is { } problem)
            throw new ModEditException($"{name} can't be used. {problem}");

        // Those of its that came with it before and aren't in it now go, and any other animation in the way stays, under its name.
        var had = session.Plugins.LastAssetIds.Where(a => a.Type == RecordTypes.Animation && a.Namespace == mod.Id && ModClip.For(session.Plugins, a) is { } clip && clip.Scene == id).ToHashSet();
        RecordId AnimationOf(ModelClip clip) => AnimationCalled(clip.Key);

        RecordId AnimationCalled(string key)
        {
            for (var n = 1; ; n++)
            {
                var animation = RecordId.Parse($"{mod.Id}:{RecordTypes.Animation}/{id.Key.Replace('/', '_')}_{key}{(n == 1 ? "" : $"_{n}")}");
                if (had.Contains(animation) || mod.Asset(animation) is null)
                    return animation;
            }
        }
        var grips = model.Grips.Select(g => (Id: AnimationCalled(g.Key), g.Grip, g.Clip)).ToList();
        var clips = model.Clips.Select(c => (Id: AnimationOf(c), c.Clip)).Concat(grips.Select(g => (g.Id, g.Clip))).ToList();
        var gone = had.Except(clips.Select(c => c.Id)).ToList();
        var actor = ActorOf(id);
        var record = ActorMaking.Make(actor, id, model.Clips, AnimationOf);
        var was = mod.GetJson(actor);
        if (was is not null)
            record = (string?)was["scene"] == id.ToString() ? ActorMaking.Merge(was, record, gone.Select(g => g.ToString()).ToHashSet()) : throw new ModEditException($"There's already a {actor}, of another model. Call the file something else.");
        ActorMaking.PutGrips(record, [.. grips.Select(g => (g.Grip, g.Id))], gone.Select(g => g.ToString()).ToHashSet());
        ActorMaking.Put(record, model.Measured, mod.Asset(id) is { } old ? MovingModel.MeasuredIn(old) : null, isInPlace);

        var says = new List<string> { $"{(was is null ? "Made" : "Updated")} {actor} of it, which plays {string.Join(", ", model.Clips.Where(c => c.Name is not null).Select(c => c.Name))}{(model.Clips.All(c => c.Name is null) ? "nothing of its own" : "")}." };
        says.AddRange(model.Says);
        if (record["inPlace"] is JsonObject fit)
        {
            says.Add(fit["strike"] is { } lands ? string.Create(CultureInfo.InvariantCulture, $"Its blows land {(float)lands * 100:0}% of the way through, by how fast its hand goes{(fit["strikes"] is JsonObject { Count: > 0 } ? ", but for those that say otherwise" : "")}. If that looks early or late, change inPlace.strike in {actor}.")
                : $"When its blows land can't be told, so that's as with the old one: look at one, and set inPlace.strike in {actor}.");
        }
        if (was is null && !isInPlace)
            says.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"For whoever is to look so: \"body\": {{ \"actor\": \"{actor}\", \"radius\": {Math.Clamp(model.Width / 2, 0.5f, 1.5f):0.##}, \"scale\": 1, \"height\": {model.Height:0.##} }}."));
        return new Taken([id, actor, .. clips.Select(c => c.Id)], says, to =>
        {
            to.SetAsset(id, model.Scene);
            foreach (var (animation, content) in clips)
                to.SetAsset(animation, content);
            to.Set(actor, record);
            foreach (var animation in gone)
                to.SetAsset(animation, null);
        });
    }

    /// <summary>
    /// Why a shot or a song, with the game's models or samples in it, can't be written out to a file, as a sentence, or null where they can: never into the folder of a mod, which they'd be given to others with, nor anywhere among the plugins.
    /// </summary>
    /// <param name="plugins">The plugins' folder.</param>
    /// <param name="has">What of the game's is in it.</param>
    public static string? WhyNotThere(string file, string plugins, string has = "models")
    {
        var at = Path.GetFullPath(file);
        var isAmong = at.StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(plugins)) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        for (var folder = Path.GetDirectoryName(at); !isAmong && folder is not null; folder = Path.GetDirectoryName(folder))
            isAmong = File.Exists(Path.Combine(folder, "plugin.json"));
        return isAmong ? $"{at} is in a mod's folder. What's written out has the game's own {has} in it, which a mod must never have: put it somewhere else." : null;
    }

    private static string FileOf(string type) => type == RecordTypes.Scene ? "a model" : type == RecordTypes.Animation ? "an animation" : type == RecordTypes.CameraMove ? "a camera's move" : type == RecordTypes.Image ? "an image" : type == RecordTypes.Sequence ? "a sound" : type == RecordTypes.Typeface ? "a font's outlines" : $"a {type}";

    private static byte[]? Whole(string path)
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists)
                return null;
            // What's taken out of a glTF may be the least part of it, as a camera is of a whole place: that's as large as it may be on its own account.
            var most = file.Extension.ToLowerInvariant() is ".glb" or ".gltf" or ".bin" ? 8L * AssetCheck.MostBytes : AssetCheck.MostBytes;
            if (file.Length > most)
                throw new ModEditException($"{file.Name} is {file.Length / (1024 * 1024)} MB, and a file may be {most / (1024 * 1024)} at most.");
            return File.ReadAllBytes(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new ModEditException($"{path} can't be read: {e.Message}", e);
        }
    }
}
