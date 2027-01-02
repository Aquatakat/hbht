using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Core.Staging;

/// <summary>A script's use of one of a stage's marks.</summary>
/// <param name="Marks">What the script's marks count from there.</param>
public readonly record struct MarkUser(RecordId Script, int Marks, NamedMark Use)
{
    /// <summary>The mark's number on the stage.</summary>
    public int Mark => Use.Mark + Marks & 0xFFFF;
}

/// <summary>What's to be done with a mark that others use too.</summary>
public enum SharedMark
{
    /// <summary>It hasn't been said, so nothing's done.</summary>
    Ask,
    /// <summary>It's moved for all of them.</summary>
    Move,
    /// <summary>The line gets one of its own.</summary>
    New,
}

/// <summary>What a line's camera does by the view that's given it.</summary>
public enum ShotWay
{
    /// <summary>Nothing in the line places it yet, so a cut is added.</summary>
    Added,
    Cut,
    /// <summary>It moves there, over the time that the line gives it.</summary>
    Move,
    /// <summary>It goes round something from there, and is aimed at that.</summary>
    Round,
}

/// <summary>What a line's setup does with the camera.</summary>
/// <param name="Line">
/// The line whose it is: a choice's is its menu's, as that's what's on the screen while it's offered, and one that's come to while a move from a step before it is still going has that step's, as that's
/// what ends where it's seen.
/// </param>
/// <param name="PlaceAt">Which of the setup's ops places it, or null for none.</param>
/// <param name="AimAt">Which aims it.</param>
public sealed record ShotPlan(string Line, ShotWay Way, int? PlaceAt, int? AimAt);

/// <summary>What was done, for whoever is told of it.</summary>
/// <param name="Made">The new marks, as the line writes them.</param>
/// <param name="Moved">The marks that were moved.</param>
public sealed record StageDone(IReadOnlyList<int> Made, IReadOnlyList<int> Moved)
{
    /// <summary>The other chunks it's staged in where one of the new marks isn't, which each has to have of its own.</summary>
    public IReadOnlyList<RecordId> Without { get; init; } = [];

    /// <summary>What to say of those, or null for none.</summary>
    public string? SaysWithout(PluginSet plugins) => Without.Count == 0 ? null
        : $"It's staged in {string.Join(" and ", Without.Select(w => ChunkPlace.Of(plugins, w)?.ToString() ?? w.ToString()))} too, which {(Without.Count == 1 ? "has" : "have")} no mark {string.Join(" or ", Made)} yet";

    /// <summary>In words, to follow what it was done for. Empty for nothing to tell.</summary>
    public string Words => string.Join(", ", new[] { Say("new mark", Made), Say("moved mark", Moved) }.Where(w => w.Length > 0));

    private static string Say(string what, IReadOnlyList<int> marks) => marks.Count == 0 ? "" : $"{what}{(marks.Count > 1 ? "s" : "")} {string.Join(" and ", marks)}";
}

/// <summary>
/// What's done to a cut-scene by hand on its stage (docs/systems/editor.md#changing-it-there): a line's camera set from a view, a mark moved, one that's missing made. Each is one step to undo, with
/// the marks in the stage's chunk and what the script says of them together, by the edits that a form makes. It has nothing drawn in it, so a test or a command does what the page does. Places are the
/// map set's.
/// </summary>
/// <remarks>What can't be done is a <see cref="ModEditException"/>, worded for whoever tried, and changes nothing.</remarks>
public sealed class StageEdits
{
    private static readonly FieldType Script = FieldType.Of(typeof(ScriptRecord));

    private readonly ScriptForm _form;
    private readonly RecordForm _chunk;
    private readonly int _marks;

    /// <param name="stage">The chunk it's staged in.</param>
    /// <param name="marks">What the script's marks count from there.</param>
    public StageEdits(ModSession session, RecordId script, RecordId stage, int marks)
    {
        Session = session;
        (_form, _chunk, Stage, _marks) = (new ScriptForm(session, script), new RecordForm(session, stage), stage, marks);
    }

    public ModSession Session { get; }

    public RecordId Stage { get; }

    /// <summary>Why nothing here can be changed, in words, or null where it can be.</summary>
    public string? WhyNot => _form.WhyNot ?? _chunk.WhyNot;

    private Vector3 Origin => ChunkPlace.Of(Session.Plugins, Stage) is { } place ? place.Set.Origin(place.Chunk) : throw new ModEditException($"There's no {Stage}.");

    // ---- Who uses a mark ---------------------------------------------------------------------------------------------------------

    private (PluginCatalog? Of, ILookup<int, MarkUser>? By) _users;

