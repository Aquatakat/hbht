using System.Text.Json.Nodes;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>
/// What a script can't do where it plays, each with why and what to do about it, for a menu or a list that shows it greyed (docs/systems/editor.md#what-cant-be-done-here). It goes by what the runner and
/// those who carry out its cues do: a conversation in trek has no stage, so its cameras and actors are passed over (<c>Conversation</c>), and <see cref="TrackRules"/> refuses the ops of side tracks.
/// </summary>
/// <param name="mode">What the script is.</param>
/// <param name="isOnStage">Whether it's played on a cut-scene's stage: its own, or that of one that runs it.</param>
/// <param name="isBeside">Whether it's about a line of a side track.</param>
public sealed class ScriptLimits(ScriptMode mode, bool isOnStage, bool isBeside = false)
{
    public ScriptMode Mode => mode;

    public bool IsOnStage => isOnStage;

    /// <summary>What limits a script, or one of its lines.</summary>
    public static ScriptLimits Of(PluginCatalog catalog, RecordId script, ScriptGraph graph, string? key = null) =>
        new(ModeOf(graph.Json), IsStaged(catalog, script), graph.CardOf(key)?.InTrack is not null);

    /// <summary>What a script's JSON says it is.</summary>
    public static ScriptMode ModeOf(JsonObject? script) => Enum.TryParse<ScriptMode>((string?)script?["mode"], ignoreCase: true, out var mode) ? mode : ScriptMode.Conversation;

    /// <summary>Whether a script is a cut-scene, or run by one, however many scripts that's through.</summary>
    public static bool IsStaged(PluginCatalog catalog, RecordId script)
    {
        var all = new List<RecordId> { script };
        for (var i = 0; i < all.Count; i++)
        {
            if (ModeOf(catalog.Plugins.GetJson(all[i])) == ScriptMode.Cutscene)
                return true;
            all.AddRange(ScriptForm.CallersOf(catalog, all[i]).Where(c => !all.Contains(c)));
        }
        return false;
    }

    /// <summary>Why nothing's said here, or null where it is: a side track only stages the scene.</summary>
    public string? WhyNotSay => isBeside ? "Nobody speaks on a side track. Put this on a line of the main script instead." : null;

    /// <summary>Why an op would do nothing or be refused, or null where it does what it says.</summary>
    /// <param name="place">Where it'd be: a line's setup, its effect or a condition.</param>
    /// <param name="step">The line it'd be done at, or null for any.</param>
    public string? WhyNot(string op, OpUse place, ScriptStep? step = null)
    {
        if (isBeside && !OpWords.RunsBeside(op, place))
            return "A side track can only move the camera and people, play sounds, wait and run scripts. Do this on a line of the main script instead.";
        // Whoever draws the choices would never get to.
        if (place == OpUse.Effect && step?.Kind is ScriptNodeKind.Menu or ScriptNodeKind.Case && ScriptEdits.Enders.Contains(op))
            return step.Kind == ScriptNodeKind.Menu ? "This ends the script, and this line has choices. Have one of the choices do it." : "This ends the script, and this line branches on a number. Have one of its branches do it.";
        return OnlyACutScene(op) is { } only ? $"Only a cut-scene can {only}. {ChangeIt}" : mode is not (ScriptMode.Conversation or ScriptMode.Cutscene) && IsForTalkers(op) && !isOnStage
            ? $"Only a conversation or a cut-scene can {(op == "actor.animate" ? "animate people" : "change what's on people's faces")}. {ChangeIt}" : null;
    }

    /// <summary>Whether an op about someone is for a conversation as well as a cut-scene, as those talking are there to do it.</summary>
    internal static bool IsForTalkers(string op) => op is "actor.animate" or "actor.express";

    private string ChangeIt => $"This is {FieldWords.A(NameOf(mode))}: change it at the top of the page.";

    /// <summary>What an op does that only a cut-scene can, to follow "only a cut-scene can", or null where this script can.</summary>
    private string? OnlyACutScene(string op) => mode == ScriptMode.Cutscene ? null : op switch
    {
        // These are refused wherever it plays.
        _ when op.StartsWith("track.", StringComparison.Ordinal) => "have side tracks",
        "camera.goRound" => "take the camera round something",
        "actor.fade" => "fade people",
        "actor.look" => "have people look at something",
        _ when isOnStage => null,
        _ when op.StartsWith("camera.", StringComparison.Ordinal) => "move the camera",
        // A conversation's speaker does it as they talk.
        _ when IsForTalkers(op) => null,
        _ when op.StartsWith("actor.", StringComparison.Ordinal) => "bring people in, move them or hand them things to hold",
        "screen.dip" => "dip the screen to black",
        _ => null,
    };

