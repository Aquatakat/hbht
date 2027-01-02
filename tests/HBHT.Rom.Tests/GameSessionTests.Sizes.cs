using System.Numerics;
using HBHT.Core;
using HBHT.Core.Balance;
using HBHT.Core.Combat;
using HBHT.Core.Controls;
using HBHT.Core.Movement;
using HBHT.Core.Scripts;
using HBHT.Core.Ui;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>Sizes, the player's jump and where he is, which the toggling cheats ask for (docs/systems/characters.md#sizes, docs/systems/movement.md#jumping), as trek, a battle and a save have them.</summary>
public sealed partial class GameSessionTests
{
    private static void Enter(GameSession session, string code) => Assert.True(session.Game.Triggers.Cheat(session.Game, code, w => Assert.Fail(w), _ => { }));

    [Theory]
    [InlineData(MovementMode.Original)]
    [InlineData(MovementMode.Modern)]
    public void AFleaJumpsWithAAndComesBackDown(MovementMode movement)
    {
        var (session, _) = Start("G14", 40, 40);
        var settings = SessionSettings.Original with { Movement = movement };
        for (var i = 0; i < 30; i++)
            Tick(session, settings);
        var body = session.Trek.Player.Body;
        Assert.Equal(PressOutcome.Ignored, session.Press(MenuAction.Accept));

        Enter(session, "!flea");
        Tick(session, settings);
        Assert.Equal(0.25f, body.Scale);
        var from = body.Sphere.Position;
        Assert.Equal(PressOutcome.Taken, session.Press(MenuAction.Accept));
        var top = 0f;
        for (var i = 0; i < 120; i++)
        {
            Tick(session, settings);
            top = MathF.Max(top, body.Sphere.Position.Y - from.Y);
            // Off the ground there's nothing to jump from.
            if (i == 20)
                Assert.Equal(PressOutcome.Ignored, session.Press(MenuAction.Accept));
        }
        // 0.084 a tick against 0.003 a tick² is 1.18 up.
        Assert.InRange(top, 1, 1.3f);
        Assert.InRange(body.Sphere.Position.Y - from.Y, -0.8f, 0.8f);
        Assert.InRange(Vector2.Distance(new(from.X, from.Z), new(body.Sphere.Position.X, body.Sphere.Position.Z)), 1.5f, 4.5f);
        Assert.True(session.Trek.Player.Grounded);

        Enter(session, "!flea");
        Tick(session, settings);
        Assert.Equal(1, body.Scale);
        Assert.Equal(PressOutcome.Ignored, session.Press(MenuAction.Accept));
    }

    [Fact]
    public void SizesReachThoseWhoAreThereAlreadyAndThoseWhoComeAfter()
    {
        var (session, _) = Start();
        Tick(session);
        var wanderer = session.Trek.Wanderers.All[0];
        var own = Data.Set.Get<DbRecord>(wanderer.Party.Entity).Body!;
        Assert.True(((IScriptWorld)session.Game).Change(new ScriptOp.BodySize(Scale: 2, Head: 3)));
        Tick(session);
        Assert.Equal((own.Scale * 2, 3f, 1f), (wanderer.Body.Scale, wanderer.Body.HeadScale, wanderer.Body.HeldScale));
        Assert.Equal(own.Scale * 2, wanderer.Look.Scale);
        Assert.Equal(3, session.Trek.Player.Body.HeadScale);

        // A battle begun after has them too, someone's own size over everyone's.
        var built = TestBattles.Plain(Data.Set, before: g =>
        {
            ((IScriptWorld)g).Change(new ScriptOp.BodySize(Head: 2));
            ((IScriptWorld)g).Change(new ScriptOp.BodySize(TestBattles.Rat, Scale: 0.5f, Head: 2));
        });
        var rat = built.Battle.Combatants.First(c => c.Entity == TestBattles.Rat);
        var rats = Data.Set.Get<EntityRecord>(TestBattles.Rat).Body!;
        Assert.Equal((rats.Scale / 2, 4f), (rat.Body.Scale, rat.Body.HeadScale));
        Assert.Equal(rats.Height * rats.Scale / 2, rat.Tall);
    }

    /// <summary>A quarter-size Alaron has a quarter of the reach and the step, and the biggest heads and weapons change nothing a battle goes by.</summary>
    [Fact]
    public void BattlesPlayToTheirEndAtAnySize()
    {
        var game = StorySaves.Game(Data.Set, 'A');
        ((IScriptWorld)game).Change(new ScriptOp.BodySize(Ids.Alaron, Scale: 0.25f));
        ((IScriptWorld)game).Change(new ScriptOp.BodySize(Head: 2, Held: 2));
        var save = game.Save();
        var fight = new FightSetup(BattleSource.Wanderer, null, null, null, [new PartyEnemy(TestBattles.Rat, 3, 3)], Battlefield.Chunk(3), Ambush: false,
            CutScene: false, EncounterFlag: null, Approach: 0, Pace: 2, 3, 3, null);
        foreach (var policy in (string[])["ai", "player"])
        {
            for (var seed = 1u; seed <= 3; seed++)
            {
                var scale = 0f;
                var result = FightRunner.Play(Data.Set, save, fight, seed, PartyPolicies.All[policy](), SessionSettings.Original,
                    begin: b => scale = b.Combatants.First(c => c.Entity == Ids.Alaron).Body.Scale);
                Assert.Equal(0.25f, scale);
                Assert.NotEqual(FightEnd.Stalemate, result.End);
            }
        }
    }

    [Fact]
    public void WhereThePlayerIsIsShownInTrekUntilItsAskedForAgain()
    {
        var (session, _) = Start("G14", 40, 40);
        Tick(session);
        Assert.Null(session.PlaceShown);
        Enter(session, "!version");
        Assert.Matches(@"^G14-\(\d+\.\d,\d+\.\d\)$", session.PlaceShown);
        session.Press(MenuAction.Start);
        Assert.Null(session.PlaceShown);
        session.Menu.CloseNow();
        Tick(session);
        Enter(session, "!version");
        Assert.Null(session.PlaceShown);
    }
}