    /// <summary>Everything that the scripts staged there do with their marks, by the marks' numbers there.</summary>
    private ILookup<int, MarkUser> Users
    {
        get
        {
            if (_users.Of != Session.Catalog)
                _users = (Session.Catalog, StageStart.On(Session.Catalog, Stage).Append((_form.Script, _marks)).Distinct().SelectMany(s => StageStart.Read(Session.Plugins, s.Item1) is { } script
                    ? StageMarks.Of(script).Select(m => new MarkUser(s.Item1, s.Item2, m)) : []).Distinct().ToLookup(u => u.Mark));
            return _users.By!;
        }
    }

    /// <summary>What every script staged there does with a mark.</summary>
    /// <param name="mark">Its number on the stage.</param>
    public IReadOnlyList<MarkUser> UsersOf(int mark) => [.. Users[mark]];

    /// <summary>Whether anyone comes in at a mark or goes to it, which the game keeps in the stage's chunk.</summary>
    public bool StandsAt(int mark) => Users[mark].Any(IsStood);

    private static bool IsStood(MarkUser user) => user.Use.Use is MarkUse.Spawn or MarkUse.Walk;

    /// <summary>Refuses a place out of the stage's chunk for a mark that someone's to stand at.</summary>
    private void Inside(IEnumerable<MarkUser> uses, Vector3 at)
    {
        var place = ChunkPlace.Of(Session.Plugins, Stage)!;
        var (x, z, size) = (at.X - Origin.X, at.Z - Origin.Z, place.Set.CellSize);
        if ((x < 0 || z < 0 || x >= size || z >= size) && uses.Any(IsStood))
            throw new ModEditException($"Someone's to stand at that mark, and nobody leaves {place} in the scene, as it's staged there.");
    }

    // ---- Its other stages --------------------------------------------------------------------------------------------------------

    /// <summary>Everywhere else that a script is staged, with what its marks count from there.</summary>
    private List<(RecordId Stage, int Marks)> Elsewhere(RecordId script, int marks) => [.. StageStart.Of(Session.Catalog, script).Select(s => s.Stage).Distinct()
        .SelectMany(stage => StageStart.On(Session.Catalog, stage).Where(s => s.Script == script).Select(s => (stage, s.Marks))).Where(s => s != (Stage, marks)).Distinct()];

    /// <summary>What the script's node does with a mark.</summary>
    public MarkUser User(NamedMark use) => new(_form.Script, _marks, use);

    /// <summary>What else on the map names a mark's reference point, as a door that comes out at it does.</summary>
    private List<RecordReference> Namers(RecordId point) => [.. Session.Catalog.ReferencesTo(point)];

    /// <summary>Who uses a mark beside some of its users, in words: "2 other lines of this scene and a line of Edur". Null for no one.</summary>
    public string? Others(int mark, IReadOnlyCollection<MarkUser> mine)
    {
        var others = Users[mark].Where(u => !mine.Contains(u)).ToList();
        var parts = new List<string>();
        foreach (var of in others.GroupBy(u => u.Script).OrderBy(g => g.Key != _form.Script))
        {
            var isHere = mine.Any(m => m.Script == of.Key);
            var same = mine.Where(m => m.Script == of.Key).Select(m => m.Use.Node).ToHashSet();
            if (of.Any(u => same.Contains(u.Use.Node)))
                parts.Add("the same line for something else");
            if (of.Select(u => u.Use.Node).Distinct().Count(n => !same.Contains(n)) is > 0 and var lines)
                parts.Add($"{(lines == 1 ? isHere ? "another line" : "a line" : $"{lines} {(isHere ? "other " : "")}lines")} of {(of.Key == _form.Script ? "this scene" : RecordNames.Of(Session.Catalog, of.Key))}");
        }
        if (PointOf(mark) is { } point && Namers(point) is { Count: > 0 } named)
            parts.Add(named.Count == 1 ? "something on the map, such as a door that comes out there" : $"{named.Count} things on the map, such as doors that come out there");
        return parts.Count switch { 0 => null, 1 => parts[0], _ => $"{string.Join(", ", parts.SkipLast(1))} and {parts[^1]}" };
    }

