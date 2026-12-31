using HBHT.Core.Characters;
using HBHT.Core.Flags;
using HBHT.Core.Rng;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Records;

using Lua;

namespace HBHT.Core.Lua;

/// <summary>
/// Where a <c>lua</c> op runs, and what it runs on: the handler's one argument (docs/systems/lua.md#what-a-handler-is-given).
/// </summary>
/// <param name="Place">
/// Where the op is: a node's <see cref="OpUse.Setup"/>, <see cref="OpUse.Condition"/> or <see cref="OpUse.Effect"/>, a trigger's
/// <see cref="OpUse.Condition"/> (its <c>if</c>) or <see cref="OpUse.Trigger"/> (its <c>do</c>). What the handler may do is what an op
/// there may.
/// </param>
/// <param name="Event">The event a trigger's op runs on, or null in a script.</param>
/// <param name="Subject">What the event is about.</param>
/// <param name="Round">The battle's round, on an event inside one.</param>
/// <param name="Outcome">How the battle ended, on the events that say.</param>
/// <param name="Side">The side the combatant the event is about fights on: <c>blow.landing</c>'s struck, <c>combatant.died</c>'s, <c>battle.lost</c>'s leader.</param>
/// <param name="Text">The name typed, on <c>cheat.entered</c>.</param>
/// <param name="Script">The script a node's op runs in.</param>
/// <param name="Node">The node.</param>
public sealed record LuaCall(OpUse Place, string? Event = null, RecordId? Subject = null, int? Round = null, BattleOutcome Outcome = BattleOutcome.None,
    BattleSide? Side = null, string? Text = null, RecordId? Script = null, int? Node = null)
{
    /// <summary>How many blows have hurt the combatant the event is about in this battle, before the one about to land on <c>blow.landing</c>.</summary>
    public int? HitsTaken { get; init; }

    /// <summary>The entity of the combatant whose blow is about to land, on <c>blow.landing</c>.</summary>
    public RecordId? Striker { get; init; }

    /// <summary>The side the striker fights on.</summary>
    public BattleSide? StrikerSide { get; init; }

    /// <summary>The hit points the blow about to land takes, as the triggers before left it.</summary>
    public int? Damage { get; init; }

    /// <summary>The spell whose damage the blow is, or null for an attack.</summary>
    public RecordId? Spell { get; init; }

    /// <summary>The battle the event is fired in, whose combatants' sheets a handler may read (<c>character.*</c>).</summary>
    internal Combat.Battle? Battle { get; init; }

    /// <summary>The menu of a mod's own whose ops these are, with which of its commands, or none as it comes up, and what goes with that: a row of a list, or a share.</summary>
    public Menus.CustomMenu? Menu { get; init; }
    public string? Command { get; init; }
    public string? List { get; init; }
    public int? Row { get; init; }
    public float? Share { get; init; }

    /// <summary>The combatant the event is about, whose sheet is read where the battle has several of its entity.</summary>
    internal Combat.Combatant? About { get; init; }

    /// <summary>Whether it runs on an event inside a battle, where only the ops marked <see cref="OpUse.InBattle"/> may.</summary>
    public bool InBattle => Event is not null && BattleEvents.All.Contains(Event);

    /// <summary>How a message names where it is.</summary>
    public string Where => Menu is not null ? (Place == OpUse.Condition ? "a command's if" : Command is null ? "a menu's opens" : "a command's do")
        : Event is not null
        ? (Place == OpUse.Condition ? $"a trigger's if on {Event}" : $"a trigger's do on {Event}") + (InBattle ? ", inside a battle" : "")
        : Place switch
        {
            OpUse.Setup => "a node's setup",
            OpUse.Condition => "a node's condition",
            OpUse.Effect => "a node's effect",
            _ => "a trigger's do",
        };
}

/// <summary>
/// What a handler did: whether it ran to its end, its value as a condition, and the ops it asked for, in order, which the caller carries
/// out as it does its own ops of that place. A handler that failed asked for nothing.
/// </summary>
public sealed record LuaResult(bool Completed, int Value, IReadOnlyList<ScriptOp> Ops, string? Problem)
{
    /// <summary>The instructions it took of its budget, for whoever watches (<see cref="LuaHost.Watch"/>): counted a <see cref="LuaLimits.Slice"/> at a time, so 0 for a small one.</summary>
    public long Used { get; init; }
    public static readonly LuaResult Nothing = new(false, 0, [], null);
}

