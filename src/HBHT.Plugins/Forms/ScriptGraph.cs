using System.Text.Json.Nodes;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>A node of a script as its graph shows it: read from the JSON, so that one that's half made, or that the game would refuse, is there too.</summary>
/// <param name="Key">What links name it by: a number, or the name a mod gave it.</param>
/// <param name="Json">The node, the plugins' own: read it, don't change it.</param>
public sealed record ScriptStep(string Key, JsonObject Json)
{
    public ScriptNodeKind Kind { get; } = Enum.TryParse<ScriptNodeKind>((string?)Json["kind"], ignoreCase: true, out var kind) ? kind : ScriptNodeKind.Line;

    public string Text { get; } = (string?)Json["text"] ?? "";

    /// <summary>Whether it's a kind that says something: not a test, nor one that goes to its links in turn.</summary>
    public bool CanSay => Kind is not (ScriptNodeKind.If or ScriptNodeKind.InTurn);

    /// <summary>Who says it, as the record's ID is written, or null for no one.</summary>
    public string? Speaker { get; } = (string?)Json["speaker"];

    public JsonObject? Condition { get; } = Json["condition"] as JsonObject;

    public JsonObject? Effect { get; } = Json["effect"] as JsonObject;

    public JsonObject? Selects { get; } = Json["selects"] as JsonObject;

    /// <summary>What's run as it's reached, in order.</summary>
    public IReadOnlyList<JsonObject> Setup { get; } = [.. (Json["setup"] as JsonArray ?? []).OfType<JsonObject>()];

    /// <summary>The keys of the nodes it goes to.</summary>
    public IReadOnlyList<string> Links { get; } = [.. (Json["links"] as JsonArray ?? []).Select(l => l?.ToString() ?? "")];

    /// <summary>What stands for the slot of <see cref="Then"/>, which is none of its links.</summary>
    public const int After = -1;

    /// <summary>For a node that goes to its links in turn, the key of the one it goes on to after them, or null for none.</summary>
    public string? Then { get; } = Json["then"]?.ToString();

    /// <summary>Those it really goes to: none where it ends the script, whatever it links to, and last where one that goes in turn goes on to after them.</summary>
    internal IReadOnlyList<string> Goes => Kind == ScriptNodeKind.Line && Ends ? [] : Kind == ScriptNodeKind.InTurn && Then is { } then ? [.. Links, then] : Links;

    /// <summary>Which slot a place in <see cref="Goes"/> is.</summary>
    internal int SlotAt(int place) => place < Links.Count ? place : After;

    /// <summary>What its effect is called, or null for none.</summary>
    public string? Does { get; } = (string?)(Json["effect"] as JsonObject)?["op"];

    /// <summary>The script that it runs and goes on from (<see cref="ScriptOp.ScriptCall"/>), as it's written, or null for none.</summary>
    public string? Calls => Does == "script.call" ? (string?)Effect!["script"] : null;

    /// <summary>The side tracks it starts at nodes of its own script (<see cref="ScriptOp.TrackStart"/>), in order.</summary>
    public IReadOnlyList<(string Track, string Node, bool Loops)> Starts { get; } = [.. (Json["setup"] as JsonArray ?? []).OfType<JsonObject>().Where(op => (string?)op["op"] == "track.start" && op["node"] is not null)
        .Select(op => (op["track"]?.ToString() ?? "", op["node"]!.ToString(), op["loops"]?.ToString() == "true"))];

    /// <summary>Whether what it does is to end the script, so that it goes nowhere after.</summary>
    public bool Ends => Does is not null && ScriptEdits.Enders.Contains(Does);

    /// <summary>
    /// Whether it's only there to stage a scene, or for nothing at all: a line that says nothing and changes nothing in the game, and only moves cameras and actors, plays a sound or waits.
    /// </summary>
    public bool IsStaging => Kind == ScriptNodeKind.Line && Text.Length == 0 && Selects is null && (Does is null || ScriptEdits.IsStaging(Does)) && Setup.All(op => ScriptEdits.IsStaging((string?)op["op"] ?? ""));
}

/// <summary>Where a card of a script's graph goes.</summary>
public enum ScriptGoes
{
    /// <summary>To another node, or one that isn't there (<see cref="ScriptExit.IsBroken"/>).</summary>
    On,
    /// <summary>Nowhere, as what it does ends the script.</summary>
    Ends,
    /// <summary>
    /// Back, as a line with no link goes: to the last menu or case, whose choices not yet taken are offered again, or to a node that goes to its links in turn, which goes to the next.
    /// </summary>
    Back,
    /// <summary>Nowhere, with no menu to go back to: the original breaks off there, and the port ends the script.</summary>
    Nowhere,
    /// <summary>The same, in a script that another runs: back to that one, which goes on.</summary>
    Returns,
    /// <summary>A side track is done there, or goes round again where it loops, and the rest of the scene goes on.</summary>
    TrackDone,
}

