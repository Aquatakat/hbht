using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Rom.Db;
using HBHT.Rom.Text;
using HBHT.Rom.Engine;
using HBHT.Rom.Maps;
using HBHT.Rom.Quests;

namespace HBHT.Rom.Import;

/// <summary>
/// The base game's triggers (roadmap 2.10): what the original's engine code does when a new game begins, a cut-scene's
/// script ends, a cinematic ends, a battle ends, the party camps, a cheat code is typed, the first spell is trained, the first
/// potion is gained and a journal entry is told, as records a plugin can change. docs/systems/events.md has each with its address.
/// </summary>
internal static class TriggerImporter
{
    /// <summary>The opening's cut-scene: Borg13 0x0362 (number 1004), from its script object in Overworld I08's Borg9.</summary>
    internal const int OpeningScript = 0x0362, OpeningMap = 0x0FDB;

    /// <summary>The cinematics by their place in the table.</summary>
    internal const int Opening = 0, Shadow = 1, Roog = 2, Ending = 3;

    /// <summary>The flag Roog's cinematic waits on as the Rooughah scene ends (<c>CutScene.Free</c>'s kind 3).</summary>
    internal const int RoogFlag = 3442;

    /// <summary>
    /// The flags the first spell learnt at a trainer and the first potion gained in a shop or loot set, each the once its help
    /// shows (<c>WidgetSpellTrain::Purchase</c>, flag <c>0xE1B</c>; <c>WidgetBarter::AFunc</c>, <c>0xE1C</c>).
    /// </summary>
    internal const int FirstSpellFlag = 3611, FirstPotionFlag = 3612;

    /// <summary>Their help, lines of the Common string table, which the parchment shows (<c>WidgetMenuPrompt</c>).</summary>
    internal const int FirstSpellHelp = 497, FirstPotionHelp = 521;

    public static void Import(ImportContext ctx)
    {
        ctx.Report("Triggers");
        var common = ctx.Db.Strings[RomStringTable.Common];
        var messages = new Messages(DialogueText.Unescape(common[FirstSpellHelp]), DialogueText.Unescape(common[FirstPotionHelp]),
            MenuTables.Text(ctx.Rom, CodeTable.JournalNotice));
        var chunks = ctx.ChunkRecords ?? throw new InvalidOperationException("The triggers are built after the chunks.");
        var cheats = ctx.Db.Strings[RomStringTable.Cheats].Select(DialogueText.Unescape).ToList();
        ctx.WriteRecords("triggers.json",
            BuildTriggers(ctx.Engine, WorldImporter.FirstScriptObject(ctx.Chunks, ctx.Archive, OpeningMap, OpeningScript), messages, chunks, cheats,
                CombatImporter.SparedLine(ctx.Db)));
        ctx.WriteLua(GoblinAmbushLua, Lua(GoblinAmbushLua));
    }

    /// <summary>The Goblin Ambush's handlers (<c>Import/Lua/goblin-ambush.lua</c>), the port's own code, which the base plugin's triggers call.</summary>
    internal const string GoblinAmbushLua = "goblin-ambush.lua";

