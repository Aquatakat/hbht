using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Scripts;

/// <summary>
/// Who has each of the places a script can name someone by (<see cref="Who"/>, docs/systems/scripts.md#places-in-the-party): the party as it was when the script started, and whoever a called
/// script is about. It never changes, so whoever leaves on the way keeps their place and their name, and nobody moves up into it.
/// </summary>
public sealed class ScriptCast
{
    private readonly IReadOnlyList<RecordId> _members;
    private readonly Func<RecordId, string?> _nameOf;

    private ScriptCast(IReadOnlyList<RecordId> members, RecordId? subject, Func<RecordId, string?> nameOf) => (_members, Subject, _nameOf, Places) = (members, subject, nameOf, At);

    /// <summary>The party as it is now, the leader first.</summary>
    /// <param name="subject">Whom the script is about, or null for no one.</param>
    public static ScriptCast Of(IScriptWorld world, RecordId? subject = null)
    {
        // Named now, as a member's own name goes with them when they leave.
        var members = world.Members.ToList();
        var names = members.ToDictionary(m => m, world.NameOf);
        return new ScriptCast(members, subject, id => names.TryGetValue(id, out var name) ? name : world.NameOf(id));
    }

    /// <summary>Whom the script is about, or null for no one.</summary>
    public RecordId? Subject { get; }

    /// <summary><see cref="At"/>, for <see cref="ScriptOp.With"/>.</summary>
    public Func<RecordId, RecordId?> Places { get; }

    /// <summary>The same party, in a script about someone else.</summary>
    public ScriptCast About(RecordId? subject) => new(_members, subject, _nameOf);

    /// <summary>The entity an ID means: who has the place it is, or null where no one does, and itself where it's no place.</summary>
    public RecordId? At(RecordId id) => !Who.Is(id) ? id
        : id == Who.Subject ? Subject
        : id == Who.Leader ? Member(0)
        : Member(id == Who.Companion1 ? 1 : id == Who.Companion2 ? 2 : 3);

    private RecordId? Member(int place) => place < _members.Count ? _members[place] : null;

    /// <summary>Whether a text says the name of someone whose place no one has.</summary>
    public bool NamesNoOne(string text) => text.Contains('{', StringComparison.Ordinal) && Who.Tokens.Any(t => At(t.Who) is null && text.Contains(t.Token, StringComparison.Ordinal));

    /// <summary>A text with the names of those in their places where it says so, and nothing for a place that no one has.</summary>
    public string Named(string text)
    {
        if (!text.Contains('{', StringComparison.Ordinal))
            return text;
        foreach (var (token, who) in Who.Tokens)
        {
            if (text.Contains(token, StringComparison.Ordinal))
                text = text.Replace(token, At(who) is { } entity ? _nameOf(entity) ?? "" : "", StringComparison.Ordinal);
        }
        return text;
    }
}

/// <summary>
/// A script that a runner is in (<see cref="ScriptRunner.Frames"/>): the one it was started with, or one that another runs (<see cref="ScriptOp.ScriptCall"/>), with where it has got to, which is
/// its own and starts afresh each time it's called. What a script gathers for later, its enemies, checks and actors, is the runner's, for all of them.
/// </summary>
public sealed class ScriptFrame
{
    private readonly bool[] _visited;

    internal ScriptFrame(ScriptRecord script, ScriptCast cast, int marks)
    {
        (Script, Cast, Marks) = (script, cast, marks);
        // Node i at position i; a node a plugin removed leaves its position empty (docs/systems/plugins.md#adding-to-a-conversation).
        _visited = new bool[script.Positions];
    }

    public ScriptRecord Script { get; }

    /// <summary>Who has the places it names someone by.</summary>
    public ScriptCast Cast { get; }

    /// <summary>What its marks count from.</summary>
    public int Marks { get; }

    /// <summary>The node whose call is being played, or null in the one that's playing itself.</summary>
    public int? Calling { get; internal set; }

    private readonly List<(int Node, int Gone)> _back = [];

    /// <summary>
    /// What it's in the middle of, the innermost last, each node once: the menus and cases that have been shown, and the <see cref="ScriptNodeKind.InTurn"/> nodes that aren't through yet, with how
    /// many of their links have been gone to. A line with no link goes back to the last of them.
    /// </summary>
    public IReadOnlyList<(int Node, int Gone)> Back => _back;

    /// <summary>The menu, case or in-turn node that a line with no link goes back to (<c>unk116</c>).</summary>
    public int? LastMenu => _back.Count > 0 ? _back[^1].Node : null;

    /// <summary>Whether it's in the middle of a node: for an in-turn one, that it's been begun and isn't through.</summary>
    internal bool IsIn(int node) => _back.Exists(b => b.Node == node);

    /// <summary>A menu, a case or an in-turn node is come to, or come back to, which leaves whatever was begun since it was last.</summary>
    internal int ComeTo(int node, int gone = 0)
    {
        var at = _back.FindIndex(b => b.Node == node);
        if (at < 0)
            _back.Add((node, gone));
        else
            _back.RemoveRange(at + 1, _back.Count - at - 1);
        return at < 0 ? _back.Count - 1 : at;
    }

    /// <summary>Where an in-turn node goes now: the next of its links, or after the last, once and for all, on, or back to what it was itself come to from. Null for nowhere.</summary>
    internal int? NextOf(ScriptNode node)
    {
        var at = ComeTo(node.Index);
        var gone = _back[at].Gone;
        if (node.Links is { } links && gone < links.Count)
        {
            _back[at] = (node.Index, gone + 1);
            return links[gone];
        }
        _back.RemoveAt(at);
        return node.Then ?? LastMenu;
    }

    /// <summary>A node is reached: where that's where an in-turn node goes on to after its last, it's through with that one, however it got there.</summary>
    internal void Pass(int node)
    {
        var at = _back.FindIndex(b => b.Node != node && Script.NodeAt(b.Node) is { Kind: ScriptNodeKind.InTurn, Then: { } then } && then == node);
        if (at >= 0)
            _back.RemoveRange(at, _back.Count - at);
    }

    /// <summary>A case's value, when fewer than two of its links matched (<c>unk10e</c>).</summary>
    internal int? PendingCase { get; set; }

    /// <summary>Whether a node has been taken, which hides it as a choice.</summary>
    public bool Visited(int node) => _visited[node];

    internal void Visit(int node) => _visited[node] = true;

    internal void Forget() => Array.Clear(_visited);

    /// <summary>Takes on where another of the same script is, or of the script as it was before it was changed.</summary>
    /// <param name="now">Where a node of the other's is in this one's, or null for one that's gone.</param>
    internal void GoOnFrom(ScriptFrame was, Func<int, int?> now)
    {
        for (var n = 0; n < was._visited.Length; n++)
        {
            if (was._visited[n] && now(n) is { } taken)
                _visited[taken] = true;
        }
        foreach (var (node, gone) in was._back)
        {
            if (now(node) is not { } there)
                continue;
            // By the link it went to last, as others may have been put before it.
            var last = gone > 0 && was.Script.NodeAt(node)?.Links is { } links && gone <= links.Count ? now(links[gone - 1]) : null;
            var place = last is { } link ? (Script.NodeAt(there)?.Links ?? []).ToList().IndexOf(link) : -1;
            _back.Add((there, place < 0 ? gone : place + 1));
        }
    }
}