/// <summary>One way out of a card: its last node's link, one of them, or the want of one.</summary>
/// <param name="Slot">
/// Which of the node's links it is: for an If, 0 is where it goes when its condition holds and 1 where it doesn't, and <see cref="ScriptStep.After"/> is where one that goes to its links in turn goes after them.
/// </param>
/// <param name="To">The node it goes to: the one it goes back to, for <see cref="ScriptGoes.Back"/>. Null for nowhere.</param>
/// <param name="IsBroken">Whether it names a node that isn't there.</param>
public sealed record ScriptExit(int Slot, ScriptGoes Goes, string? To, bool IsBroken = false);

/// <summary>How a card is hung from the one above it in the layout.</summary>
public enum ScriptHang
{
    /// <summary>It starts a column of its own: the script's first, or one that nothing leads to.</summary>
    Root,
    /// <summary>To the right: a menu's choice, a case's, each of those gone to in turn, or where a test goes when it holds.</summary>
    Beside,
    /// <summary>To the right of the one that starts it: a side track, which runs beside the rest.</summary>
    Track,
    /// <summary>Under it: where a test goes when it doesn't hold, where one that goes to its links in turn goes after them, and where the ways that part here come together again.</summary>
    Below,
}

/// <summary>
/// Nodes that are read as one: lines that each lead only to the next, down to where the way parts, which is the last of them.
/// </summary>
public sealed class ScriptCard(IReadOnlyList<ScriptStep> steps)
{
    /// <summary>Its place among the cards.</summary>
    public int Place { get; internal set; }

    public IReadOnlyList<ScriptStep> Steps => steps;

    public ScriptStep Head => steps[0];

    public ScriptStep Tail => steps[^1];

    /// <summary>Where it goes, in the order its last node says.</summary>
    public IReadOnlyList<ScriptExit> Exits { get; internal set; } = [];

    /// <summary>The card it's hung from, or null for a root.</summary>
    public ScriptCard? Under { get; internal set; }

    public ScriptHang Hang { get; internal set; }

    /// <summary>Which of the exits of the card it's under leads straight to it, or null where none does, as where ways come together.</summary>
    public int? Slot { get; internal set; }

    /// <summary>The side track it's in: its first card, itself for that one. Null for what the script comes to itself.</summary>
    public ScriptCard? InTrack { get; internal set; }

    /// <summary>For the first card of a side track, what the track's called and whether it goes round again once it's done. Null for any other.</summary>
    public (string Name, bool Loops)? Track { get; internal set; }

    /// <summary>Those hung from it: first those beside it, in order, then the side tracks it starts, then those below.</summary>
    public IReadOnlyList<ScriptCard> Hung { get; internal set; } = [];

    /// <summary>Whether a script that's played from its start can come to it.</summary>
    public bool IsReached { get; internal set; }

    /// <summary>Whether an exit is the way to a card that's hung from this one, so that the layout shows it going there.</summary>
    public bool Leads(ScriptExit exit) => Hung.Any(h => h.Slot == exit.Slot);

    /// <summary>Whether it's beside a test that isn't the only one to go there: others after it do, where they hold, and nothing else does.</summary>
    public bool IsShared { get; internal set; }

    /// <summary>Whether it's one of the choices of the menu it's beside.</summary>
    public bool IsChoice => Hang == ScriptHang.Beside && Under?.Tail.Kind == ScriptNodeKind.Menu;
}

/// <summary>
/// A script as cards, each read down, and how they hang from one another (docs/systems/editor.md#conversations). What parts at a card is beside it, and where that comes together again is below it,
/// so a conversation reads down its left edge as its text would, with each aside to the right of where it's taken. Made from the JSON afresh at each change.
/// </summary>
public sealed class ScriptGraph
{
    /// <summary>The key of the node every script starts at.</summary>
    public const string Start = "0";

    private readonly Dictionary<string, ScriptStep> _steps = [];
    private readonly Dictionary<string, ScriptCard> _cardOf = [];
    private readonly Dictionary<string, List<(string From, int Slot)>> _into = [];
    private readonly HashSet<string> _starts = [];