/// <summary>
/// The Lua host (ADR 0008's layer 4, docs/systems/lua.md): runs the <c>lua</c> ops of a game's triggers and scripts in one sandboxed Lua
/// state, made when the first runs. One belongs to each <see cref="GameState"/>, so each of the bot's threads, the editor's game and each
/// loaded save has its own, over the code the plugin set compiled once (<see cref="PluginSet.Lua"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Nothing a handler holds outlives it.</b> Each call runs the file afresh in a new environment and then the handler, so a game played
/// straight through and one loaded from a save run the same: what lasts is in flags and the game's other records, which saves keep.
/// </para>
/// <para>
/// <b>A handler is all or nothing.</b> What it does is collected as the ops a trigger runs (<c>flag.set</c>, <c>party.addGold</c>,
/// <c>message.show</c>), each refused at once where its place doesn't allow it, and handed back when the handler returns for the caller to
/// carry out as its own. While it runs, it reads its own writes: a flag it set reads as set, gold it gave counts. One that fails (an error,
/// its budget spent, a record it didn't declare) asks for nothing, and the Lua stream is put back as it was.
/// </para>
/// </remarks>
public sealed partial class LuaHost
{
    private readonly PluginSet _plugins;
    private readonly IScriptWorld _world;
    private readonly FlagNetwork _flags;
    private readonly Lcg _random;
    private readonly List<string> _problems = [];
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly HashSet<string> _off = new(StringComparer.Ordinal);
    private LuaSandbox? _sandbox;
    private Running? _running;

    /// <param name="world">What the handlers read, unless a call gives its own.</param>
    /// <param name="random">The stream <c>math.random</c> draws on (<see cref="RandomStreams.Lua"/>).</param>
    public LuaHost(PluginSet plugins, IScriptWorld world, FlagNetwork flags, Lcg random)
    {
        _plugins = plugins;
        _world = world;
        _flags = flags;
        _random = random;
    }

    /// <summary>What went wrong as handlers ran, each once, blaming the plugin first: <c>mymod: mymod:quest.lua onShown: …</c>.</summary>
    public IReadOnlyList<string> Problems => _problems;

    /// <summary>Where each new problem is said as it's found, as the session's other warnings are (<see cref="GameSession"/> sets it).</summary>
    public Action<string>? Warn { get; set; }

    /// <summary>Where <c>print</c> writes, for a modder's console. Nothing it writes changes the game.</summary>
    public Action<string>? Output
    {
        get => _output;
        set
        {
            _output = value;
            if (_sandbox is not null)
                _sandbox.Output = value;
        }
    }

    private Action<string>? _output;

    /// <summary>Who's told of each handler as it has run, for a <see cref="Events.Trial"/>. Nothing it does may change the game.</summary>
    internal Action<ScriptOp.Lua, LuaCall, LuaResult>? Watch { get; set; }

    /// <summary>Whether a Lua state has been made: only once a <c>lua</c> op runs.</summary>
    public bool Started => _sandbox is not null;

    /// <summary>Everything a handler can call or use, by its name, <c>flag.set</c>, which a test holds <see cref="LuaApi"/> to.</summary>
    internal IEnumerable<string> Names() => Api().SelectMany(t => t.Value.Select(f => $"{t.Key}.{f.Key.Read<string>()}")).Concat(LuaSandbox.Allowed.SelectMany(l => l.Value.Select(f => l.Key.Length == 0 ? f : $"{l.Key}.{f}")));

    /// <summary>The sandbox, once made, for tests of what a call leaves behind.</summary>
    internal LuaSandbox? Sandbox => _sandbox;

    /// <summary>
    /// Runs a <c>lua</c> op's handler where <paramref name="call"/> says, and hands back what it asked for. A problem (a file that won't
    /// load, an error, its budget spent) is reported in <see cref="Problems"/> and in the result, and the handler asks for nothing.
    /// </summary>
    /// <param name="world">What it reads, where the caller reads another than the game (the editor's fixed skill checks).</param>
    public LuaResult Run(ScriptOp.Lua op, LuaCall call, IScriptWorld? world = null)
    {
        var result = RunWhole(op, call, world);
        Watch?.Invoke(op, call, result with { Used = _sandbox?.Used ?? 0 });
        return result;
    }

