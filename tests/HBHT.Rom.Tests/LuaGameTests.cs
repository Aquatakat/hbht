using HBHT.Core.Combat;
using HBHT.Core.Headless;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// The Lua host (docs/systems/lua.md) in the game over NA 1.0's base: a set with no Lua plays as it did, and makes no Lua state; a battle
/// with Lua handlers listening on every event plays draw for draw as one without; and a headless session whose handlers draw from the Lua
/// stream and change the game plays the same tick for tick twice over, and the same straight through as after a save and a load.
/// </summary>
public sealed class LuaGameTests(Na10Import fixture) : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private static RecordId ModFlag(string name) => RecordId.Parse($"luatest:flag/{name}");

    /// <summary>The base and a mod of these records and Lua files, checked.</summary>
    private PluginSet Load(string records, params (string Path, string Source)[] files)
    {
        var mod = _temp.Add("luatest", ["aidyn"], ("records.json", records));
        foreach (var (path, source) in files)
            TempPlugins.Lua(mod, path, source);
        var set = PluginSet.Load([fixture.Data.Dir, mod]);
        var report = set.ValidateHeld(unread: false);
        Assert.True(report.IsClean, report.Describe());
        return set;
    }

    private static uint[] Streams(RandomStreams r) =>
        [r.Combat.Seed, r.Loot.Seed, r.World.Seed, r.Wander.Seed, r.Cosmetic.Seed, r.Twinkle.Seed, r.Animation.Seed, r.Sort.Seed];

    private static string Bodies(Battle battle) => string.Join("; ", battle.Combatants.Select(c =>
        $"{c.Slot} {c.Sheet.Hp} {c.Body.Sphere.Position} {c.Body.Heading} {c.Body.Request} {c.Flags} {c.Freed} {c.Sheet.Effects.Count}"));

    /// <summary>
    /// The rats' battle played twice from one seed, with no Lua and with a mod whose Lua handlers on every battle event read the event, draw
    /// from the Lua stream, build strings and set a flag: every stream the game draws on and every combatant the same tick for tick. The plain
    /// one never makes a Lua state.
    /// </summary>
    [Fact]
    public void ABattlePlaysTheSameTickForTickWithLuaListening()
    {
        var plain = PluginSet.Load([fixture.Data.Dir]);
        var flags = string.Join(", ", GameEvents().Select((_, i) => $$"""{ "id": "luatest:flag/{{i}}" }"""));
        var triggers = string.Join(", ", GameEvents().Select((e, i) => $$"""
            { "id": "luatest:trigger/{{i}}", "on": "{{e}}",
              "do": [{ "op": "lua", "file": "luatest:listen.lua", "handler": "heard", "writes": ["luatest:flag/{{i}}"] }] }
            """));
        var heard = Load($"[{flags}, {triggers}]", ("listen.lua", """
            local names = {}
            for i, e in ipairs({ 'battle.started', 'round.ended', 'blow.landing', 'combatant.died', 'battle.won', 'battle.lost', 'battle.fled',
              'combatant.joining', 'round.ending', 'combatant.touching', 'aura.overwhelming', 'battle.ending' }) do names[e] = i - 1 end
            function heard(e)
              local said = string.format('%s %s %s', e.event, tostring(e.round), e.subject or '-')
              if said:find('round') and math.random(6) > 9 then error('never') end
              flag.set('luatest:flag/' .. names[e.event])
            end
            """));
        var a = TestBattles.Plain(plain);
        var b = TestBattles.Plain(heard);
        var (za, zb) = (TestBattles.Zone(a), TestBattles.Zone(b));
        var ticks = 0;
        var routed = false;

        Same();
        while (!a.Battle.Over)
        {
            Assert.True(++ticks < 100_000, "The battle never ended.");
            if (a.Battle.Current is { Controlled: false } && a.Battle.State == CombatState.Turn && !a.Battle.Fade.Fading && a.Battle.Lines.Hold is null)
            {
                if (a.Battle.Round >= 4 && !routed)
                {
                    Assert.True(a.Battle.ForceWin());
                    Assert.True(b.Battle.ForceWin());
                    routed = true;
                }
                else
                {
                    Assert.True(a.Battle.Skip());
                    Assert.True(b.Battle.Skip());
                }
            }
            else
            {
                a.Battle.Tick(za);
                b.Battle.Tick(zb);
            }
            Same();
        }
        Assert.True(b.Battle.Over);
        Assert.Equal(BattleOutcome.Won, b.Battle.Outcome);
        var fired = GameEvents().Select((e, i) => (e, b.Game.Flags.IsSet(ModFlag(i.ToString(System.Globalization.CultureInfo.InvariantCulture))))).ToList();
        var hurt = b.Battle.Combatants.Any(c => c.HitsTaken > 0);
        // No one has an aura or a touch in the rats' battle, so neither of those goes off.
        Assert.Equal(GameEvents().Select(e => (e, e == BattleEvents.BlowLanding ? hurt
            : e is not (BattleEvents.Lost or BattleEvents.Fled or BattleEvents.Touching or BattleEvents.AuraOverwhelming))), fired);
        Assert.False(a.Game.Lua.Started);
        Assert.True(b.Game.Lua.Started);
        Assert.NotEqual(a.Game.Random.Lua.Seed, b.Game.Random.Lua.Seed);
        Assert.Empty(b.Game.Lua.Problems);

        void Same()
        {
            Assert.Equal(Streams(a.Game.Random), Streams(b.Game.Random));
            Assert.Equal((a.Battle.State, a.Battle.Round, a.Battle.Current?.Slot, a.Battle.Log.Count, a.Battle.Lines.Text),
                (b.Battle.State, b.Battle.Round, b.Battle.Current?.Slot, b.Battle.Log.Count, b.Battle.Lines.Text));
            Assert.Equal(Bodies(a.Battle), Bodies(b.Battle));
            Assert.Equal(a.Game.Party.Gold, b.Game.Party.Gold);
        }
    }

    private static IReadOnlyList<string> GameEvents() => Core.Events.GameEvents.InBattle;

    // ---- A session -----------------------------------------------------------------------------------------------------------

    /// <summary>
    /// A mod whose Lua runs as a new game starts, before the opening, and as script 0x039A's cut-scene ends: each handler draws from the Lua
    /// stream, gives gold by the draw and sets flags, one by what the other set. Its file keeps a count at its top level, which would set
    /// <c>again</c> if anything of a call outlived it.
    /// </summary>
    private PluginSet Session() => Load("""
        [
          { "id": "luatest:flag/started" }, { "id": "luatest:flag/heads" }, { "id": "luatest:flag/scene" }, { "id": "luatest:flag/again" },
          { "id": "luatest:trigger/start", "on": "game.started", "priority": 1,
            "do": [{ "op": "lua", "file": "luatest:session.lua", "handler": "started",
                     "writes": ["luatest:flag/started", "luatest:flag/heads", "luatest:flag/again"] }] },
          { "id": "luatest:trigger/scene", "on": "script.ended", "subject": "aidyn:script/0x039A",
            "if": [{ "op": "lua", "file": "luatest:session.lua", "handler": "started_already", "reads": ["luatest:flag/started"] }],
            "do": [{ "op": "lua", "file": "luatest:session.lua", "handler": "scene", "reads": ["luatest:flag/heads"],
                     "writes": ["luatest:flag/scene", "luatest:flag/again"] }] }
        ]
        """, ("session.lua", """
        local calls = 0
        local function once()
          calls = calls + 1
          if calls > 1 then flag.set('luatest:flag/again') end
        end
        function started(e)
          once()
          flag.set('luatest:flag/started')
          if math.random(2) == 1 then flag.set('luatest:flag/heads') end
          party.addGold(math.random(10, 100))
        end
        function started_already(e)
          return flag.isSet('luatest:flag/started')
        end
        function scene(e)
          once()
          local roll = math.random(100)
          if flag.isSet('luatest:flag/heads') then roll = roll + 1000 end
          party.addGold(roll)
          flag.set('luatest:flag/scene')
        end
        """));

    /// <summary>What a tick of a session is compared by: the streams, the Lua one among them, the gold, the mod's flags, the mode and the player's place.</summary>
    private static string State(HeadlessHost host)
    {
        var game = host.Game;
        var flags = string.Join(",", new[] { "started", "heads", "scene", "again" }.Select(f => game.Flags.IsSet(ModFlag(f)) ? f : "-"));
        return $"{string.Join(",", Streams(game.Random))} {game.Random.Lua.Seed} {game.Party.Gold} {flags} {host.Session.Mode} {game.PlayTime} "
            + $"{host.Session.Trek.Player.Sphere.Position}";
    }

    /// <summary>Cues script 0x039A from its object in I08, as walking into it would.</summary>
    private void CueScene(HeadlessHost host)
    {
        var id = RecordId.Hex(RecordTypes.Script, 0x039A);
        var (voxel, _, launcher) = fixture.Data.Of<ScriptObject>().Single(d => d.Object.Plays == id && d.Map.Name == "I08");
        host.Session.Cue(host.Game.Plugins.Get<ScriptRecord>(id), new Core.Scripts.ScriptStart(launcher.Marks, voxel), launcher.Stage!.Value);
    }

    /// <summary>Cues script 0x039A and plays it out to trek.</summary>
    private void PlayScene(HeadlessHost host)
    {
        CueScene(host);
        var from = host.Clock.Ticks;
        Assert.Equal(HostRun.Done, host.RunUntil(h => h.Clock.Ticks > from + 1 && h.PlayerHasControl, 20_000));
    }

    [Fact]
    public void ASessionWithLuaPlaysTheSameTickForTickTwice()
    {
        var set = Session();
        var a = HeadlessHost.NewGame(set);
        var b = HeadlessHost.NewGame(set);
        Assert.Equal(State(a), State(b));
        for (var tick = 0; tick < 1_500 && !(a.PlayerHasControl && b.PlayerHasControl); tick++)
        {
            a.Step();
            b.Step();
            Assert.Equal(State(a), State(b));
        }
        Assert.True(a.PlayerHasControl);

        // The scene, its end's handlers among it, in step too.
        CueScene(a);
        CueScene(b);
        var from = a.Clock.Ticks;
        for (var tick = 0; tick < 20_000 && !(a.Clock.Ticks > from + 1 && a.PlayerHasControl); tick++)
        {
            a.Step();
            b.Step();
            Assert.Equal(State(a), State(b));
        }
        Assert.True(b.PlayerHasControl);

        var game = a.Game;
        Assert.True(game.Flags.IsSet(ModFlag("started")));
        Assert.True(game.Flags.IsSet(ModFlag("scene")));
        Assert.False(game.Flags.IsSet(ModFlag("again")));
        Assert.NotEqual(Lcg.BootSeed, game.Random.Lua.Seed);
        Assert.Empty(game.Lua.Problems);
        Assert.Empty(a.Warnings);
    }

    [Fact]
    public void ASessionWithLuaPlaysTheSameStraightThroughAndAfterASaveAndALoad()
    {
        var set = Session();
        var straight = HeadlessHost.NewGame(set);
        var loaded = HeadlessHost.NewGame(set);
        Assert.Equal(HostRun.Done, straight.RunUntilControl(10_000));
        Assert.Equal(HostRun.Done, loaded.RunUntilControl(10_000));
        var lua = loaded.Game.Random.Lua.Seed;
        Assert.True(loaded.SaveAndLoad());
        Assert.Equal(lua, loaded.Game.Random.Lua.Seed);
        Assert.False(loaded.Game.Lua.Started);

        PlayScene(straight);
        PlayScene(loaded);

        Assert.Equal(straight.Game.Random.Lua.Seed, loaded.Game.Random.Lua.Seed);
        Assert.Equal(straight.Game.Party.Gold, loaded.Game.Party.Gold);
        foreach (var name in new[] { "started", "heads", "scene", "again" })
            Assert.Equal(straight.Game.Flags.IsSet(ModFlag(name)), loaded.Game.Flags.IsSet(ModFlag(name)));
        Assert.True(loaded.Game.Flags.IsSet(ModFlag("scene")));
        Assert.False(loaded.Game.Flags.IsSet(ModFlag("again")));
    }
}
