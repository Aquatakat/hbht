using System.Globalization;
using System.Numerics;
using HBHT.Core;
using HBHT.Core.Movement;
using HBHT.Core.Staging;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Cli.Mod;

// Changing a cut-scene on its stage, by what the editor's page does it by (StageEdits).
internal sealed partial class ModTool
{
    /// <summary>A cut-scene's line, played to on its stage.</summary>
    private sealed record StagedLine(StageDirector Director, ScriptRecord Script, int Node, StageStart Start, StageFilm Film, StageSpan Span) : IDisposable
    {
        public Vector3 Origin => Film.Stage.Origin;

        public void Dispose() => Director.Dispose();
    }

    /// <param name="on">The chunk to have it staged in, where it's staged in several, or null for the first.</param>
    private (ScriptRecord Script, StageStart Start) StagedOf(RecordId script, RecordId? on = null)
    {
        var record = Plugins.TryGet<ScriptRecord>(script) ?? throw new ModEditException($"{script} isn't a script, and only a cut-scene's has lines on a stage.");
        // One that a cut-scene runs is on the cut-scene's stage, whatever kind it is.
        var starts = StageStart.Of(Catalog, script);
        var start = starts.FirstOrDefault(s => s.Stage == on) ?? starts.FirstOrDefault();
        if (start is null && record.Mode != ScriptMode.Cutscene)
            throw new ModEditException($"{script} isn't a cut-scene, and none runs it, so it has no stage.");
        return (record, start ?? StageStart.Guess(Plugins, record, Session.Touched.Where(t => t.Type == RecordTypes.Chunk))
            ?? throw new ModEditException($"Nothing starts {script} on a stage yet: a script object on the map does, or someone there whose script it is."));
    }

    private StagedLine LineOf(RecordId script, string key, RecordId? on = null)
    {
        var (record, start) = StagedOf(script, on);
        if (StageDirector.NodeOf(Plugins, script, key) is not { } node)
            throw new ModEditException($"{script} has no line {key}. show says what it has.");
        var director = new StageDirector();
        using var more = new AutoResetEvent(false);
        void Tell() => more.Set();
        director.Changed += Tell;
        director.Follow(new StageGiven(Plugins, GameState.NewGame(Plugins).Save() with { Plugins = [] }, new Dictionary<RecordId, int>(), Settings.Load(DataPaths.Settings).Movement), start);
        StageLook look;
        while ((look = director.Look(script, key)).IsWorking)
            more.WaitOne(1000);
        director.Changed -= Tell;
        if (look is { Film: { } film, Span: var span })
            return new StagedLine(director, record, node, start, film, span);
        director.Dispose();
        throw new ModEditException(look.Why ?? "The line can't be come to.");
    }

    private static SharedMark SharedOf(ModArgs args) => args.Get("shared") switch
    {
        null => SharedMark.Ask,
        "all" => SharedMark.Move,
        "new" => SharedMark.New,
        var other => throw new ModEditException($"--shared is all or new, not {other}."),
    };

    /// <summary>Does what may be refused as others use a mark, with what to say then.</summary>
    private static StageDone Sharing(SharedMark shared, string? others, Func<StageDone> does) =>
        shared == SharedMark.Ask && others is not null ? throw new ModEditException($"{others} --shared all moves it for all of them, and --shared new gives this line one of its own.") : does();

    /// <summary>A place on a stage, by the chunk's own coordinates or as every other place is given.</summary>
    private Spot PlaceOn(MapSetRecord set, ChunkRecord chunk, string text, ModArgs args) => PlaceOf(IsNumbers(text) ? $"{chunk.Id} {text}" : text, args) is var spot && spot.Set.Id == set.Id ? spot
        : throw new ModEditException($"It's staged in {set.Label} {chunk.Name}, and that's in {spot.Set.Label}.");

    /// <summary>The chunk that a place names, or null for one that leaves it to the stage.</summary>
    private RecordId? ChunkIn(string text, ModArgs args) => !IsNumbers(text) && PlaceOf(text, args) is var spot && Ground(spot.Set).ChunkAt(spot.At) is var (chunk, _) ? chunk.Id : null;

    /// <summary>Says which other stages of the scene haven't a mark that was made.</summary>
    private void SayWithout(RecordId script, StageDone done)
    {
        if (done.SaysWithout(Plugins) is { } says)
            Say($"{says}: mark {script} {done.Made[0]} \"{ChunkPlace.Of(Plugins, done.Without[0])?.Chunk.Name} 17,77\" makes one there.", matters: true);
    }