    private LuaResult RunWhole(ScriptOp.Lua op, LuaCall call, IScriptWorld? world)
    {
        var file = _plugins.Lua.Get(op.File);
        if (file.Problem is { } broken)
            return Fail(op, file.Plugin, broken);
        if (_off.Contains(file.Plugin))
            return LuaResult.Nothing;
        if (_running is not null)
            return Fail(op, file.Plugin, "it was called while another handler ran, which can't happen: nothing a handler does runs until it returns.");
        _sandbox ??= new LuaSandbox(_random, Api()) { Output = _output };
        var running = _running = new Running(op, call, world ?? _world);
        var seed = _random.Seed;
        try
        {
            var returned = _sandbox.Run(file.Code!, op.Handler, Argument(call, op.Args));
            var value = 0;
            if (call.Place == OpUse.Condition && !TryValue(returned, out value, out var why))
                return Undo(op, file.Plugin, seed, why);
            return new LuaResult(true, value, running.Ops, null);
        }
        catch (OperationCanceledException e) when (Stopped(e) is { } stopped)
        {
            if (stopped.Memory)
                _off.Add(file.Plugin);
            return Undo(op, file.Plugin, seed, stopped.Message + (stopped.Memory ? $", so {file.Plugin}'s Lua is off for this game" : "") + ", and it was stopped");
        }
        catch (KeyNotFoundException e)
        {
            return Undo(op, file.Plugin, seed, $"{op.File} ran, but {e.Message}");
        }
        catch (LuaRuntimeException e)
        {
            // An error raised with a table, not a message, would read as where the table lives, which changes from run to run.
            var message = e.ErrorObject.Type is LuaValueType.String or LuaValueType.Number or LuaValueType.Nil
                ? LuaFiles.Message(e)
                : $"it raised a {LuaSandbox.Name(e.ErrorObject)} as its error";
            return Undo(op, file.Plugin, seed, message);
        }
        catch (Exception e) when (e is LuaCompileException or InvalidOperationException or OutOfMemoryException or InsufficientExecutionStackException)
        {
            return Undo(op, file.Plugin, seed, LuaFiles.Message(e));
        }
        finally
        {
            _running = null;
        }
    }

    internal static LuaStopped? Stopped(Exception? e)
    {
        for (; e is not null; e = e.InnerException)
        {
            if (e is LuaStopped stopped)
                return stopped;
        }
        return null;
    }

    private LuaResult Undo(ScriptOp.Lua op, string plugin, uint seed, string message)
    {
        _random.Seed = seed;
        return Fail(op, plugin, message + "; it changed nothing.");
    }

    private LuaResult Fail(ScriptOp.Lua op, string plugin, string message)
    {
        var problem = $"{(plugin.Length > 0 ? plugin : "?")}: {op.File} {op.Handler}: {message}";
        if (_seen.Add(problem))
        {
            _problems.Add(problem);
            Warn?.Invoke(problem);
        }
        return LuaResult.Nothing with { Problem = problem };
    }

    /// <summary>A condition's value: true 1, false or nil 0, or a whole number.</summary>
    private static bool TryValue(LuaValue returned, out int value, out string why)
    {
        why = "";
        value = 0;
        switch (returned.Type)
        {
            case LuaValueType.Nil:
                return true;
            case LuaValueType.Boolean:
                value = returned.ToBoolean() ? 1 : 0;
                return true;
            case LuaValueType.Number:
                var d = returned.Read<double>();
                if (d == Math.Floor(d) && d is >= int.MinValue and <= int.MaxValue)
                {
                    value = (int)d;
                    return true;
                }
                why = $"as a condition it returned {LuaSandbox.LuaNumber(d)}, which isn't a whole number";
                return false;
            default:
                why = $"as a condition it returned a {LuaSandbox.Name(returned)}, where a condition is true, false, nil or a whole number";
                return false;
        }
    }

    /// <summary>The handler's argument: what the op runs on, and the op's <paramref name="args"/>, a fresh table each call.</summary>
    private static LuaTable Argument(LuaCall call, IReadOnlyDictionary<string, string>? args)
    {
        var t = new LuaTable();
        t["place"] = call.Place switch
        {
            OpUse.Setup => "setup",
            OpUse.Condition => "condition",
            OpUse.Effect => "effect",
            _ => "trigger",
        };
        if (call.Event is { } name)
            t["event"] = name;
        if (call.Subject is { } subject)
            t["subject"] = subject.ToString();
        if (call.Round is { } round)
            t["round"] = round;
        if (call.Outcome != BattleOutcome.None)
            t["outcome"] = call.Outcome.ToString();
        if (call.Side is { } side)
            t["side"] = side.ToString();
        if (call.HitsTaken is { } hits)
            t["hitsTaken"] = hits;
        if (call.Striker is { } striker)
            t["striker"] = striker.ToString();
        if (call.StrikerSide is { } strikerSide)
            t["strikerSide"] = strikerSide.ToString();
        if (call.Damage is { } damage)
            t["damage"] = damage;
        if (call.Spell is { } spell)
            t["spell"] = spell.ToString();
        if (call.Text is { } text)
            t["text"] = text;
        if (call.Script is { } script)
            t["script"] = script.ToString();
        if (call.Node is { } node)
            t["node"] = node;
        if (call.Menu is { } menu)
        {
            t["menu"] = menu.Record.Id.ToString();
            if (call.Command is { } command)
                t["command"] = command;
            if (call.Share is { } share)
                t["share"] = share;
            if (call.Row is { } row)
            {
                // Counted from 1, as Lua counts, with what's in it.
                t["row"] = row + 1;
                t["values"] = RowOf(menu, call.List!, row);
            }
        }
        if (args is { Count: > 0 })
        {
            var given = new LuaTable();
            foreach (var (key, value) in args.OrderBy(a => a.Key, StringComparer.Ordinal))
                given[key] = value;
            t["args"] = given;
        }
        return t;
    }

