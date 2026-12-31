using System.Text.Json.Nodes;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>Something in a record that's worth a look and isn't a problem: the game starts with it.</summary>
/// <param name="Path">The field it's about.</param>
public sealed record ModNote(RecordId Record, string Path, string Says);

/// <summary>
/// What a mod has that won't be as it may be meant: what in its conversations won't play (<see cref="ScriptNotes"/>), a journal entry with no words that a flag gives, someone in a pose their model can't take, an errand that can't be done as it's written, a mark that its chunk has already, one of the game's things that's moved or reaches further where the game doesn't look for it, scenery that blocks the way with nothing solid in it or with a shape that isn't used, what of its models isn't drawn, what one in place of the game's can't do (<see cref="InPlaceNotes"/>), a part of a menu that no style shows, and what of its sounds isn't heard as it may be meant. The Problems panel and
/// <c>mod check</c> list them apart from what's wrong.
/// </summary>
public static class ModNotes
{
    /// <summary>The notes on every record that the open mod has or changes; none with no mod open.</summary>
    /// <param name="hears">Whether its sounds and music are heard through, which takes about a second for a song (<see cref="OfSound"/>).</param>
    public static IReadOnlyList<ModNote> Of(ModSession session, bool hears = false)
    {
        var touched = session.Touched.OrderBy(i => i, PluginCatalog.InOrder).ToList();
        // An entry is given by a flag, so one of either that the mod touches will do.
        return [.. touched.Where(i => i.Type == RecordTypes.Script).SelectMany(s => OfScript(session.Catalog, s)),
            .. touched.Where(i => i.Type is RecordTypes.Journal or RecordTypes.Flag).Select(i => i.Type == RecordTypes.Flag ? EntryOf(session.Plugins, i) : i).OfType<RecordId>().Distinct()
                .Select(i => OfEntry(session.Catalog, i)).OfType<ModNote>(),
            .. touched.Where(i => i.Type == RecordTypes.Chunk).SelectMany(i => OfChunk(session.Catalog, i)),
            .. touched.Where(i => i.Type == RecordTypes.Shot).SelectMany(i => OfShot(session.Plugins, i)),
            .. touched.SelectMany(i => OfAsset(session.Plugins, i)),
            .. touched.SelectMany(i => InPlaceNotes.Of(session, i)),
            .. touched.Where(i => i.Type == RecordTypes.Font).Select(i => OfFont(session.Plugins, i)).OfType<ModNote>(),
            .. touched.Where(i => i.Type == RecordTypes.Menu).SelectMany(i => OfMenu(session.Plugins, i)),
            .. touched.Where(i => i.Type == RecordTypes.Actor).SelectMany(i => OfFingers(session.Plugins, i)),
            .. hears ? touched.Where(i => i.Type == RecordTypes.Sequence).SelectMany(i => OfSound(session.Plugins, i)) : []];
    }

    /// <summary>What's on the screen itself in a menu and is the root of none of its styles, so it's never shown (docs/systems/menus.md#styles).</summary>
    private static IEnumerable<ModNote> OfMenu(PluginSet plugins, RecordId id)
    {
        if (plugins.TryGet<MenuRecord>(id) is not { Styles.Count: > 0 } menu)
            yield break;
        var roots = menu.Styles.Values.Select(s => s.Root).Where(r => menu.Elements.GetValueOrDefault(r) is { Parent: null }).Distinct().ToList();
        if (roots.Count == 0)
            yield break;
        foreach (var name in menu.Elements.Where(e => e.Value.Parent is null && !roots.Contains(e.Key)).Select(e => e.Key))
            yield return new ModNote(id, $"elements.{name}", $"{name} is never shown: it's in no other element, and none of the menu's styles has it as its root. Put it in {string.Join(" or ", roots)}, or give it to a style.");
    }

    /// <summary>Who in a composed shot is told to have an expression that their model hasn't got, or to look with eyes that it hasn't.</summary>
    private static IEnumerable<ModNote> OfShot(PluginSet plugins, RecordId id)
    {
        foreach (var member in plugins.TryGet<ShotRecord>(id)?.Cast ?? [])
        {
            if ((member.Entity ?? member.Model) is not { } who || who.Type is not (RecordTypes.Entity or RecordTypes.Actor))
                continue;
            foreach (var face in member.Expressions ?? [])
            {
                if (face.Expression is { } expression && ActorFace.Lacks(plugins, who, expression) is { } lacks)
                    yield return new ModNote(id, $"cast[{member.Key}].expressions[{face.Tick}].expression", lacks);
            }
            foreach (var look in member.Looks ?? [])
            {
                if (look.EyesOnly && who.Type == RecordTypes.Entity && HeadRules.HasNoEyes(plugins, who))
                    yield return new ModNote(id, $"cast[{member.Key}].looks[{look.Tick}].eyesOnly", $"{plugins.TryGet<DbRecord>(who)?.Name ?? member.Key} looks at nothing: this is for the eyes alone, and their model has none that turn.");
            }
        }
    }

