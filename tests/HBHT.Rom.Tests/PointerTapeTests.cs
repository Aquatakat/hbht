using System.Numerics;
using HBHT.Core;
using HBHT.Core.Combat;
using HBHT.Core.Controls;
using HBHT.Core.Headless;
using HBHT.Core.Recording;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>
/// The pointer on a session's tape (docs/systems/recordings.md): what the mouse does in a menu, recorded as it's played, does the same
/// in a replay, which has no view and so nothing laid out.
/// </summary>
public sealed class PointerTapeTests(Na10Import fixture, ITestOutputHelper output)
{
    private Na10Import.Loaded Data => fixture.Data;

    /// <summary>Opens C-down's menu on the first turn whose member has spells enough to scroll, turns the wheel over it, and lets the button go.</summary>
    private sealed class Wheeler(SessionRecording recording) : IBattlePolicy
    {
        private int _open;

        public int? Chosen { get; private set; }

        public PlayerInput Tick(HeadlessHost host, Battle battle)
        {
            var still = new PlayerInput(Vector2.Zero);
            if (Chosen is not null || battle.Over || battle.Fade.Fading)
                return still;
            if (battle.Menu is { } menu)
            {
                if (++_open == 5)
                {
                    recording.Event(new TapeEvent(TapeEventKind.Point, "battleScroll", 4));
                    menu.ScrollBy(4);
                }
                else if (_open == 10)
                {
                    Chosen = menu.Cursor;
                    host.Press(MenuAction.DetailsRelease);
                }
            }
            else if (battle is { WaitsOnPlayer: true, State: CombatState.Turn, Current: { } c } && host.Session.Drawing!.TakesPresses)
            {
                host.Press(battle.SpellRows(c).Count > 7 ? MenuAction.Details : MenuAction.TabPrevious);
            }
            return still;
        }
    }

    [Fact]
    public void TheWheelOverABattlesHeldMenuChoosesTheSameRowInAReplay()
    {
        var root = Path.Combine(Path.GetTempPath(), "hbht-tape-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var recording = SessionRecording.Start(root);
            var game = StorySaves.Game(Data.Set, 'C');
            var wizard = game.Party.Members.First(m => m.Spells.Count > 0);
            foreach (var spell in Data.Set.All<SpellRecord>("spell").Where(s => wizard.FindSpell(s.Id) is null).Take(12))
                wizard.LearnSpell(spell);
            var host = HeadlessHost.From(game, HeadlessOptions.Default, opening: false, recording: recording);
            var wheeler = new Wheeler(recording);
            host.Battles = wheeler;
            Assert.Equal(HostRun.Done, host.RunUntilControl(10_000));
            // A second of trek first, so the cue falls after a tick on the tape.
            host.RunUntil(_ => false, 60);
            var (objectId, _, party) = Data.Of<PartyObject>().Single(p => p.Id == RecordId.Parse("aidyn:mapobject/0/O17/4"));
            var (place, terrain) = host.Session.Trek.Here();
            host.Session.CueBattle(BattleSetup.WithParty(BattleSource.Encounter, objectId, party, place, terrain, ambush: false));
            // The replay has no cue on its tape: it's cued on the same tick below.
            var cued = recording.Tick;
            Assert.Equal(HostRun.Done, host.RunUntil(_ => wheeler.Chosen is not null, 20_000));
            recording.Dispose();
            Assert.True(wheeler.Chosen > 0, "the wheel moved the cursor");

            var rows = new List<int>();
            var tape = Assert.Single(SessionTape.Segments(recording.Folder));
            TapeReplay.Run(Data.Set, tape, visit: (replay, tick) =>
            {
                if (tick.Tick == cued - 1)
                    replay.Session.CueBattle(BattleSetup.WithParty(BattleSource.Encounter, objectId, party, place, terrain, ambush: false));
                if (replay.Session.Battle?.Menu is { } menu)
                    rows.Add(menu.Cursor);
            });
            output.WriteLine($"chosen {wheeler.Chosen}; replayed {string.Join(' ', rows)}");
            Assert.Equal(wheeler.Chosen, rows[^1]);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }
}
