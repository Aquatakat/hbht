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
/// <param name="InitialState">The index in <paramref name="States"/> it starts in.</param>
/// <param name="States">Its animation states, by number.</param>
/// <param name="Head">A head drawn on the actor, which it turns to look at things nearby.</param>
public sealed record ActorRecord(RecordId Id, [property: RefersTo(RecordTypes.Scene)] RecordId Scene, [property: KeepZero] int RootTransform, [property: KeepZero] int InitialState, IReadOnlyList<ActorState> States,
    ActorHead? Head = null);

/// <summary>
/// A head scene drawn at one of the actor's locators. Only Alaron's actor has one: his body's scene
/// has only a placeholder at the neck (<c>Actor::ChangeAppearance</c>, <c>some_borg5</c>).
/// </summary>
/// <param name="Scene">The head's scene (<c>aidyn:scene/0x…</c>).</param>
/// <param name="Locator">The locator of the actor's scene it sits on, and faces along.</param>
public sealed record ActorHead([property: RefersTo(RecordTypes.Scene)] RecordId Scene, [property: KeepZero] int Locator);

/// <summary>One animation state of an actor.</summary>
/// <param name="Animation">The animation it plays (<c>aidyn:animation/…</c>).</param>
/// <param name="Branches">Tried in order when the animation ends, or when the request changes.</param>
public sealed record ActorState([property: RefersTo(RecordTypes.Animation)] RecordId Animation, IReadOnlyList<ActorBranch> Branches);

/// <summary>
/// A way out of a state: taken for <see cref="Request"/> (<c>aidyn:request/n</c>; none is any, the original's 255) with a chance in 100.
/// </summary>
/// <param name="Request">The request that takes it, or null for any.</param>
/// <param name="Chance">The percent chance it's taken when tried.</param>
/// <param name="Interrupts">Rolled for as soon as the request changes, not only when the animation ends.</param>
/// <param name="State">The index of the state it leads to.</param>
public sealed record ActorBranch([property: RefersTo(RecordTypes.Request)] RecordId? Request, int Chance, bool Interrupts, [property: KeepZero] int State)
{
    /// <summary>The number its request is played by, or <see cref="Requests.Any"/> for any.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int Number => Requests.NumberOrAny(Request);
}