    // ---- The API -------------------------------------------------------------------------------------------------------------

    /// <summary>The call running now, with what it has asked for so far and what it reads of its own writes.</summary>
    private sealed class Running(ScriptOp.Lua op, LuaCall call, IScriptWorld world)
    {
        public readonly LuaCall Call = call;
        public readonly IScriptWorld World = world;
        public readonly List<ScriptOp> Ops = [];
        public readonly HashSet<RecordId> Reads = [.. op.Reads ?? [], .. op.Writes ?? []];
        public readonly HashSet<RecordId> Writes = [.. op.Writes ?? []];
        public readonly Dictionary<RecordId, bool> Flags = [];
        public readonly Dictionary<RecordId, int> Items = [];
        public uint? Gold;

        /// <summary>What it has set of a menu's values, and whether that menu isn't the one that was there, as it opened or closed one.</summary>
        public readonly Dictionary<string, ScriptOp.MenuSet> MenuValues = new(StringComparer.Ordinal);
        public bool IsOtherMenu;

        /// <summary>The characters raised so far, with what was asked for done to them (<see cref="Character.NumbersCopy"/>).</summary>
        public readonly Dictionary<RecordId, Character> Raised = [];
    }

    private Running Now(LuaFunctionExecutionContext c) =>
        _running ?? throw LuaSandbox.Error(c, "the game's API is only there while a handler runs");