    /// <summary>A Lua file the importer copies into the base plugin as it is, with Unix line ends whatever the checkout's.</summary>
    internal static string Lua(string name)
    {
        using var stream = typeof(TriggerImporter).Assembly.GetManifestResourceStream($"HBHT.Rom.Import.Lua.{name}")
            ?? throw new InvalidOperationException($"The importer has no Lua file {name}.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }

    /// <summary>What the triggers on the help and the notice show.</summary>
    internal sealed record Messages(string FirstSpell, string FirstPotion, string JournalEntry);

    /// <summary>
    /// The triggers, numbered from 0: a new game's opening cinematic and its script after it, each script-endings table
    /// entry (<c>CutScene.Free</c>'s kinds: the game over, Roog's cinematic with its flag, the ending's), Roog's True Name
    /// after his cinematic, the ending's credits after its, the first spell's and first potion's help, each shown while its
    /// flag is clear, which it sets, the journal's notice, and then the Goblin Ambush's end and the Shadow's cinematic after a
    /// merge, the camp scenes, the cheats, and the Goblin Ambush's handlers on its battle's events. Those added later come last, so the
    /// numbers a plugin patches stay.
    /// </summary>
    /// <param name="openingObject">The script object the opening's cut-scene starts from.</param>
    /// <param name="chunks">The chunks, whose camp scenes are started by triggers on <c>camp.started</c>. None writes none.</param>
    /// <param name="cheats">The Cheats string table, the codes and the two hints. None writes no cheats.</param>
    /// <param name="sparedLine">The line Alaron says as the party falls in the Goblin Ambush, the combat strings' <c>0x74</c>.</param>
    internal static List<TriggerRecord> BuildTriggers(EngineTables tables, RecordId openingObject, Messages messages,
        IReadOnlyList<ChunkRecord>? chunks = null, IReadOnlyList<string>? cheats = null, string sparedLine = "")
    {
        var cinematic = (int n) => RecordId.Decimal(RecordTypes.Cinematic, n);
        var triggers = new List<(string On, RecordId? Subject, IReadOnlyList<ScriptOp>? If, IReadOnlyList<ScriptOp> Do)>
        {
            ("game.started", null, null, [new ScriptOp.CinematicPlay(cinematic(Opening))]),
            ("cinematic.ended", cinematic(Opening), null, [new ScriptOp.StartScript(openingObject)]),
        };
        foreach (var (script, ending) in tables.ScriptEndings.OrderBy(e => e.Key))
        {
            var subject = RecordId.Hex(RecordTypes.Script, script);
            triggers.Add(ending switch
            {
                ScriptEnding.GameOver => ("script.ended", subject, null, [new ScriptOp.GameOver()]),
                ScriptEnding.RoogCinematic => ("script.ended", subject,
                    [new ScriptOp.CheckFlag(DbRecordIds.Flag(RoogFlag))],
                    [new ScriptOp.CinematicPlay(cinematic(Roog))]),
                ScriptEnding.EndingCinematic => ("script.ended", subject, null, [new ScriptOp.CinematicPlay(cinematic(Ending))]),
                _ => throw new InvalidDataException($"Script {script} has an ending no trigger carries."),
            });
        }
        triggers.Add(("cinematic.ended", cinematic(Roog), null, [new ScriptOp.PartyLearnTrueName(DbRecordIds.Required(new ItemId(Alaron)))]));
        triggers.Add(("cinematic.ended", cinematic(Ending), null, [new ScriptOp.CreditsRoll(Final: true)]));
        var clear = (int flag) => new ScriptOp.CheckFlag(DbRecordIds.Flag(flag)) { Between = new ScriptRange(0, 0) };
        triggers.Add(("spell.trained", null, [clear(FirstSpellFlag)],
            [new ScriptOp.FlagSet(DbRecordIds.Flag(FirstSpellFlag)), new ScriptOp.MessageShow(messages.FirstSpell)]));
        triggers.Add(("item.gained", null, [new ScriptOp.CheckSubjectKind(ItemKind.Potion), clear(FirstPotionFlag)],
            [new ScriptOp.FlagSet(DbRecordIds.Flag(FirstPotionFlag)), new ScriptOp.MessageShow(messages.FirstPotion)]));
        triggers.Add(("journal.added", null, null, [new ScriptOp.MessageShow(messages.JournalEntry)]));
        // Combat.Exit (0x80023060): the Goblin Ambush's end, however it ends, before the effects come off; then
        // Combat.StateShadowMerge's game mode 0xE, the Shadow's cinematic.
        var alaron = DbRecordIds.Required(new ItemId(Alaron));
        triggers.Add(("battle.ended", DbRecordIds.Flag(CombatImporter.GoblinAmbush), null,
        [
            new ScriptOp.PartyRestoreStat(RecordId.Decimal(RecordTypes.Stat, Strength)),
            new ScriptOp.FlagSet(DbRecordIds.Flag(CombatImporter.GoblinAmbushEnded)),
            new ScriptOp.TrekReturnTo(MapImporter.ChunkId(MapSet.MiscInteriors, 5, 3), CombatImporter.OrianasHut, CombatImporter.OrianasHutHeading),
            new ScriptOp.PartyHeal(alaron),
        ]));
        triggers.Add(("battle.ended", null, [new ScriptOp.CheckOutcome(BattleOutcome.Merged)], [new ScriptOp.CinematicPlay(cinematic(Shadow))]));
        // dialoug_ref_obj_func (0x80004b0c): as the party camps, with the check flag set, the first script object in the player's chunk,
        // in its map's order, whose flag A is one of the camp scenes' (Camp_CheckDialougFlags) and holds starts, however far it is.
        var scenes = tables.CampDialogueFlags.Select(f => DbRecordIds.Flag(f)).ToHashSet();
        foreach (var chunk in chunks ?? [])
        {
            foreach (var scene in chunk.Objects.OfType<ScriptObject>())
            {
                if (scene.Enabled is not { } gate || !scenes.Contains(gate.Flag))
                    continue;
                triggers.Add(("camp.started", chunk.Id,
                    [new ScriptOp.CheckFlag(gate.Flag) { Between = gate.Inverted ? new ScriptRange(0, 0) : null }],
                    [new ScriptOp.StartScript(chunk.ObjectId(scene.Index))]));
            }
        }
        if (cheats is not null)
            triggers.AddRange(Cheats(cheats));
        triggers.AddRange(GoblinAmbush(sparedLine));
        return [.. triggers.Select((t, i) => new TriggerRecord(RecordId.Decimal(RecordTypes.Trigger, i), t.On, t.Subject, t.If, t.Do))];
    }

    /// <summary>
    /// The cheats a trigger carries (<c>Cheats.Check</c>, <c>0x8003E940</c>, and its handlers), each on <c>cheat.entered</c> with the code
    /// typed, a line of the Cheats string table: <c>!slashing</c> sets 3673 and <c>!darkside</c> 3675, again and again
    /// (<c>Cheats.Slashing</c> <c>0x8003ED24</c>, <c>Cheats.Darkside</c> <c>0x8003ED48</c>); <c>!cheater</c> gives each member 500,000
    /// experience and <c>!bingo</c> the party 100,000 gold, each once, by its flag (<c>Cheats.Cheater</c> <c>0x8003EE28</c>, 3693;
    /// <c>Cheats.Bingo</c> <c>0x8003EFA4</c>, 3694); <c>Keepbusy</c> and <c>Imadoofus</c> each show the line after it, which names the other
    /// (<c>Cheats.Keepbusy</c> <c>0x8003F030</c>, <c>Cheats.Imadoofus</c> <c>0x8003F094</c>). The toggles, the model swaps and
    /// <c>!version</c> (lines 0–2, 5–7, 16) aren't ported; <c>!gene</c> and <c>!gotmilk</c> (14, 15) are no codes in 1.0.
    /// </summary>
    internal static IEnumerable<(string On, RecordId? Subject, IReadOnlyList<ScriptOp>? If, IReadOnlyList<ScriptOp> Do)> Cheats(IReadOnlyList<string> lines)
    {
        var typed = (int line) => new ScriptOp.CheckName(lines[line]);
        var clear = (int flag) => new ScriptOp.CheckFlag(DbRecordIds.Flag(flag)) { Between = new ScriptRange(0, 0) };
        var set = (int flag) => new ScriptOp.FlagSet(DbRecordIds.Flag(flag));
        yield return ("cheat.entered", null, [typed(3)], [set(3673)]);
        yield return ("cheat.entered", null, [typed(4)], [set(3675)]);
        yield return ("cheat.entered", null, [typed(8), clear(3693)], [set(3693), new ScriptOp.PartyAddExperience(null, 500000)]);
        yield return ("cheat.entered", null, [typed(9), clear(3694)], [set(3694), new ScriptOp.PartyAddGold(100000)]);
        yield return ("cheat.entered", null, [typed(10)], [new ScriptOp.MessageShow(lines[11])]);
        yield return ("cheat.entered", null, [typed(12)], [new ScriptOp.MessageShow(lines[13])]);
    }

    /// <summary>
    /// The Goblin Ambush's one-offs, which 1.0 keys by its encounter flag, 978 (<c>Combat.Init</c>, <c>0x80022D1C</c>; <c>Combat.NonLethal</c>,
    /// <c>0x800DA0DC</c>; <c>TurnOrder.Victory</c>, <c>0x8006A804</c>; <c>Combat.StateDefeat</c>, <c>0x80022590</c>): a trigger on each of its
    /// battle's events that calls its handler in <see cref="GoblinAmbushLua"/>, which heals Alaron as it begins, keeps a win quiet, and
    /// spares a loss, held 120 frames under <paramref name="sparedLine"/>, waking the party at 6:00 the next day.
    /// </summary>
    internal static IEnumerable<(string On, RecordId? Subject, IReadOnlyList<ScriptOp>? If, IReadOnlyList<ScriptOp> Do)> GoblinAmbush(string sparedLine)
    {
        var ambush = DbRecordIds.Flag(CombatImporter.GoblinAmbush);
        var handler = (string name) => new ScriptOp.Lua($"{RecordId.BaseNamespace}:{GoblinAmbushLua}", name);
        yield return (BattleEvents.Started, ambush, null, [handler("started")]);
        yield return (BattleEvents.Won, ambush, null, [handler("won")]);
        yield return (BattleEvents.Lost, ambush, null, [handler("lost") with
        {
            Reads = [DbRecordIds.Required(new ItemId(Alaron))],
            Args = new Dictionary<string, string> { ["line"] = sparedLine },
        }]);
    }

    /// <summary>Alaron's entity, who gains his True Name.</summary>
    private const ushort Alaron = 0x023F;

    /// <summary>Strength's stat record, which the Goblin Ambush's end gives back.</summary>
    private const int Strength = 4;
}