    /// <summary>
    /// Who comes in at a mark or goes to it beside some of its users that aren't people, as a camera's are, in words: "Alaron starts at mark 39, so moving it moves Alaron too." Null for no one, and where
    /// it's someone that it's moved for.
    /// </summary>
    /// <param name="to">Where it's to go, for whether whoever starts there would have any ground, by <paramref name="hasGround"/>.</param>
    public string? People(int mark, IReadOnlyCollection<MarkUser> mine, Vector3? to = null, Func<Vector3, bool>? hasGround = null)
    {
        var people = Users[mark].Where(u => IsStood(u) && u.Use.Who is not null).ToList();
        if (people.Count == 0 || mine.Any(IsStood))
            return null;
        string Name(MarkUser user) => RecordNames.Of(Session.Catalog, user.Use.Who!.Value);
        // Where someone starts says more than that they're there again later.
        var by = people.GroupBy(u => (Who: Name(u), u.Script)).Select(g => (g.Key.Who, g.Key.Script, Starts: g.Any(u => u.Use.Use == MarkUse.Spawn))).OrderBy(p => p.Script != _form.Script).ThenBy(p => !p.Starts).ToList();
        var said = by.Select((p, i) => $"{p.Who} {(p.Starts ? "starts at" : "goes to")} {(i == 0 ? $"mark {mark - _marks}" : "it")}{(p.Script == _form.Script ? "" : $" in {RecordNames.Of(Session.Catalog, p.Script)}")}").ToList();
        var names = by.Select(p => p.Who).Distinct().ToList();
        var falls = to is { } there && hasGround?.Invoke(there) == false ? by.Where(p => p.Starts).Select(p => p.Who).Distinct().ToList() : [];
        return $"{(said.Count == 1 ? said[0] : $"{string.Join(", ", said.SkipLast(1))} and {said[^1]}")}, so moving it moves {(names.Count == 1 ? names[0] : "them")} too."
            + (falls.Count > 0 ? $" There's no ground at the new place, so {string.Join(" and ", falls)} would fall out of the world." : "");
    }

    /// <summary>The reference point that has a mark, or null for none.</summary>
    private RecordId? PointOf(int mark) => StageMarks.On(Session.Plugins, Stage).TryGetValue(mark, out var point) ? Session.Plugins.Get<ChunkRecord>(Stage).ObjectId(point) : null;

    /// <summary>The next number for a mark there: from 2001, that no mark of the chunk has and no script staged in it names, whether or not it's there.</summary>
    /// <param name="from">What the marks of those that are to use it count from, as a script's own numbers start at 1.</param>
    /// <param name="by">The scripts that are to write it, with what their marks count from. It's free on their other stages too, or it would be some other mark there with no one told.</param>
    private int FreeMark(ICollection<int> taken, int from, IReadOnlyCollection<(RecordId Script, int Marks)> by)
    {
        var there = StageMarks.On(Session.Plugins, Stage);
        var elsewhere = by.SelectMany(b => Elsewhere(b.Script, b.Marks).Select(s => (Off: s.Marks - b.Marks, Marks: StageMarks.On(Session.Plugins, s.Stage),
            Named: StageStart.On(Session.Catalog, s.Stage).SelectMany(o => StageStart.Read(Session.Plugins, o.Script) is { } script ? StageMarks.Of(script).Select(m => m.Mark + o.Marks & 0xFFFF) : []).ToHashSet()))).ToList();
        for (var mark = Math.Max(MapEdits.FirstMark, from + 1); mark <= 0xFFFF; mark++)
        {
            if (!there.ContainsKey(mark) && !Users.Contains(mark) && !taken.Contains(mark) && elsewhere.TrueForAll(e => (mark + e.Off & 0xFFFF) is var its && !e.Marks.ContainsKey(its) && !e.Named.Contains(its)))
                return mark;
        }
        throw new ModEditException("The chunk has no number left for another mark.");
    }

    /// <summary>A number for a new mark, as the script is to write it, for whoever writes one by hand: the chunk's own have the small ones.</summary>
    public int NextMark => FreeMark([], _marks, [(_form.Script, _marks)]) - _marks;

    // ---- A line's camera ---------------------------------------------------------------------------------------------------------

    private static string OpOf(JsonNode? op) => (string?)op?["op"] ?? "";

    /// <summary>What a view would do to a line's camera.</summary>
    /// <param name="film">The scene as it was played, for what's still moving as the line's come to, and <paramref name="span"/> the line in it.</param>
    public ShotPlan PlanOf(string key, StageFilm film, StageSpan span)
    {
        var card = _form.Graph.CardOf(key) ?? throw new ModEditException("There's no such line.");
        var line = IsChoice(key) ? card.Under!.Tail : _form.Graph[key]!;
        var plan = PlanOf(line);
        return plan.Way == ShotWay.Added && film.Placed.ToList().LastOrDefault(p => p.First <= span.First && p.Track == span.Track) is { Until: var until } moving && until > span.First + 1 && moving.Script == _form.Script
            && StageStart.Read(Session.Plugins, _form.Script)?.NodeAt(moving.Node) is { } before && _form.Graph[StageDirector.KeyOf(before)] is { } step ? PlanOf(step) : plan;
    }

