using System.Globalization;
using System.Text.Json.Nodes;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>
/// What's worth a look where a mod has put a model of its own in place of one of the game's (docs/formats/actors.md#one-in-place-of-another): what the game has the old one do that this one can't, and what the mod says of the old
/// one that nothing goes by now.
/// </summary>
internal static class InPlaceNotes
{
    /// <summary>How far off the old one's height a new one may be with nothing said.</summary>
    private const float Apart = 0.15f;

    private const string Field = "replacedBy";

    /// <summary>The notes on one record that the mod has or changes: an actor with another in its place, or whoever has the body of one.</summary>
    public static IEnumerable<ModNote> Of(ModSession session, RecordId id)
    {
        var plugins = session.Plugins;
        if (id.Type == RecordTypes.Entity)
        {
            if (Unused(session, id, plugins.TryGet<DbRecord>(id)?.Body?.Actor) is { } unused)
                yield return unused;
            yield break;
        }
        if (id.Type != RecordTypes.Actor || plugins.ActorAsWritten(id) is not { ReplacedBy: not null } old || plugins.InPlaceOf(old) is not { } now)
            yield break;

        if (session.ChangeTo(id) is { } change && change.Fields.Where(f => !Field.Equals(Top(f.Path), StringComparison.Ordinal)).Select(f => Top(f.Path)).Distinct().ToList() is { Count: > 0 } dead)
            yield return new ModNote(id, dead[0], $"Nothing goes by its {string.Join(" and ", dead)} while {now.Id} is in its place: change that one's instead.");

        var (catalog, name) = (session.Catalog, Whose(session, id));
        var lacks = Asked(catalog, id).Where(a => old.StateFor(Requests.Number(a.Request)) is not null && now.StateFor(Requests.Number(a.Request)) is null)
            .GroupBy(a => a.Request).OrderBy(g => g.Key, PluginCatalog.InOrder).ToList();
        if (lacks.Count > 0)
        {
            yield return new ModNote(id, Field, $"The game has {name} do what {now.Id} has no animation for, so they go on standing then: "
                + $"{string.Join("; ", lacks.Select(l => $"{RecordNames.Of(catalog, l.Key)} in {Listed([.. l.Select(a => RecordNames.Of(catalog, a.From)).Distinct()])}"))}. An animation of that name in the model would be played there.");
        }

        var (was, has) = (SceneJoints.For(plugins, old.Scene), SceneJoints.For(plugins, now.Scene));
        if (was is not null && has is not null)
        {
            var gone = new List<string>();
            if (SceneHands.Has(old, was, SceneHands.Right) && !SceneHands.Has(now, has, SceneHands.Right))
                gone.Add("a weapon, nor what a scene has them hold (a bone called hand.R, or an empty called weapon)");
            if (SceneHands.Has(old, was, SceneHands.Left) && !SceneHands.Has(now, has, SceneHands.Left))
                gone.Add("a bow (hand.L, or bow)");
            if (was.Hands.Marked(ModelWords.ShieldArm) is not null && has.Hands.Marked(ModelWords.ShieldArm) is null)
                gone.Add("a shield (forearm.L, or shield)");
            if (gone.Count > 0)
                yield return new ModNote(id, Field, $"The old model had somewhere to hold what this one hasn't, so that isn't seen: {string.Join("; ", gone)}.");
        }

        if (now.InPlace?.Height is { } tall && Heights(plugins, id) is { Count: > 0 } heights && heights[heights.Count / 2] is > 0 and var before && MathF.Abs(tall / before - 1) > Apart)
        {
            yield return new ModNote(id, Field, string.Create(CultureInfo.InvariantCulture,
                $"It's {tall:0.##} tall, and the old one {before:0.##} by the game's own word, so {name} is {(tall > before ? "taller" : "shorter")} than they were beside everyone else. If that isn't meant, scale the whole of it by {before / tall:0.##} in Blender, armature and all, and apply that (Ctrl+A, Scale)."));
        }
        if (plugins.TryGet<EmittersRecord>(EmittersRecord.IdOf(old.Scene)) is { } gives && plugins.TryGet<EmittersRecord>(EmittersRecord.IdOf(now.Scene)) is null)
            yield return new ModNote(id, Field, $"The old model gives off particles, {gives.Id}, and this one doesn't. To have them again, copy that as {EmittersRecord.IdOf(now.Scene)}, and set where on your model each comes from.");
    }

    /// <summary>What the mod says of someone's body that's their model's to say, where that has another in its place.</summary>
    private static ModNote? Unused(ModSession session, RecordId id, RecordId? actor)
    {
        if (actor is not { } its || session.Plugins.ActorAsWritten(its) is not { ReplacedBy: not null } old || session.Plugins.InPlaceOf(old) is not { InPlace: { } fit } now || session.ChangeTo(id) is not { Kind: ChangeKind.Changed } change)
            return null;
        string[] goes = [.. fit.Height is null ? [] : new[] { "body.height" }, .. fit.Strike is null ? [] : new[] { "body.strike" }, .. fit.Strikes is null ? [] : new[] { "body.strikes" }, "body.weaponsModelled", "body.bowHand"];
        var dead = change.Fields.Select(f => goes.FirstOrDefault(g => PluginSet.IsIn(f.Path, g))).OfType<string>().Distinct().ToList();
        return dead.Count == 0 ? null : new ModNote(id, dead[0], $"Nothing goes by {string.Join(" and ", dead)} while {now.Id} is in place of {its}: that's its inPlace to say.");
    }

    private static string Top(string path) => path.IndexOfAny(['.', '[']) is >= 0 and var end ? path[..end] : path;

    private static string Listed(List<string> names) => names.Count <= 3 ? string.Join(", ", names) : $"{string.Join(", ", names.Take(3))} and {names.Count - 3} more";

    private static IEnumerable<DbRecord> Having(PluginSet plugins, RecordId actor) => plugins.All<DbRecord>(RecordTypes.Entity).Where(e => e.Body?.Actor == actor);

    private static string Whose(ModSession session, RecordId actor) => Having(session.Plugins, actor).Select(e => e.Name).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? "whoever has it";

    /// <summary>How tall the old model is, by what each of its bodies says of it.</summary>
    private static List<float> Heights(PluginSet plugins, RecordId actor) =>
        [.. Having(plugins, actor).Select(e => plugins.GetJson(e.Id)?["body"]?["height"]).OfType<JsonValue>().Select(h => h.TryGetValue(out float tall) ? tall : 0).Order()];

    /// <summary>What records have someone with an actor do: a scene, an errand, a pose they're found in and a composed shot.</summary>
    private static IEnumerable<(RecordId Request, RecordId From)> Asked(PluginCatalog catalog, RecordId actor)
    {
        foreach (var who in Having(catalog.Plugins, actor))
        {
            foreach (var (from, path) in catalog.ReferencesTo(who.Id))
            {
                if (from.Type is not (RecordTypes.Script or RecordTypes.Trigger or RecordTypes.Chunk or RecordTypes.Shot) || catalog.Plugins.GetJson(from) is not { } json || RecordTypes.ClassOf(from.Type) is not { } type
                    || FieldPath.Find(path, json, type) is not { IsRoot: false } at || at.Parent!.In(json) is not JsonObject by)
                    continue;
                foreach (var asked in new[] { by["request"], by["pose"]?["request"] }.Concat((by["cues"] as JsonArray ?? []).Select(c => c?["request"])))
                {
                    if (asked is JsonValue && RecordId.TryParse(asked.ToString(), out var request) && request.Type == RecordTypes.Request)
                        yield return (request, from);
                }
            }
        }
    }
}
