using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>What a piece of a card says.</summary>
public enum PieceKind
{
    /// <summary>Who speaks: a click picks someone else.</summary>
    Speaker,
    Text,
    /// <summary>What a test asks, or the number a case goes by.</summary>
    Condition,
    /// <summary>The numbers a case picks it for.</summary>
    Selects,
    /// <summary>The 180° line that it sets for the shots from there on.</summary>
    Sides,
    /// <summary>Something done as it's reached.</summary>
    Setup,
    /// <summary>What's done as it's left.</summary>
    Effect,
    /// <summary>One of the scripts that a line runs: a click opens it.</summary>
    Called,
    /// <summary>What stops a line's scripts early.</summary>
    Stops,
    /// <summary>Where the card goes, where the layout doesn't show it.</summary>
    Exit,
    /// <summary>How many ways lead to the card, where no line shows them.</summary>
    WaysIn,
    /// <summary>What's wrong.</summary>
    Problem,
    /// <summary>What won't play as it may be meant to (<see cref="ScriptNotes"/>).</summary>
    Note,
    /// <summary>What someone noted on it, for whoever changes the script next.</summary>
    Remark,
}

/// <summary>Some text of a card, and where in the card it is.</summary>
public sealed class CardPiece(PieceKind kind, TextParagraph text, Color colour, Rect2 at)
{
    public PieceKind Kind => kind;

    public TextParagraph Text => text;

    public Color Colour => colour;

    public Rect2 At => at;

    /// <summary>For <see cref="PieceKind.Setup"/>, which op of the setup it is.</summary>
    public int? Op { get; set; }

    /// <summary>For <see cref="PieceKind.Exit"/>, the way out.</summary>
    public ScriptExit? Exit { get; init; }

    /// <summary>For <see cref="PieceKind.Called"/>, the script.</summary>
    public RecordId? Called { get; init; }

    /// <summary>More about it than there's room for.</summary>
    public string? Tip { get; init; }

    /// <summary>What tells its kind at a glance, before the text.</summary>
    public Icon? Icon { get; init; }

    /// <summary>Where it can be pressed: its icon too.</summary>
    public Rect2 Area => Icon is null ? at.Grow(2) : at.GrowIndividual(ScriptCards.IconWidth, 2, 2, 2);
}

/// <summary>A node of a card, with those after it that say and do nothing.</summary>
public sealed class CardRow(IReadOnlyList<ScriptStep> steps)
{
    public IReadOnlyList<ScriptStep> Steps => steps;

    public ScriptStep Step => steps[0];

    public List<CardPiece> Pieces { get; } = [];

    public float Y { get; set; }

    public float Height { get; set; }

    /// <summary>What the mod makes of it, or null for a node as it is beneath.</summary>
    public ChangeKind? Mark { get; set; }

    /// <summary>Where in it the shot is that it gives the scene, to take hold of it by, or null for none.</summary>
    public Rect2? ShotAt { get; set; }

    /// <summary>Where one of its actions is, by its place in the setup: how far down the card.</summary>
    public float? DownTo(int op) => Pieces.FirstOrDefault(p => p.Kind == PieceKind.Setup && p.Op == op) is { } piece ? Y + piece.At.GetCenter().Y : null;

    public Rect2 TextAt => Pieces.FirstOrDefault(p => p.Kind == PieceKind.Text)?.At ?? default;
}

/// <summary>A card as it's drawn.</summary>
public sealed class CardView(ScriptCard card)
{
    public ScriptCard Card => card;

    public List<CardRow> Rows { get; } = [];

    public CardSize Size { get; set; }

    /// <summary>Where it's drawn, on its way to <see cref="Place"/>.</summary>
    public Vector2 At { get; set; }

    /// <summary>Where the layout has it.</summary>
    public Vector2 Place { get; set; }

    public Vector2 From { get; set; }

    public Rect2 Rect => new(At, ScriptCards.Width, Size.Height);
}

/// <summary>
/// Turns a script's cards into what's drawn of them: who says what, what it does in words, and where it goes, each a piece of text with its place in the card. A card's height is worked out here, for
/// <see cref="ScriptLayout"/>.
/// </summary>
/// <param name="form">The script, for its records' names, its marks and what's wrong.</param>
public sealed class ScriptCards(ScriptForm form, Font font)
{
    public const float Width = 344, Pad = 12, TextWidth = Width - 2 * Pad - 4;
    public const int FontSize = 14, SmallSize = 12;
    /// <summary>An icon's size, and how far in the text beside it is.</summary>
    public const float IconSize = 14, IconWidth = 19;
    // Steps that only stage a scene are nearer to one another, as there are many in a run.
    public const float RemarkPad = 4;
    private const float Gap = 3, RowPad = 6, StagingPad = 2;