    /// <summary>
    /// The API's tables, as the sandbox locks them: <c>flag</c>, <c>party</c>, <c>character</c>, <c>message</c>, <c>world</c> and <c>battle</c>, named as
    /// the ops they run are.
    /// </summary>
    private Dictionary<string, LuaTable> Api()
    {
        var flag = new LuaTable
        {
            ["isSet"] = Function("flag.isSet", c =>
            {
                var id = Id(c, 0, RecordTypes.Flag, "flag.isSet", write: false);
                var now = Now(c);
                return c.Return(now.Flags.TryGetValue(id, out var set) ? set : _flags.IsSet(id));
            }),
            ["set"] = Function("flag.set", c => SetFlag(c, "flag.set", true)),
            ["clear"] = Function("flag.clear", c => SetFlag(c, "flag.clear", false)),
        };
        var party = new LuaTable
        {
            ["gold"] = Function("party.gold", c => c.Return((double)Gold(Now(c)))),
            ["addGold"] = Function("party.addGold", c =>
            {
                var amount = Amount(c, "party.addGold");
                var now = Now(c);
                Ask(c, new ScriptOp.PartyAddGold(amount));
                // As the op adds it, in 32 bits.
                now.Gold = Gold(now) + (uint)amount;
                return c.Return();
            }),
            ["takeGold"] = Function("party.takeGold", c =>
            {
                var amount = Amount(c, "party.takeGold");
                var now = Now(c);
                Ask(c, new ScriptOp.PartyTakeGold(amount));
                // The op takes nothing from a party with too little.
                if (Gold(now) >= (uint)amount)
                    now.Gold = Gold(now) - (uint)amount;
                return c.Return();
            }),
            ["hasItem"] = Function("party.hasItem", c => c.Return(Count(c, "party.hasItem") > 0)),
            ["itemCount"] = Function("party.itemCount", c => c.Return(Count(c, "party.itemCount"))),
            ["addItem"] = Function("party.addItem", c =>
            {
                var id = Id(c, 0, RecordTypes.Item, "party.addItem", write: true);
                var now = Now(c);
                Ask(c, new ScriptOp.PartyAddItem(id));
                now.Items[id] = ItemCount(now, id) + 1;
                return c.Return();
            }),
            ["takeItem"] = Function("party.takeItem", c =>
            {
                var id = Id(c, 0, RecordTypes.Item, "party.takeItem", write: true);
                var now = Now(c);
                Ask(c, new ScriptOp.PartyTakeItem(id));
                now.Items[id] = Math.Max(0, ItemCount(now, id) - 1);
                return c.Return();
            }),
        };
        var message = new LuaTable
        {
            ["show"] = Function("message.show", c =>
            {
                var text = LuaSandbox.StringArgument(c, 0, "message.show");
                Ask(c, new ScriptOp.MessageShow(text));
                return c.Return();
            }),
        };
        var world = new LuaTable
        {
            ["regate"] = Function("world.regate", c =>
            {
                Ask(c, new ScriptOp.WorldRegate());
                return c.Return();
            }),
        };
        var battle = new LuaTable
        {
            ["heal"] = Function("battle.heal", c =>
            {
                RecordId? member = Given(c, 0) ? Id(c, 0, RecordTypes.Entity, "battle.heal", write: true) : null;
                int? amount = null;
                if (Given(c, 1))
                {
                    var n = LuaSandbox.IntegerArgument(c, 1, "battle.heal");
                    if (n is < 1 or > int.MaxValue)
                        throw LuaSandbox.Error(c, $"bad argument #2 to 'battle.heal' (hit points from 1 expected, got {n})");
                    amount = (int)n;
                }
                Ask(c, new ScriptOp.BattleHeal(member, amount));
                return c.Return();
            }),
            ["lockLine"] = Function("battle.lockLine", c =>
            {
                var text = LuaSandbox.StringArgument(c, 0, "battle.lockLine");
                RecordId? speaker = Given(c, 1) ? Id(c, 1, RecordTypes.Entity, "battle.lockLine", write: false) : null;
                Ask(c, new ScriptOp.BattleLockLine(text, speaker));
                return c.Return();
            }),
            ["victoryLine"] = Function("battle.victoryLine", c =>
            {
                var text = Given(c, 0) ? LuaSandbox.StringArgument(c, 0, "battle.victoryLine") : null;
                Ask(c, new ScriptOp.BattleVictoryLine(text));
                return c.Return();
            }),
            ["spare"] = Function("battle.spare", c =>
            {
                int? wakes = null;
                if (Given(c, 0))
                {
                    var hour = LuaSandbox.IntegerArgument(c, 0, "battle.spare");
                    if (hour is < 0 or > 23)
                        throw LuaSandbox.Error(c, $"bad argument #1 to 'battle.spare' (an hour from 0 to 23 expected, got {hour})");
                    wakes = (int)hour;
                }
                Ask(c, new ScriptOp.BattleSpare(wakes));
                return c.Return();
            }),
            ["hold"] = Function("battle.hold", c =>
            {
                var frames = LuaSandbox.IntegerArgument(c, 0, "battle.hold");
                if (frames is < 0 or > int.MaxValue)
                    throw LuaSandbox.Error(c, $"bad argument #1 to 'battle.hold' (frames from 0 expected, got {frames})");
                Ask(c, new ScriptOp.BattleHold((int)frames));
                return c.Return();
            }),
            ["damage"] = Function("battle.damage", c =>
            {
                var amount = LuaSandbox.IntegerArgument(c, 0, "battle.damage");
                if (amount is < 1 or > 255)
                    throw LuaSandbox.Error(c, $"bad argument #1 to 'battle.damage' (hit points from 1 to 255 expected, got {amount})");
                Ask(c, new ScriptOp.BattleDamage((int)amount));
                return c.Return();
            }),
            ["keelOver"] = Function("battle.keelOver", c =>
            {
                Ask(c, new ScriptOp.BattleKeelOver());
                return c.Return();
            }),
            ["aura"] = Function("battle.aura", c =>
            {
                var entity = Id(c, 0, RecordTypes.Entity, "battle.aura", write: false);
                var squared = Given(c, 1) && c.GetArgument(1).ToBoolean();
                Ask(c, new ScriptOp.BattleAura(entity, squared));
                return c.Return();
            }),
            ["interrupt"] = Function("battle.interrupt", Interrupt),
            ["seek"] = Function("battle.seek", c =>
            {
                var target = Id(c, 0, RecordTypes.Entity, "battle.seek", write: false);
                Ask(c, new ScriptOp.BattleSeek(target));
                return c.Return();
            }),
        };
        return new() { ["flag"] = flag, ["party"] = party, ["character"] = Characters(), ["message"] = message, ["world"] = world, ["menu"] = Menu(), ["battle"] = battle };
    }