    /// <param name="isCalled">Whether another script runs it, so that where it has nowhere to go it goes back to that one.</param>
    public ScriptGraph(JsonObject script, bool isCalled = false)
    {
        (Json, IsCalled) = (script, isCalled);
        foreach (var node in (script["nodes"] as JsonArray ?? []).OfType<JsonObject>())
        {
            if (node["index"]?.ToString() is { } key)
                _steps.TryAdd(key, new ScriptStep(key, node));
        }
        Steps = [.. _steps.Values];
        foreach (var step in Steps)
        {
            for (var i = 0; i < step.Goes.Count; i++)
            {
                if (!_into.TryGetValue(step.Goes[i], out var into))
                    _into[step.Goes[i]] = into = [];
                into.Add((step.Key, step.SlotAt(i)));
            }
        }
        _starts.UnionWith(Steps.SelectMany(s => s.Starts).Select(s => s.Node));
        Cards = Gather();
        foreach (var card in Cards)
        {
            foreach (var step in card.Steps)
                _cardOf[step.Key] = card;
        }
        Hang();
        foreach (var card in Cards)
            card.Exits = [.. ExitsOf(card)];
    }

    /// <summary>The script it's of.</summary>
    public JsonObject Json { get; }

    /// <summary>Whether another script runs it (<see cref="ScriptForm.CallersOf"/>).</summary>
    public bool IsCalled { get; }

    /// <summary>The nodes, as the record lists them.</summary>
    public IReadOnlyList<ScriptStep> Steps { get; }

    /// <summary>The cards: the script's first, then the others as they're read, and last those that nothing leads to.</summary>
    public IReadOnlyList<ScriptCard> Cards { get; private set; }

    public ScriptStep? this[string? key] => key is null ? null : _steps.GetValueOrDefault(key);

    public ScriptCard? CardOf(string? key) => key is null ? null : _cardOf.GetValueOrDefault(key);

    /// <summary>The links that lead to a node, as the node they're from and which of its links.</summary>
    public IReadOnlyList<(string From, int Slot)> Into(string key) => _into.TryGetValue(key, out var into) ? into : [];

    /// <summary>Who speaks in it, in the order they first do.</summary>
    public IReadOnlyList<string> Speakers => [.. Cards.SelectMany(c => c.Steps).Select(s => s.Speaker).OfType<string>().Distinct()];

    /// <summary>
    /// The menu, case or in-turn node that a line with no link goes back to, as far as the way to it tells: the nearest that every way to it passes. What an in-turn node goes on to after its last isn't in it.
    /// </summary>
    public ScriptStep? MenuOver(ScriptCard card) => Over(card).Cast<(ScriptStep Step, int Gone)?>().FirstOrDefault()?.Step;

    /// <summary>All that a line with no link could go back to, the nearest first, each with how many of its links have been gone to by then, which matters for those gone to in turn.</summary>
    public IEnumerable<(ScriptStep Step, int Gone)> Over(ScriptCard card)
    {
        // What starts a side track isn't what it goes back to.
        for (var at = card; at != card.InTrack && at.Under is { } under; at = under)
        {
            if (under.Tail.Kind is ScriptNodeKind.Menu or ScriptNodeKind.Case)
                yield return (under.Tail, 0);
            else if (under.Tail.Kind == ScriptNodeKind.InTurn && at.Slot != ScriptStep.After)
                yield return (under.Tail, at.Slot is { } slot ? slot + 1 : under.Tail.Links.Count);
        }
    }

    /// <summary>Every menu, case and in-turn node that a line with no link may go back to, by one way to it or another.</summary>
    public IReadOnlyCollection<string> MenusTo(string key)
    {
        var (found, seen, next) = (new HashSet<string>(), new HashSet<string>(), new Stack<string>([key]));
        while (next.TryPop(out var at))
        {
            if (!seen.Add(at))
                continue;
            // What's never come to brings no one here.
            foreach (var (from, slot) in Into(at).Select(f => (From: this[f.From]!, f.Slot)).Where(f => CardOf(f.From.Key)!.IsReached || !CardOf(key)!.IsReached))
            {
                if (from.Kind is ScriptNodeKind.Menu or ScriptNodeKind.Case || from.Kind == ScriptNodeKind.InTurn && slot != ScriptStep.After)
                    found.Add(from.Key);
                // It's through with that one, so it's back to what that was come to from.
                else if (from.Kind == ScriptNodeKind.InTurn)
                    found.UnionWith(MenuOver(CardOf(from.Key)!) is { } over ? [over.Key] : []);
                else
                    next.Push(from.Key);
            }
        }
        return found;
    }