    public static readonly Color Ink = new(0.92f, 0.92f, 0.92f), Dim = new(0.62f, 0.64f, 0.68f), Does = new(0.62f, 0.84f, 0.62f), Asks = new(0.95f, 0.77f, 0.42f), Offers = new(0.5f, 0.72f, 1f), Beside = new(0.72f, 0.62f, 0.95f), Wrong = new(1, 0.5f, 0.45f), Remarks = new(0.93f, 0.87f, 0.66f);

    // Told apart by hue, as far as a talk has voices. The player's is the first of them wherever they speak.
    private static readonly Color[] Voices =
        [new(0.56f, 0.78f, 1), new(1, 0.74f, 0.5f), new(0.72f, 0.9f, 0.55f), new(0.93f, 0.65f, 0.9f), new(0.55f, 0.9f, 0.85f), new(0.95f, 0.85f, 0.5f), new(0.75f, 0.7f, 1), new(1, 0.65f, 0.65f)];

    // Text is laid out once and kept, as most of a script is as it was after an edit.
    private Dictionary<(string Text, int Size, float Width, bool IsSlanted), TextParagraph> _texts = [], _last = [];

    // A note is slanted, as nothing that's said is.
    private readonly FontVariation _slanted = new() { BaseFont = font, VariationTransform = new Transform2D(new Vector2(1, 0.18f), new Vector2(0, 1), Vector2.Zero) };
    private Dictionary<string, Color> _voices = [];

    public ScriptForm Form => form;

    /// <summary>What's being typed in a node, and how tall the box it's typed in is.</summary>
    public (string Key, string Text, float Height)? Typing { get; set; }

    /// <summary>What's being typed as a node's note, and how tall the box it's typed in is.</summary>
    public (string Key, string Text, float Height)? Noting { get; set; }

    public Color VoiceOf(string? speaker) => speaker is null ? Dim : _voices.GetValueOrDefault(speaker, Ink);

    /// <summary>Starts again over the script as it is now. Text that's as it was is kept.</summary>
    public void Start(ScriptGraph graph)
    {
        (_last, _texts) = (_texts, []);
        // The party's leader is the player, by either name.
        var leader = Who.Leader.ToString();
        var voices = new[] { form.Player }.OfType<string>().Concat(graph.Speakers.Order(StringComparer.Ordinal)).Where(v => v != leader).Distinct().ToList();
        _voices = voices.Select((v, i) => (v, i)).ToDictionary(v => v.v, v => Voices[v.i % Voices.Length]);
        _voices[leader] = Voices[0];
        _problems = form.Form.Problems;
        _notes = ScriptNotes.Of(graph, form.Session.Plugins, form.LimitsAt()).ToLookup(n => n.Key, n => n.Says);
    }

    private IReadOnlyCollection<string> _problems = [];
    private ILookup<string, string> _notes = Enumerable.Empty<string>().ToLookup(n => n);

    /// <inheritdoc cref="ScriptCanvas.Faults"/>
    public ILookup<string, string> Faults { get; set; } = Enumerable.Empty<string>().ToLookup(n => n);

    private TextParagraph Laid(string text, int size, float width, bool isSlanted = false)
    {
        if (_texts.TryGetValue((text, size, width, isSlanted), out var there))
            return there;
        if (!_last.TryGetValue((text, size, width, isSlanted), out var laid))
        {
            laid = new TextParagraph { Width = width, BreakFlags = TextServer.LineBreakFlag.Mandatory | TextServer.LineBreakFlag.WordBound | TextServer.LineBreakFlag.Adaptive };
            laid.AddString(text, isSlanted ? _slanted : font, size);
        }
        return _texts[(text, size, width, isSlanted)] = laid;
    }