    /// <summary>Who in a chunk is to be found in a pose that their model has no animation for (docs/systems/wanderers.md#a-pose), and what of its errands won't be done (<see cref="Errands"/>).</summary>
    private static IEnumerable<ModNote> OfChunk(PluginCatalog catalog, RecordId id)
    {
        if (catalog.Plugins.TryGet<ChunkRecord>(id) is not { } chunk)
            yield break;
        foreach (var npc in chunk.Objects.OfType<NpcObject>())
        {
            if (npc.Pose is { } pose && Poses.For(catalog.Plugins, npc.Entity) is { } has && !has.Contains(pose.Request))
                yield return new ModNote(id, $"objects[{ChunkRecord.KeyOf(chunk.ObjectId(npc))}].pose", $"{RecordNames.Of(catalog, npc.Entity)}'s model has no {RecordNames.Of(catalog, pose.Request)}, so they stand and wander as if they had no pose. "
                    + $"It has {string.Join(", ", has.Select(r => RecordNames.Of(catalog, r)))}.");
        }
        foreach (var note in Errands.Notes(catalog, chunk))
            yield return note;
        foreach (var note in Solids(catalog.Plugins, chunk))
            yield return note;
        foreach (var note in RepeatedMarks(catalog, chunk))
            yield return note;
        foreach (var note in PastTheirCells(catalog.Plugins, id))
            yield return note;
    }

