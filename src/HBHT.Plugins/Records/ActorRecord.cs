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
/// <param name="ReplacedBy">
/// The actor that's in this one's place wherever the game has it: its model, its states, its hands and all else that's here are what's drawn and played, and none of this one's. For a new model of someone the game
/// has, whose own animations are for the old one (docs/formats/actors.md#one-in-place-of-another).
/// </param>
/// <param name="InPlace">What's asked of whoever has it in place of another's body (<see cref="ReplacedBy"/>), as a matter of its model rather than of who they are. It says nothing for anyone given this actor by name.</param>
/// <param name="Steps">
/// Where in its walk, its run and its sneak a foot comes down, by the request, each a share of the animation from 0 to 1: when its steps are heard. A request that isn't here has one at the end of each time round, as the
/// game's own have.
/// </param>
/// <param name="Look">Which parts of the model turn as it looks at something, and how far. With none, its head is found, and how far it can turn is worked out.</param>
/// <param name="Grips">The poses of its fingers as it holds things, one for each way of holding that it has one for (docs/formats/actors.md#grips). For a way that isn't here the nearest that is does.</param>
/// <param name="Expressions">What its expressions are made of, for a model whose shape keys and animations aren't named for them. Any that isn't here is by those names.</param>
/// <param name="Unblinking">It doesn't blink by itself, though its model has what it would blink by.</param>
/// <param name="Parts">Names for parts of the model, each by what the model calls it, for a menu that shows some of them or goes by one (docs/systems/menus.md#scenes).</param>
public sealed record ActorRecord(RecordId Id, [property: RefersTo(RecordTypes.Scene)] RecordId Scene, [property: KeepZero] int RootTransform, [property: KeepZero, KeyOf("states")] int InitialState,
    [property: KeyedList(nameof(ActorState.Index), Positional = true)] IReadOnlyList<ActorState> States,
    ActorHead? Head = null,
    ActorHands? Hands = null,
    [property: RefersTo(RecordTypes.Actor)] RecordId? ReplacedBy = null,
    ActorInPlace? InPlace = null,
    [property: RefersTo(RecordTypes.Request)] IReadOnlyDictionary<RecordId, IReadOnlyList<float>>? Steps = null,
    ActorLooking? Look = null,
    [property: KeyedList(nameof(ActorGrip.Grip))] IReadOnlyList<ActorGrip>? Grips = null,
    [property: KeyedList(nameof(ActorExpression.Expression))] IReadOnlyList<ActorExpression>? Expressions = null,
    bool Unblinking = false,
    IReadOnlyDictionary<string, string>? Parts = null)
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

/// <summary>How an actor's fingers close on what's held one way.</summary>
/// <param name="Grip">The way of holding: one of the engine's, <c>hbht:grip/hilt</c>, or a mod's.</param>
/// <param name="Animation">The pose, of which the fingers alone are gone by, as they are at its end. One that moves only one hand's is for that hand.</param>
public sealed record ActorGrip([property: RefersTo(RecordTypes.Grip), JsonPropertyOrder(-1)] RecordId Grip, [property: RefersTo(RecordTypes.Animation)] RecordId Animation);

/// <summary>What of an entity's body goes by the model, for an actor that's in place of another (<see cref="ActorRecord.ReplacedBy"/>): the entity's own are the old model's.</summary>
/// <param name="Height">How tall the model is at a scale of 1, in place of <see cref="EntityBody.Height"/>. Left out, it's the entity's.</param>
/// <param name="Strike">When a blow lands, as a share of its attack's length, in place of <see cref="EntityBody.Strike"/>. Left out, it's the entity's.</param>
/// <param name="Strikes">The same for the requests that have a share of their own, in place of <see cref="EntityBody.Strikes"/>. Left out, they're the entity's.</param>
/// <param name="WeaponsModelled">Whether the model has its weapon in its hand already, so that none is drawn there in a battle, in place of <see cref="EntityBody.WeaponsModelled"/>.</param>
public sealed record ActorInPlace(float? Height = null, float? Strike = null, [property: RefersTo(RecordTypes.Request)] IReadOnlyDictionary<RecordId, float>? Strikes = null, bool WeaponsModelled = false)
{
    /// <summary>An entity's body with this model on it. A model of a mod's own marks its hands the usual way round, whichever way the old one did.</summary>
    internal EntityBody On(EntityBody body) => body with
    {
        Height = Height ?? body.Height, Strike = Strike ?? body.Strike, Strikes = Strikes ?? body.Strikes, WeaponsModelled = WeaponsModelled, BowHand = BowHand.Usual,
    };
}

/// <summary>How an actor looks at things, by its author's word, over what's found of its model (docs/formats/actors.md#heads). Each field left out is as it's found.</summary>
/// <param name="Head">
/// The parts of the model that turn, by their names: <c>transform 19</c> in one of the game's, or what its author called the bone in a model of a mod's own. They turn as one, about the first of them.
/// </param>
/// <param name="Turn">How far it turns to either side, in degrees from facing ahead.</param>
/// <param name="Nod">How far it nods, down or up, in degrees.</param>
/// <param name="Tilt">How far it tilts to either shoulder, in degrees.</param>
/// <param name="Eyes">The parts that are its eyes, one or two, by their names, each of which turns about its own origin.</param>
/// <param name="EyesTurn">How far they turn to either side of where the head faces, in degrees.</param>
/// <param name="EyesNod">How far they turn down or up from there, in degrees.</param>
public sealed record ActorLooking([property: KeepZero] float? Turn = null, [property: KeepZero] float? Nod = null, [property: KeepZero] float? Tilt = null, IReadOnlyList<string>? Head = null,
    IReadOnlyList<string>? Eyes = null, [property: KeepZero] float? EyesTurn = null, [property: KeepZero] float? EyesNod = null);

/// <summary>What one expression is made of on an actor's model (docs/formats/actors.md#expressions). With neither, the model hasn't got it, whatever its names say.</summary>
/// <param name="Expression">The expression.</param>
/// <param name="Shapes">How much more of each shape key there is, by the name its author gave it, 1 for all of it.</param>
/// <param name="Pose">A pose of the face's bones, by the name of the animation that its author made it as.</param>
public sealed record ActorExpression([property: RefersTo(RecordTypes.Expression)] RecordId Expression, IReadOnlyDictionary<string, float>? Shapes = null, string? Pose = null);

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
