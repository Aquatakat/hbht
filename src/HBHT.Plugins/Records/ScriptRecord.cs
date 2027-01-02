using System.Text.Json.Serialization;

namespace HBHT.Plugins.Records;

/// <summary>
/// A script (<c>aidyn:script/0xHHHH</c>, a Borg13): a conversation, cut-scene, backdrop, sign or the help menu (docs/systems/scripts.md#the-format).
/// It's a graph of nodes that starts at node 0, run by the core's script runner. The base plugin writes each in a file of its
/// own, <c>records/scripts/0xHHHH.json</c>.
/// </summary>
/// <param name="Number">The script's number in the original tools (1004–13147). The debug build prints it.</param>
/// <param name="Mode">How it's presented.</param>
/// <param name="Nodes">
/// Its nodes; node 0 is where it starts. A positional list (docs/systems/plugins.md#adding-to-a-conversation): the script's definer numbers
/// them, and a plugin that adds one to another's script names it in its own namespace.
/// </param>
/// <param name="Label">For tools: the number and the first speaker's name, or the mode where no one speaks.</param>
/// <param name="Entities">The entities a cut-scene directs, which <see cref="ScriptOp.ActorSpawn"/> spawns.</param>
/// <param name="Done">
/// Set when a cut-scene, backdrop or the help menu ends, however it ends. Conversations and signs
/// have none.
/// </param>
/// <param name="Backdrop">
/// How a backdrop or the help menu dresses its page (<see cref="BackdropRecord"/>), which every one names and no other script does:
/// in the base plugin the record of the original's picture number (<c>libraryType</c>, read by <c>BigBGDialoug</c>).
/// </param>
/// <param name="Won">
/// Set by winning the battle this script starts. Only the Goblin Ambush and Lugash's fight have
/// one; the original keeps them in a table (<c>dialoug_func</c>).
/// </param>
/// <param name="Rests">
/// It's a camp: the camping record's hours (<see cref="CampingRecord.Hours"/>) pass when it ends. The camp scenes and the Campsite's own
/// script (<c>isCampfireScene</c>). Left out when false.
/// </param>
/// <param name="BattleRules">
/// The rules of the battle this script starts when it's played from a script object, under its <paramref name="Won"/>
/// (docs/formats/maps.md#chunks-in-the-base-plugin): the Goblin Ambush's and Lugash's. A battle an npc's script starts is the npc's, with the npc's rules.
/// </param>
/// <param name="Note">A note for whoever changes the script next, such as what another mod may add to it and where. The game never shows it. The editor has it at the top of the script's page.</param>
public sealed record ScriptRecord(
    RecordId Id,
    [property: KeepZero] int Number,
    ScriptMode Mode,
    [property: KeyedList(nameof(ScriptNode.Index), Positional = true), JsonPropertyOrder(1)] IReadOnlyList<ScriptNode> Nodes,
    string? Label = null,
    [property: RefersTo(RecordTypes.Entity)] IReadOnlyList<RecordId>? Entities = null,
    [property: RefersTo(RecordTypes.Flag)] RecordId? Done = null,
    [property: RefersTo(RecordTypes.Backdrop)] RecordId? Backdrop = null,
    [property: RefersTo(RecordTypes.Flag)] RecordId? Won = null,
    bool Rests = false,
    BattleRules? BattleRules = null,
    string? Note = null)
{
    /// <summary>
    /// Whether a script of one mode can call one of another (<see cref="ScriptOp.ScriptCall"/>): of its own mode, as it plays where the caller does, or a
    /// conversation from a cut-scene, which shows lines as one does.
    /// </summary>
    public static bool CanCall(ScriptMode caller, ScriptMode called) => caller == called || caller == ScriptMode.Cutscene && called == ScriptMode.Conversation;

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ScriptRecord, ScriptNode?[]> _byPosition = new();

    /// <summary>
    /// The node at a position, or null for none: past the last, or one a plugin removed, whose position stays empty
    /// (<see cref="PositionalLists"/>). Node <i>i</i> is at <i>i</i>.
    /// </summary>
    public ScriptNode? NodeAt(int position)
    {
        var nodes = ByPosition;
        return position >= 0 && position < nodes.Length ? nodes[position] : null;
    }

    /// <summary>One past the last node's position: how many positions there are, empty ones among them.</summary>
    [JsonIgnore]
    public int Positions => ByPosition.Length;

    private ScriptNode?[] ByPosition => _byPosition.GetValue(this, static script =>
    {
        var nodes = new ScriptNode?[script.Nodes.Count == 0 ? 0 : Math.Max(0, script.Nodes.Max(n => n.Index) + 1)];
        foreach (var node in script.Nodes)
        {
            if (node.Index >= 0)
                nodes[node.Index] ??= node;
        }
        return nodes;
    });
}

/// <summary>How a script is presented (the original's <c>start_func</c>).</summary>
public enum ScriptMode
{
    /// <summary>Talking to someone on the map.</summary>
    Conversation,
    /// <summary>A scene on its own map, with actors and cameras.</summary>
    Cutscene,
    /// <summary>Text over a full-screen picture, such as a book. Choices can be taken again.</summary>
    Backdrop,
    Sign,
    /// <summary>The help menu. Like a backdrop, choices can be taken again.</summary>
    Help,
}

