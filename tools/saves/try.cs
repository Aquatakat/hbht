#:project ../../src/HBHT.Core/HBHT.Core.csproj
#:property PublishAot=false
using System.Globalization;
using System.Numerics;
using HBHT.Core;
using HBHT.Core.Characters;
using HBHT.Core.Combat;
using HBHT.Core.Controls;
using HBHT.Core.Flags;
using HBHT.Core.Headless;
using HBHT.Core.Movement;
using HBHT.Core.Playthrough;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;

// Plays a save with nothing drawn, to see that a user check comes up as it should:
//   dotnet run tools/saves/try.cs -- <save.json> [<step> ...] [--flee | --fight] [--peaceful] [--lines] [--choose <script hex>/<node>=<choice's node>,...]
// The steps, one after another, each until the player has had the controls for two seconds with nothing starting:
//   to=<chunk>,<x>,<z>     walks straight at a point of a chunk of the map set he's in, as a player holding the stick does
//   use=<map object ID>    finds the way to a map object and uses it: walks into it, talks to it or presses A
//   near=<map object ID>   only goes to it
//   wait=<seconds>         stands still
// With none, it stands where it loads. It moves as Modern at the Brisk pace. Every scene and conversation, battle and change of place is
// printed as it comes, with the lines said under --lines, then the flags that turned on, the party and where it ended. A battle is won
// outright, run from under --flee, or under --fight played by the bot against the enhanced enemies, which says how hard it is (one lost
// is then played again and won outright); --peaceful has monsters leave the party be, which the user's own game doesn't.
var plugins = PluginSet.LoadInstalled(DataPaths.Plugins);
var game = GameState.Load(plugins, SaveFile.Read(args[0]));
foreach (var problem in game.Problems)
    Console.WriteLine($"PROBLEM: {problem}");
float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);
var choices = new List<ChoiceWanted>();
for (var i = 1; i < args.Length; i++)
{
    if (args[i] != "--choose")
        continue;
    foreach (var c in args[i + 1].Split(','))
    {
        var (script, rest) = (c.Split('/')[0], c.Split('/')[1].Split('='));
        choices.Add(new ChoiceWanted(RecordId.Hex(RecordTypes.Script, Convert.ToInt32(script, 16)), int.Parse(rest[0], CultureInfo.InvariantCulture), int.Parse(rest[1], CultureInfo.InvariantCulture)));
    }
}
var settings = SessionSettings.Original with { Movement = MovementMode.Modern, Pace = SessionSettings.BriskPace, BattleAi = BattleAi.Enhanced, Peaceful = args.Contains("--peaceful") };
var host = HeadlessHost.From(game, HeadlessOptions.Default with { Settings = settings });
var ledger = new FlagLedger();
foreach (var flag in plugins.All<FlagRecord>(RecordTypes.Flag).Where(f => game.Flags.IsSet(f.Id)))
    ledger.Mark(game.Flags.Handle(flag.Id));
ledger.TakeFresh();
host.Ledger = ledger;
if (args.Contains("--flee"))
    host.Battles = new RunsAway();
if (args.Contains("--fight"))
    host.Battles = new BattlePilot();
if (choices.Count > 0)
    host.Conversations = new Chosen(choices);
