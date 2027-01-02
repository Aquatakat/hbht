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
                CombatImporter.SparedLine(ctx.Db), CombatImporter.CombatLine(ctx.Db, CombatImporter.DissipatesLine), VersionText(ctx.Rom)));
        ctx.WriteLua(ShadowMergeLua);
    }

    /// <summary>What Alaron gains as the Shadow merges with him (<c>Import/Lua/shadow-merge.lua</c>), the port's own code, which a trigger on <c>battle.ending</c> calls.</summary>
    internal const string ShadowMergeLua = "shadow-merge.lua";

    /// <summary>
    /// The flag the merge sets (<c>Combat.MergeShadow</c>, <c>0x800675C0</c>), and the done flag of the Shadow's cinematic, which 1.0 plays as the
    /// merged battle ends: the first set and the second still clear is the battle they merged in.
    /// </summary>
    internal const int MergedFlag = 566, ShadowCinematicDone = 569;

    /// <summary>What the triggers on the help and the notice show.</summary>
    internal sealed record Messages(string FirstSpell, string FirstPotion, string JournalEntry);

    /// <summary>
    /// The triggers, numbered from 0: a new game's opening cinematic and its script after it, each script-endings table
    /// entry (<c>CutScene.Free</c>'s kinds: the game over, Roog's cinematic with its flag, the ending's), Roog's True Name
    /// after his cinematic, the ending's credits after its, the first spell's and first potion's help, each shown while its
    /// flag is clear, which it sets, the journal's notice, and then the Goblin Ambush's end and the Shadow's cinematic after a
    /// merge, the camp scenes, the cheats, the Goblin Ambush's one-offs on its battle's events, and the Shadow's. Those added later come last, so the
    /// numbers a plugin patches stay.
    /// </summary>
    /// <param name="openingObject">The script object the opening's cut-scene starts from.</param>
    /// <param name="chunks">The chunks, whose camp scenes are started by triggers on <c>camp.started</c>. None writes none.</param>
    /// <param name="cheats">The Cheats string table, the codes and the two hints. None writes no cheats.</param>
    /// <param name="sparedLine">The line Alaron says as the party falls in the Goblin Ambush, the combat strings' <c>0x74</c>.</param>
    /// <param name="dissipates">What the Shadow's vanishing shows, the combat strings' <c>0xF0</c>.</param>
    /// <param name="version">What <c>!version</c> shows (<see cref="VersionText"/>).</param>
    internal static List<TriggerRecord> BuildTriggers(EngineTables tables, RecordId openingObject, Messages messages,
        IReadOnlyList<ChunkRecord>? chunks = null, IReadOnlyList<string>? cheats = null, string sparedLine = "", string dissipates = "", string version = "")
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
        triggers.Add(("battle.ended", null,
            [new ScriptOp.CheckOutcome(BattleOutcome.Interrupted), new ScriptOp.CheckFlag(DbRecordIds.Flag(MergedFlag)), clear(ShadowCinematicDone)],
            [new ScriptOp.CinematicPlay(cinematic(Shadow))]));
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
        triggers.AddRange(ShadowRules(tables, dissipates));
        if (cheats is not null)
            triggers.AddRange(Toggles(cheats, version));
        return [.. triggers.Select((t, i) => new TriggerRecord(RecordId.Decimal(RecordTypes.Trigger, i), t.On, t.Subject, t.If, t.Do))];
    }

    /// <summary>
    /// The cheats a trigger carries (<c>Cheats.Check</c>, <c>0x8003E940</c>, and its handlers), each on <c>cheat.entered</c> with the code
    /// typed, a line of the Cheats string table: <c>!slashing</c> sets 3673 and <c>!darkside</c> 3675, again and again
    /// (<c>Cheats.Slashing</c> <c>0x8003ED24</c>, <c>Cheats.Darkside</c> <c>0x8003ED48</c>); <c>!cheater</c> gives each member 500,000
    /// experience and <c>!bingo</c> the party 100,000 gold, each once, by its flag (<c>Cheats.Cheater</c> <c>0x8003EE28</c>, 3693;
    /// <c>Cheats.Bingo</c> <c>0x8003EFA4</c>, 3694); <c>Keepbusy</c> and <c>Imadoofus</c> each show the line after it, which names the other
    /// (<c>Cheats.Keepbusy</c> <c>0x8003F030</c>, <c>Cheats.Imadoofus</c> <c>0x8003F094</c>). The toggles and <c>!version</c>
    /// (lines 0–2, 16) are <see cref="Toggles"/>, and the model swaps (5–7) aren't ported; <c>!gene</c> and <c>!gotmilk</c> (14, 15) are no codes in 1.0.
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
    /// The cheats that change how people look and what the player can do: <c>!balloon</c> has heads at twice their size and <c>!bigw</c> what's held
    /// (<c>Cheats.ToggleBalloon</c>, <c>0x8003ECD0</c>, and <c>ToggleBigWeapons</c>, <c>0x8003ECEC</c>; 2 at <c>0x800CDC08</c> and <c>0x800CDBE4</c>), <c>!flea</c> has Alaron at a quarter of his and jumping
    /// (<c>Cheats.ToggleFlea</c>, <c>0x8003ED08</c>; 0.25 at <c>0x800CDBF4</c>), each until it's typed again, and <c>!version</c> says the game's version and shows where the player is (<c>Cheats.Version</c>,
    /// <c>0x8003F0F8</c>), which typed again it no longer does, the port's. 1.0's heads are Alaron's alone, the only one drawn apart from its body; the port's are everyone's.
    /// </summary>
    internal static IEnumerable<(string On, RecordId? Subject, IReadOnlyList<ScriptOp>? If, IReadOnlyList<ScriptOp> Do)> Toggles(IReadOnlyList<string> lines, string version)
    {
        var typed = (string code) => new ScriptOp.CheckName(lines.First(l => l == code));
        yield return ("cheat.entered", null, [typed("!balloon")], [new ScriptOp.BodySize(Head: 2, Toggle: true)]);
        yield return ("cheat.entered", null, [typed("!bigw")], [new ScriptOp.BodySize(Held: 2, Toggle: true)]);
        yield return ("cheat.entered", null, [typed("!flea")],
            [new ScriptOp.BodySize(DbRecordIds.Required(new ItemId(Alaron)), Scale: 0.25f, Toggle: true), new ScriptOp.PlayerJump(Toggle: true)]);
        yield return ("cheat.entered", null, [typed("!version")], [new ScriptOp.MessageShow(version), new ScriptOp.WorldShowPlace(Toggle: true)]);
    }

    /// <summary>What <c>!version</c> says: the version, and the date and time it was compiled. 1.0's last line, the size of its code, is left out, as the port has none of it.</summary>
    internal static string VersionText(RomImage rom)
    {
        var parts = System.Text.Encoding.ASCII.GetString(rom.Table(CodeTable.VersionText)).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        // An edited ROM may have put words of its own there.
        if (parts.Length < 3)
            return string.Concat(parts);
        return string.Join('\n', parts[0].Split('\n').Where(l => !l.Contains("%lu", StringComparison.Ordinal))).Replace("%s-%s", $"{parts[1]}-{parts[2]}", StringComparison.Ordinal);
    }

    /// <summary>
    /// The Goblin Ambush's one-offs, which 1.0 keys by its encounter flag, 978, as triggers on its battle's events. <c>Combat.Init</c>
    /// (<c>0x80022D1C</c>) heals the party's first member as it begins, and <c>TurnOrder.Victory</c> (<c>0x8006A804</c>) writes no victory
    /// line. <c>Combat.NonLethal</c> (<c>0x800DA0DC</c>) spares a loss, and once faded out the party wakes at 6:00 the next day, whatever
    /// the hour (<c>Combat.StateDefeat</c>, <c>0x80022590</c>, through <c>World.SetDate</c>, <c>0x8007B914</c>); <c>Combat.StateDefeatWait</c>
    /// (<c>0x80022998</c>) holds the field 120 frames before the fade. Where the party fell (<c>TurnOrder.Defeat</c>, <c>0x8006A780</c>),
    /// Alaron's words, <paramref name="sparedLine"/>, are held over the party's line under his portrait; where the leader's death lost it
    /// (<c>TurnOrder.Advance</c>), which <c>battle.lost</c> is then about, no line is written, so that trigger asks that the event be
    /// about no party member. Last, its hold on Alaron (<c>Combatant.ShadowFightTrick</c>, <c>0x80065DCC</c>, from
    /// <c>Combatant.ExecuteAction</c> as a blow with damage is about to land, for encounter flag 978 and his entity): every blow on him takes
    /// 1 hit point, with the line that says so, and the second (<c>Combat.ShadowTurnsLeft</c>, <c>0x800D94CE</c>, 2 from <c>Combat.Init</c>
    /// and counted down to 0) keels him over, his Strength 0, which <c>Combat.ApplyHit</c> (<c>0x80021930</c>) plays as a fall. The count
    /// is a byte that wraps after 0, so no later blow keels him over again.
    /// </summary>
    internal static IEnumerable<(string On, RecordId? Subject, IReadOnlyList<ScriptOp>? If, IReadOnlyList<ScriptOp> Do)> GoblinAmbush(string sparedLine)
    {
        var ambush = DbRecordIds.Flag(CombatImporter.GoblinAmbush);
        yield return (BattleEvents.Started, ambush, null, [new ScriptOp.BattleHeal()]);
        yield return (BattleEvents.Won, ambush, null, [new ScriptOp.BattleVictoryLine()]);
        yield return (BattleEvents.Lost, ambush, null, [new ScriptOp.BattleSpare(6), new ScriptOp.BattleHold(120)]);
        yield return (BattleEvents.Lost, ambush, [new ScriptOp.CheckSubjectSide(BattleSide.Party) { Between = new ScriptRange(0, 0) }],
            [new ScriptOp.BattleLockLine(sparedLine, DbRecordIds.Required(new ItemId(Alaron)))]);
        var alaron = DbRecordIds.Required(new ItemId(Alaron));
        var inAmbush = new ScriptOp.CheckEncounter(ambush);
        yield return (BattleEvents.BlowLanding, alaron, [inAmbush], [new ScriptOp.BattleDamage(1)]);
        yield return (BattleEvents.BlowLanding, alaron, [inAmbush, new ScriptOp.CheckHitsTaken { Between = new ScriptRange(KeelOverHits - 1, KeelOverHits - 1) }],
            [new ScriptOp.BattleKeelOver()]);
    }

    /// <summary>
    /// The Shadow's rules, which 1.0 keys by its slot in any battle it's in and the Horn of Kynon (<c>Combat.PartyHasHorn</c>,
    /// <c>0x80023AA4</c>, tested afresh at each use; the triggers test it at each event, the same while nothing gives or takes it
    /// mid-battle), as triggers on the battle's events over its entity's aura and touch (<see cref="CombatImporter.ShadowAura"/>).
    /// With the Horn, as it joins: its base Dexterity raised to 30 (<c>Combatant.Init</c>, <c>0x8005EAE0</c>), and its walk set at Alaron
    /// (<c>EnemyAI.RunStyle</c>, <c>0x80059628</c>). At each round's end while it stands (<c>Combat.ShadowAura</c>, <c>0x80023AD0</c>, first
    /// in <c>TurnOrder.EndRound</c>): without the Horn, after four round ends it vanishes at the fifth (the count's <c>sltiu v1, 4</c>, which
    /// only counts while the Horn isn't carried), and before then its aura hurts squared; with it, its aura hurts. Its body touching
    /// Alaron's (<c>Combat.CheckShadowMerge</c>, <c>0x80023884</c>) and its aura about to fell someone both end the battle
    /// (<c>Combat.ShadowDissipates</c>, <c>0x800239B4</c>): with the Horn it merges into him (state 17), without it vanishes (state 29),
    /// <paramref name="dissipates"/> shown and the field held to the 60th frame. Last, what Alaron gains by the merge from the Shadow's sheet
    /// (<c>Combat.MergeShadow</c>, <c>0x800675C0</c>, on state 17's first frame): the handler in <see cref="ShadowMergeLua"/>, on
    /// <c>battle.ending</c>, fired on that frame as the battle leaves. The cinematic after a merge is trigger 13's.
    /// </summary>
    internal static IEnumerable<(string On, RecordId? Subject, IReadOnlyList<ScriptOp>? If, IReadOnlyList<ScriptOp> Do)> ShadowRules(EngineTables tables, string dissipates)
    {
        var shadow = CombatImporter.EntityAt(tables, CombatImporter.ShadowPlace);
        var alaron = CombatImporter.EntityAt(tables, CombatImporter.AlaronPlace);
        var horn = RecordId.Hex(RecordTypes.Item, CombatImporter.HornOfKynon);
        var carried = new ScriptOp.CheckItem(horn);
        var notCarried = new ScriptOp.CheckItem(horn) { Between = new ScriptRange(0, 0) };
        var standing = new ScriptOp.CheckEnemy(shadow) { Between = new ScriptRange(1) };
        var vanish = new ScriptOp.BattleInterrupt { Text = dissipates, Frames = CombatImporter.ShadowVanishFrames, Entity = shadow };
        var merge = new ScriptOp.BattleInterrupt { Entity = shadow };
        var rounds = CombatImporter.ShadowVanishRounds;
        yield return (BattleEvents.Joining, shadow, [carried],
            [new ScriptOp.CharacterRaiseStat(RecordId.Decimal(RecordTypes.Stat, Dexterity)) { To = CombatImporter.ShadowDexterity }, new ScriptOp.BattleSeek(alaron)]);
        yield return (BattleEvents.RoundEnding, null, [standing, notCarried, new ScriptOp.CheckRound { Between = new ScriptRange(rounds + 1) }], [vanish]);
        yield return (BattleEvents.RoundEnding, null, [standing, carried], [new ScriptOp.BattleAura(shadow)]);
        yield return (BattleEvents.RoundEnding, null, [standing, notCarried, new ScriptOp.CheckRound { Between = new ScriptRange(1, rounds) }],
            [new ScriptOp.BattleAura(shadow, Squared: true)]);
        yield return (BattleEvents.Touching, shadow, [carried], [merge]);
        yield return (BattleEvents.Touching, shadow, [notCarried], [vanish]);
        yield return (BattleEvents.AuraOverwhelming, shadow, [carried], [merge]);
        yield return (BattleEvents.AuraOverwhelming, shadow, [notCarried], [vanish]);
        yield return (BattleEvents.Ending, null, [new ScriptOp.CheckOutcome(BattleOutcome.Interrupted), standing, carried],
            [new ScriptOp.Lua($"{RecordId.BaseNamespace}:{ShadowMergeLua}", "merge") { Reads = [shadow], Writes = [alaron, DbRecordIds.Flag(MergedFlag)] }]);
    }

    /// <summary>Dexterity's stat record, which the Shadow is made quick in with the Horn.</summary>
    private const int Dexterity = 2;

    /// <summary>The Goblin Ambush's blows on Alaron, the last of which keels him over (<c>Combat.ShadowTurnsLeft</c>'s 2, <c>Combat.Init</c>).</summary>
    private const int KeelOverHits = 2;

    /// <summary>Alaron's entity, who gains his True Name and says the Goblin Ambush's spared line.</summary>
    private const ushort Alaron = 0x023F;

    /// <summary>Strength's stat record, which the Goblin Ambush's end gives back.</summary>
    private const int Strength = 4;
}