    /// <summary>Whether an op that this script can't do is refused by the game's loader, rather than passed over.</summary>
    public static bool IsRefused(JsonObject op) => (string?)op["op"] is { } name && (name.StartsWith("track.", StringComparison.Ordinal) || name is "camera.goRound" or "actor.fade" or "actor.look" || name is "camera.lookAt" or "camera.turnTo" && op["and"] is not null);

    // ---- What a script is ------------------------------------------------------------------------------------------------

    /// <summary>The kinds of script there are, those that a mod makes most first.</summary>
    public static IReadOnlyList<ScriptMode> Modes { get; } = [ScriptMode.Conversation, ScriptMode.Cutscene, ScriptMode.Sign, ScriptMode.Backdrop, ScriptMode.Help];

    /// <summary>A kind of script in a sentence: "cut-scene".</summary>
    public static string NameOf(ScriptMode mode) => RecordRules.Named(mode);

    /// <summary>A kind of script by itself: "Cut-scene".</summary>
    public static string TitleOf(ScriptMode mode) => NameOf(mode) is var name ? char.ToUpperInvariant(name[0]) + name[1..] : "";

    /// <summary>What a kind of script is, for whoever's choosing one.</summary>
    public static string About(ScriptMode mode) => mode switch
    {
        ScriptMode.Conversation => "People talk in the game's box while the world goes on around them. The game moves the camera.",
        ScriptMode.Cutscene => "A scene on a stage of its own. You bring in the people, move them and the camera, and can have side tracks.",
        ScriptMode.Sign => "Words in the game's box with nobody talking, as on a signpost.",
        ScriptMode.Backdrop => "Words over a picture that fills the screen, such as a book. Its choices can be taken again.",
        _ => "The help menu's pages. Its choices can be taken again.",
    };

    /// <summary>Whether its words are over a picture, so that it names a backdrop's record.</summary>
    public static bool HasBackdrop(ScriptMode mode) => mode is ScriptMode.Backdrop or ScriptMode.Help;

    /// <summary>Makes a script of another kind, with the backdrop that kind can't be without, or without one that it can't have.</summary>
    /// <param name="backdrop">The backdrop for one that has none.</param>
    public static void SetMode(JsonObject script, ScriptMode mode, RecordId? backdrop)
    {
        var type = FieldType.Of(typeof(ScriptRecord));
        FormEdits.Set(script, type, FieldPath.Root.Field("mode"), mode.ToString());
        if (!HasBackdrop(mode))
            FormEdits.Set(script, type, FieldPath.Root.Field("backdrop"), null);
        else if (script["backdrop"] is null && backdrop is { } page)
            FormEdits.Set(script, type, FieldPath.Root.Field("backdrop"), page.ToString());
    }

    /// <summary>The backdrop that a script starts with once it's made one: the first there is.</summary>
    public static RecordId? FirstBackdrop(PluginCatalog catalog) => catalog.Entries.Where(e => e.Id.Type == RecordTypes.Backdrop).Select(e => (RecordId?)e.Id).FirstOrDefault();

