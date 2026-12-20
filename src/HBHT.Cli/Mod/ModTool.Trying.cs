using System.Diagnostics;
using System.Globalization;
using HBHT.Core;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;

namespace HBHT.Cli.Mod;

// Playing a conversation as text, and having the editor draw a picture.
internal sealed partial class ModTool
{
    // ---- Talking ---------------------------------------------------------------------------------------------------------

    private void Talk(ModArgs args)
    {
        var id = There(args.Need("a script, or someone who has one"));
        var (script, talker) = ScriptOf(id);
        var record = Plugins.TryGet<ScriptRecord>(script) ?? throw new ModEditException($"{script} can't be read: mod check says why.");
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
        game.Flags.Process();
        var choices = new Queue<string>(args.Many("choose"));
        var keep = args.Get("keep");

        var before = Now(game);
        if (talker is { Visible: { } gate } && !game.Flags.Holds(gate))
            _out.WriteLine($"(In this game they aren't there to talk to: they are while {gate.Flag} ({NameOf(gate.Flag)}) {(gate.Inverted ? "isn't" : "is")} set.)");
        var host = new Quiet();
        var runner = game.RunScript(record, host, new ScriptStart(talker?.Marks ?? 0, talker?.Id));
        runner.Start();
        ScriptLine? last = null;
        string? waits = null;
        for (var moves = 0; runner.Status != ScriptStatus.Ended; moves++)
        {
            if (moves > 5000)
                throw new ModEditException("It goes round and round: it was stopped after 5,000 lines.");
            if (runner.Status == ScriptStatus.Waiting)
            {
                if (runner.Wait == ScriptWait.Timer)
                    runner.Step(int.MaxValue);
                else
                    runner.Resume();
                continue;
            }
            if (runner.Page is not { } page)
                break;
            if (page.Line != last && page.Line.Text.Length > 0)
                _out.WriteLine($"[{page.Line.Node}] {Speaker(page.Line)}{page.Line.Text}");
            last = page.Line;
            if (page.Choices.Count == 0 || runner.Wait == ScriptWait.Player)
            {
                runner.Continue();
                continue;
            }
            foreach (var (choice, i) in page.Choices.Select((c, i) => (c, i)))
                _out.WriteLine($"    {i + 1}. [{choice.Node}] {choice.Text}");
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
        if (choices.Count > 0)
            _out.WriteLine($"It had no use for {choices.Count} more of the choices given.");
        game.Flags.Process();
        var did = Differences(before, Now(game), game).ToList();
        _out.WriteLine(did.Count == 0 ? "It changed nothing." : "It did this:");
        foreach (var line in did)
            _out.WriteLine($"  {line}");
        foreach (var problem in game.Lua.Started ? game.Lua.Problems : [])
            _out.WriteLine($"  Lua went wrong: {problem}");
        if (keep is null)
            return;
        SaveFile.Write(Path.Combine(_folder, keep), game.Save());
        _out.WriteLine($"Kept the game in {keep}.");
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

    private sealed record Moment(HashSet<RecordId> Set, uint Gold, Dictionary<RecordId, int> Items, Dictionary<RecordId, uint> Experience, List<RecordId> Journal);

    private static Moment Now(GameState game) => new([.. Enumerable.Range(0, game.Flags.Count).Where(h => game.Flags.IsFlag(h) && !game.Flags.IsDerived(h) && game.Flags.Peek(h)).Select(game.Flags.Id)], game.Party.Gold,
        game.Party.Inventory.Stacks.GroupBy(s => s.Item.Id).ToDictionary(g => g.Key, g => g.Sum(s => s.Quantity)), game.Party.Members.ToDictionary(m => m.Entity, m => m.TotalExp), [.. game.Flags.JournalOrder]);

    private IEnumerable<string> Differences(Moment was, Moment now, GameState game)
    {
        foreach (var flag in now.Set.Except(was.Set).OrderBy(f => f, PluginCatalog.InOrder))
            yield return $"set {flag} ({NameOf(flag)})";
        foreach (var flag in was.Set.Except(now.Set).OrderBy(f => f, PluginCatalog.InOrder))
            yield return $"cleared {flag} ({NameOf(flag)})";
        foreach (var entry in now.Journal.Except(was.Journal))
            yield return $"added to the journal: “{PluginCatalog.Truncate(NameOf(entry), 80)}”";
        if (now.Gold != was.Gold)
            yield return $"gold {was.Gold} → {now.Gold}";
        foreach (var item in now.Items.Keys.Union(was.Items.Keys))
        {
            var (a, b) = (was.Items.GetValueOrDefault(item), now.Items.GetValueOrDefault(item));
            if (a != b)
                yield return $"{(b > a ? "gave" : "took")} {NameOf(item)}{(Math.Abs(b - a) > 1 ? $" × {Math.Abs(b - a)}" : "")} ({item})";
        }
        foreach (var member in now.Experience.Keys.Except(was.Experience.Keys))
            yield return $"{NameOf(member)} joined the party";
        foreach (var member in was.Experience.Keys.Except(now.Experience.Keys))
            yield return $"{NameOf(member)} left the party";
        foreach (var (member, total) in now.Experience.Where(m => was.Experience.TryGetValue(m.Key, out var before) && before != m.Value))
            yield return $"{NameOf(member)}'s experience {was.Experience[member]} → {total}{(game.Rules.Progression.ExperienceAward is var award && award != 1 ? $", as every award counts × {award.ToString(CultureInfo.InvariantCulture)}" : "")}";
    }

    private sealed class Quiet : IScriptHost
    {
        /// <summary>How often it moved the camera or someone, which a conversation in text lacks.</summary>
        public int Staged { get; private set; }

        public void Cue(ScriptCue cue)
        {
            if (cue is not (SoundCue or AnimateCue))
                Staged++;
        }
    }

    // ---- A picture -------------------------------------------------------------------------------------------------------

    private const int DrawsWithin = 90_000;

    private void Picture(ModArgs args)
    {
        var what = args.Need("a record's ID, or a place in quotes, such as \"I08 17,77\"");
        var file = Path.GetFullPath(Path.Combine(_folder, args.Need("the picture's file, such as bow.png")));
        var (program, start) = Program();
        List<string> options = [.. start, "--edit", "--rendering-method", "forward_plus", "--data", Path.GetFullPath(_plugins), "--screenshot", file,
            // Out of sight, so that it's in nobody's way.
            "--position", "-20000,-20000", "--away"];
        if (!args.Has("window"))
            options.Add("--page-only");
        if (_mod is not null)
            options.AddRange(["--mod", _mod]);
        if (RecordId.TryParse(what, out var id))
        {
            options.AddRange(["--record", There(what).ToString(), "--tab", args.Get("tab") ?? "preview"]);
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
        options.AddRange(["--window", args.Get("size") ?? "1600x900"]);
        File.Delete(file);
        var info = new ProcessStartInfo(program) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var option in options)
            info.ArgumentList.Add(option);
        using var editor = Process.Start(info) ?? throw new ModEditException($"{program} couldn't be started.");
        var said = new List<string>();
        editor.OutputDataReceived += (_, e) => { };
        editor.ErrorDataReceived += (_, e) =>
        {
            lock (said)
                said.Add(e.Data ?? "");
        };
        editor.BeginOutputReadLine();
        editor.BeginErrorReadLine();
        if (!editor.WaitForExit(DrawsWithin))
        {
            editor.Kill(entireProcessTree: true);
            throw new ModEditException("The editor took too long to draw it, and was stopped.");
        }
        if (!File.Exists(file))
        {
            lock (said)
                throw new ModEditException($"The editor drew nothing: {string.Join(" ", said.Where(l => l.Length > 0).Take(3))}");
        }
        _out.WriteLine($"Drew {file}.");
    }

    /// <summary>The variable that names Godot's program, for pictures in development where the checkout hasn't fetched one.</summary>
    private const string GodotVariable = "HBHT_GODOT";

    /// <summary>The program that has the editor: HBHT's, which this is beside in a release, or in development Godot with the project.</summary>
    private static (string Program, string[] Start) Program()
    {
        var name = OperatingSystem.IsWindows() ? "hbht.exe" : "hbht";
        var folder = AppContext.BaseDirectory;
        for (var at = new DirectoryInfo(folder); at is not null; at = at.Parent)
        {
            if (File.Exists(Path.Combine(at.FullName, name)) && File.Exists(Path.Combine(at.FullName, "hbht.pck")))
                return (Path.Combine(at.FullName, name), []);
            var project = Path.Combine(at.FullName, "src", "HBHT");
            if (!File.Exists(Path.Combine(project, "project.godot")))
                continue;
            var godot = Environment.GetEnvironmentVariable(GodotVariable) is { Length: > 0 } named ? named
                : Directory.Exists(Path.Combine(at.FullName, ".tools", "godot")) ? Directory.EnumerateFiles(Path.Combine(at.FullName, ".tools", "godot"), OperatingSystem.IsWindows() ? "Godot*mono*.exe" : "Godot*mono*.x86_64", SearchOption.AllDirectories)
                    .FirstOrDefault(f => !f.Contains("console", StringComparison.OrdinalIgnoreCase)) : null;
            return godot is not null ? (godot, ["--path", project]) : throw new ModEditException($"There's no Godot in .tools/godot: run tools/godot.ps1 -ExePath once, which fetches it, or name one in {GodotVariable}.");
        }
        throw new ModEditException($"{name} isn't beside this, so there's no editor to draw with.");
    }
}