    /// <summary>
    /// The <c>character</c> table (docs/systems/lua.md#characters): a party member's sheet, or that of a combatant in the battle the event is in,
    /// as it stands with what the handler has asked for, and the raises. The entity is declared; its stats, skills and spells, which the
    /// handler may only come upon by walking them, needn't be.
    /// </summary>
    private LuaTable Characters() => new()
    {
        ["isPresent"] = Function("character.isPresent", c => c.Return(Find(Now(c), Id(c, 0, RecordTypes.Entity, "character.isPresent", write: false)) is not null)),
        ["hp"] = Function("character.hp", c => c.Return(Sheet(c, "character.hp").Hp)),
        ["maxHp"] = Function("character.maxHp", c => c.Return(Sheet(c, "character.maxHp").MaxHp)),
        ["protection"] = Function("character.protection", c => c.Return(Sheet(c, "character.protection").Protection)),
        ["stat"] = Function("character.stat", c => c.Return(Sheet(c, "character.stat").Stats.Modified(StatArgument(c, "character.stat")))),
        ["baseStat"] = Function("character.baseStat", c => c.Return(Sheet(c, "character.baseStat").Stats.Base(StatArgument(c, "character.baseStat")))),
        ["skills"] = Function("character.skills", c =>
        {
            var sheet = Sheet(c, "character.skills");
            return c.Return(Ids(sheet.Rules.SkillIds.Where(sheet.Skills.CanLearn).Select(s => s.Record)));
        }),
        ["skill"] = Function("character.skill", c => c.Return(Sheet(c, "character.skill").Skills.Modified(SkillArgument(c, "character.skill")))),
        ["baseSkill"] = Function("character.baseSkill", c =>
        {
            var skills = Sheet(c, "character.baseSkill").Skills;
            var skill = SkillArgument(c, "character.baseSkill");
            return c.Return(skills.CanLearn(skill) ? skills.Base(skill) : LuaValue.Nil);
        }),
        ["spells"] = Function("character.spells", c => c.Return(Ids(Sheet(c, "character.spells").Spells.Select(s => s.Spell.Id)))),
        ["spell"] = Function("character.spell", c => c.Return(Sheet(c, "character.spell").FindSpell(SpellArgument(c, "character.spell"))?.Level ?? 0)),
        ["raiseStat"] = Function("character.raiseStat", c =>
            Raise(c, "character.raiseStat", 2, (who, by) => new ScriptOp.CharacterRaiseStat(StatArgument(c, "character.raiseStat").Record) { Entity = who, By = by })),
        ["raiseSkill"] = Function("character.raiseSkill", c =>
            Raise(c, "character.raiseSkill", 2, (who, by) => new ScriptOp.CharacterRaiseSkill(SkillArgument(c, "character.raiseSkill").Record) { Entity = who, By = by })),
        ["raiseSpell"] = Function("character.raiseSpell", c =>
            Raise(c, "character.raiseSpell", 2, (who, by) => new ScriptOp.CharacterRaiseSpell(SpellArgument(c, "character.raiseSpell")) { Entity = who, By = by })),
        ["raiseProtection"] = Function("character.raiseProtection", c =>
            Raise(c, "character.raiseProtection", 1, (who, by) => new ScriptOp.CharacterRaiseProtection { Entity = who, By = by })),
    };

    /// <summary>A list of IDs, as strings, fresh for the handler.</summary>
    private static LuaTable Ids(IEnumerable<RecordId> ids)
    {
        var list = new LuaTable();
        var n = 0;
        foreach (var id in ids)
            list[++n] = id.ToString();
        return list;
    }

    /// <summary>A character's sheet as the handler sees it: with what it has raised, or the battle's, or the party member's. Null for neither.</summary>
    private static Character? Find(Running now, RecordId who) =>
        now.Raised.TryGetValue(who, out var raised) ? raised
            : now.Call.Battle is { } battle ? battle.SheetOf(who, now.Call.About)
            : now.World.Member(who);

    /// <summary>The sheet of the character the first argument names, which the op declares and who is there.</summary>
    private Character Sheet(LuaFunctionExecutionContext c, string function)
    {
        var who = Id(c, 0, RecordTypes.Entity, function, write: false);
        return Find(Now(c), who) ?? throw LuaSandbox.Error(c, Absent(who, Now(c)));
    }

    private static string Absent(RecordId who, Running now) =>
        $"{who} isn't in the party{(now.Call.Battle is null ? "" : " or the battle")}; character.isPresent asks whether one is";

    private Stat StatArgument(LuaFunctionExecutionContext c, string function) =>
        Stat.Of(Known<StatRecord>(c, Parse(c, 1, RecordTypes.Stat, function)));

    private SkillId SkillArgument(LuaFunctionExecutionContext c, string function) =>
        SkillId.Of(Known<SkillRecord>(c, Parse(c, 1, RecordTypes.Skill, function, RecordTypes.WeaponSkill)));

