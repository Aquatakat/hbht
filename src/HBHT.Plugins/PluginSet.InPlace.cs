using System.Runtime.CompilerServices;
using HBHT.Plugins.Records;

namespace HBHT.Plugins;

// Actors with another in their place (docs/formats/actors.md#one-in-place-of-another). It's done as a record is read, so that nothing that has an actor or a body needs to know of it.
public sealed partial class PluginSet
{
    // What a record comes to with another in its place, by the record as it's written: the same object for as long as both are, as that's how a view tells what it needn't draw again.
    private static readonly ConditionalWeakTable<object, Tuple<ActorRecord, object>> Made = [];

    private bool? _hasReplaced;

    /// <summary>Whether any actor has another in its place. Only a mod can say so.</summary>
    private bool HasReplaced => _hasReplaced ??= _sources.Keys.Any(id => id.Type == RecordTypes.Actor && Peek(id)?.ContainsKey("replacedBy") == true);

    /// <summary>An actor as its record says, whatever is in its place: for what's asked of the record rather than of how it looks in the game.</summary>
    public ActorRecord? ActorAsWritten(RecordId id) => Own<ActorRecord>(id);

    /// <summary>
    /// Whether an actor has an animation for a request, or had one before another mod put a new model in its place: a scene that asks for it was right to, and goes on without.
    /// </summary>
    internal bool CanPlay(ActorRecord actor, int request) => actor.StateFor(request) is not null || actor.ReplacedBy is not null && ActorAsWritten(actor.Id)?.StateFor(request) is not null;

    /// <summary>The actor that's in place of another in the end, or null for one with none: one that names itself, goes round or names what isn't there has none, and is a problem (<see cref="ReplacedRules"/>).</summary>
    internal ActorRecord? InPlaceOf(ActorRecord actor)
    {
        if (actor.ReplacedBy is null)
            return null;
        var been = new HashSet<RecordId> { actor.Id };
        var at = actor;
        while (at.ReplacedBy is { Type: RecordTypes.Actor } by)
        {
            if (!been.Add(by) || Own<ActorRecord>(by) is not { } next)
                return null;
            at = next;
        }
        return at;
    }

    private T InPlace<T>(T own) where T : class
    {
        if (own is ActorRecord actor)
            return InPlaceOf(actor) is { } by ? As(own, by, () => by with { Id = actor.Id, ReplacedBy = actor.ReplacedBy }) : own;
        var body = own switch { EntityRecord e => e.Body, DbRecord r => r.Body, _ => null };
        if (body is not { Actor: { Type: RecordTypes.Actor } its })
            return own;
        // An edit may put another in its place.
        SetReads.Now?.Read.Add(its);
        if (!HasReplaced || Own<ActorRecord>(its) is not { } old || InPlaceOf(old) is not { InPlace: { } fit } there)
            return own;
        return As(own, there, () => own is EntityRecord e ? e with { Body = fit.On(body) } : ((DbRecord)(object)own) with { Body = fit.On(body) });

        static T As(T own, ActorRecord by, Func<object> make)
        {
            if (Made.TryGetValue(own, out var known) && ReferenceEquals(known.Item1, by))
                return (T)known.Item2;
            var made = make();
            Made.AddOrUpdate(own, Tuple.Create(by, made));
            return (T)made;
        }
    }
}