    /// <param name="lined">The ways out that needn't be said, as a line shows them.</param>
    public CardView Make(ScriptGraph graph, ScriptCard card, IReadOnlyDictionary<ScriptExit, WayShown> lined)
    {
        var view = new CardView(card);
        var y = 0f;
        var waysIn = Ways(graph, card);
        for (var i = 0; i < card.Steps.Count;)
        {
            var count = 1;
            while (i + count < card.Steps.Count && Adds(card, i + count))
                count++;
            var row = new CardRow([.. card.Steps.Skip(i).Take(count)]) { Y = y };
            var at = new Pen(this, row) { Y = i > 0 && IsRun(i - 1, i) ? StagingPad : RowPad };
            if (i == 0 && card.Track is var (track, loops))
                at.Say(PieceKind.WaysIn, $"side track “{track}”{(loops ? ", round and round" : "")}", Beside, SmallSize, tip: "It runs beside what starts it, and the player reads on.", icon: Icons.OfOp("track"));
            if (i == 0 && waysIn is not null)
                at.Say(PieceKind.WaysIn, waysIn, card.IsReached ? Dim : Asks, SmallSize);
            Fill(graph, row, at);
            if (form.Mode == ScriptMode.Cutscene && row.Step.Kind != ScriptNodeKind.If)
                FindShot(graph, row);
            Judge(row, at, _problems);
            i += count;
            if (i == card.Steps.Count)
            {
                foreach (var exit in card.Exits.Where(e => !card.Leads(e) && !lined.ContainsKey(e)))
                    Way(graph, card, exit, at);
            }
            row.Height = at.Y + (i < card.Steps.Count && IsRun(i - 1, i) ? StagingPad : RowPad);
            y += row.Height;
            view.Rows.Add(row);
        }
        var last = view.Rows[^1];
        var starts = new Dictionary<string, float>();
        foreach (var row in view.Rows)
        {
            foreach (var (n, op) in row.Step.Setup.Index())
            {
                if ((string?)op["op"] == "track.start" && op["node"]?.ToString() is { } track && row.DownTo(n) is { } down)
                    starts.TryAdd(track, down);
            }
        }
        view.Size = new CardSize(y, last.Y + 18, starts);
        return view;

        bool IsRun(int step, int next) => card.Steps[step].IsStaging && card.Steps[next].IsStaging;
    }

    /// <summary>Notes which of a line's actions are its shot: what it does with the camera, and the side tracks that only move it.</summary>
    private static void FindShot(ScriptGraph graph, CardRow row)
    {
        // A moving shot's side track is taken hold of by the line that starts it.
        if (ScriptEdits.ShotLine(graph, row.Step.Key) != row.Step.Key)
            return;
        var tracks = row.Step.Starts.Count > 0 ? ScriptEdits.CameraTracks(graph, row.Step.Key).Select(t => t.Op).ToHashSet() : [];
        foreach (var piece in row.Pieces.Where(p => p is { Kind: PieceKind.Setup, Op: { } op } && (tracks.Contains(op) || ScriptEdits.IsOfShot(row.Step.Setup[op]))))
            row.ShotAt = row.ShotAt?.Merge(piece.At) ?? piece.At;
    }

    /// <summary>Whether a step only ends the script, or does nothing at all, so that it's of the row of the one before it: it's nothing to anyone but the game.</summary>
    private bool Adds(ScriptCard card, int place) => card.Steps[place] is { Kind: ScriptNodeKind.Line, Text.Length: 0, Speaker: null, Setup.Count: 0, Selects: null, Note: null } step && step.Key != Typing?.Key && step.Key != Noting?.Key
        && (step.Effect is null || step.Does == "script.end" && place == card.Steps.Count - 1);

    /// <summary>Puts text in a row, one under another.</summary>
    private sealed class Pen(ScriptCards cards, CardRow row)
    {
        public float Y { get; set; }

        public CardPiece Say(PieceKind kind, string text, Color colour, int size = FontSize, float indent = 0, ScriptExit? exit = null, string? tip = null, float? height = null, RecordId? called = null, Icon? icon = null)
        {
            indent += icon is null ? 0 : IconWidth;
            var laid = cards.Laid(text, size, TextWidth - indent, kind == PieceKind.Remark);
            var tall = height ?? laid.GetSize().Y;
            var piece = new CardPiece(kind, laid, colour, new Rect2(Pad + 2 + indent, Y, TextWidth - indent, tall)) { Exit = exit, Tip = tip, Called = called, Icon = icon };
            row.Pieces.Add(piece);
            Y += tall + Gap;
            return piece;
        }
    }

    private string OneLine(string text, float width, int size = SmallSize)
    {
        if (font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X <= width)
            return text;
        var (from, to) = (0, text.Length);
        while (from < to)
        {
            var middle = (from + to + 1) / 2;
            if (font.GetStringSize(string.Concat(text.AsSpan(0, middle), "…"), HorizontalAlignment.Left, -1, size).X <= width)
                from = middle;
            else
                to = middle - 1;
        }
        return string.Concat(text.AsSpan(0, from).TrimEnd(), "…");
    }