    private RecordId SpellArgument(LuaFunctionExecutionContext c, string function) =>
        Known<SpellRecord>(c, Parse(c, 1, RecordTypes.Spell, function));

    /// <summary>An ID some plugin has the record of: one misspelt would read as 0.</summary>
    private RecordId Known<T>(LuaFunctionExecutionContext c, RecordId id) where T : class =>
        _plugins.TryGet<T>(id) is not null ? id : throw LuaSandbox.Error(c, $"no plugin has {id}");

    /// <summary>
    /// Asks for a raise (<see cref="ScriptOp.CharacterRaise"/>) of the character the first argument names, by the argument at
    /// <paramref name="at"/>, and does it to the handler's own copy of the sheet, so it reads what it raised. Whom a raise can't change is an
    /// error: on <c>combatant.joining</c> anyone but the enemy joining, elsewhere anyone but a party member, and a member's Level.
    /// </summary>
    private int Raise(LuaFunctionExecutionContext c, string function, int at, Func<RecordId, int, ScriptOp.CharacterRaise> make)
    {
        var who = Id(c, 0, RecordTypes.Entity, function, write: true);
        var by = LuaSandbox.IntegerArgument(c, at, function);
        if (by is < 0 or > 255)
            throw LuaSandbox.Error(c, $"bad argument #{at + 1} to '{function}' (how much to raise by, from 0 to 255, expected, got {by})");
        var op = make(who, (int)by);
        var now = Now(c);
        Allow(c, op);
        var joining = now.Call.Battle?.Joining;
        if (joining is not null ? joining.Entity != who : now.World.Member(who) is null)
            throw LuaSandbox.Error(c, joining is not null ? $"on combatant.joining {function} raises only the enemy joining, {joining.Entity}, not {who}"
                : $"{who} isn't in the party, whose members alone {function} raises");
        if (joining is null && ScriptOps.RaisesLevel(op))
            throw LuaSandbox.Error(c, "a member's Level follows their experience, so character.raiseStat can't raise it");
        // By nothing is nothing, as a handler's sums may come to.
        if (by == 0)
            return c.Return();
        now.Ops.Add(op);
        if (!now.Raised.TryGetValue(who, out var sheet))
            now.Raised[who] = sheet = (joining ?? now.World.Member(who)!).NumbersCopy();
        sheet.Raise(op, _plugins.TryGet<SpellRecord>);
        return c.Return();
    }

    /// <summary>
    /// <c>battle.interrupt([how])</c>: <c>how</c> a table of <c>text</c>, <c>frames</c> and <c>entity</c>, as the op's fields
    /// (<see cref="ScriptOp.BattleInterrupt"/>), or nothing to end it at once. Another key is an error, so a misspelt one isn't passed over.
    /// </summary>
    private int Interrupt(LuaFunctionExecutionContext c)
    {
        var end = new ScriptOp.BattleInterrupt();
        if (Given(c, 0))
        {
            if (!c.GetArgument(0).TryRead<LuaTable>(out var how))
                throw LuaSandbox.Error(c, $"bad argument #1 to 'battle.interrupt' (a table of text, frames and entity expected, got {LuaSandbox.Name(c.GetArgument(0))})");
            foreach (var (key, value) in how)
            {
                end = key.TryRead<string>(out var name) ? name switch
                {
                    "text" when value.TryRead<string>(out var text) => end with { Text = text },
                    "frames" when value.TryRead<double>(out var n) && n == Math.Floor(n) && n is >= 0 and <= int.MaxValue => end with { Frames = (int)n },
                    "entity" => end with { Entity = Declared(c, Parse(c, value, "entity in argument #1", "battle.interrupt", RecordTypes.Entity), write: false) },
                    "text" => throw LuaSandbox.Error(c, $"bad argument #1 to 'battle.interrupt' (its text is a string, got {LuaSandbox.Name(value)})"),
                    "frames" => throw LuaSandbox.Error(c, "bad argument #1 to 'battle.interrupt' (its frames are a whole number from 0)"),
                    _ => throw LuaSandbox.Error(c, $"bad argument #1 to 'battle.interrupt' (it has no {name}: a table of text, frames and entity expected)"),
                } : throw LuaSandbox.Error(c, "bad argument #1 to 'battle.interrupt' (a table of text, frames and entity expected, got a list)");
            }
            if (end is { Text: not null, Frames: null })
                throw LuaSandbox.Error(c, "bad argument #1 to 'battle.interrupt' (with no frames the battle leaves at once, so its text would never be seen)");
        }
        Ask(c, end);
        return c.Return();
    }

