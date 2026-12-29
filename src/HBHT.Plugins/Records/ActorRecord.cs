using System.Text.Json.Serialization;

namespace HBHT.Plugins.Records;

/// <summary>
/// An animated model and its animation state machine (<c>aidyn:actor/0xHHHH</c>, a Borg7). Every
/// state's animation animates <see cref="Scene"/>, whose asset holds them as glTF animations named
/// <c>borg6 &lt;index&gt;</c>.
/// </summary>
/// <param name="Scene">The scene it animates (<c>aidyn:scene/0x…</c>).</param>
/// <param name="RootTransform">
/// The scene transform drawn with its position zeroed. Its motion moves the actor instead.
/// </param>
/// <param name="InitialState">The key of the state it starts in: read, its position.</param>
/// <param name="States">
/// Its animation states, keyed by <see cref="ActorState.Index"/>: the base's by number, a plugin's that it adds to another's actor by a
/// name in its namespace (<see cref="PositionalLists"/>). Read, state <i>i</i> is at position <i>i</i>; find one with <see cref="StateAt"/>.
/// </param>
/// <param name="Head">A head drawn on the actor, which it turns to look at things nearby.</param>
/// <param name="Hands">
/// Where it holds things, for a model that marks no hand or marks it wrong. With none, that's where the model marks it, or else where its arms are found to end.
/// </param>
/// <param name="Look">Which parts of the model turn as it looks at something, and how far. With none, its head is found, and how far it can turn is worked out.</param>
public sealed record ActorRecord(RecordId Id, [property: RefersTo(RecordTypes.Scene)] RecordId Scene, [property: KeepZero] int RootTransform, [property: KeepZero, KeyOf("states")] int InitialState,
    [property: KeyedList(nameof(ActorState.Index), Positional = true)] IReadOnlyList<ActorState> States,
    ActorHead? Head = null,
    ActorHands? Hands = null,
    ActorLooking? Look = null)
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ActorRecord, ActorState?[]> _byPosition = new();

    /// <summary>
    /// The state at a position, or null for none: past the last, or one a plugin removed, whose position stays empty
    /// (<see cref="PositionalLists"/>).
    /// </summary>
    public ActorState? StateAt(int position)
    {
        var states = ByPosition;
        return position >= 0 && position < states.Length ? states[position] : null;
    }

    /// <summary>One past the last state's position: how many positions there are, empty ones among them.</summary>
    [JsonIgnore]
    public int Positions => ByPosition.Length;

    /// <summary>
    /// The state that standing leads to for a request, the first of them where there are several, or null for a request the actor can't take from there. Idle is the initial state where no
    /// branch names it.
    /// </summary>
    public int? StateFor(int request)
    {
        var state = StateAt(InitialState)?.Branches.FirstOrDefault(b => b.Number == request)?.State ?? (request == 0 ? InitialState : -1);
        return StateAt(state) is null ? null : state;
    }

    private ActorState?[] ByPosition => _byPosition.GetValue(this, static actor =>
    {
        var states = new ActorState?[actor.States.Count == 0 ? 0 : Math.Max(0, actor.States.Max(s => s.Index) + 1)];
        foreach (var state in actor.States)
        {
            if (state.Index >= 0)
                states[state.Index] ??= state;
        }
        return states;
    });
}

/// <summary>
/// A head scene drawn at one of the actor's locators. Only Alaron's actor has one: his body's scene
/// has only a placeholder at the neck (<c>Actor::ChangeAppearance</c>, <c>some_borg5</c>).
/// </summary>
/// <param name="Scene">The head's scene (<c>aidyn:scene/0x…</c>).</param>
/// <param name="Locator">The locator of the actor's scene it sits on, and faces along.</param>
public sealed record ActorHead([property: RefersTo(RecordTypes.Scene)] RecordId Scene, [property: KeepZero] int Locator);

/// <summary>Where an actor holds things, by its author's word, over what its model says (docs/formats/actors.md#hands). The base game's say nothing.</summary>
/// <param name="Right">The hand for a weapon, a flask and what a script or an errand has it hold.</param>
/// <param name="Left">The hand for a bow.</param>
public sealed record ActorHands(ActorHand? Right = null, ActorHand? Left = null);

/// <summary>One of an actor's hands. Each field left out is as it's without.</summary>
/// <param name="Joint">
/// The part of the model that's the hand, by its name: <c>transform 17</c> in one of the game's, or what its author called the bone in a model of a mod's own.
/// </param>
/// <param name="Offset">How far to move what's held from the middle of the hand: to its side, up it and to its front, as it lies in the hand.</param>
/// <param name="Turn">How to turn what's held, in degrees about its side, its up and its front.</param>
public sealed record ActorHand(string? Joint = null, System.Numerics.Vector3? Offset = null, System.Numerics.Vector3? Turn = null);

/// <summary>How an actor looks at things, by its author's word, over what's found of its model (docs/formats/actors.md#heads). Each field left out is as it's found.</summary>
/// <param name="Head">
/// The parts of the model that turn, by their names: <c>transform 19</c> in one of the game's, or what its author called the bone in a model of a mod's own. They turn as one, about the first of them.
/// </param>
/// <param name="Turn">How far it turns to either side, in degrees from facing ahead.</param>
/// <param name="Nod">How far it nods, down or up, in degrees.</param>
/// <param name="Tilt">How far it tilts to either shoulder, in degrees.</param>
public sealed record ActorLooking([property: KeepZero] float? Turn = null, [property: KeepZero] float? Nod = null, [property: KeepZero] float? Tilt = null, IReadOnlyList<string>? Head = null);

/// <summary>One animation state of an actor.</summary>
/// <param name="Index">
/// Its key, which branches and <see cref="ActorRecord.InitialState"/> name: the base's number, which is also its position, or a name a
/// plugin gave the state it added, <c>"mymod:dance"</c>, which the loader gives a position after the numbered states'. Read, it's the position.
/// </param>
/// <param name="Animation">The animation it plays (<c>aidyn:animation/…</c>).</param>
/// <param name="Branches">Tried in order when the animation ends, or when the request changes.</param>
public sealed record ActorState([property: KeyOf("states"), JsonPropertyOrder(-1)] int Index, [property: RefersTo(RecordTypes.Animation)] RecordId Animation, IReadOnlyList<ActorBranch> Branches);

/// <summary>
/// A way out of a state: taken for <see cref="Request"/> (<c>aidyn:request/n</c>; none is any, the original's 255) with a chance in 100.
/// </summary>
/// <param name="Request">The request that takes it, or null for any.</param>
/// <param name="Chance">The percent chance it's taken when tried.</param>
/// <param name="Interrupts">Rolled for as soon as the request changes, not only when the animation ends.</param>
/// <param name="State">The key of the state it leads to: read, its position.</param>
public sealed record ActorBranch([property: RefersTo(RecordTypes.Request)] RecordId? Request, int Chance, bool Interrupts, [property: KeepZero, KeyOf("states")] int State)
{
    /// <summary>The number its request is played by, or <see cref="Requests.Any"/> for any.</summary>
    [JsonIgnore]
    public int Number => Requests.NumberOrAny(Request);
}
