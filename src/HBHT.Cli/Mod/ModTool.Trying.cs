using System.Globalization;
using System.Numerics;
using HBHT.Core;
using HBHT.Core.Characters;
using HBHT.Core.Events;
using HBHT.Core.Lua;
using HBHT.Core.Menus;
using HBHT.Core.Playtest;
using HBHT.Core.Scripts;
using HBHT.Core.Staging;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;

namespace HBHT.Cli.Mod;

// Playing a conversation as text, starting the game, and having the editor draw a picture.
internal sealed partial class ModTool
{
    // ---- Talking ---------------------------------------------------------------------------------------------------------

    private void Talk(ModArgs args)
    {
        var id = There(args.Need("a script, or someone who has one"));
        var (script, talker) = ScriptOf(id);
        var record = Plugins.TryGet<ScriptRecord>(script) ?? throw new ModEditException($"{script} can't be read: mod check says why.");
        // A mod's node in someone else's script goes by its name, not by the number it's given for the game.
        string At(ScriptLine line)
        {
            var node = (line.Called is { } other ? Plugins.TryGet<ScriptRecord>(other) : record)?.NodeAt(line.Node);
            var name = (node is null ? null : PositionalLists.NameOf(node)) ?? line.Node.ToString(CultureInfo.InvariantCulture);
            return line.Called is { } called ? $"{called} {name}" : name;
        }
        var game = GameFor(args);
        var choices = new Queue<string>(args.Many("choose"));
        var keep = args.Get("keep");

        var before = GameMoment.Of(game);
        if (talker is { Visible: { } gate } && !game.Flags.Holds(gate))
            _out.WriteLine($"(In this game they aren't there to talk to: they are while {gate.Flag} ({NameOf(gate.Flag)}) {(gate.Inverted ? "isn't" : "is")} set.)");
        var host = new Quiet();
        // One that others run is played as they'd run it: about whom it's said, or whom one of them runs it about.
        var isCalled = ScriptForm.CallersOf(Catalog, script).Count > 0;
        var about = args.Get("about") is { } named ? There(named) : isCalled ? ScriptForm.AboutOf(Catalog, script) : null;
        var runner = game.RunScript(record, host, new ScriptStart(talker?.Marks ?? 0, talker?.Id, about, isCalled));
        runner.Start();
        ScriptLine? last = null;
        string? waits = null;
        for (var moves = 0; runner.Status != ScriptStatus.Ended; moves++)
        {
            if (moves > 5000)
                throw new ModEditException("It goes round and round: it was stopped after 5,000 lines.");
            if (runner.Status == ScriptStatus.Waiting)
            {
                runner.FinishWait();
                continue;
            }
            // Side tracks get on by a step for each thing the player does, as there's no stage to say how long theirs take.
            runner.PassBeside();
            if (runner.Page is not { } page)
                break;
            if (page.Line != last && page.Line.Text.Length > 0)
                _out.WriteLine($"[{At(page.Line)}] {Speaker(page.Line)}{page.Line.Text}");
            last = page.Line;
            if (page.Choices.Count == 0 || runner.Wait == ScriptWait.Player)
            {
                runner.Continue();
                continue;
            }
            foreach (var (choice, i) in page.Choices.Select((c, i) => (c, i)))
                _out.WriteLine($"    {i + 1}. [{At(choice)}] {choice.Text}");
            if (!choices.TryDequeue(out var chosen))
            {
                waits = $"It waits for a choice: --choose {string.Join(',', args.Many("choose").Append("<number>"))} goes on.";
                break;
            }
            if (!int.TryParse(chosen, NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n < 1 || n > page.Choices.Count)
                throw new ModEditException($"There's no choice {chosen} there: it's 1 to {page.Choices.Count}.");
            _out.WriteLine($"> {n}");
            runner.Choose(n - 1);
        }
        _out.WriteLine(waits ?? EndOf(runner, game));
        if (host.Staged > 0)
            _out.WriteLine($"(It also moves the camera or the actors {host.Staged} {(host.Staged == 1 ? "time" : "times")}, which text can't show: mod picture, or the editor's Play.)");
        if (host.Beside.Count > 0)
            _out.WriteLine($"(Beside it ran the side track{(host.Beside.Count == 1 ? "" : "s")} {string.Join(", ", host.Beside)}. In the game each keeps its own time.)");
        foreach (var problem in runner.Problems)
            _out.WriteLine($"Something went wrong: {problem}");
        if (choices.Count > 0)
            _out.WriteLine($"It had no use for {choices.Count} more of the choices given.");
        game.Flags.Process();
        var did = GameMoment.Of(game).Since(before, Catalog).ToList();
        _out.WriteLine(did.Count == 0 ? "It changed nothing." : "It did this:");
        foreach (var line in did)
            _out.WriteLine($"  {line}");
        foreach (var problem in game.Lua.Started ? game.Lua.Problems : [])
            _out.WriteLine($"  Lua went wrong: {problem}");
        _failed = game.Lua is { Started: true, Problems.Count: > 0 } || runner.Ending?.Fault is not null || runner.Problems.Count > 0;
        Keep(game, keep);
    }

    /// <summary>The game that something's tried on: a new one, or a save's, with the flags and the items that are asked for.</summary>
    private GameState GameFor(ModArgs args)
    {
        var game = args.Get("game") is { } from ? GameState.Load(Plugins, SaveFile.Read(Path.Combine(_folder, from), Plugins)) : GameState.NewGame(Plugins);
        foreach (var (option, set) in new[] { ("set", true), ("clear", false) })
        {
            foreach (var flag in args.Many(option).Select(There))
            {
                if (!game.Flags.TrySet(flag, set))
                    throw new ModEditException($"{flag} can't be {(set ? "set" : "cleared")}: it's worked out from others, or isn't a flag.");
            }
        }
        foreach (var item in args.Many("have").Select(There))
        {
            if (item.Type != RecordTypes.Item || !game.Party.Inventory.Add(item))
                throw new ModEditException($"The party can't have {item}.");
        }
        foreach (var member in args.Many("join").Select(There))
        {
            if (member.Type != RecordTypes.Entity || !game.AddMember(member))
                throw new ModEditException($"{NameOf(member)} can't join the party: {(game.Party.Count == Party.MaxSize ? "it's full" : "they've no sheet to join with")}.");
        }
        game.Flags.Process();
        return game;
    }

    private void Keep(GameState game, string? file)
    {
        if (file is null)
            return;
        SaveFile.Write(Path.Combine(_folder, file), game.Save());
        _out.WriteLine($"Kept the game in {file}.");
    }

    // ---- Firing an event -------------------------------------------------------------------------------------------------

    private void Fire(ModArgs args)
    {
        var what = args.Need("a trigger, or an event such as combatant.died");
        var (about, round, side, outcome, hits, damage, spell, text) = (args.Get("about"), args.Number("round", 0), args.Get("side"), args.Get("outcome"), args.Number("hits", -1), args.Number("damage", 0), args.Get("spell"), args.Get("typed"));
        var (anyway, keep) = (args.Has("anyway"), args.Get("keep"));
        List<RecordId> triggers;
        if (what.Contains(':', StringComparison.Ordinal))
        {
            triggers = [There(what)];
            if (triggers[0].Type != RecordTypes.Trigger)
                throw new ModEditException($"{triggers[0]} isn't a trigger. A conversation's Lua runs as it's talked through: mod talk.");
        }
        else
        {
            if (TriggerEvents.Of(what) is null)
                throw new ModEditException($"There's no event {what}.{TypedPath.Likely(what, [.. TriggerEvents.All.Select(e => e.Name)])}");
            triggers = [.. Plugins.All<TriggerRecord>(RecordTypes.Trigger).Where(t => t.On == what && (_mod is null || Session.Touched.Contains(t.Id))).Select(t => t.Id)];
            if (triggers.Count == 0)
                throw new ModEditException($"{(_mod is null ? "Nothing" : $"Nothing of {_mod}'s")} is on {what}.");
        }
        if (keep is not null && triggers.Count > 1)
            throw new ModEditException($"Each of the {triggers.Count} on {what} is tried on a game of its own, so say which one's to --keep: {string.Join(", ", triggers)}.");
        foreach (var id in triggers)
        {
            var trigger = Plugins.TryGet<TriggerRecord>(id) ?? throw new ModEditException($"{id} can't be read: mod check says why.");
            var game = GameFor(args);
            var facts = Trial.Sensible(Catalog, trigger, game);
            facts = facts with
            {
                Subject = about is null ? facts.Subject : There(about), Round = round > 0 ? round : facts.Round, HitsTaken = hits >= 0 ? hits : facts.HitsTaken, Damage = damage > 0 ? damage : facts.Damage,
                Side = side is null ? facts.Side : Of<BattleSide>(side), Outcome = outcome is null ? facts.Outcome : Of<BattleOutcome>(outcome), Spell = spell is null ? facts.Spell : There(spell), Text = text ?? facts.Text,
            };
            TrialReport report;
            try
            {
                report = Trial.Fire(game, Catalog, trigger, facts, anyway);
            }
            catch (InvalidOperationException e)
            {
                throw new ModEditException(e.Message, e);
            }
            Say(id, trigger, facts, report, anyway);
            if (report.WentOff)
                Keep(game, keep);
        }

        static T Of<T>(string typed) where T : struct, Enum => Enum.TryParse<T>(typed, ignoreCase: true, out var value) ? value : throw new ModEditException($"It's one of {string.Join(", ", Enum.GetNames<T>())}, not {typed}.");
    }

    private void Say(RecordId id, TriggerRecord trigger, TrialFacts facts, TrialReport report, bool anyway)
    {
        // What it was given, as what isn't said may have been guessed.
        var given = LuaFacts.For(OpUse.Trigger, trigger.On).Select(f => f.Name switch
        {
            "subject" => facts.Subject is { } about ? $"about {about} ({NameOf(about)})" : "about nothing",
            "side" when trigger.On != BattleEvents.Lost => $"--side {facts.Side}",
            "round" => $"--round {facts.Round}",
            "hitsTaken" when trigger.On != BattleEvents.Lost => $"--hits {facts.HitsTaken}",
            "outcome" when trigger.On is BattleEvents.Ending or GameEvents.BattleEnded => $"--outcome {facts.Outcome}",
            "damage" => $"--damage {facts.Damage}",
            "text" => $"--typed {facts.Text}",
            _ => null,
        }).OfType<string>();
        _out.WriteLine($"{id}, on {string.Join(", ", given.Prepend(trigger.On))}:");
        if (trigger.Disabled)
            _out.WriteLine("  It's disabled, so in the game it never goes off.");
        if (report.Unmet.Count > 0)
            _out.WriteLine($"  In this game it {(report.WentOff ? "wouldn't" : "doesn't")} go off, as {string.Join(", and ", report.Unmet)}.{(anyway ? "" : " --set, --clear, --have and the rest of what it's about can make it so, or --anyway tries it all the same.")}");
        foreach (var run in report.Ran)
        {
            var used = run.Used < LuaLimits.Slice ? $"under {LuaLimits.Slice:N0}" : $"{run.Used:N0}";
            _out.WriteLine($"  {run.Op.File} {run.Op.Handler} {(run.Problem is null ? "ran" : "failed")}{(run.Value is { } value ? $", and as a condition came to {value}" : "")}, with {used} of its {LuaLimits.Budget:N0} instructions.");
            if (run.Problem is { } problem)
                _out.WriteLine($"    {(run.Line is { } line ? $"Line {line}: " : "")}{problem}");
            foreach (var asked in run.Asked)
                _out.WriteLine($"    it asked: {asked}");
        }
        foreach (var line in report.Printed)
            _out.WriteLine($"  it printed: {line}");
        foreach (var line in report.Shown)
            _out.WriteLine($"  the player sees: {line}");
        foreach (var line in report.Did)
            _out.WriteLine($"  {line}");
        foreach (var line in report.Warnings)
            _out.WriteLine($"  couldn't be done: {line}");
        if (report.TakesOver is { } next)
            _out.WriteLine($"  and then: {next}");
        if (report.WentOff && report.Did.Count == 0 && report.Ran.All(r => r.Problem is null && r.Asked.Count == 0) && report.TakesOver is null)
            _out.WriteLine("  It changed nothing.");
        if (report.Ran.Any(r => r.Problem is not null))
            _failed = true;
    }

    private string Speaker(ScriptLine line) => line.Speaker is { } speaker ? $"{NameOf(speaker)}: " : "";

    /// <summary>Who talks, where that's more than a script: their map object, its gate, and what marks count from.</summary>
    private readonly record struct Talker(RecordId Id, FlagGate? Visible, int Marks);

    private (RecordId Script, Talker? Talker) ScriptOf(RecordId id)
    {
        switch (id.Type)
        {
            case RecordTypes.Script:
                return (id, null);
            case RecordTypes.MapObject:
                return Plugins.TryGet<ChunkRecord>(ChunkRecord.ChunkOf(id))?.Object(id) switch
                {
                    NpcObject npc => (npc.Script, new Talker(id, npc.Visible, 0)),
                    ScriptObject staged => (staged.Plays, new Talker(id, staged.Visible, staged.Marks)),
                    _ => throw new ModEditException($"{NameOf(id)} has no conversation."),
                };
            case RecordTypes.Entity:
                var objects = Catalog.ReferencesTo(id).Where(r => r.From.Type == RecordTypes.Chunk).Select(r => r.From).Distinct()
                    .SelectMany(c => Plugins.Get<ChunkRecord>(c).Objects.OfType<NpcObject>().Where(o => o.Entity == id).Select(o => (Id: Plugins.Get<ChunkRecord>(c).ObjectId(o), Npc: o))).ToList();
                return objects switch
                {
                    [var only] => ScriptOf(only.Id),
                    [] => throw new ModEditException($"{NameOf(id)} stands nowhere with something to say."),
                    _ => throw new ModEditException($"{NameOf(id)} talks in {objects.Count} places, so say which: {string.Join(", ", objects.Take(8).Select(o => $"{o.Id} ({o.Npc.Script})"))}."),
                };
            default:
                throw new ModEditException($"{id} isn't a script, or someone who has one.");
        }
    }

    private string EndOf(ScriptRunner runner, GameState game)
    {
        if (runner.Ending is not { } ending)
            return "It stopped with nothing to show.";
        var said = ending.Kind switch
        {
            ScriptEndKind.Shop => ending.Speaker is { } keeper && Plugins.ShopOf(keeper) is { } shop
                ? $"It ends, and {NameOf(keeper)}'s shop opens ({shop.Id}): {string.Join(", ", Transition.AfterScript(game, ending, keeper).OfType<Transition.OpenShop>().SelectMany(o => o.Shop.Stock.Stacks).Take(12).Select(s => s.Item.Name))}."
                : $"It ends in a shop, and {(ending.Speaker is { } none ? NameOf(none) : "no one")} keeps none.",
            ScriptEndKind.Train => $"It ends, and training with {(ending.Speaker is { } trainer ? NameOf(trainer) : "no one")} opens.",
            ScriptEndKind.Battle => $"It ends in a battle with {string.Join(", ", ending.Battle?.Enemies.Select(e => NameOf(e.Entity)) ?? [])}.",
            ScriptEndKind.Camp => "It ends, and the party has rested.",
            _ => "It ends.",
        };
        return ending.Fault is { } fault ? $"{said} {fault}" : said;
    }

    private sealed class Quiet : IScriptHost
    {
        /// <summary>How often it moved the camera or someone, which a conversation in text lacks.</summary>
        public int Staged { get; private set; }

        /// <summary>The side tracks that did something, in the order they first did.</summary>
        public List<string> Beside { get; } = [];

        public void Cue(ScriptCue cue)
        {
            if (cue.Track is { } track && !Beside.Contains(track.Name))
                Beside.Add(track.Name);
            if (cue is not (SoundCue or AnimateCue or TrackStopCue))
                Staged++;
        }
    }

    // ---- The game itself -------------------------------------------------------------------------------------------------

    /// <summary>How far from someone the player stands to talk to them.</summary>
    private const float ToTalk = 1.2f;

    private void Play(ModArgs args)
    {
        if (Session.CheckRest().Report is { IsClean: false })
        {
            SayProblems();
            throw new ModEditException("The game would refuse it, so it wasn't started.");
        }
        var picture = args.Get("picture") is { } file ? Path.GetFullPath(Path.Combine(_folder, file)) : null;
        var opens = args.Get("open") is { } named ? OwnMenu(named) : (RecordId?)null;
        PlaytestStart? start = null;
        if (args.Has("new"))
        {
            if (opens is not null)
                throw new ModEditException("--new plays the opening first, so there's no menu to --open.");
        }
        else
        {
            var spot = args.Left > 0 ? PlaceOf(args) : null;
            start = StartAt(GameFor(args).Save(), spot);
            foreach (var warning in start.Warnings)
                _out.WriteLine($"Said as it starts: {warning}");
            foreach (var passed in start.Passed)
                _out.WriteLine($"Passed over as seen, as it starts there: {NameOf(passed)} ({passed}).");
        }
        args.Done();
        var (program, first) = Program();
        PlaytestFolder.Sweep();
        var folder = PlaytestFolder.Make(Plugins, _mod is null ? "Everything installed" : Session.Mod!.Manifest.Name, start?.Save, DataPaths.Settings, opens);
        if (picture is not null)
        {
            PlayForPicture(program, first, folder, picture);
            return;
        }
        using var run = PlaytestRun.Start(program, first, folder);
        SayAsItComes();
        _out.WriteLine("Playing it, until its window is closed. What it warns of comes here.");
        for (var isLast = false; !isLast;)
        {
            isLast = run.HasEnded;
            foreach (var message in run.Read())
                _out.WriteLine($"{(message.IsError ? "Error" : "Warning")}: {message.Text}");
            if (!isLast)
                Thread.Sleep(250);
        }
        _out.WriteLine(run.Failed ? $"It stopped by itself, with error {run.ExitCode}." : "It was closed.");
        _failed = run.Failed;
    }

    /// <summary>A menu that can be brought up by itself, or the refusal that says where one that can't is seen.</summary>
    private RecordId OwnMenu(string named)
    {
        var id = There(named);
        if (id.Type != RecordTypes.Menu || Plugins.TryGet<MenuRecord>(id) is not { } menu)
            throw new ModEditException($"--open is for a menu, and {id} isn't one that can be read.");
        return menu.Kind == MenuKind.Custom ? id
            : throw new ModEditException($"{id} is {MenuModels.Of(menu.Kind).What}, which the game brings up by itself where it belongs. --open is for a menu whose kind is Custom. mod picture {id} draws this one.");
    }

    /// <summary>The game with the player at a place, or for someone, beside them and facing them.</summary>
    private PlaytestStart StartAt(SaveGame game, Spot? spot)
    {
        try
        {
            if (spot is null)
                return PlaytestStart.Of(Plugins, game);
            if (spot.Object is not { } id || Plugins.TryGet<ChunkRecord>(ChunkRecord.ChunkOf(id))?.Object(id) is not PartyObject)
                return PlaytestStart.Of(Plugins, game, new PlaytestSpot(spot.Set, spot.At, spot.HasHeight, default));
            PlaytestException? first = null;
            for (var way = 0; way < 8; way++)
            {
                var (sin, cos) = MathF.SinCos(way * MathF.PI / 4);
                try
                {
                    return PlaytestStart.Of(Plugins, game, new PlaytestSpot(spot.Set, spot.At + new Vector3(sin, 0, cos) * ToTalk, true, new Vector2(-sin, -cos)));
                }
                catch (PlaytestException e)
                {
                    first ??= e;
                }
            }
            throw first!;
        }
        catch (PlaytestException e)
        {
            throw new ModEditException(e.Message, e);
        }
    }

    /// <summary>Has the game draw where it starts, out of sight, and says what it said.</summary>
    private void PlayForPicture(string program, string[] first, PlaytestFolder folder, string picture)
    {
        // The unseen program has this one's environment.
        var before = Environment.GetEnvironmentVariable(DataPaths.Variable);
        try
        {
            Environment.SetEnvironmentVariable(DataPaths.Variable, folder.Path);
            Draw(program, at => [.. first, .. PlaytestRun.ArgumentsFor(folder), "--screenshot", at], picture, "The game took too long to draw it, and was stopped.", "The game drew nothing.");
            foreach (var message in File.Exists(folder.Log) ? new PlaytestLog().Take(File.ReadAllText(folder.Log)) : [])
                _out.WriteLine($"{(message.IsError ? "Error" : "Warning")}: {message.Text}");
            _out.WriteLine($"Drew {picture}.");
        }
        finally
        {
            Environment.SetEnvironmentVariable(DataPaths.Variable, before);
            folder.Delete();
        }
    }

    // ---- A picture -------------------------------------------------------------------------------------------------------

    private static readonly TimeSpan DrawsWithin = TimeSpan.FromSeconds(90);

    private void Picture(ModArgs args)
    {
        var what = args.Need("a record's ID, or a place in quotes, such as \"I08 17,77\"");
        var file = Path.GetFullPath(Path.Combine(_folder, args.Need("the picture's file, such as bow.png")));
        var situation = args.Get("situation") is { } asked ? Situation(RecordId.TryParse(what, out var menu) ? menu : null, asked) : null;
        var style = args.Get("style") is { } worn ? Style(RecordId.TryParse(what, out var shown) ? shown : null, worn) : null;
        var (program, start) = Program();
        List<string> options = [.. start, "--edit", "--rendering-method", "forward_plus", "--data", Path.GetFullPath(_plugins)];
        if (!args.Has("window") && !args.Has("line"))
            options.Add("--page-only");
        if (_mod is not null)
            options.AddRange(["--mod", _mod]);
        if (RecordId.TryParse(what, out var id))
        {
            options.AddRange(["--record", There(what).ToString(), "--tab", args.Get("tab") ?? (args.Has("field") && id.Type != RecordTypes.Menu ? "fields" : "preview")]);
            if (args.Get("field") is { } field)
                options.AddRange(["--field", field]);
            if (args.Get("holding") is { } holding)
            {
                var held = There(holding);
                if (id.Type != RecordTypes.Actor || held.Type is not (RecordTypes.Item or RecordTypes.Grip))
                    throw new ModEditException("--holding is for a picture of an actor, and is an item or a way of holding, such as hbht:grip/bow.");
                options.AddRange(["--holding", held.ToString()]);
            }
            if (situation is not null)
                options.AddRange(["--situation", situation]);
            if (style is not null)
                options.AddRange(["--menu-style", style]);
            Moves(args, id, options);
            if (args.Get("set") is { } set)
                options.AddRange(["--set", MadeUp(id, set)]);
            if (args.Has("pad"))
            {
                if (id.Type is not (RecordTypes.Menu or RecordTypes.MenuStyle or RecordTypes.MenuLook))
                    throw new ModEditException("--pad is for a picture of a menu, a menu style or a menu look.");
                options.Add("--pad");
            }
            if (args.Get("line") is { } line)
            {
                Line(id, line);
                options.AddRange(["--line", line, "--view", args.Has("outside") ? "outside" : "camera"]);
                if (!args.Has("window"))
                    options.AddRange(["--stage-only", "1"]);
            }
        }
        else
        {
            var ground = Ground(PlaceOf(what, args).Set);
            var spot = PlaceOf(what, args);
            var stand = ground.Under(spot.At, spot.HasHeight ? spot.At.Y : null);
            var at = spot.At with { Y = stand.Feet?.Y ?? spot.At.Y };
            var (chunk, local) = ground.ChunkAt(at) ?? throw new ModEditException($"{spot.Set.Label} has no chunk there.");
            options.AddRange(["--record", chunk.Id.ToString(), "--tab", "preview", "--at", string.Create(CultureInfo.InvariantCulture, $"{local.X},{local.Y},{local.Z}")]);
        }
        if (args.Has("collision"))
        {
            if (options.Contains("--line") || !options.Contains("--at") && id.Type is not (RecordTypes.MapSet or RecordTypes.Chunk or RecordTypes.MapObject))
                throw new ModEditException("--collision is for a picture of a map: a place, a chunk or a map object.");
            options.AddRange(["--collision", "surface"]);
        }
        options.AddRange(["--window", args.Get("size") ?? (args.Has("window") ? "1600x900" : args.Has("line") ? "1200x900" : id.Type is RecordTypes.Menu or RecordTypes.MenuStyle or RecordTypes.MenuLook ? "1280x720" : "1600x900")]);
        Draw(program, options, file);
        _out.WriteLine($"Drew {file}.");
    }

    /// <summary>What a menu's picture is to show otherwise than its situation does, as <c>name=value</c> with commas between, or the refusal that says what can be.</summary>
    private string MadeUp(RecordId id, string set)
    {
        if (id.Type != RecordTypes.Menu || Plugins.TryGet<MenuRecord>(id) is not { } menu)
            throw new ModEditException("--set is for a picture of a menu.");
        var there = MenuMadeUp.Of(Plugins, menu);
        foreach (var part in set.Split(','))
        {
            var name = part.Split('=')[0].Trim();
            if (!part.Contains('=', StringComparison.Ordinal))
                throw new ModEditException($"--set is name=value, with commas between: {part} has no =.");
            if (there.FirstOrDefault(v => v.Name == name) is not { } value)
                throw new ModEditException($"{id} has no {name} that can be set for a picture. There's {string.Join(", ", there.Select(v => v.Name))}.");
            if (!MenuMadeUp.TryRead(Plugins, value, part[(part.IndexOf('=') + 1)..].Trim(), out _))
                throw new ModEditException($"{name} can't be {part[(part.IndexOf('=') + 1)..]}: it's {(value.Names is { } names ? string.Join(", ", names) : value.Kind switch { MenuValueKind.Flag => "true or false", MenuValueKind.Number => "a whole number", MenuValueKind.Measure => "a number", _ => "a picture's ID" })}.");
        }
        return set;
    }

    /// <summary>What a menu's picture is to have its list and what moves do.</summary>
    private void Moves(ModArgs args, RecordId id, List<string> options)
    {
        var then = args.Get("then");
        List<(string Name, int Least, int Most)> numbers = [("row", 1, MenuSample.MostRows), ("then-row", 1, MenuSample.MostRows), ("ticks", 0, MenuRecord.Longest)];
        var said = numbers.Where(n => args.Get(n.Name) is not null).ToList();
        if (then is null && said.Count == 0)
            return;
        if (id.Type is not (RecordTypes.Menu or RecordTypes.MenuStyle or RecordTypes.MenuLook))
            throw new ModEditException($"--{(then is not null ? "then" : said[0].Name)} is for a picture of a menu, a menu style or a menu look.");
        foreach (var (name, least, most) in said)
        {
            var number = args.Number(name, least);
            if (number < least || number > most)
                throw new ModEditException($"--{name} is a whole number from {least} to {most:N0}.");
            options.AddRange([$"--{name}", number.ToString(CultureInfo.InvariantCulture)]);
        }
        if (then is not null)
            options.AddRange(["--then", Situation(id, then)]);
    }

    /// <summary>The style a menu's picture is to be in, by its ID or the last of that, or the refusal that says what there is.</summary>
    private string Style(RecordId? of, string key)
    {
        if (of is not { Type: RecordTypes.Menu or RecordTypes.MenuLook } id)
            throw new ModEditException("--style is for a picture of a menu or of a menu look. A menu style's own picture is in it already.");
        var menus = id.Type == RecordTypes.Menu ? [id] : Plugins.IdsOf(RecordTypes.Menu);
        var there = menus.Select(m => Plugins.TryGet<MenuRecord>(m)).OfType<MenuRecord>().Where(m => id.Type == RecordTypes.Menu || MenuStyles.SeenIn(Plugins, m, id) is not null)
            .SelectMany(m => MenuStyles.ToSee(Plugins, m)).DistinctBy(s => s.Id).ToList();
        return there.FirstOrDefault(s => s.Id.ToString() == key || s.Id.Key == key)?.Id.ToString()
            ?? throw new ModEditException($"It isn't in a style called {key}, and none by that name changes its looks. There's {string.Join(", ", there.Select(s => $"{s.Id} ({s.Name})"))}.");
    }

    /// <summary>What a menu's picture is to be with, by its key, or the refusal that says what there is.</summary>
    private string Situation(RecordId? of, string key)
    {
        if (of is not { Type: RecordTypes.Menu or RecordTypes.MenuStyle or RecordTypes.MenuLook } id)
            throw new ModEditException("--situation is for a picture of a menu, a menu style or a menu look.");
        // A style or a look is shown on a menu that has it, whichever kind that's of.
        var kinds = id.Type == RecordTypes.Menu && Plugins.TryGet<MenuRecord>(id) is { } menu ? [menu.Kind] : Enum.GetValues<MenuKind>();
        var there = kinds.SelectMany(MenuSituations.Of).DistinctBy(s => s.Key).ToList();
        return there.Any(s => s.Key == key) ? key : throw new ModEditException($"There's no situation called {key}. There's {string.Join(", ", there.Select(s => $"{s.Key} ({s.Label.ToLowerInvariant()})"))}.");
    }

    /// <summary>Says what a cut-scene's line has in it, on its stage: what a picture shows, and what it can't.</summary>
    private void Line(RecordId script, string key)
    {
        using var line = LineOf(script, key);
        var (record, node, start, film, span) = (line.Script, line.Node, line.Start, line.Film, line.Span);
        var frame = film.Frames[span.Moment];
        var place = film.Stage;
        string At(System.Numerics.Vector3 at) => string.Create(CultureInfo.InvariantCulture, $"{at.X - place.Origin.X:0.##},{at.Y:0.##},{at.Z - place.Origin.Z:0.##}");
        _out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"In {ChunkPlace.Of(Plugins, start.Stage)}{(start.By is { } by ? $", as {MapEdits.NameOf(Catalog, by)} starts it" : ", to try it")}, {span.Moment / 60f:0.0} s in; the line lasts {(span.Last - span.First) / 60f:0.0} s."));
        _out.WriteLine(frame.HasCamera ? $"The camera is at {At(frame.Eye)} and looks at {At(frame.Aim)}{(frame.Middle is { } middle ? $", going round {At(middle)}" : "")}." : "The camera hasn't been put anywhere yet.");
        for (var i = 0; i < frame.Bodies.Length; i++)
        {
            var (from, to) = (film.Frames[span.First].Bodies is { } first && i < first.Length ? first[i].Position : frame.Bodies[i].Position, film.Frames[span.Last].Bodies[i].Position);
            var feet = new System.Numerics.Vector3(0, film.Actors[i].Radius, 0);
            _out.WriteLine($"{RecordNames.Of(Catalog, film.Actors[i].Entity)} stands at {At(frame.Bodies[i].Position - feet)}{(System.Numerics.Vector3.Distance(from, to) > 0.15f ? $", going from {At(from - feet)} to {At(to - feet)}" : "")}{(frame.Bodies[i].IsHidden ? ", unseen, as the camera looks out of their eyes" : "")}.");
        }
        foreach (var mark in StageDiagram.Of(film, span, Plugins, record, node).Marks.Where(m => m.Here.Count > 0))
            _out.WriteLine($"Mark {mark.Mark} is {mark.Object}, at {At(mark.Position)}.");
        foreach (var supposed in film.SupposedBy(span))
        {
            var asks = Plugins.Get<ScriptRecord>(supposed.Script).NodeAt(supposed.Node)!;
            _out.WriteLine($"To come here it's supposed that what line {StageDirector.KeyOf(asks)}{(supposed.Script == script ? "" : $" of {supposed.Script}")} asks, {supposed.Asks.Name}, {(asks.Kind == ScriptNodeKind.Case ? $"comes to {supposed.Value}" : (supposed is { Ran: not null, Asks: ScriptOp.Check stop } ? stop.Holds(supposed.Value) : supposed.Value == 1) ? "is so" : "isn't so")}.");
        }
        foreach (var note in StageNote.Of(Plugins, record, start.Stage, span.Marks, line.Director.Films).Where(n => n.Node == node))
            _out.WriteLine($"Wrong: {note.Words(Catalog, ChunkPlace.Of(Plugins, start.Stage)?.ToString() ?? start.Stage.ToString())}.");
    }

    private static void Draw(string program, IReadOnlyList<string> options, string file) => Draw(program, at => [.. options, "--screenshot", at], file,
        "The editor took too long to draw it, and was stopped.", "The editor drew nothing. It does as it would in its own window, so open the record there to see why.");

    /// <summary>Has a program draw a picture, out of sight, beside the file it's for, which is replaced only once there's one.</summary>
    /// <param name="options">The program's, given where it's to draw.</param>
    private static void Draw(string program, Func<string, IReadOnlyList<string>> options, string file, string tooLong, string nothing)
    {
        var folder = Path.GetDirectoryName(file) is { } of && Directory.Exists(of) ? of : throw new ModEditException($"There's no folder for {file} to go in.");
        var made = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(file)}.{Environment.ProcessId}.new{Path.GetExtension(file)}");
        try
        {
            if (!UnseenProcess.Run(program, options(made), DrawsWithin))
                throw new ModEditException(tooLong);
            if (!File.Exists(made))
                throw new ModEditException(nothing);
            File.Move(made, file, overwrite: true);
        }
        finally
        {
            File.Delete(made);
        }
    }

    /// <summary>As many pictures as go in a window of the size one is drawn in.</summary>
    private const int MostPictures = 55;

    private void Sheet(ModArgs args)
    {
        var (types, from, words) = (TypesOf(args), args.Number("from", 0), args.Rest());
        if (types.FirstOrDefault(t => !AssetUses.IsFor(t)) is { } other)
            throw new ModEditException($"There are pictures of scenes, actors, images and textures, not of the type {other}. An entity's model is found by the entity's name.");
        if (words.Count == 0 || words.Count == 1 && types.Count == 0)
            throw new ModEditException("It needs words to look for, or a --type, and then the picture's file, such as goblins.png.");
        var file = Path.GetFullPath(Path.Combine(_folder, words[^1]));
        var found = new LinkSearch(Catalog, types.Count > 0 ? types : [RecordTypes.Scene, RecordTypes.Actor, RecordTypes.Image]).Find(string.Join(' ', words.SkipLast(1)), int.MaxValue, out var count).Skip(from).Take(MostPictures).ToList();
        if (found.Count == 0)
            throw new ModEditException(count == 0 ? "Nothing with a picture is found by that." : $"There are {count:N0} in all, so none from {from:N0} on.");
        var (program, start) = Program();
        List<string> options = [.. start, "--edit", "--rendering-method", "forward_plus", "--data", Path.GetFullPath(_plugins), "--window", "1600x900",
            "--sheet", string.Join(',', found.Select(c => c.Id))];
        if (_mod is not null)
            options.AddRange(["--mod", _mod]);
        Draw(program, options, file);
        _out.WriteLine($"Drew {file}: {(count > found.Count ? $"{from + 1:N0} to {from + found.Count:N0} of {count:N0}" : $"{count:N0}")}, from left to right.{(from + found.Count < count ? $" --from {from + found.Count} has the next." : "")}");
        foreach (var choice in found)
            Row(choice.Id, choice.Use?.Line ?? "", "");
    }

    /// <summary>The variable that names Godot's program, for pictures in development where the checkout hasn't fetched one.</summary>
    private const string GodotVariable = "HBHT_GODOT";

    /// <summary>The program that has the editor: HBHT's, which this is beside in a release, or in development Godot with the project.</summary>
    private static (string Program, string[] Start) Program()
    {
        if (ReleasedProgram.Folder is { } release)
            return (Path.Combine(release, ReleasedProgram.Name), []);
        for (var at = new DirectoryInfo(AppContext.BaseDirectory); at is not null; at = at.Parent)
        {
            var project = Path.Combine(at.FullName, "src", "HBHT");
            if (!File.Exists(Path.Combine(project, "project.godot")))
                continue;
            var godot = Environment.GetEnvironmentVariable(GodotVariable) is { Length: > 0 } named ? named
                : Directory.Exists(Path.Combine(at.FullName, ".tools", "godot")) ? Directory.EnumerateFiles(Path.Combine(at.FullName, ".tools", "godot"), OperatingSystem.IsWindows() ? "Godot*mono*.exe" : "Godot*mono*.x86_64", SearchOption.AllDirectories)
                    .FirstOrDefault(f => !f.Contains("console", StringComparison.OrdinalIgnoreCase)) : null;
            return godot is not null ? (godot, ["--path", project]) : throw new ModEditException($"There's no Godot in .tools/godot: run tools/godot.ps1 -ExePath once, which fetches it, or name one in {GodotVariable}.");
        }
        throw new ModEditException($"{ReleasedProgram.Name} isn't beside this, so there's no editor to draw with.");
    }
}
