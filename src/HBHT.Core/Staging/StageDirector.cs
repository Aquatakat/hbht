using System.Text.Json.Nodes;
using HBHT.Core.Rng;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;

namespace HBHT.Core.Staging;

/// <summary>What there's to see of a line.</summary>
/// <param name="Film">The film it's in, or null for none.</param>
/// <param name="IsWorking">Whether it's still being worked out. What's shown meanwhile is from before what was changed.</param>
/// <param name="Why">Why there's nothing to show, once that's known.</param>
public sealed record StageLook(StageFilm? Film, StageSpan Span, bool IsWorking, string? Why)
{
    public StageFrame? Frame => Film is { } film && Span.Moment < film.Frames.Count ? film.Frames[Span.Moment] : null;
}

/// <summary>
/// Has a cut-scene played and filmed for whoever looks at its lines (docs/systems/editor.md#a-cut-scene-on-its-stage), on a thread of its own: once through as the game would have it, and again by
/// another way for a line that this doesn't come to. What's been filmed is kept, so that going to another line of it is only looking it up, and after an edit the lines that come before what
/// was changed are as they were. All but the filming is for one thread.
/// </summary>
public sealed class StageDirector : IDisposable
{
    // As many ways as are kept.
    private const int MostFilms = 6;

    // How often a way is looked for again, by what the game turned out to say on the last.
    private const int Tries = 4;

    private readonly object _gate = new();
    private Work? _work;
    private Work? _was;

    /// <summary>There's more to see, or it's known that there's nothing. On any thread.</summary>
    public event Action? Changed;

    /// <summary>What's filmed over one state of the game and the plugins, on one stage.</summary>
    /// <param name="like">The way that was shown last before an edit, which is gone again where it still leads there.</param>
    private sealed class Work(StageGiven given, StageStart start, string game, StageRoute like)
    {
        public StageRoute Like => like;
        public StageGiven Given => given;
        public StageStart Start => start;
        public string Game => game;
        /// <summary>The latest shown last.</summary>
        public List<StageFilm> Films { get; } = [];
        public Dictionary<(RecordId, int), string> Nowhere { get; } = [];
        public Dictionary<(RecordId, int), int> Said { get; } = [];
        public CancellationTokenSource Cancel { get; } = new();
        public Task? Running { get; set; }
        public (RecordId Script, int Node)? Wanted { get; set; }
        public string? Broken { get; set; }
    }

    public StageStart? Start => _work?.Start;

    /// <summary>The stage to draw what's filmed on. It's the same one for as long as it looks the same. Null till there's one.</summary>
    public StageScene? Scene { get; private set; }

    /// <summary>What's been filmed so far of what's there now.</summary>
    public IReadOnlyList<StageFilm> Films
    {
        get
        {
            lock (_gate)
                return _work is { } work ? [.. work.Films] : [];
        }
    }

    public StageGiven? Given => _work?.Given;

    /// <summary>
    /// Films what's there now. Where nothing the scene goes by has changed, what's been filmed stays.
    /// </summary>
    /// <param name="start">What starts it, or null for a script with no stage.</param>
    public void Follow(StageGiven given, StageStart? start)
    {
        var game = SaveFile.Serialize(given.Game);
        lock (_gate)
        {
            if (start is not null && _work is { } now && now.Start == start && now.Game == game && Same(now.Given.Checks, given.Checks) && Same(now, given.Plugins))
                return;
            _work?.Cancel.Cancel();
            if (_work is { Films.Count: > 0 } && _work.Start.Script == start?.Script)
                _was = _work;
            _work = start is null ? null : new Work(given, start, game, _was?.Films[^1].Route ?? StageRoute.Natural);
            if (_work is null || _was?.Start.Stage != _work.Start.Stage)
                _was = null;
            if (_work is null)
                Scene = null;
            else if (Scene?.Start.Stage != _work.Start.Stage)
                Scene = null;
        }
    }

    private static bool Same(IReadOnlyDictionary<RecordId, int> was, IReadOnlyDictionary<RecordId, int> now) => was.Count == now.Count && was.All(c => now.TryGetValue(c.Key, out var value) && value == c.Value);

    /// <summary>Whether everything that a scene was filmed by is as it was. A record that an edit left alone is the same object.</summary>
    private static bool Same(Work work, PluginSet plugins) => ReferenceEquals(work.Given.Plugins, plugins)
        || work.Films.Count > 0 && work.Films.TrueForAll(f => HasSameStage(f, work.Given.Plugins, plugins))
        && Scripts(work.Given.Plugins, work.Start.Script).All(s => ReferenceEquals(StageStart.Read(work.Given.Plugins, s), StageStart.Read(plugins, s)));