    private void Shot(ModArgs args)
    {
        Opened();
        var (script, key) = (There(args.Need("a cut-scene's script")), args.Need("which line: its node's index, as show has it"));
        var (from, at, shared) = (args.Get("from") ?? throw new ModEditException("It needs --from, where the camera is, such as 17,-18.6,72.4."), args.Get("at") ?? throw new ModEditException("It needs --at, whom or what it's aimed at."), SharedOf(args));
        using var line = LineOf(script, key, ChunkIn(from, args));
        var stage = line.Film.Stage;
        var eye = PlaceOn(stage.Set, stage.Chunk, from, args);
        if (!eye.HasHeight)
            throw new ModEditException("A camera's place needs its height too, as in 17,-18.6,72.4. ground says how high the ground is.");
        var edits = new StageEdits(Session, script, line.Start.Stage, line.Span.Marks);
        var plan = edits.PlanOf(key, line.Film, line.Span);
        ShotAim aim;
        string? stirs = null;
        if (at.Split(',') is { Length: 1 or 2 } named && named.All(n => RecordId.TryParse(n, out var id) && id.Type is RecordTypes.Entity or RecordTypes.Who))
        {
            var who = named.Select(Id).ToList();
            var cast = line.Film.CastAt(script, line.Node);
            var there = line.Film.Actors.ToList().Take(line.Film.Frames[line.Span.First].Bodies.Length).Select(a => a.Entity).ToHashSet();
            foreach (var one in who.Where(w => cast?.At(w) is not { } entity || !there.Contains(entity)))
                throw new ModEditException($"{NameOf(one)} isn't there as the line begins, which is when the camera looks for them.");
            var targets = StageShot.Targets(line.Film, line.Span, line.Script, line.Node);
            if (who.FirstOrDefault(w => !targets.Any(t => t.Entity == cast!.At(w))) is { Type: not null } moves)
                stirs = $"{NameOf(moves)} goes elsewhere in the line, and the camera is aimed where they were as it began.";
            aim = new ShotAim(default, who[0], who.Count > 1 ? who[1] : null, cast!.At(who[0]));
        }
        else
        {
            var spot = PlaceOn(stage.Set, stage.Chunk, at, args);
            aim = ShotAim.Spot((spot.HasHeight ? spot : OnGround(spot)).At);
        }
        var done = Sharing(shared, edits.ShotOthers(plan, aim), () => edits.SetCamera(plan, eye.At, aim, shared));
        Did();
        Say($"The camera {plan.Way switch { ShotWay.Move => "goes", ShotWay.Round => "goes round from", _ => "is" }} there{(done.Words.Length > 0 ? $", by {done.Words}" : "")}.", matters: true);
        if (plan.Line != key)
            Say($"It's line {plan.Line} that says so, as {(edits.IsChoice(key) ? "that's what's shown while the choices are" : "its move was still going when this one was come to")}.", matters: true);
        SayWithout(script, done);
        if (stirs is not null)
            Say(stirs, matters: true);
    }

    private void Mark(ModArgs args)
    {
        Opened();
        var script = There(args.Need("a cut-scene's script"));
        var what = args.Need("a mark's number, or whoever stands at the --line");
        var (key, shared) = (args.Get("line"), SharedOf(args));
        var where = args.Need("where in the chunk it's staged in, such as 17,77");
        var (record, start) = StagedOf(script, ChunkIn(where, args));
        var place = ChunkPlace.Of(Plugins, start.Stage)!;
        var to = OnGround(PlaceOn(place.Set, place.Chunk, where, args)).At;
        StageDone done;
        if (int.TryParse(what, NumberStyles.None, CultureInfo.InvariantCulture, out var mark))
        {
            var marks = start.Start.Marks;
            // One that others run counts from what they do.
            if (start.Script != script)
            {
                using var line = LineOf(script, key ?? ScriptGraph.Start, start.Stage);
                marks = line.Span.Marks;
            }
            var edits = new StageEdits(Session, script, start.Stage, marks);
            if (!StageMarks.On(Plugins, start.Stage).ContainsKey(mark + marks & 0xFFFF))
            {
                done = edits.MakeMark(mark, to);
            }
            else
            {
                if (key is not null && StageDirector.NodeOf(Plugins, script, key) is null)
                    throw new ModEditException($"{script} has no line {key}. show says what it has.");
                var node = key is null ? null : StageDirector.NodeOf(Plugins, script, key);
                var uses = StageMarks.Of(record).Where(m => m.Mark == mark).ToList();
                // By its number alone it's the mark that's meant, for whichever line has it, unless there are several.
                List<MarkUser> mine = [.. uses.Where(m => node is null ? uses.Select(u => u.Node).Distinct().Count() == 1 : m.Node == node).Select(edits.User)];
                var number = mark + marks & 0xFFFF;
                done = Sharing(shared, edits.Others(number, mine) is { } others ? $"{(edits.People(number, mine) is { } people ? $"{people} " : "")}Mark {mark} is used by {others}{(mine.Count > 0 ? " too" : "")}." : null, () => edits.MoveMark(number, to, mine, shared, $"Move mark {mark} of {NameOf(script)}"));
            }
        }
        else
        {
            var who = There(what);
            using var line = LineOf(script, key ?? throw new ModEditException("Whoever it is stands somewhere at a line: say which, --line."), start.Stage);
            var entity = line.Film.CastAt(script, line.Node)?.At(who);
            List<StageActor> actors = [.. line.Film.Actors.ToList()];
            var actor = actors.FindLastIndex(a => a.Entity == entity);
            var move = StageMove.Of(Plugins, line.Film, line.Span.Moment, actor) ?? throw new ModEditException($"{NameOf(who)} isn't there at that line.");
            var edits = new StageEdits(Session, script, start.Stage, line.Span.Marks);
            done = Sharing(shared, edits.Others(move.Mark, move.Mine) is { } others ? $"{NameOf(who)} is there by mark {move.Mark - line.Span.Marks}, which is used by {others} too." : null,
                () => edits.MoveMark(move.Mark, to, move.Mine, shared, $"Move {NameOf(who)} in {NameOf(script)}"));
        }
        Did();
        if (done.Words.Length > 0)
            Say($"It has {done.Words}.", matters: true);
        SayWithout(script, done);
    }
}