    /// <summary>Whether argument <paramref name="i"/> is given, and not nil.</summary>
    private static bool Given(LuaFunctionExecutionContext c, int i) => i < c.ArgumentCount && c.GetArgument(i).Type != LuaValueType.Nil;

    private static LuaFunction Function(string name, Func<LuaFunctionExecutionContext, int> body) =>
        new(name, (c, ct) => new ValueTask<int>(body(c)));

    private int SetFlag(LuaFunctionExecutionContext c, string name, bool value)
    {
        var id = Id(c, 0, RecordTypes.Flag, name, write: true);
        var now = Now(c);
        Ask(c, value ? new ScriptOp.FlagSet(id) : new ScriptOp.FlagClear(id));
        // Only a plain flag takes a write, as the op finds.
        if (_flags.IsWritable(id))
            now.Flags[id] = value;
        return c.Return();
    }

    private uint Gold(Running now) => now.Gold ?? now.World.Gold;

    private static int ItemCount(Running now, RecordId item) => now.Items.TryGetValue(item, out var count) ? count : now.World.ItemCount(item);

    private int Count(LuaFunctionExecutionContext c, string name)
    {
        var id = Id(c, 0, RecordTypes.Item, name, write: false);
        return ItemCount(Now(c), id);
    }

    /// <summary>
    /// Asks for an op, refusing it where the handler's place doesn't allow it, as validation refuses it in a trigger or a node there: the same
    /// rules (<see cref="ScriptOp.Use"/>) for an op from Lua as for one written in the record.
    /// </summary>
    private void Ask(LuaFunctionExecutionContext c, ScriptOp op)
    {
        Allow(c, op);
        Now(c).Ops.Add(op);
    }

    /// <summary>Refuses an op the handler's place doesn't allow.</summary>
    private void Allow(LuaFunctionExecutionContext c, ScriptOp op)
    {
        var now = Now(c);
        if ((op.Use & now.Call.Place) == 0)
            throw LuaSandbox.Error(c, $"{op.Name} can't run in {now.Call.Where}");
        if (now.Call.InBattle && (op.Use & OpUse.InBattle) == 0)
            throw LuaSandbox.Error(c, $"{op.Name} can't run in {now.Call.Where}: it would change what the battle plays with");
        if (BattleEvents.Refuses(op, now.Call.Event) is { } refused)
            throw LuaSandbox.Error(c, refused);
    }

    /// <summary>A record's ID, of the type given, that the op declares the handler touches.</summary>
    private RecordId Id(LuaFunctionExecutionContext c, int i, string type, string function, bool write) =>
        Declared(c, Parse(c, i, type, function), write);

    /// <summary>An ID the op declares the handler touches.</summary>
    private RecordId Declared(LuaFunctionExecutionContext c, RecordId id, bool write)
    {
        var now = Now(c);
        if (!(write ? now.Writes : now.Reads).Contains(id))
            throw LuaSandbox.Error(c, write
                ? $"{id} isn't among the lua op's writes, so the handler can't change it"
                : $"{id} isn't among the lua op's reads or writes, so the handler can't read it");
        return id;
    }

    /// <summary>A record's ID, of the type given, or of <paramref name="orType"/>.</summary>
    private static RecordId Parse(LuaFunctionExecutionContext c, int i, string type, string function, string? orType = null) =>
        Parse(c, i < c.ArgumentCount ? c.GetArgument(i) : LuaValue.Nil, $"argument #{i + 1}", function, type, orType);

    private static RecordId Parse(LuaFunctionExecutionContext c, LuaValue value, string where, string function, string type, string? orType = null)
    {
        if (!value.TryRead<string>(out var text))
            throw LuaSandbox.Error(c, $"bad {where} to '{function}' (a {type}'s ID expected, got {LuaSandbox.Name(value)})");
        if (!RecordId.TryParse(text, out var id, out var error))
            throw LuaSandbox.Error(c, $"bad {where} to '{function}' (\"{text}\" isn't a record ID: {error})");
        if (id.Type != type && id.Type != orType)
            throw LuaSandbox.Error(c, $"bad {where} to '{function}' (a {type}'s ID expected, got {id})");
        return id;
    }

    /// <summary>An amount of gold: a whole number from 0, as the ops take.</summary>
    private static int Amount(LuaFunctionExecutionContext c, string function)
    {
        var amount = LuaSandbox.IntegerArgument(c, 0, function);
        if (amount is < 0 or > int.MaxValue)
            throw LuaSandbox.Error(c, $"bad argument #1 to '{function}' (an amount from 0 to {int.MaxValue:N0} expected, got {amount})");
        return (int)amount;
    }
}