    private void Fill(ScriptGraph graph, CardRow row, Pen at)
    {
        var step = row.Step;
        var isNoted = Noting?.Key == step.Key;
        if (isNoted || step.Note is not null)
        {
            // Room about it, for the paper it's on.
            at.Y += RemarkPad;
            at.Say(PieceKind.Remark, isNoted ? Noting!.Value.Text : step.Note!, Remarks, SmallSize, tip: "Notes show in the editor only. Click to edit.", height: isNoted ? Noting!.Value.Height : null, icon: Icons.Note);
            at.Y += RemarkPad + Gap;
        }
        if (form.SaysLineOfAction(step) is { } sides)
            at.Say(PieceKind.Sides, sides, Dim, SmallSize, tip: "The shots from here on keep to this side, until another line changes it. Click to change it. The game doesn't go by it.");
        if (step.Selects is { } range)
            at.Say(PieceKind.Selects, $"when it's {form.Form.Words.Of(range, FieldType.Of(typeof(ScriptRange)))}", Asks, SmallSize, tip: "The numbers that its case picks this for.");
        if (step.Kind == ScriptNodeKind.If)
        {
            at.Say(PieceKind.Condition, $"if {form.Holds(step)}", Asks, icon: Icons.OfOp("check"), tip: "Where the talk goes by this: to the right where it's so, and down where it isn't.");
            return;
        }
        var isTyped = Typing?.Key == step.Key;
        var says = isTyped ? Typing!.Value.Text : ScriptText.Typed(step.Text).Trim();
        foreach (var (n, before) in step.Setup.Index())
            at.Say(PieceKind.Setup, form.DoesInSetup(step, n), ((string?)before["op"])?.StartsWith("track.", StringComparison.Ordinal) == true ? Beside : IsStaging(before) ? Dim : Does, SmallSize, tip: "This is done as the talk comes to this line.", icon: Icons.OfOp((string?)before["op"] ?? "")).Op = n;
        if (says.Length > 0 || isTyped || step.Speaker is not null)
        {
            if (step.Speaker is not null || graph.Speakers.Count > 0 || isTyped)
                at.Say(PieceKind.Speaker, step.Speaker is { } who ? form.Form.Words.Link(who) : graph.Speakers.Count == 0 ? "Speaker? (Ctrl+P)" : "No one", VoiceOf(step.Speaker), SmallSize, tip: "Who says it. A click picks someone else.");
            if (says.Length > 0 || isTyped)
                at.Say(PieceKind.Text, says, Ink, height: isTyped ? Typing!.Value.Height : null);
            else
                at.Say(PieceKind.Text, "says nothing yet", Dim);
        }
        if (step.Kind == ScriptNodeKind.Case)
            at.Say(PieceKind.Condition, $"branches on: {(step.Condition is { } by ? form.Does(by) : "nothing yet")}", Asks, SmallSize, icon: Icons.OfOp("check"));
        if (step.IsCall)
            Calls(step, at);
        else if (step.Effect is { } op && step.Does != "script.end")
            at.Say(PieceKind.Effect, form.Does(op), step.Does == "track.wait" ? Beside : IsStaging(op) ? Dim : Does, SmallSize, tip: "This is done as the talk goes on from this line. Click to change it.", icon: Icons.OfOp(step.Does ?? ""));
        if (row.Pieces.All(p => p.Kind is PieceKind.WaysIn or PieceKind.Selects or PieceKind.Remark or PieceKind.Sides) && step.Does != "script.end")
            at.Say(PieceKind.Text, "· empty line ·", Dim, SmallSize);
    }

    /// <summary>The scripts that a line runs, one under another.</summary>
    private void Calls(ScriptStep step, Pen at)
    {
        var scripts = step.Calls;
        at.Say(PieceKind.Effect, scripts.Count switch { 0 => "Run script: none yet", 1 => "Run script", _ => "Run scripts, in this order" }, Offers, SmallSize, icon: Icons.OfOp("script.call"),
            tip: $"{(scripts.Count == 0 ? "The list is empty, so the talk just carries on. " : "Each one plays from its start to its end. Then the talk carries on from here. ")}Right-click to add a script. Other mods can add theirs too.");
        for (var i = 0; i < scripts.Count; i++)
        {
            at.Say(PieceKind.Called, $"{(scripts.Count > 1 ? $"{i + 1}. " : "")}{form.Form.Words.Link(scripts[i])}", Offers, SmallSize, indent: IconWidth, tip: "Click to open this script.", called: RecordId.TryParse(scripts[i], out var id) ? id : null);
        }
        if ((string?)step.Effect!["about"] is { } about)
            at.Say(PieceKind.Effect, $"about {form.Form.Words.Link(about)}", Dim, SmallSize, indent: IconWidth, tip: "In those scripts, “Whom it's about” is this person, and {subject} is their name.");
        if (form.StopsWhen(step) is { } stops)
            at.Say(PieceKind.Stops, $"Stop early if {stops}", Asks, SmallSize, indent: IconWidth, tip: "This is checked before each script. Once it's true, the scripts that are left don't play.");
    }

