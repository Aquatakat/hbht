using HBHT.Core.Characters;
using HBHT.Core.Chunks;
using HBHT.Core.Combat;
using HBHT.Core.Items;
using HBHT.Core.MapObjects;
using HBHT.Core.Scripts;
using HBHT.Core.Trek;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core;

/// <summary>What carries out the game's transitions: the runtime, the editor or a test.</summary>
public interface ITransitionHost
{
    /// <summary>The game moves on as <paramref name="next"/> says; the rules it takes have already been carried out.</summary>
    void Transition(Transition next);
}

/// <summary>
/// Where the game goes as a mode, a menu or a script ends (ADR 0019): a window to open, a battle to start, a mode to show
/// or a word to say. The core decides each and carries out its rules, such as the hours a rest passes, and hands it to
/// the host in order (<see cref="ITransitionHost.Transition"/>), which shows it. <see cref="GameSession"/> and
/// <see cref="TrekLoop"/> send them.
/// </summary>
public abstract record Transition
{
    private Transition()
    {
    }

    /// <summary>A shop opens on the party, opened by <see cref="Items.Shop.Open"/>: the pause menu in its barter state (<c>InitShop</c>).</summary>
    public sealed record OpenShop(Shop Shop) : Transition;

    /// <summary>Training opens at a trainer: the pause menu in its training state (<c>init_skill_trainer</c>).</summary>
    public sealed record OpenTraining(Trainer Trainer) : Transition;

    /// <summary>A container's loot opens, with any gold in it: the pause menu in its barter state (<see cref="IMapObjectHost.OpenLoot"/>).</summary>
    public sealed record OpenLoot(ItemPile Loot, int Gold) : Transition;

    /// <summary>
    /// The pause menu opens in trek, as Start asks (<see cref="GameSession.OpenMenu"/>), on a tab or the one it last showed; or, as the
    /// game comes back from a change of renderer, at the options' Renderer, saying how it went (<see cref="GameSession.OpenRestarted"/>).
    /// </summary>
    public sealed record OpenMenu(PauseTab? Tab = null, (Renderer Asked, Renderer Running)? Restarted = null) : Transition;

    /// <summary>
    /// A battle is to start, as a script's end or a map object decides it. Trek cues it (<see cref="TrekLoop.CueBattle"/>),
    /// so a host sees it only where nothing plays it, as on the editor's script page.
    /// </summary>
    public sealed record StartBattle(BattleSetup Setup) : Transition;

    /// <summary>A battle has begun on its arena, fading in (<c>Combat.Init</c>, <see cref="GameSession.BeginBattle"/>).</summary>
    public sealed record StartedBattle(Battle Battle, ZoneEngine Arena) : Transition;

    /// <summary>
    /// The battle's pause asks for its pause menu (combat's mode 3): from a turn (state 14) with the Party tab, and Flee if
    /// <paramref name="CanFlee"/>. <paramref name="PartyTab"/> is always so now: 1.0's state 27, the System tab alone, is the short
    /// pause's (<see cref="GameSession.ShortPause"/>).
    /// </summary>
    public sealed record PauseBattle(bool PartyTab, bool CanFlee) : Transition;

    /// <summary>A battle is over and its arena gone (<c>Combat.Exit</c>): trek is about to be built again (<see cref="ResumeTrek"/> follows).</summary>
    public sealed record EndBattle(Battle Battle) : Transition;

    /// <summary>
    /// A battle was won and its arena is gone (game mode 6): the pause menu opens over black on the post-battle window (pause
    /// state 5), then the loot window (6), and trek is built again where the battle began once it closes
    /// (<see cref="GameSession.MenuClosed"/>).
    /// </summary>
    public sealed record PostBattle(BattleSpoils Spoils) : Transition;

    /// <summary>
    /// The game is over (a trigger's <see cref="TriggerEffect.GameOver"/>, as the game over's death scene ends, or the ending's
    /// credits): the game starts again at the title (<c>Game.Restart</c>, <c>0x8001f284</c>, by way of the intro cards).
    /// </summary>
    public sealed record GameOver : Transition;

    /// <summary>Quit Game, in the pause menu or the title's (<see cref="PauseExit.Quit"/>): the program ends.</summary>
    public sealed record Quit : Transition;