    /// <summary>The node before one that has a single way to it, or null.</summary>
    public ScriptStep? Before(string key) => Into(key) is [var only] ? this[only.From] : null;

    /// <summary>Everything that can only be come to by way of a node, itself first: what goes with it if it's taken out with all it leads to.</summary>
    public IReadOnlyList<ScriptStep> Only(string key)
    {
        if (CardOf(key) is not { } card)
            return [];
        var found = card.Steps.SkipWhile(s => s.Key != key).ToList();
        // A side track goes with the line that starts it.
        var next = new Queue<ScriptCard>(card.Hung.Where(h => h.Hang != ScriptHang.Track || found.Exists(s => s.Starts.Any(t => t.Node == h.Head.Key))));
        while (next.TryDequeue(out var at))
        {
            found.AddRange(at.Steps);
            foreach (var hung in at.Hung)
                next.Enqueue(hung);
        }
        return found;
    }

    // ---- Cards -------------------------------------------------------------------------------------------------------------

    /// <summary>Whether a node goes on in the card of the one that leads to it: a line's only way on, to what has no other way to it.</summary>
    private bool GoesOn(string key) => key != Start && !_starts.Contains(key) && Into(key) is [var only] && this[only.From] is { Kind: ScriptNodeKind.Line, Goes.Count: 1 } from && from.Key != key;

    private List<ScriptCard> Gather()
    {
        var carded = new HashSet<string>();
        var cards = new List<ScriptCard>();
        // Heads first, so a card starts where its run does, then any loop that nothing leads into.
        foreach (var start in Steps.Where(s => !GoesOn(s.Key)).Concat(Steps))
        {
            if (carded.Contains(start.Key))
                continue;
            var run = new List<ScriptStep>();
            for (var at = start; at is not null && carded.Add(at.Key); at = at.Kind == ScriptNodeKind.Line && at.Goes is [var next] && GoesOn(next) ? this[next] : null)
                run.Add(at);
            cards.Add(new ScriptCard(run));
        }
        return cards;
    }

    private IEnumerable<ScriptExit> ExitsOf(ScriptCard card)
    {
        var tail = card.Tail;
        if (tail.Kind == ScriptNodeKind.Line)
        {
            if (card.InTrack is not null && tail.Does == "script.end")
                yield return new ScriptExit(0, ScriptGoes.TrackDone, null);
            else if (tail.Ends)
                yield return new ScriptExit(0, ScriptGoes.Ends, null);
            else
                yield return tail.Links.Count > 0 ? To(0, tail.Links[0]) : Unlinked(0);
            yield break;
        }
        for (var i = 0; i < Math.Max(tail.Links.Count, tail.Kind == ScriptNodeKind.If ? 2 : 0); i++)
            yield return i < tail.Links.Count ? To(i, tail.Links[i]) : Unlinked(i);
        if (tail.Kind == ScriptNodeKind.InTurn)
            yield return tail.Then is { } then ? To(ScriptStep.After, then) : Unlinked(ScriptStep.After);

        ScriptExit Unlinked(int slot) => MenuOver(card) is { } over ? new ScriptExit(slot, ScriptGoes.Back, over.Key)
            : new ScriptExit(slot, card.InTrack is not null ? ScriptGoes.TrackDone : IsCalled ? ScriptGoes.Returns : ScriptGoes.Nowhere, null);

        ScriptExit To(int slot, string key) => new(slot, ScriptGoes.On, key, !_steps.ContainsKey(key));
    }

    // ---- How they hang -----------------------------------------------------------------------------------------------------