    /// <summary>Things that the mod moves or has reach further, by a file written by hand, and that the game looks for only where they were: the form and the map clear what says so.</summary>
    private static IEnumerable<ModNote> PastTheirCells(PluginSet plugins, RecordId chunk)
    {
        if (plugins.Below?.GetJson(chunk)?["objects"] is not JsonArray were || plugins.GetJson(chunk)?["objects"] is not JsonArray objects)
            yield break;
        var beneath = were.OfType<JsonObject>().Where(o => o["cells"] is not null && o["index"] is not null).ToDictionary(o => o["index"]!.ToString());
        foreach (var o in objects.OfType<JsonObject>())
        {
            if (o["index"]?.ToString() is { } key && MapEdits.PastItsCells(o, beneath.GetValueOrDefault(key)) is { } field)
                yield return new ModNote(chunk, $"objects[{key}].{field}", $"{(field == "position" ? "It's been moved, but the game still looks for it only where it was" : "It reaches further, but the game still looks for it only as far as it did")}. Clear Cells (\"cells\": null) to have it found by its place and how far it reaches.");
        }
    }

    /// <summary>The most triangles a shape has before a simpler one is suggested.</summary>
    private const int ManyTriangles = 2000;

    /// <summary>Scene objects that block the way (docs/systems/plugins.md#solid-models) and won't as they may be meant to. Those that a plugin beneath the mod has as they are aren't its to change.</summary>
    private static IEnumerable<ModNote> Solids(PluginSet plugins, ChunkRecord chunk)
    {
        var beneath = plugins.Below?.TryGet<ChunkRecord>(chunk.Id);
        foreach (var o in chunk.Objects.OfType<SceneObject>().Where(o => o.Blocks || o.Shape is not null))
        {
            var id = chunk.ObjectId(o);
            if (beneath?.Object(id) is SceneObject was && (was.Blocks, was.Shape) == (o.Blocks, o.Shape) && was.Models.SequenceEqual(o.Models))
                continue;
            var path = $"objects[{ChunkRecord.KeyOf(id)}]";
            var shown = o.Models.FirstOrDefault() is { Empty: false } first ? first.Model : (RecordId?)null;
            if (!o.Blocks)
                yield return new ModNote(chunk.Id, $"{path}.shape", "Shape isn't used, because Blocks the way is off. Turn that on, or clear Shape.");
            else if (o.Shape is null && shown is null)
                yield return new ModNote(chunk.Id, $"{path}.blocks", "It blocks the way, but it shows no model, so nothing is solid. Give it a model or a Shape.");
            else
            {
                var actor = o.Shape is null && shown is { Type: RecordTypes.Actor } its ? plugins.TryGet<ActorRecord>(its) : null;
                var scene = o.Shape ?? actor?.Scene ?? shown!.Value;
                // One that isn't there is a problem, and told as that.
                if (SolidShape.FileOf(plugins, scene) is not { } file)
                    continue;
                var count = SolidShape.Of(file, made: o.Shape is not null).Count;
                if (count == 0)
                    yield return new ModNote(chunk.Id, o.Shape is null ? $"{path}.blocks" : $"{path}.shape", o.Shape is null
                        ? "It blocks the way, but its model has no opaque faces, so nothing is solid. Give it a Shape, whose faces all block, or turn Blocks the way off."
                        : "Its Shape has no faces, so nothing is solid. Use another model for it.");
                else if (count > ManyTriangles)
                    yield return new ModNote(chunk.Id, $"{path}.shape", FormattableString.Invariant($"Its solid shape has {count:N0} triangles, which can slow the game down. Make a simpler model, such as a few boxes, and set it as the Shape."));
                if (actor is { States.Count: > 0 })
                    yield return new ModNote(chunk.Id, $"{path}.blocks", "Its model is animated, but what's solid doesn't move with it: it stays as the model stands before it's animated. If that's in the wrong place, give it a Shape.");
            }
        }
    }

    /// <summary>Marks that the mod gives to a second reference point of a chunk: a cut-scene finds the first that has one. What the plugins beneath it repeat by themselves is theirs.</summary>
    private static IEnumerable<ModNote> RepeatedMarks(PluginCatalog catalog, ChunkRecord chunk)
    {
        var points = chunk.Objects.OfType<ReferencePointObject>().Where(p => p.Mark is not null).ToLookup(p => p.Mark!.Value);
        var beneath = catalog.Plugins.Below?.TryGet<ChunkRecord>(chunk.Id) is { } was ? was.Objects.OfType<ReferencePointObject>().Where(p => p.Mark is not null).Select(p => (was.ObjectId(p), p.Mark!.Value)).ToHashSet() : [];
        foreach (var same in points.Where(p => p.Count() > 1))
        {
            var free = Enumerable.Range(Math.Max(same.Key, MapEdits.FirstMark), int.MaxValue - 0x20000).First(n => !points.Contains(n));
            var first = chunk.ObjectId(same.First());
            var (repeats, isFirst) = same.Skip(1).Select(p => chunk.ObjectId(p)).Where(id => !beneath.Contains((id, same.Key))).ToList() is { Count: > 0 } later ? (later, false) : beneath.Contains((first, same.Key)) ? ([], false) : ([first], true);
            foreach (var id in repeats)
            {
                yield return new ModNote(chunk.Id, $"objects[{ChunkRecord.KeyOf(id)}].mark", isFirst
                    ? $"Mark {same.Key} is {MapEdits.NameOf(catalog, chunk.ObjectId(same.ElementAt(1)))}'s too, and cut-scenes staged here find this one now, as it comes first. {free} is free."
                    : $"Mark {same.Key} is {MapEdits.NameOf(catalog, first)}'s already, and a cut-scene finds the first that has it, so never this one. {free} is free.");
            }
        }
    }

    /// <summary>A hand whose fingers stay open on what it holds, as there's no pose of them and nothing to tell how they close by (docs/formats/actors.md#grips).</summary>
    private static IEnumerable<ModNote> OfFingers(PluginSet plugins, RecordId id)
    {
        if (plugins.ActorAsWritten(id) is not { } actor || ActorGrips.For(plugins, actor) is not { } grips || grips.Hands.Where(h => grips.In(h, Grips.Closed) is null && !grips.StandsClosed(h)).ToList() is not { Count: > 0 } open)
            yield break;
        yield return new ModNote(id, "grips", $"The fingers of its {(open.Count == 2 ? "hands" : open[0].IsRight ? "right hand" : "left hand")} stay as its animations have them on what it holds. An animation called Grip Hilt, of one frame, says how they close. "
            + "Without one they're simply closed, if the bones say which they are: thumb, index, middle, ring and little.");
    }

    /// <summary>What's found by hearing a sound of the mod's through: that it can't be, that it's silent or begins so, and that how loud it is isn't what its record says.</summary>
    private static IEnumerable<ModNote> OfSound(PluginSet plugins, RecordId id)
    {
        const double Apart = 1.5, Late = 0.15;
        if (plugins.FindRecording(id) is not { } path || plugins.TryGet<SequenceRecord>(id) is not { } record)
            yield break;
        RecordingMeasure? measure = null;
        var problem = "";
        try
        {
            measure = RecordingMeasure.Of(RecordingFile.Read(path));
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            problem = e.Message;
        }
        if (measure is null)
            yield return new ModNote(id, "", $"It can't be heard to its end. {problem}");
        else if (measure.IsSilent)
            yield return new ModNote(id, "", "There's nothing to be heard in it: it's silent from beginning to end.");
        else
        {
            if (record.Recording?.Loudness is not { } says)
                yield return new ModNote(id, "recording.loudness", FormattableString.Invariant($"How loud it is hasn't been measured, so it may be louder or softer than the game's own. It's {measure.PlayedBy:0.0}: put that in \"recording\" as its \"loudness\", or bring the file in again."));
            else if (Math.Abs(says - measure.PlayedBy) > Apart)
                yield return new ModNote(id, "recording.loudness", FormattableString.Invariant($"It says {says:0.0}, and the file is {measure.PlayedBy:0.0}, so it's played {(measure.PlayedBy > says ? "louder" : "softer")} than the game's own. It may be another file than was measured: bring it in again. To have it louder or softer on purpose, change its volume."));
            if (measure.SilentFor > Late && record.Recording?.Music != true)
                yield return new ModNote(id, "", FormattableString.Invariant($"It begins with {measure.SilentFor:0.0#} seconds of silence, so it's heard that much late."));
        }
    }

    /// <summary>The space, letters and figures that a font hasn't got, which any text needs.</summary>
    public static ModNote? OfFont(PluginSet plugins, RecordId id)
    {
        if (plugins.TryGet<FontRecord>(id) is not { } font || FontFace.Of(font, plugins.FindTypeface) is null)
            return null;
        var faces = plugins.Faces(id);
        var missing = string.Concat(Enumerable.Range(' ', '~' - ' ' + 1).Select(c => (char)c).Where(c => (c == ' ' || char.IsAsciiLetterOrDigit(c)) && !FontFace.Draws(faces, c)));
        if (missing.Length == 0)
            return null;
        var says = missing.Trim() is { Length: > 0 } marks ? $"It has nothing for {string.Join(' ', marks.AsEnumerable())}, so the game leaves {(marks.Length == 1 ? "it" : "them")} out." : "";
        return new ModNote(id, font.Sheet is null ? "outline.file" : "sheet.glyphs", missing[0] == ' ' ? $"It has nothing for the space, so words run together and text is never broken into lines. {says}".TrimEnd() : says);
    }

    /// <summary>What of a mod's picture or model isn't drawn, or not as it is, or of its sound is more than it need be.</summary>
    private static IEnumerable<ModNote> OfAsset(PluginSet plugins, RecordId id)
    {
        if (id.Type == RecordTypes.Sequence)
            return plugins.FindRecording(id) is { } sound ? AssetCheck.Notes(id.Type, sound).Select(n => new ModNote(id, "", n)) : [];
        if (!AssetCheck.IsReady(id.Type) || (id.Type == RecordTypes.Typeface ? plugins.FindTypeface(id) : plugins.FindAsset(id, AssetCheck.ExtensionOf(id.Type)!)) is not { } file)
            return [];
        var notes = AssetCheck.Notes(id.Type, file).Select(n => new ModNote(id, "", n));
        if (id.Type == RecordTypes.Image && PngHeader.Size(file) is var (width, height) && plugins.ImageSize(id) is { Width: > 0, Height: > 0 } drawn
            && Math.Abs(width * drawn.Height / (float)(height * drawn.Width) - 1) > 0.1f)
            notes = notes.Append(new ModNote(id, "", $"It's {width} × {height}, and is drawn {drawn.Width} × {drawn.Height}, so it's stretched."));
        return notes;
    }

    private static IEnumerable<ModNote> OfScript(PluginCatalog catalog, RecordId script)
    {
        if (!catalog.Plugins.Contains(script) || catalog.Plugins.GetJson(script) is not { } json)
            return [];
        var graph = new ScriptGraph(json, ScriptForm.CallersOf(catalog, script).Count > 0);
        return ScriptNotes.Of(graph, catalog.Plugins, ScriptLimits.Of(catalog, script, graph)).Select(n => new ModNote(script, ScriptForm.PathOf(n.Key).Text, n.Says));
    }

    /// <summary>What there is to say of a journal entry, or null for nothing.</summary>
    public static ModNote? OfEntry(PluginCatalog catalog, RecordId entry) =>
        catalog.Plugins.Contains(entry) && string.IsNullOrWhiteSpace(catalog.Plugins.PeekString(entry, "text"))
        && catalog.ReferencesTo(entry).FirstOrDefault(r => r.From.Type == RecordTypes.Flag && r.Path == "journal") is { } by
            ? new ModNote(entry, "text", $"It has no words, so the journal has an empty entry once {RecordNames.Of(catalog, by.From)} is set: write its text.") : null;

    private static RecordId? EntryOf(PluginSet plugins, RecordId flag) => plugins.Contains(flag) && plugins.PeekString(flag, "journal") is { } entry && RecordId.TryParse(entry, out var id) ? id : null;
}