    /// <summary>Whether a line's one of a menu's choices, which are shown with it.</summary>
    public bool IsChoice(string key) => _form.Graph.CardOf(key) is { IsChoice: true } card && card.Head.Key == key;

    private static ShotPlan PlanOf(ScriptStep line)
    {
        var ops = line.Json["setup"] as JsonArray ?? [];
        int? Last(params string[] kinds) => Enumerable.Range(0, ops.Count).Where(i => kinds.Contains(OpOf(ops[i]))).Select(i => (int?)i).LastOrDefault();
        var (place, aim) = (Last("camera.cutTo", "camera.moveTo"), Last("camera.lookAt", "camera.turnTo", "camera.follow"));
        return new ShotPlan(line.Key, Last("camera.goRound") is not null ? ShotWay.Round : place is not { } at ? ShotWay.Added : OpOf(ops[at]) == "camera.moveTo" ? ShotWay.Move : ShotWay.Cut, place, aim);
    }

    /// <summary>What one of a line's ops does with a mark, where it names one.</summary>
    private NamedMark? UseOf(string key, int? op, MarkUse use)
    {
        if (op is not { } at || (_form.Graph[key]!.Json["setup"] as JsonArray)?[at]?["mark"] is not { } mark || StageStart.Read(Session.Plugins, _form.Script)?.Nodes.FirstOrDefault(n => StageDirector.KeyOf(n) == key) is not { } node)
            return null;
        return new NamedMark(node.Index, (int)mark, use, null);
    }