/// <summary>What a node does once reached.</summary>
public enum ScriptNodeKind
{
    /// <summary>Shows its text, then goes to its one link. With no link, it goes back to the last menu or case.</summary>
    Line,
    /// <summary>Evaluates its condition: exactly 1 goes to the first link, anything else to the second. With no such link, it does as a line with none.</summary>
    If,
    /// <summary>
    /// Shows its text and evaluates its condition, then considers the links whose
    /// <see cref="ScriptNode.Selects"/> holds the value. One match is followed; several are offered as choices.
    /// </summary>
    Case,
    /// <summary>Shows its text and offers its links as choices. Choices already taken are hidden, except in backdrops and the help menu.</summary>
    Menu,
}

/// <summary>A node of a script.</summary>
/// <param name="Index">
/// Its key, which links name: a number from the script's definer, which is also its position, or a name a plugin gave the node it added,
/// <c>"mymod:offerWork"</c>, which the loader gives a position after the numbered nodes' (<see cref="PositionalLists"/>). Read, it's the position.
/// </param>
/// <param name="Kind">What it does once reached.</param>
/// <param name="Text">
/// What it shows, with line breaks. <c>{player}</c> stands for the name of the party's first
/// member, <c>{companion1}</c> to <c>{companion3}</c> for those who are with them, <c>{subject}</c> for whom a called script is about (<see cref="Who"/>), and
/// characters U+007F–U+0087 are the font's button pictures. A line that names someone who isn't there isn't said.
/// </param>
/// <param name="Speaker">
/// Who says its line, whose portrait shows and who talks as it does. None draws the fallback portrait, as the narrator,
/// books and signs do. A place in the party that no one has says nothing (<see cref="Who"/>). Only a node that shows a line has one: one with text, or one whose effect is a random line.
/// </param>
/// <param name="Setup">Run in order when the node is reached: the camera, the actors, the battle to come.</param>
/// <param name="Condition">What an If or Case evaluates. Other kinds never do.</param>
/// <param name="Effect">Run as a line is left, or at once for menus and cases.</param>
/// <param name="Links">The nodes' keys, numbers or names, in order: read, their positions. What they mean depends on the <see cref="Kind"/>.</param>
/// <param name="Selects">When a Case links to this node: the values that select it. A node without one is never selected.</param>
/// <param name="Note">A note for whoever changes the script next, about this line. The game never shows it. The editor has it on the line's card.</param>
/// <param name="LineOfAction">
/// The 180° line for a cut-scene's shots from this line on, until another line says otherwise. The game doesn't go by it. The editor's gallery of shots leaves out those that would cross it.
/// </param>
public sealed record ScriptNode(
    [property: KeyOf("nodes"), JsonPropertyOrder(-1)] int Index,
    [property: JsonPropertyOrder(-1)] ScriptNodeKind Kind,
    string Text = "",
    [property: RefersTo(RecordTypes.Entity, RecordTypes.Who), JsonPropertyOrder(-1)] RecordId? Speaker = null,
    [property: OpPlace(OpUse.Setup)] IReadOnlyList<ScriptOp>? Setup = null,
    [property: OpPlace(OpUse.Condition)] ScriptOp? Condition = null,
    [property: OpPlace(OpUse.Effect)] ScriptOp? Effect = null,
    [property: KeyOf("nodes")] IReadOnlyList<int>? Links = null,
    ScriptRange? Selects = null,
    string? Note = null,
    LineOfAction? LineOfAction = null)
{
    /// <summary>Its ops: the setup's in order, then the condition, then the effect, and after a call what stops it.</summary>
    [JsonIgnore]
    public IEnumerable<ScriptOp> Ops => (Setup ?? []).Concat(Condition is { } c ? [c] : []).Concat(Effect is { } e ? [e] : []).Concat(Effect is ScriptOp.ScriptCall { StopWhen: { } stop } ? [stop] : []);
}

/// <summary>The 180° line through two people: the camera stays on one side of it, so that each stays on the same side of the picture from shot to shot.</summary>
/// <param name="Left">Who is on the left of the picture.</param>
/// <param name="Right">Who is on the right.</param>
/// <param name="Off">No line holds from here on, whatever one before said.</param>
public sealed record LineOfAction(
    [property: RefersTo(RecordTypes.Entity, RecordTypes.Who)] RecordId? Left = null,
    [property: RefersTo(RecordTypes.Entity, RecordTypes.Who)] RecordId? Right = null,
    bool Off = false);

/// <summary>A range of values a Case, or a trigger's condition, matches.</summary>
/// <param name="Min">Inclusive.</param>
/// <param name="Max">Inclusive. Null for no upper bound.</param>
public sealed record ScriptRange([property: KeepZero] int Min, int? Max = null)
{
    public bool Holds(int value) => Min <= value && (Max is not { } max || value <= max);
}