    /// <summary>The title menu's Update (<see cref="PauseExit.Update"/>): the game ends, and the program updates itself (docs/systems/updates.md).</summary>
    public sealed record InstallUpdate : Transition;

    /// <summary>The title menu's Mods (<see cref="PauseExit.Mods"/>): the game ends, and the program shows the mods page, which comes back to the title (docs/systems/mods.md#the-mods-page).</summary>
    public sealed record ShowMods : Transition;

    /// <summary>Quit Game's Return to Title (<see cref="PauseExit.ToTitle"/>): this game ends, and the title shows over a new one, at its logo.</summary>
    public sealed record ToTitle : Transition;

    /// <summary>
    /// The options' Renderer chose another (<see cref="PauseExit.Restart"/>): the program restarts on <paramref name="Renderer"/>,
    /// and comes back where it was, the game saved to come back to from trek, or the title from the title's menu
    /// (<paramref name="FromTitle"/>), with the options open at the Renderer row saying how it went.
    /// </summary>
    public sealed record Restart(Renderer Renderer, bool FromTitle) : Transition;

    /// <summary>The title shows (<see cref="GameSession.ShowTitle"/>): its cards, or the title over its fly-throughs, with trek's world gone.</summary>
    public sealed record ShowTitle(TitleScreen Title) : Transition;

    /// <summary>
    /// A fly-through starts on the title, its scenery the Overworld's chunks about it in a zone engine of its own (<c>Title.StartScenery</c>).
    /// Its animation's coordinates are from the corner of its origin chunk (<see cref="TitleFlycam.Origin"/>): <paramref name="Corner"/> in the world's.
    /// </summary>
    public sealed record StartTitleScenery(TitleFlycam Flycam, ZoneEngine Scenery, System.Numerics.Vector3 Corner) : Transition;

    /// <summary>A fly-through's scenery has gone (<c>Title.FreeScenery</c>, <c>0x80055698</c>), as the next starts or the title ends.</summary>
    public sealed record EndTitleScenery : Transition;

    /// <summary>The title has ended (<c>Title.Leave</c>, <c>0x80055718</c>), its music stopped, as New Game begins the game.</summary>
    public sealed record EndTitle : Transition;

    /// <summary>The party camped, as the World tab's Camp asked (<see cref="TrekLoop.Camp"/>).</summary>
    public sealed record Camp(CampOutcome Outcome) : Transition;

    /// <summary>Hours passed at once (<see cref="GameState.Lapse"/>), after a camp heal or a camp scene.</summary>
    public sealed record Rest(int Hours) : Transition;

    /// <summary>Something to tell the player, such as that a keeper keeps no shop.</summary>
    public sealed record Say(string Text) : Transition;

    /// <summary>The System tab's Load chose a save: this game ends, and the one at <paramref name="Path"/> starts, as the original's teleports there.</summary>
    public sealed record LoadGame(string Path) : Transition;

    /// <summary>A cut-scene has begun on its stage, its first nodes run (<c>DialogueModeInitPrescripted</c>).</summary>
    public sealed record StartCutScene(CutScene Scene, ZoneEngine Stage) : Transition;

    /// <summary>
    /// A cut-scene is over and its stage gone, or one couldn't start (<paramref name="Scene"/> null): trek is about to be
    /// built again (<see cref="ResumeTrek"/> follows).
    /// </summary>
    public sealed record EndCutScene(CutScene? Scene) : Transition;

    /// <summary>Trek is back where the player stood, its world built again and fading in (<see cref="TrekLoop.Resume"/>).</summary>
    public sealed record ResumeTrek : Transition;

    /// <summary>
    /// The credits play over trek held still (game mode 0x13); the session steps them (<see cref="GameSession.Credits"/>).
    /// The ending's (<paramref name="Ending"/>) end with "The End", and end the game
    /// (<see cref="GameOver"/> follows them).
    /// </summary>
    public sealed record PlayCredits(bool Ending = false) : Transition;

    /// <summary>The credits have ended (<c>Credits.Destroy</c>): their music stops at once, and the game's own comes back.</summary>
    public sealed record EndCredits(bool Ending) : Transition;

    /// <summary>A cinematic plays over everything (game mode 0xE); the session steps it (<see cref="GameSession.Cinematic"/>).</summary>
    public sealed record PlayCinematic(CinematicRecord Cinematic) : Transition;