    /// <summary>Who else uses the marks that a line's camera is by, where a view would move them, in words, the people first, or null for no one.</summary>
    /// <param name="eye">Where the view is from, for <see cref="People"/>.</param>
    public string? ShotOthers(ShotPlan plan, ShotAim aim, Vector3? eye = null, Func<Vector3, bool>? hasGround = null)
    {
        var said = new List<string>();
        foreach (var (at, use, to) in new[] { (plan.PlaceAt, MarkUse.Camera, eye), (aim.Who is null && plan.Way != ShotWay.Round ? plan.AimAt : null, MarkUse.Aim, aim.At) })
        {
            if (UseOf(plan.Line, at, use) is not { } named || PointOf(User(named).Mark) is null || Others(User(named).Mark, [User(named)]) is not { } others)
                continue;
            if (People(User(named).Mark, [User(named)], to, hasGround) is { } people)
                said.Add(people);
            said.Add($"Mark {named.Mark}, {(use == MarkUse.Camera ? "where its camera is" : "which it's aimed at")}, is used by {others} too.");
        }
        return said.Count == 0 ? null : string.Join(" ", said);
    }

    /// <summary>
    /// Has a line's camera be at a place, aimed at something, as one step. The line's own cut or move is what changes, and one that has none gets a cut. A mark that only it uses is moved, one that it
    /// has none for is made, and the mod's own that nothing uses any more is taken out.
    /// </summary>
    public StageDone SetCamera(ShotPlan plan, Vector3 eye, ShotAim aim, SharedMark shared)
    {
        if (WhyNot is { } why)
            throw new ModEditException(why);
        if (shared == SharedMark.Ask && ShotOthers(plan, aim) is { } others)
            throw new ModEditException(others);
        // A moving shot's side track would have the camera from it at once.
        if (ScriptEdits.CameraTracks(_form.Graph, plan.Line).Count > 0)
            return SetShot(plan, eye, aim);
        var marks = new Marks(this);
        var place = marks.Put(UseOf(plan.Line, plan.PlaceAt, MarkUse.Camera), MarkUse.Camera, eye, shared);
        int? spot = null;
        if (plan.Way != ShotWay.Round)
        {
            var was = UseOf(plan.Line, plan.AimAt, MarkUse.Aim);
            if (aim.Who is null)
                spot = marks.Put(was, MarkUse.Aim, aim.At, shared);
            else if (was is { } mark)
                marks.Leave(User(mark));
        }
        Session.Edit($"Set the camera of {_form.Says(plan.Line)}", mod =>
        {
            marks.Do(mod);
            mod.Change(_form.Script, r => Shoot(r, plan, place, spot, aim));
        });
        return marks.Done;
    }

    /// <summary>
    /// Has a line show a shot and keep to it, as one step: a cut, aimed, in place of whatever the line did with the camera. Whatever else uses its marks keeps them as they are. How long later moves take
    /// by default is theirs, and stays. A shot that moves does so on a side track of its own (<see cref="ScriptEdits.AddCameraTrack"/>), as the player can't read on while the script's own camera moves.
    /// </summary>
    /// <param name="motion">How it moves, or null for one that's still.</param>
    public StageDone SetShot(ShotPlan plan, Vector3 eye, ShotAim aim, ShotMotion? motion = null)
    {
        if (WhyNot is { } why)
            throw new ModEditException(why);
        var line = _form.Graph[plan.Line] ?? throw new ModEditException("There's no such line.");
        var ops = line.Json["setup"] as JsonArray ?? [];
        var gone = Enumerable.Range(0, ops.Count).Where(i => ops[i] is JsonObject op && ScriptEdits.IsOfShot(op)).ToList();
        var (tracks, isBeside) = (ScriptEdits.CameraTracks(_form.Graph, line.Key), _form.Graph.CardOf(line.Key)?.InTrack is not null);
        // A drift is two steps, which a line of a side track has no room for itself.
        var isOnTrack = motion is not null && (!isBeside || motion.Move == ShotMove.Drift);
        var marks = new Marks(this);
        NamedMark? Was(MarkUse use, params string[] kinds) => gone.Where(i => kinds.Contains(OpOf(ops[i]))).Select(i => UseOf(line.Key, i, use)).LastOrDefault(m => m is not null);
        var (was, looked) = (Was(MarkUse.Camera, "camera.cutTo", "camera.moveTo"), Was(MarkUse.Aim, "camera.lookAt", "camera.turnTo"));
        var place = marks.Put(was, MarkUse.Camera, motion?.Eye ?? eye, SharedMark.New);
        // What goes sideways looks past whoever it's of.
        var isDrift = motion?.Move == ShotMove.Drift;
        int? spot = isDrift || aim.Who is null ? marks.Put(looked, MarkUse.Aim, isDrift ? motion!.Aim : aim.At, SharedMark.New) : null;
        var then = isDrift ? (Place: marks.Put(null, MarkUse.Camera, motion!.ToEye, SharedMark.New), Spot: marks.Put(null, MarkUse.Aim, motion.ToAim, SharedMark.New)) : default;
        foreach (var left in UsesOfShot(line.Key))
        {
            // Of a cut and a move, or an aim at a spot, one's mark has no more use.
            if (left != was && (spot is null || left != looked))
                marks.Leave(User(left));
        }
        Session.Edit($"Set the shot of {_form.Says(line.Key)}", mod =>
        {
            marks.Do(mod);
            mod.Change(_form.Script, r =>
            {
                var had = Write(r);
                // Each step but the last waits a tick for its cuts to be done.
                if (isOnTrack)
                    ScriptEdits.AddCameraTrack(r, line.Key, _form.Names, [.. Steps().Reverse().Index().Reverse().Select(s => (new JsonArray([.. s.Item]), s.Index == 0 ? null : new JsonObject { ["op"] = "script.wait", ["ticks"] = 1 }))], had);
            });

            // What the camera does, and what it does once that's done.
            IEnumerable<JsonObject[]> Steps()
            {
                var (who, and) = spot is null ? (aim.Who?.ToString(), aim.And?.ToString()) : (null, null);
                JsonObject[] cut = [Aimed(null, "camera.cutTo", place, null, null), Aimed(null, "camera.lookAt", spot, who, and)];
                if (isDrift)
                    return [cut, [Timed(Aimed(null, "camera.moveTo", then.Place, null, null)), Timed(Aimed(null, "camera.turnTo", then.Spot, null, null))]];
                if (motion is null)
                    return [cut];
                var round = Timed(Aimed(null, "camera.goRound", spot, who, and));
                round["degrees"] = motion.Degrees;
                if (motion.Move != ShotMove.Orbit)
                {
                    var off = motion.ToEye - motion.Middle;
                    round["distance"] = MathF.Round(new Vector2(off.X, off.Z).Length(), 2);
                    round["height"] = MathF.Round(off.Y, 2);
                }
                if (motion.Degrees == 0)
                    round.Remove("degrees");
                return [[.. cut, round]];
            }

            JsonObject Timed(JsonObject op)
            {
                op["ticks"] = motion!.Ticks;
                return op;
            }

            string? Write(JsonObject r)
            {
                var had = ScriptEdits.RemoveCameraTracks(r, line.Key, keepsStops: isOnTrack);
                var path = ScriptForm.PathOf(line.Key).Field("setup");
                var now = (path.In(r) as JsonArray)?.Select(o => (JsonObject)o!.DeepClone()).ToList() ?? [];
                var (who, and) = (aim.Who?.ToString(), aim.And?.ToString());
                // The tracks' starts have gone with their nodes.
                var starts = tracks.Select(t => t.Op).ToList();
                var left = gone.Select(i => i - starts.Count(s => s < i)).ToList();
                var at = left.Count > 0 ? left[0] : now.Count;
                foreach (var i in left.AsEnumerable().Reverse())
                    now.RemoveAt(i);
                // No one can be aimed at before they've come in.
                at = Math.Max(at, now.FindLastIndex(o => OpOf(o) == "actor.spawn" && o["entity"]?.ToString() is { } entity && (entity == who || entity == and)) + 1);
                if (!isOnTrack)
                    now.InsertRange(at, Steps().SelectMany(s => s));
                FormEdits.Set(r, Script, path, now.Count == 0 ? null : new JsonArray([.. now]));
                return had;
            }
        });
        return marks.Done;
    }

    /// <summary>What a line's shot does with marks, its side track's too.</summary>
    private IReadOnlyList<NamedMark> UsesOfShot(string key) => [.. ScriptEdits.CameraTracks(_form.Graph, key).SelectMany(t => t.Nodes).Prepend(key)
        .SelectMany(n => _form.Graph[n]!.Setup.Index().Where(o => ScriptEdits.IsOfShot(o.Item)).Select(o => UseOf(n, o.Index, Ops.First(u => u.Value.Contains(OpOf(o.Item))).Key))).OfType<NamedMark>().Distinct()];

    /// <summary>Gives a line another's shot, as one step (<see cref="ScriptEdits.MoveShot"/>), and takes out the mod's own marks that only the shot it had was by. Returns the key of the line that has it.</summary>
    public string MoveShot(string from, string to, bool copies)
    {
        var marks = new Marks(this);
        if (_form.Graph[to] is not null && ScriptEdits.ShotLine(_form.Graph, to) is var line && line != ScriptEdits.ShotLine(_form.Graph, from))
        {
            foreach (var left in UsesOfShot(line))
                marks.Leave(User(left));
        }
        var at = to;
        Session.Edit($"{(copies ? "Copy" : "Move")} a shot to {_form.Says(to)}", mod =>
        {
            mod.Change(_form.Script, r => at = ScriptEdits.MoveShot(r, from, to, copies, _form.Names));
            marks.Do(mod);
        });
        return at;
    }

    /// <summary>Writes a view in a line's setup.</summary>
    private static void Shoot(JsonObject script, ShotPlan plan, int place, int? spot, ShotAim aim)
    {
        var path = ScriptForm.PathOf(plan.Line).Field("setup");
        var ops = (path.In(script) as JsonArray)?.Select(o => (JsonObject)o!.DeepClone()).ToList() ?? [];
        var (placed, aimed) = (plan.PlaceAt is { } p ? ops[p] : null, plan.AimAt is { } a ? ops[a] : null);
        var round = ops.FindLastIndex(o => OpOf(o) == "camera.goRound");
        if (placed is not null)
            ops[plan.PlaceAt!.Value] = Aimed(placed, OpOf(placed), place, null, null);
        else
            // Before what aims it or takes it round, which is from where it is.
            ops.Insert(round >= 0 ? round : plan.AimAt ?? ops.Count, Aimed(null, "camera.cutTo", place, null, null));
        if (plan.Way != ShotWay.Round)
        {
            var (who, and) = (aim.Who?.ToString(), aim.And?.ToString());
            if (aimed is null)
            {
                // As the camera moves, it turns, or it would be aimed there at once.
                var made = Aimed(null, plan.Way == ShotWay.Move ? "camera.turnTo" : "camera.lookAt", spot, who, and);
                if (plan.Way == ShotWay.Move && placed!["ticks"] is { } ticks)
                    made["ticks"] = ticks.DeepClone();
                ops.Add(made);
            }
            else
            {
                var at = ops.IndexOf(aimed);
                var now = Aimed(aimed, OpOf(aimed) == "camera.follow" ? "camera.lookAt" : OpOf(aimed), spot, who, and);
                ops[at] = now;
                // No one can be aimed at before they've come in.
                var comes = ops.FindLastIndex(o => OpOf(o) == "actor.spawn" && o["entity"]?.ToString() is { } entity && (entity == who || entity == and));
                if (comes > at)
                {
                    ops.RemoveAt(at);
                    ops.Insert(comes, now);
                }
            }
        }
        FormEdits.Set(script, Script, path, new JsonArray([.. ops]));
    }

    /// <summary>A camera op with what it's to go by in place of what it went by, and all else that it says.</summary>
    private static JsonObject Aimed(JsonObject? was, string kind, int? mark, string? who, string? and)
    {
        var op = new JsonObject { ["op"] = kind };
        if (mark is { } number)
            op["mark"] = number;
        if (who is not null)
            op["entity"] = who;
        if (and is not null)
            op["and"] = and;
        foreach (var (name, value) in was ?? [])
        {
            if (name is not ("op" or "mark" or "entity" or "and"))
                op[name] = value?.DeepClone();
        }
        return op;
    }

    // ---- A mark ------------------------------------------------------------------------------------------------------------------

    /// <summary>Moves a mark, or gives those that are to have it elsewhere one of their own, as one step.</summary>
    /// <param name="mark">Its number on the stage.</param>
    /// <param name="mine">What it's moved for: what the line does with it, or what put someone there.</param>
    /// <param name="what">What the step is called.</param>
    public StageDone MoveMark(int mark, Vector3 to, IReadOnlyCollection<MarkUser> mine, SharedMark shared, string what)
    {
        if (WhyNot is { } why)
            throw new ModEditException(why);
        if (PointOf(mark) is null)
            throw new ModEditException("The mark isn't there any more.");
        var others = Others(mark, mine);
        if (shared == SharedMark.Ask && others is not null)
            throw new ModEditException($"Mark {(mine.Count > 0 ? mine.First().Use.Mark : mark - _marks)} is used by {others} too.");
        if (shared == SharedMark.New && mine.Count == 0)
            throw new ModEditException("The line has no use for the mark, so it can't have one of its own for it.");
        foreach (var script in mine.Select(m => m.Script).Distinct().Where(s => s != _form.Script))
        {
            if (shared == SharedMark.New && new RecordForm(Session, script).WhyNot is { } not)
                throw new ModEditException(not);
        }
        Inside(shared == SharedMark.New && others is not null ? mine : Users[mark], to);
        var marks = new Marks(this, [.. mine.Select(m => (m.Script, m.Marks)).Distinct()]);
        var now = others is null || shared == SharedMark.Move ? marks.Move(mark, to) : marks.Make(to, mine.Max(m => m.Marks));
        Session.Edit(what, mod =>
        {
            marks.Do(mod);
            if (now == mark)
                return;
            foreach (var script in mine.GroupBy(m => (m.Script, m.Marks)))
                mod.Change(script.Key.Script, r => Renumber(r, script.Key.Script, [.. script.Select(m => m.Use)], now - script.Key.Marks));
        });
        return marks.Done;
    }

    /// <summary>Makes a mark that the script names and its stage hasn't.</summary>
    /// <param name="mark">Its number as the script writes it.</param>
    public StageDone MakeMark(int mark, Vector3 at)
    {
        if (WhyNot is { } why)
            throw new ModEditException(why);
        var number = mark + _marks & 0xFFFF;
        if (PointOf(number) is not null)
            throw new ModEditException($"There's a mark {mark} there already.");
        Inside(Users[number], at);
        var marks = new Marks(this);
        marks.Make(at, number, isGiven: true);
        Session.Edit($"Make mark {mark} of {RecordNames.Of(Session.Catalog, _form.Script)}", marks.Do);
        return marks.Done;
    }

    private static readonly Dictionary<MarkUse, string[]> Ops = new()
    {
        [MarkUse.Camera] = ["camera.cutTo", "camera.moveTo"], [MarkUse.Aim] = ["camera.lookAt", "camera.turnTo"], [MarkUse.Middle] = ["camera.goRound"],
        [MarkUse.Spawn] = ["actor.spawn"], [MarkUse.Walk] = ["actor.walkTo", "actor.runTo"], [MarkUse.Face] = ["actor.face"], [MarkUse.Look] = ["actor.look"],
    };

    /// <summary>Has some uses of a mark name another.</summary>
    private void Renumber(JsonObject script, RecordId id, IReadOnlyCollection<NamedMark> uses, int mark)
    {
        var record = StageStart.Read(Session.Plugins, id)!;
        foreach (var use in uses)
        {
            if (record.NodeAt(use.Node) is not { } node || ScriptForm.PathOf(StageDirector.KeyOf(node)).In(script) is not JsonObject json)
                continue;
            foreach (var op in (json["setup"] as JsonArray ?? []).Append(json["effect"]).OfType<JsonObject>())
            {
                if (Ops[use.Use].Contains(OpOf(op)) && op["mark"]?.ToString() == use.Mark.ToString(CultureInfo.InvariantCulture) && op["entity"]?.ToString() == use.Who?.ToString())
                    op["mark"] = mark;
            }
        }
    }

    /// <summary>The marks that a step makes, moves and takes out.</summary>
    /// <param name="by">The scripts that write the new ones, with what their marks count from, or null for the one that's looked at.</param>
    private sealed class Marks(StageEdits on, IReadOnlyCollection<(RecordId Script, int Marks)>? by = null)
    {
        private readonly IReadOnlyCollection<(RecordId Script, int Marks)> _by = by ?? [(on._form.Script, on._marks)];
        private readonly List<(int Mark, Vector3 At)> _made = [];
        private readonly List<(int Mark, RecordId Point, Vector3 At)> _moved = [];
        private readonly List<RecordId> _gone = [];

        /// <summary>Has a line's camera go by a mark at a place, and returns its number as the line writes it.</summary>
        public int Put(NamedMark? was, MarkUse use, Vector3 at, SharedMark shared)
        {
            if (was is { } named)
            {
                var user = on.User(named with { Use = use });
                var isThere = on.PointOf(user.Mark) is not null;
                if (!isThere)
                    Make(at, user.Mark, isGiven: true);
                else if (shared == SharedMark.Move || on.Others(user.Mark, [user]) is null)
                    Move(user.Mark, at);
                else
                    return Make(at, on._marks) - on._marks;
                return named.Mark;
            }
            return Make(at, on._marks) - on._marks;
        }

        public int Move(int mark, Vector3 at)
        {
            _moved.Add((mark, on.PointOf(mark)!.Value, at));
            return mark;
        }

        /// <param name="number">The number it's to have, if it's given, or the least that it may.</param>
        public int Make(Vector3 at, int number, bool isGiven = false)
        {
            if (!isGiven)
                number = on.FreeMark([.. _made.Select(m => m.Mark)], number, _by);
            _made.Add((number, at));
            return number;
        }

        /// <summary>A line has no more use for a mark: one of the mod's own that nothing else has any for goes.</summary>
        public void Leave(MarkUser user)
        {
            if (on.PointOf(user.Mark) is { } point && MapEdits.IsOwn(on.Session.Mod?.Id, point) && on.Others(user.Mark, [user]) is null)
                _gone.Add(point);
        }

        public void Do(ModProject mod)
        {
            var origin = on.Origin;
            MapEdits.SetMarks(mod, on.Stage, [.. _made.Select(m => (m.Mark, m.At - origin))], [.. _moved.Select(m => (m.Point, m.At - origin))], _gone);
        }

        public StageDone Done => new([.. _made.Select(m => m.Mark - on._marks)], [.. _moved.Select(m => m.Mark - on._marks)])
        {
            Without = _made.Count == 0 ? [] : [.. _by.SelectMany(b => on.Elsewhere(b.Script, b.Marks).Where(s => s.Stage != on.Stage && _made.Any(m => !StageMarks.On(on.Session.Plugins, s.Stage).ContainsKey(m.Mark - b.Marks + s.Marks & 0xFFFF)))
                .Select(s => s.Stage)).Distinct()],
        };
    }
}

/// <summary>What's moved as someone's moved: the mark that they're at, or on their way to.</summary>
/// <param name="Mark">Its number on the stage.</param>
/// <param name="Mine">What sent them there, and what in the same line turns to it, or has the camera look at it, as that's meant for them.</param>
public sealed record StageMove(int Mark, IReadOnlyList<MarkUser> Mine)
{
    /// <summary>What put an actor of a film where they are in a frame. Null for someone who isn't there, or by no mark.</summary>
    public static StageMove? Of(PluginSet plugins, StageFilm film, int frame, int actor)
    {
        if (actor < 0 || actor >= film.Frames[frame].Bodies.Length || film.SentTo(actor, frame) is not { } sent)
            return null;
        var cast = film.CastAt(sent.Script, sent.Node);
        var uses = StageStart.Read(plugins, sent.Script)?.NodeAt(sent.Node) is { } node ? StageMarks.Of(node).Select(m => new MarkUser(sent.Script, sent.Marks, m)).Where(u => u.Mark == sent.Mark) : [];
        return new StageMove(sent.Mark, [.. uses.Where(u => u.Use.Use is MarkUse.Face or MarkUse.Aim || u.Use.Use == (sent.ComesIn ? MarkUse.Spawn : MarkUse.Walk) && u.Use.Who is { } who
            && (cast is null ? who : cast.At(who)) == film.Actors[actor].Entity)]);
    }
}