    private static bool IsStaging(System.Text.Json.Nodes.JsonObject op) => ScriptEdits.IsStaging((string?)op["op"] ?? "");

    private void Way(ScriptGraph graph, ScriptCard card, ScriptExit exit, Pen at)
    {
        var by = card.Tail.Kind switch { ScriptNodeKind.If => exit.Slot == 0 ? "if so " : "else ", ScriptNodeKind.Menu => "also offers ", ScriptNodeKind.Case => "or ", _ => "" };
        var (said, colour, tip) = exit switch
        {
            { IsBroken: true } => ($"{by}→ nothing: what it went to isn't there", Wrong, "Pick where it goes."),
            { Goes: ScriptGoes.On } => ($"{by}→ {form.Says(graph[exit.To]!)}", Offers, "Where it goes on. A click goes there."),
            { Goes: ScriptGoes.TrackDone } => card.InTrack?.Track?.Loops == true ? ($"{by}↻ round again", Dim, "The track starts again, until it's stopped or the cut-scene ends.") : ($"{by}■ the track's done", Dim, "What it set going goes on, and so does the rest."),
            { Goes: ScriptGoes.Returns } or { Goes: ScriptGoes.Ends } when graph.IsCalled => ($"{by}↩ back to the script that runs this one", Dim, "This script is done here. The one that runs it carries on, with the next in its list if there is one."),
            { Goes: ScriptGoes.Ends } => (card.Tail.Does == "script.end" ? "■ ends" : "■ and that ends it", Dim, "The script ends here."),
            { Goes: ScriptGoes.Back } => ($"{by}↩ back to {form.Says(graph[exit.To]!)}", Dim, "With nowhere to go on to, it goes back to the last menu, for the choices not yet taken."),
            _ => ($"{by}→ nowhere: pick where, or end it here", Wrong, "With nowhere to go on to and no menu to go back to, the original breaks off here."),
        };
        at.Say(PieceKind.Exit, OneLine(said, TextWidth - 14), colour, SmallSize, exit: exit, tip: tip);
    }

    /// <summary>How many ways lead to a card that no line shows, or null for none to tell of.</summary>
    private static string? Ways(ScriptGraph graph, ScriptCard card)
    {
        if (card.Under is null && card.Head.Key != ScriptGraph.Start)
            return graph.Into(card.Head.Key).Count == 0 ? "Nothing leads here" : "Only what nothing leads to leads here";
        var more = graph.Into(card.Head.Key).Count(f => graph.CardOf(f.From) != card.Under || card.Slot != f.Slot);
        return more == 0 ? null : card.Slot is null ? $"← {more} {(more == 1 ? "way" : "ways")} here" : $"← {more} more {(more == 1 ? "way" : "ways")} here";
    }

    private void Judge(CardRow row, Pen at, IReadOnlyCollection<string> problems)
    {
        foreach (var step in row.Steps)
        {
            var path = ScriptForm.PathOf(step.Key);
            var mark = form.Form.Mark(path);
            row.Mark = mark is null ? row.Mark : mark.Kind == ChangeKind.Added ? ChangeKind.Added : ChangeKind.Changed;
            foreach (var note in _notes[step.Key])
                at.Say(PieceKind.Note, note, Asks, SmallSize);
            foreach (var fault in Faults[step.Key])
                at.Say(PieceKind.Note, fault, Wrong, SmallSize);
            if (problems.Count == 0)
                continue;
            foreach (var wrong in problems.Where(p => FieldPath.Find(p, form.Graph.Json, typeof(ScriptRecord)).IsIn(path)).SelectMany(p => form.Form.ProblemsAt(FieldPath.Find(p, form.Graph.Json, typeof(ScriptRecord)))).Distinct())
                at.Say(PieceKind.Problem, wrong, Wrong, SmallSize);
        }
    }
}