    /// <summary>
    /// The cinematic has ended (<c>Cinematic.EndCase</c>): its last shot's music stops and its picture goes, before what
    /// follows it is sent.
    /// </summary>
    public sealed record EndCinematic(CinematicRecord Cinematic) : Transition;

    /// <summary>The pause menu opens again, on the Theatre's page or as it last was (trek's state 8, <c>Theatre.Reopen</c>).</summary>
    public sealed record ReopenMenu(bool Theatre) : Transition;

    /// <summary>
    /// What a script's end leads to (<c>dialoug_func</c>'s ends): the hours a camp heal or a camp scene passes, then the
    /// keeper's shop or training, or its battle. It decides, and changes nothing; <see cref="CarryOut"/> passes the hours.
    /// </summary>
    /// <param name="keeper">Who keeps a shop or training it opens: the speaker at the end, or the one talking if they wander.</param>
    /// <param name="place">The chunk a battle would start in, and its terrain.</param>
    /// <param name="talker">The npc or encounter talking, whose party a battle fights instead (<see cref="BattleSetup.Against"/>).</param>
    public static IReadOnlyList<Transition> AfterScript(GameState game, ScriptEnding ending, RecordId? keeper,
        (RecordId? Chunk, RecordId? Terrain) place = default, (RecordId Id, PartyObject Party)? talker = null)
    {
        var next = new List<Transition>();
        if (ending.RestHours(game.Camping) is > 0 and var hours)
            next.Add(new Rest(hours));
        switch (ending.Kind)
        {
            case ScriptEndKind.Shop:
                next.Add(ShopOf(game, keeper));
                break;
            case ScriptEndKind.Train:
                if (TrainingOf(game.Plugins, game.Rules, keeper) is { } training)
                    next.Add(training);
                break;
            case ScriptEndKind.Battle when ending.Battle is { } battle:
                battle = battle with { Place = place.Chunk, Terrain = place.Terrain };
                next.Add(new StartBattle(talker is var (id, party)
                    ? battle.Against(id, party, Combat.Battle.SpawnsOf(game.Plugins.Singleton<CombatRecord>()).Front) : battle));
                break;
        }
        return next;
    }

    /// <summary>Passes the hours a <see cref="Rest"/> says (<see cref="GameState.Lapse"/>), and hands each transition to the host in turn.</summary>
    public static void CarryOut(GameState game, ITransitionHost host, IEnumerable<Transition> next)
    {
        foreach (var transition in next)
        {
            if (transition is Rest rest)
                game.Lapse(rest.Hours);
            host.Transition(transition);
        }
    }

    /// <summary>
    /// The keeper's shop, opened on the party (<c>InitShop</c>). The original crashes when the keeper runs no shop,
    /// which no script in the game does; the port says so.
    /// </summary>
    private static Transition ShopOf(GameState game, RecordId? keeper)
    {
        var plugins = game.Plugins;
        var entity = keeper is { Type: RecordTypes.Entity } id ? plugins.TryGet<EntityRecord>(id) : null;
        if (entity is null || plugins.ShopOf(entity.Id) is not { } record)
            return new Say($"{entity?.Name ?? keeper?.ToString() ?? "No one"} keeps no shop.");
        var party = game.Party;
        return new OpenShop(Shop.Open(record, entity, party, party.Inventory.Catalog));
    }

    /// <summary>
    /// Training with the keeper as the trainer (<c>init_skill_trainer</c>), from its sheet or the one it trains as
    /// (<see cref="Trainer.Of"/>), or null when the keeper has nothing to teach from, and the conversation just ends: Fyrsil, whose
    /// "Teach me." 1.0 answers with STUG02's lists, the entity DB's record at his place in the dialogue entity table, which the port
    /// doesn't keep. The original opens it with empty lists when there's no keeper, which no script leaves; the port says so.
    /// </summary>
    internal static Transition? TrainingOf(PluginSet plugins, CharacterRules rules, RecordId? keeper)
    {
        var entity = keeper is { Type: RecordTypes.Entity } id ? plugins.TryGet<EntityRecord>(id) : null;
        if (entity is null)
            return new Say($"{keeper?.ToString() ?? "No one"} teaches nothing.");
        return Trainer.Of(entity, rules, plugins) is { } trainer ? new OpenTraining(trainer) : null;
    }
}