    /// <summary>Whether a film's chunks are as they were, and everyone in it.</summary>
    private static bool HasSameStage(StageFilm film, PluginSet was, PluginSet now)
    {
        var (set, chunk) = (film.Stage.Set, film.Stage.Chunk);
        for (var row = chunk.Row - 1; row <= chunk.Row + 1; row++)
        {
            for (var column = chunk.Column - 1; column <= chunk.Column + 1; column++)
            {
                if (!ReferenceEquals(was.ChunkAt(set.Id, row, column), now.ChunkAt(set.Id, row, column)))
                    return false;
            }
        }
        return film.Actors.ToList().Select(a => a.Entity).Distinct().All(a => ReferenceEquals(was.TryGet<EntityRecord>(a), now.TryGet<EntityRecord>(a)) && ReferenceEquals(ActorOf(was, a), ActorOf(now, a)));

        static ActorRecord? ActorOf(PluginSet plugins, RecordId entity) => plugins.TryGet<EntityRecord>(entity)?.Body is { } body ? plugins.TryGet<ActorRecord>(body.Actor) : null;
    }

    /// <summary>A script and all that it can run.</summary>
    private static List<RecordId> Scripts(PluginSet plugins, RecordId root)
    {
        var all = new List<RecordId> { root };
        for (var i = 0; i < all.Count; i++)
        {
            foreach (var op in StageStart.Read(plugins, all[i])?.Nodes.SelectMany(n => n.Ops) ?? [])
            {
                if (op switch { ScriptOp.ScriptCall c => c.Script, ScriptOp.TrackStart t => t.Script, ScriptOp.ScriptFarewell f => f.Otherwise, _ => null } is { } other && !all.Contains(other))
                    all.Add(other);
            }
        }
        return all;
    }

    /// <summary>What's to be seen of a node, by its key. What isn't filmed yet is begun, and <see cref="Changed"/> says when there's more.</summary>
    public StageLook Look(RecordId script, string key)
    {
        lock (_gate)
        {
            if (_work is not { } work)
                return new StageLook(null, default, false, "Nothing starts it on a stage.");
            if (work.Broken is { } broken)
                return new StageLook(null, default, false, broken);
            if (NodeOf(work.Given.Plugins, script, key) is not { } node)
                return new StageLook(null, default, false, "The game can't read it as it is.");
            // The way that was shown last, if it's on that, and else the one that was shown before.
            for (var i = work.Films.Count - 1; i >= 0; i--)
            {
                if (work.Films[i] is not { } film || film.Find(script, node) is not { } span || !span.IsWhole)
                    continue;
                work.Films.RemoveAt(i);
                work.Films.Add(film);
                return new StageLook(film, span, false, null);
            }
            if (work.Nowhere.TryGetValue((script, node), out var why))
                return new StageLook(null, default, false, why);
            work.Wanted = (script, node);
            work.Running ??= Task.Run(() => Film(work));
            return Before(script, key) ?? new StageLook(null, default, true, null);
        }
    }

    /// <summary>A node as it was before what was changed.</summary>
    private StageLook? Before(RecordId script, string key)
    {
        if (_was is not { } was || NodeOf(was.Given.Plugins, script, key) is not { } node)
            return null;
        foreach (var film in Enumerable.Reverse(was.Films))
        {
            if (film.Find(script, node) is { IsWhole: true } span)
                return new StageLook(film, span, !IsAsItWas(was, film, span), null);
        }
        return null;
    }

    /// <summary>Whether nothing that was changed comes before the end of a line in a film: the game's the same, and the stage, and each node come to so far.</summary>
    private bool IsAsItWas(Work was, StageFilm film, StageSpan span)
    {
        var (before, now) = (was.Given.Plugins, _work!.Given.Plugins);
        if (was.Game != _work.Game || !Same(was.Given.Checks, _work.Given.Checks) || was.Start != _work.Start || !HasSameStage(film, before, now))
            return false;
        for (var i = 0; i < film.Events.Count && film.Events[i].First <= span.Last; i++)
        {
            var e = film.Events[i];
            if (e.Kind is StageEventKind.Read or StageEventKind.Ended)
                continue;
            if (!JsonNode.DeepEquals(NodeJson(before, e.Script, e.Node), NodeJson(now, e.Script, e.Node)))
                return false;
        }
        return true;
    }

    private static JsonNode? NodeJson(PluginSet plugins, RecordId script, int node) =>
        StageStart.Read(plugins, script)?.NodeAt(node) is { } there ? (plugins.GetJson(script)?["nodes"] as JsonArray)?.FirstOrDefault(n => n?["index"]?.ToString() == KeyOf(there)) : null;

    /// <summary>What a node's called: its name, or its number.</summary>
    public static string KeyOf(ScriptNode node) => PositionalLists.NameOf(node) ?? node.Index.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public static int? NodeOf(PluginSet plugins, RecordId script, string key) => StageStart.Read(plugins, script)?.Nodes.FirstOrDefault(n => KeyOf(n) == key)?.Index;