    /// <summary>
    /// Hangs each card from the last one that every way to it passes, so that a card is under whatever decides whether it's come to. What a menu or a case offers is beside it, and so is each that's
    /// gone to in turn and where a test goes when it holds; where it goes otherwise or after those, and whatever several ways lead to, is below.
    /// </summary>
    private void Hang()
    {
        var order = new List<ScriptCard>();
        var hung = Cards.ToDictionary(c => c, _ => new List<ScriptCard>());
        var looked = 0;
        if (CardOf(Start) is { } first)
            HangFrom(first, isReached: true);
        HangTracks(isReached: true);
        // Then what nothing that's played leads to, starting where nothing at all does.
        foreach (var card in Cards.Where(c => Into(c.Head.Key).Count == 0).Concat(Cards).ToList())
        {
            if (order.Contains(card))
                continue;
            HangFrom(card, isReached: false);
            HangTracks(isReached: false);
        }
        foreach (var (card, under) in hung)
            card.Hung = [.. under.Where(c => c.Hang == ScriptHang.Beside).OrderBy(c => c.Slot), .. under.Where(c => c.Hang == ScriptHang.Track), .. under.Where(c => c.Hang == ScriptHang.Below).OrderBy(c => c.Slot ?? int.MaxValue).ThenBy(order.IndexOf)];
        Cards = order.Select((c, i) => Placed(c, i)).ToList();

        static ScriptCard Placed(ScriptCard card, int place)
        {
            card.Place = place;
            return card;
        }

        // Each side track is beside the first that starts it, unless the script comes to where it starts by itself.
        void HangTracks(bool isReached)
        {
            for (; looked < order.Count; looked++)
            {
                foreach (var (track, node, loops) in order[looked].Steps.SelectMany(s => s.Starts))
                {
                    if (CardOf(node) is not { } card || order.Contains(card))
                        continue;
                    var before = order.Count;
                    HangFrom(card, isReached);
                    foreach (var part in order.Skip(before))
                        part.InTrack = card;
                    (card.Under, card.Hang, card.Track) = (order[looked], ScriptHang.Track, (track, loops));
                    hung[order[looked]].Add(card);
                }
            }
        }

        void HangFrom(ScriptCard root, bool isReached)
        {
            var seen = new HashSet<ScriptCard>();
            var after = new List<ScriptCard>();
            Walk(root);
            after.Reverse();
            var number = after.Select((c, i) => (c, i)).ToDictionary(x => x.c, x => x.i);
            order.AddRange(after);
            // Immediate dominators, by going over the cards in reverse postorder until nothing changes (Cooper, Harvey and Kennedy's way).
            var over = new ScriptCard?[after.Count];
            over[0] = root;
            for (var changed = true; changed;)
            {
                changed = false;
                for (var i = 1; i < after.Count; i++)
                {
                    ScriptCard? now = null;
                    foreach (var from in Into(after[i].Head.Key).Select(f => CardOf(f.From)!).Where(f => number.TryGetValue(f, out var n) && over[n] is not null))
                        now = now is null ? from : Common(now, from);
                    if (now != over[i])
                        (over[i], changed) = (now, true);
                }
            }
            for (var i = 0; i < after.Count; i++)
            {
                var card = after[i];
                card.IsReached = isReached;
                if (i == 0)
                    continue;
                var under = card.Under = over[i]!;
                hung[under].Add(card);
                var links = under.Tail.Goes;
                var slot = Enumerable.Range(0, links.Count).Where(l => links[l] == card.Head.Key).Select(l => (int?)under.Tail.SlotAt(l)).FirstOrDefault();
                card.Slot = slot;
                card.Hang = slot is null or ScriptStep.After || under.Tail.Kind == ScriptNodeKind.Line || under.Tail.Kind == ScriptNodeKind.If && slot == 1 ? ScriptHang.Below : ScriptHang.Beside;
                // A test may go straight to where its other way comes to by itself, which is after it, below. But not where the only ways there are tests that hold, one after another: nothing goes on
                // into it, so it's an aside of the first.
                if (card.Hang == ScriptHang.Beside && under.Tail.Kind == ScriptNodeKind.If && links.Count > 1 && links[1] != card.Head.Key && LeadsTo(links[1], card, under))
                {
                    card.IsShared = Into(card.Head.Key).All(f => f.Slot == 0 && this[f.From]!.Kind == ScriptNodeKind.If);
                    if (!card.IsShared)
                        (card.Hang, card.Slot) = (ScriptHang.Below, null);
                }
            }

            void Walk(ScriptCard card)
            {
                if (!seen.Add(card))
                    return;
                // The last exit first, so that in reverse each comes before the ones after it.
                foreach (var link in card.Tail.Goes.Reverse())
                {
                    if (CardOf(link) is { } next && !order.Contains(next))
                        Walk(next);
                }
                after.Add(card);
            }

            ScriptCard Common(ScriptCard a, ScriptCard b)
            {
                while (a != b)
                {
                    while (number[a] > number[b])
                        a = over[number[a]]!;
                    while (number[b] > number[a])
                        b = over[number[b]]!;
                }
                return a;
            }
        }
    }

    private bool LeadsTo(string from, ScriptCard to, ScriptCard without)
    {
        var seen = new HashSet<ScriptCard> { without };
        var next = new Stack<string>([from]);
        while (next.TryPop(out var key))
        {
            if (CardOf(key) is not { } card || !seen.Add(card))
                continue;
            if (card == to)
                return true;
            foreach (var link in card.Tail.Goes)
                next.Push(link);
        }
        return false;
    }
}