var showLines = args.Contains("--lines");
var (transitions, pages, battles, notes) = (0, 0, 0, 0);
string Where()
{
    var trek = host.Session.Trek;
    var at = trek.Player.Sphere.Position;
    var chunk = trek.Chunks.ChunkAt(at);
    return chunk is null ? $"{trek.Chunks.MapSet.Label} {at}" : string.Create(CultureInfo.InvariantCulture, $"{trek.Chunks.MapSet.Label} ({trek.Chunks.MapSet.Id}) {chunk.Name} {at - trek.Chunks.Origin(chunk):0.0}");
}
void Report()
{
    for (; transitions < host.Transitions.Count; transitions++)
    {
        var (tick, what) = host.Transitions[transitions];
        var more = what switch
        {
            Transition.StartCutScene s => $" {s.Scene.Runner.Script.Id} \"{s.Scene.Runner.Script.Label}\"",
            Transition.EndCutScene { Scene: { } s } => $" {s.Runner.Script.Id}{(s.Runner.Ending?.Fault is { } fault ? $" FAULT {fault}" : "")}{string.Concat(s.Problems.Select(p => $" PROBLEM {p}"))}",
            Transition.PlayCinematic c => $" {c.Cinematic.Id}",
            _ => "",
        };
        Console.WriteLine($"{tick / 60f,7:0.0}s {what.GetType().Name}{more}");
    }
    for (; pages < host.Pages.Count; pages++)
    {
        var page = host.Pages[pages];
        if (pages == 0 || host.Pages[pages - 1].Script != page.Script)
            Console.WriteLine($"{page.Tick / 60f,7:0.0}s   {page.Source} {page.Script} \"{plugins.Get<ScriptRecord>(page.Script).Label}\"");
        if (showLines || page.Choice is not null)
        {
            var node = plugins.Get<ScriptRecord>(page.Script).Nodes.FirstOrDefault(n => n.Index == page.Node);
            Console.WriteLine($"{page.Tick / 60f,7:0.0}s     {page.Node}: {node?.Speaker} {node?.Text}{(page.Choice is not null ? $" -> node {page.ChoiceNode} \"{page.ChoiceText}\"" : "")}");
        }
    }
    for (; battles < host.BattlesFought.Count && host.BattlesFought[battles].Ended is not null; battles++)
        Console.WriteLine($"        Battle {host.BattlesFought[battles]}, {(host.BattlesFought[battles].Ended - host.BattlesFought[battles].Begun) / 60}s; after it {string.Join(", ", host.Game.Party.Members.Select(m => $"{m.Name} {m.Stats.Current(Stat.Stamina)}/{m.Stats.Modified(Stat.Stamina)}"))}");
    for (; notes < host.Notes.Count; notes++)
        Console.WriteLine($"        {host.Notes[notes]}");
}
void Settle(long most = 400_000)
{
    var idle = 0;
    var run = host.RunUntil(h => (idle = h.PlayerHasControl ? idle + 1 : 0) > 120, most);
    Report();
    if (run != HostRun.Done)
        Console.WriteLine($"NOT SETTLED: {run} {host.End}");
}
Console.WriteLine($"Party: {string.Join(", ", game.Party.Members.Select(m => m.Name))}; loads in {Where()}, {game.Clock.TimeOfDay * 24:0.0}h");
Settle();
foreach (var step in args.Skip(1).Where(a => a.Contains('=') && !a.StartsWith("--", StringComparison.Ordinal) && a.Split('=')[0] is "to" or "use" or "near" or "wait"))
{
    if (host.End != HostEnd.None)
        break;
    var (kind, value) = (step[..step.IndexOf('=')], step[(step.IndexOf('=') + 1)..]);
    Console.WriteLine($"-- {step}");
    switch (kind)
    {
        case "wait":
            host.RunUntil(_ => false, (long)(F(value) * 60));
            break;
        case "to":
            var parts = value.Split(',');
            var streamer = host.Session.Trek.Chunks;
            var target = streamer.Origin(streamer.Find(parts[0]) ?? throw new ArgumentException($"No chunk {parts[0]}.")) + new Vector3(F(parts[1]), 0, F(parts[2]));
            var walk = new WalkTo(new Vector2(target.X, target.Z));
            host.Input = walk;
            var scenes = host.Transitions.Count;
            var ran = host.RunUntil(h => walk.There || walk.Stuck || h.Session.Trek.Chunks != streamer || !h.PlayerHasControl, 60 * 120);
            host.Input = NoInput.Instance;
            Report();
            Console.WriteLine($"        {(walk.There ? "there" : walk.Stuck ? "STUCK" : "stopped on the way")}, {Where()}");
            break;
        case "use" or "near":
            var graph = new WorldGraph(plugins);
            var outcome = new Pilot(graph).Run(host, new PilotStep(RecordId.Parse(value), kind == "near" ? UseKind.Arrive : UseKind.Auto, choices), 60 * 600);
            Report();
            Console.WriteLine($"        {outcome}");
            break;
    }
    Settle();
}
var now = host.Game;
Console.WriteLine($"Flags that turned on: {string.Join("; ", ledger.TakeFresh().Select(h => now.Flags.Id(h)).Select(id => $"{id} {plugins.TryGet<FlagRecord>(id)?.Label}"))}");
Console.WriteLine($"Ends {(host.End == HostEnd.None ? $"in {Where()}" : host.End)}, {now.Clock.TimeOfDay * 24:0.0}h; party: {string.Join(", ", now.Party.Members.Select(m => m.Name))}");

/// <summary>The stick held straight at a point.</summary>
internal sealed class WalkTo(Vector2 to) : IInputPolicy
{
    private float _best = float.MaxValue;
    private int _since;

    public bool There { get; private set; }

    public bool Stuck => _since > 180;

    public TickInput Next(HeadlessHost host)
    {
        if (!host.PlayerHasControl)
            return TickInput.None;
        var trek = host.Session.Trek;
        var way = to - new Vector2(trek.Player.Sphere.Position.X, trek.Player.Sphere.Position.Z);
        var left = way.Length();
        There |= left < 1;
        (_best, _since) = left < _best - 0.05f ? (left, 0) : (_best, _since + 1);
        return There ? TickInput.None : new TickInput(new PlayerInput(Pilot.StickFor(way / left, trek.Camera.LookXZ)), []);
    }
}

/// <summary>Runs from every battle that can be run from.</summary>
internal sealed class RunsAway : IBattlePolicy
{
    public PlayerInput Tick(HeadlessHost host, Battle battle)
    {
        if (battle.CanFlee && battle.Pause())
            battle.Unpause(flee: true);
        return new PlayerInput(Vector2.Zero);
    }
}

/// <summary>The choices asked for, and the first not yet taken elsewhere.</summary>
internal sealed class Chosen(List<ChoiceWanted> wanted) : IConversationPolicy
{
    public int ReadTicks => 0;

    public int Choose(ChoiceContext page)
    {
        for (var i = 0; i < page.Page.Choices.Count; i++)
        {
            if (wanted.Contains(new ChoiceWanted(page.Script.Id, page.Page.Line.Node, page.Page.Choices[i].Node)))
                return i;
        }
        return FirstChoice.Instance.Choose(page);
    }
}