    /// <summary>What of a script would stop working were it of another kind, a sentence each. None where nothing would.</summary>
    public static IReadOnlyList<ScriptLoss> LossesOf(PluginCatalog catalog, RecordId script, ScriptGraph graph, ScriptMode to)
    {
        var from = ModeOf(graph.Json);
        if (from == to)
            return [];
        var losses = new List<ScriptLoss>();
        // Whether it'd still be on a stage, by those that run it.
        var isRun = ScriptForm.CallersOf(catalog, script).Any(c => IsStaged(catalog, c));
        var (was, now) = (new ScriptLimits(from, from == ScriptMode.Cutscene || isRun), new ScriptLimits(to, to == ScriptMode.Cutscene || isRun));
        var ops = graph.Steps.SelectMany(s => s.Setup.Select(o => (Op: o, Place: OpUse.Setup)).Concat(s.Effect is { } e ? [(e, OpUse.Effect)] : [])).Select(o => (o.Op, Name: (string?)o.Op["op"] ?? "", o.Place)).ToList();
        var stops = to == ScriptMode.Cutscene ? [] : ops.Where(o => IsRefused(o.Op)).ToList();
        if (from == ScriptMode.Cutscene && stops.Count(o => o.Name == "track.start") is > 0 and var tracks)
            losses.Add(new ScriptLoss(tracks == 1 ? "Its side track. Only a cut-scene can have one." : $"Its {tracks} side tracks. Only a cut-scene can have them.", true));
        if (from == ScriptMode.Cutscene && stops.Count(o => o.Name == "actor.fade") is > 0 and var fades)
            losses.Add(new ScriptLoss($"{Steps(fades).Replace("STEP", fades == 1 ? "fades" : "fade", StringComparison.Ordinal)} someone.", true));
        if (from == ScriptMode.Cutscene && stops.Count(o => o.Name == "actor.look") is > 0 and var looks)
            losses.Add(new ScriptLoss($"{Steps(looks).Replace("STEP", looks == 1 ? "has" : "have", StringComparison.Ordinal)} someone look at something.", true));
        if (from == ScriptMode.Cutscene && stops.Count(o => o.Name.StartsWith("camera.", StringComparison.Ordinal)) is > 0 and var round)
            losses.Add(new ScriptLoss($"{Steps(round)} the camera round something, or {(round == 1 ? "aims" : "aim")} it at two people.".Replace("STEP", round == 1 ? "takes" : "take", StringComparison.Ordinal), true));
        var idle = ops.Where(o => !IsRefused(o.Op) && was.WhyNot(o.Name, o.Place) is null && now.WhyNot(o.Name, o.Place) is not null).Select(o => o.Name.Split('.')[0]).CountBy(o => o).ToDictionary();
        foreach (var (group, one, many) in new[] { ("camera", "moves the camera", "move the camera"), ("actor", "brings people in or moves them", "bring people in or move them"), ("screen", "dips the screen to black", "dip the screen to black") })
        {
            if (idle.GetValueOrDefault(group) is > 0 and var count)
                losses.Add(new ScriptLoss($"{Steps(count).Replace("STEP", count == 1 ? one : many, StringComparison.Ordinal)}.", false));
        }
        foreach (var called in graph.Steps.SelectMany(s => s.Calls).Distinct())
        {
            if (Mode(called) is { } mode && ScriptRecord.CanCall(from, mode) && !ScriptRecord.CanCall(to, mode))
                losses.Add(new ScriptLoss($"{Called(called)}, which it runs, is {FieldWords.A(NameOf(mode))}. {Capital(FieldWords.A(NameOf(to)))} can't run one.", true));
        }
        foreach (var caller in ScriptForm.CallersOf(catalog, script))
        {
            var mode = ModeOf(catalog.Plugins.GetJson(caller));
            if (ScriptRecord.CanCall(mode, from) && !ScriptRecord.CanCall(mode, to))
                losses.Add(new ScriptLoss($"{Called(caller.ToString())} runs this script. It's {FieldWords.A(NameOf(mode))}, and can't run {FieldWords.A(NameOf(to))}.", true));
        }
        foreach (var by in catalog.ReferencesTo(script))
        {
            var json = by.From.Type is RecordTypes.Script or RecordTypes.Chunk ? catalog.Plugins.GetJson(by.From) : null;
            if (from == ScriptMode.Cutscene && by.From.Type == RecordTypes.Script && StartsBeside(json, script))
                losses.Add(new ScriptLoss($"{Called(by.From.ToString())} runs this script as a side track. Only a cut-scene can be one.", true));
            if (to == ScriptMode.Cutscene && by.From.Type == RecordTypes.Chunk)
            {
                foreach (var o in (json?["objects"] as JsonArray ?? []).OfType<JsonObject>().Where(o => (string?)o["plays"] == script.ToString() && o["stage"] is null))
                    losses.Add(new ScriptLoss($"{MapEdits.NameOf(catalog, ChunkRecord.ObjectId(by.From, o["index"]!.ToString()))} on the map starts this script, and has no stage for a cut-scene. Set its Stage, or nothing will happen there.", false));
            }
        }
        return [.. losses.Distinct()];

        static string Steps(int count) => count == 1 ? "1 step that STEP" : $"{count} steps that STEP";

        static string Capital(string text) => char.ToUpperInvariant(text[0]) + text[1..];

        string Called(string id) => RecordId.TryParse(id, out var other) ? $"“{RecordNames.Of(catalog, other)}”" : id;

        ScriptMode? Mode(string id) => RecordId.TryParse(id, out var other) && catalog.Plugins.GetJson(other) is { } json ? ModeOf(json) : null;

        static bool StartsBeside(JsonObject? of, RecordId script) => (of?["nodes"] as JsonArray ?? []).OfType<JsonObject>()
            .Any(n => (n["setup"] as JsonArray ?? []).OfType<JsonObject>().Any(op => (string?)op["op"] == "track.start" && (string?)op["script"] == script.ToString()));
    }
}

/// <summary>Something that wouldn't work any more.</summary>
/// <param name="Stops">Whether the game won't start until it's put right, rather than that it's only passed over.</param>
public sealed record ScriptLoss(string Says, bool Stops);
