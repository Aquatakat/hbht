using System.Text.Json.Nodes;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>One animation that a share is of.</summary>
/// <param name="Label">What it's called: the request's name.</param>
/// <param name="Animation">The animation.</param>
/// <param name="Length">Its length in ticks.</param>
/// <param name="Request">The request that plays it.</param>
public sealed record ShareClip(string Label, RecordId Animation, int Length, int Request);

/// <summary>
/// A field that's a place in an animation (<see cref="AnimationShare"/>), and whose animation it is, for a picture of it to be scrubbed through (docs/systems/editor.md#a-place-in-an-animation): when an entity's
/// or a spell's blow lands, or an actor's in place of another, when a sound of theirs plays, where an actor's foot comes down, and where someone's pose starts and stops.
/// </summary>
/// <param name="Actor">The model that plays it.</param>
/// <param name="Clips">The animations it's a place in: one, but for an entity's strike, which is every attack's that has none of its own.</param>
/// <param name="Stretch">For a pose, the object with its start and stop, which are dialled in together. Null for a single moment.</param>
public sealed record ShareField(ActorRecord Actor, IReadOnlyList<ShareClip> Clips, FieldPath? Stretch)
{
    /// <summary>Whether a field is one, by its record's type and its path alone, whether or not there's an animation to show.</summary>
    public static bool Is(RecordForm form, FieldPath path) => KindOf(form, path) is not null;

    /// <summary>Whose animations a field is a place in, as the record is now, or null for a field that's no such thing, or that has none to show: no model, or one without the animation.</summary>
    public static ShareField? Of(RecordForm form, FieldPath path)
    {
        if (KindOf(form, path) is not { } kind || form.Json is not { } json)
            return null;
        var plugins = form.Session.Plugins;
        var body = form.Record.Type == RecordTypes.Actor ? form.Record : kind == Kind.Pose ? Link(path.Parent!.Parent!.In(json)?["entity"]) is { } who ? plugins.TryGet<DbRecord>(who)?.Body?.Actor : null
            : kind == Kind.Spell ? Link(json["presentation"]?["target"]) ?? Link(json["presentation"]?["caster"]) : Link(json["body"]?["actor"]);
        if (body is not { } id || plugins.TryGet<ActorRecord>(id) is not { } actor || ActorClips.For(plugins, actor.Scene, actor.RootTransform) is not { } clips)
            return null;
        IEnumerable<RecordId> requests = kind switch
        {
            Kind.Pose or Kind.Sound => Link(path.Parent!.In(json)?["request"]) is { } request ? [request] : [],
            Kind.Spell => [Requests.Id(EntityBody.CastRequest)],
            Kind.Step => RecordId.TryParse(path.Parent!.Name, out var stepped) ? [stepped] : [],
            Kind.Strikes => RecordId.TryParse(path.Name, out var one) ? [one] : [],
            // A shot and a throw go by their own shares.
            _ => plugins.All<ItemRecord>(RecordTypes.Item).Select(i => i.Weapon?.Request).OfType<RecordId>().Distinct().Where(r => Requests.Number(r) is not (EntityBody.ShotRequest or EntityBody.ThrowRequest))
                .OrderBy(r => r, PluginCatalog.InOrder),
        };
        var found = new List<ShareClip>();
        foreach (var request in requests)
        {
            // An effect with no cast of its own (Sense Aura's) goes on with what it starts with.
            if (plugins.TryGet<RequestRecord>(request) is null || (actor.StateFor(Requests.Number(request)) ?? (kind == Kind.Spell ? actor.InitialState : null)) is not { } state)
                continue;
            var animation = actor.StateAt(state)!.Animation;
            if (clips.Clip(animation) is { } clip)
                found.Add(new ShareClip(RecordNames.Of(form.Session.Catalog, request), animation, clip.Length, Requests.Number(request)));
        }
        return found.Count == 0 ? null : new ShareField(actor, found, kind == Kind.Pose ? path.Parent : null);
    }

    /// <summary>
    /// The weapon in the hand of whoever strikes in one of the animations, or null for one that isn't an attack, or is made with nothing: an entity's own that's used so, or for one whose own isn't, and
    /// for an actor in place of another, who may be anybody, the first there is.
    /// </summary>
    public ItemRecord? Weapon(RecordForm form, ShareClip clip)
    {
        var plugins = form.Session.Plugins;
        var isAnyones = form.Record.Type == RecordTypes.Actor && plugins.TryGet<ActorRecord>(form.Record)?.InPlace is { WeaponsModelled: false };
        IEnumerable<RecordId> own = form.Record.Type == RecordTypes.Actor ? [] : plugins.TryGet<DbRecord>(form.Record) is { Body: not { WeaponsModelled: true } } && form.Json?["sheet"]?["weapons"] is JsonObject has ? new[] { Link(has["joins"]), Link(has["fights"]), Link(has["spare"]) }.OfType<RecordId>() : [];
        var weapons = own.Select(plugins.TryGet<ItemRecord>).OfType<ItemRecord>().Where(i => i.Model is not null).ToList();
        // Whoever goes about with a weapon may come by another.
        if (weapons.Count > 0 || isAnyones)
            weapons.AddRange(plugins.All<ItemRecord>(RecordTypes.Item).OrderBy(i => i.Id, PluginCatalog.InOrder));
        return weapons.FirstOrDefault(i => i is { Model: not null, Weapon.Request: { } request } && Requests.Number(request) == clip.Request);
    }

    private enum Kind
    {
        Strike,
        Strikes,
        Spell,
        Sound,
        Pose,
        Step,
    }

    private static Kind? KindOf(RecordForm form, FieldPath path) => form.Record.Type switch
    {
        RecordTypes.Entity when path.Text == "body.strike" => Kind.Strike,
        RecordTypes.Entity when path is { IsRoot: false, Parent.Text: "body.strikes" } => Kind.Strikes,
        RecordTypes.Entity when path is { IsRoot: false, Name: "at", Parent: { IsRoot: false, Parent.Text: "sounds.keys" } } => Kind.Sound,
        RecordTypes.Actor when path.Text == "inPlace.strike" => Kind.Strike,
        RecordTypes.Actor when path is { IsRoot: false, Parent.Text: "inPlace.strikes" } => Kind.Strikes,
        RecordTypes.Actor when path is { IsRoot: false, At: not null, Parent: { IsRoot: false, Parent.Text: "steps" } } => Kind.Step,
        RecordTypes.Spell when path.Text == "strike" => Kind.Spell,
        RecordTypes.Chunk when path is { IsRoot: false, Name: "start" or "stop", Parent: { IsRoot: false, Name: "pose", Parent: not null } pose } && FormEdits.TypeOf(form.Json, form.Type, pose)?.Type == typeof(NpcPose) => Kind.Pose,
        _ => null,
    };

    private static RecordId? Link(JsonNode? node) => node is JsonValue && RecordId.TryParse(node.ToString(), out var id) ? id : null;
}