    /// <summary>The same scene again as far as a frame of a film, to be played on from there by whoever presses. It takes a moment, so it's for another thread.</summary>
    public static StageRun Again(StageGiven given, StageFilm film, int frame, Particles.ParticleHead? particles = null)
    {
        var run = new StageRun(given, film.Start, film.Route, particles);
        while (run.Film.Frames.Count <= frame && run.Step())
        {
        }
        run.IsPlayed = true;
        return run;
    }

    // ---- Filming, on another thread --------------------------------------------------------------------------------------------

    private void Film(Work work)
    {
        try
        {
            var ending = work.Cancel.Token;
            var stage = Task.Run(() => Set(work), CancellationToken.None);
            if (work.Like.Equals(StageRoute.Natural))
                Play(work, StageRoute.Natural, ending);
            while (!ending.IsCancellationRequested)
            {
                (RecordId Script, int Node) wanted;
                if (!stage.IsCompleted)
                    stage.GetAwaiter().GetResult();
                lock (_gate)
                {
                    if (work.Wanted is not { } next || work.Nowhere.ContainsKey(next) || work.Films.Exists(f => f.Find(next.Script, next.Node) is { IsWhole: true }))
                    {
                        work.Running = null;
                        break;
                    }
                    wanted = next;
                }
                if (!Lead(work, wanted.Script, wanted.Node, ending))
                {
                    lock (_gate)
                        work.Nowhere[wanted] = "Nothing that the script does leads here.";
                }
                Changed?.Invoke();
            }
        }
        // A scene that's half made can be wrong in ways that the game would refuse before it began.
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            lock (_gate)
                (work.Broken, work.Running) = ($"It can't be played as it is: {e.Message}", null);
        }
        if (!work.Cancel.IsCancellationRequested)
            Changed?.Invoke();
    }

    /// <summary>Sets the stage that it's drawn on, unless the one there is looks the same.</summary>
    private void Set(Work work)
    {
        var scene = new StageScene(work.Given, work.Start);
        lock (_gate)
        {
            if (_work != work || Scene is { } there && there.IsLike(scene))
                return;
            Scene = scene;
        }
        Changed?.Invoke();
    }

    /// <summary>Films a way to its end, telling of it as the line that's wanted is done.</summary>
    private StageRun Play(Work work, StageRoute route, CancellationToken ending, bool isShown = true)
    {
        var run = new StageRun(work.Given, work.Start, route);
        if (isShown)
            Keep(work, run.Film);
        (RecordId, int)? told = null;
        while (!ending.IsCancellationRequested && run.Step())
        {
            if (!isShown || run.Film.Frames.Count % 64 != 0 || work.Wanted is not { } wanted || told == wanted || run.Film.Find(wanted.Script, wanted.Node) is not { IsWhole: true })
                continue;
            told = wanted;
            Changed?.Invoke();
        }
        foreach (var (node, said) in run.Said)
            work.Said[node] = said;
        return run;
    }

    private void Keep(Work work, StageFilm film)
    {
        lock (_gate)
        {
            work.Films.Add(film);
            if (work.Films.Count > MostFilms)
                work.Films.RemoveAt(0);
        }
    }

    /// <summary>Finds a way to a node that supposes as little as any, and films it. False where there's none.</summary>
    private bool Lead(Work work, RecordId script, int node, CancellationToken ending)
    {
        var game = GameState.Load(work.Given.Plugins, work.Given.Game);
        var ops = new ScriptOps(game.Flags, game, new Lcg(1));
        int Says(RecordId of, int at, ScriptOp? asks) => work.Said.TryGetValue((of, at), out var said) ? said
            : asks is ScriptOp.CheckSkill skill && work.Given.Checks.TryGetValue(skill.Skill, out var isFixed) ? isFixed
            : asks is ScriptOp.Check check and not ScriptOp.Lua ? ops.Condition(check) : 0;
        StageFilm? best = null;
        StageRoute like;
        lock (_gate)
            like = work.Films.LastOrDefault()?.Route ?? work.Like;
        var tried = new List<StageRoute>();
        for (var i = 0; i < Tries && !ending.IsCancellationRequested; i++)
        {
            // What the game says on the way isn't always what it says before it, as what the script does changes that: the next try goes by what it said on the last.
            if (new StageRoutes(game, work.Start, Says) { Like = like }.Find(script, node) is not { } route || tried.Contains(route))
                break;
            tried.Add(route);
            var film = Play(work, route, ending, isShown: false).Film;
            if (film.Find(script, node) is null)
                continue;
            if (best is null || film.Supposed.Count < best.Supposed.Count)
                best = film;
            if (best.Supposed.Count == 0)
                break;
        }
        if (best is not null)
            Keep(work, best);
        return best is not null || ending.IsCancellationRequested;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _work?.Cancel.Cancel();
            (_work, _was) = (null, null);
        }
    }
}
