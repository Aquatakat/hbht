using System.Numerics;
using HBHT.Core.Actors;
using HBHT.Core.Cameras;
using HBHT.Core.Movement;
using HBHT.Core.Physics;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Trek;

/// <summary>
/// A script running in trek, in the conversation box over the world: talking to a wanderer
/// (<c>monsterpary_func</c>, and the dialogue mode's functions for a conversation), or a sign. The
/// world runs on under it, but the clock and <see cref="Wanderers.Tick"/> stop, and the player gets
/// no input. Checked in 1.0's code. A backdrop or the help menu runs here too, on its own page, with
/// the world stopped under it (<see cref="ShowsBackdrop"/>).
/// </summary>
/// <remarks>
/// <para>
/// Talking to a wanderer holds it: it's calmed, its body held, both are asked to stand, and each
/// turns to face the other, but for a wanderer in a pose, who keeps it (<see cref="Wanderer.Pose"/>). The camera frames the two (<see cref="FollowCamera.Frame"/>). Each
/// press moves the script on and asks the speaker for its talking for a tick (<see cref="SpeakerTalk"/>):
/// Alaron for his lines, and the wanderer for anyone else's, unless the script played an animation itself.
/// A line that plays one (<see cref="ScriptOp.ActorAnimate"/>) asks the same body for its request
/// as it shows, in place of the talk, if the speaker's actor has a state for it; if not, the speaker talks.
/// That's the port's fix: in 1.0 the line's speaker talks, nobody plays the request, and the line shows
/// again until A (docs/systems/scripts.md).
/// </para>
/// <para>
/// At the end the camera goes back to the player, and the wanderer sets off for its node again, or
/// if someone joined the party in the conversation, its body goes.
/// </para>
/// </remarks>
public sealed class Conversation
{
    private readonly PlayerMotion _player;
    private readonly GameState _game;
    private readonly PluginSet _plugins;
    private readonly Watch _host;
    private readonly FaceShown? _face;

    /// <param name="face">What's on the player's face, which the leader's expressions are told to, or null where nobody sees it.</param>
    private Conversation(GameState game, ScriptRecord script, ScriptStart start, IScriptHost host, PlayerMotion player, Wanderer? with, FaceShown? face)
    {
        _face = face;
        _player = player;
        _game = game;
        _plugins = game.Plugins;
        _host = new Watch(host, Animate, Express);
        With = with;
        Runner = game.RunScript(script, _host, start);
    }

    public ScriptRunner Runner { get; }

    /// <summary>The wanderer talked to, or none for a sign.</summary>
    public Wanderer? With { get; }

    /// <summary>
    /// Who keeps the shop or training the script ends in (<c>set_shopkeep</c>, <c>0x80050a34</c>): the
    /// wanderer talked to, or with none, the speaker at the end.
    /// </summary>
    public RecordId? Keeper => With?.Party.Entity ?? Runner.Ending?.Speaker;

    /// <summary>Whether the script has ended, so the runtime should <see cref="End"/> it.</summary>
    public bool Ended => Runner.Status == ScriptStatus.Ended;

    /// <summary>
    /// Whether the script shows its page over a picture, a backdrop or the help menu, rather than in the
    /// conversation box. The world stops under it, as under the pause menu.
    /// </summary>
    public bool ShowsBackdrop => Runner.Script.Mode is ScriptMode.Backdrop or ScriptMode.Help;

    /// <summary>
    /// Whether trek's world is rebuilt when the script ends, as it is for a cut-scene, a backdrop or the
    /// help menu. The original frees the chunks and every wanderer as one starts (<c>clear_HUD_elements</c>,
    /// from <c>Trek_GameState</c> once <c>dialoug_func</c> asks for the dialog mode) and loads them again
    /// when it ends (<c>initGameTrek</c>), so every map object is gated again and every wanderer whose
    /// party is still there starts again at its home node. That's what takes a recruit away whose
    /// cut-scene added them. A conversation or a sign stays in trek, and nothing is gated again.
    /// </summary>
    public bool RebuildsTrek => Runner.Script.Mode is ScriptMode.Cutscene or ScriptMode.Backdrop or ScriptMode.Help;

    /// <summary>
    /// Talks to a wanderer (<c>monsterpary_func</c>, <c>monsterparty_wanderstruct</c>): its party's
    /// script starts, from reference point 0 and remembering by the party; the wanderer is held, both
    /// stand and turn to face each other, and the party's flag B is set. Null for a hunter or a silent
    /// party, which have no conversation.
    /// </summary>
    public static Conversation? TalkTo(GameState game, Wanderer wanderer, IScriptHost host, PlayerMotion player, FaceShown? face = null)
    {
        var party = wanderer.Party;
        if (party is not NpcObject { Script: var id } || (party.Flags & PartyFlags.Silent) != 0 || game.Plugins.TryGet<ScriptRecord>(id) is not { } script)
            return null;
        var conversation = new Conversation(game, script, new ScriptStart(0, wanderer.Map.Record.ObjectId(party)), host,
            player, wanderer, face);
        conversation.Runner.Start();
        conversation.Hold();
        var body = wanderer.Body;
        var toBody = new Vector2(body.Sphere.Position.X - player.Sphere.Position.X, body.Sphere.Position.Z - player.Sphere.Position.Z);
        if (wanderer.Pose is null)
            body.Face(-toBody);
        player.Face(toBody);
        // IMapObjectHost.Talk (0x800109fc) writes flag B and reads 5626, a flag in the slot or not.
        game.Flags.TrySetAndProcess(party.Used?.Flag, true);
        return conversation;
    }

    /// <summary>
    /// Runs a script with no one to talk to, as a sign does (<c>dialouge_vobject_func</c> with a sign's
    /// script): the box shows, and the player stands.
    /// </summary>
    public static Conversation Show(GameState game, ScriptRecord script, ScriptStart start, IScriptHost host, PlayerMotion player, FaceShown? face = null)
    {
        var conversation = new Conversation(game, script, start, host, player, null, face);
        conversation.Runner.Start();
        player.Asked = Body.Idle;
        return conversation;
    }

    /// <summary>
    /// A button moving the conversation on (<c>run_dialougemode_funcs2</c>): both stand, the script
    /// moves on by <paramref name="advance"/>, and then, unless the script played an animation, the
    /// speaker of what's showing is asked to talk for a tick (<see cref="SpeakerTalk"/>).
    /// </summary>
    /// <param name="advance">What the button does: <see cref="ScriptRunner.Continue"/>, <see cref="ScriptRunner.Choose"/> and so on.</param>
    public void Press(Action advance)
    {
        Stand();
        if (_host.Talk.Press(advance))
            Ask(Runner.Page?.Line.Speaker, Body.Talk);
    }

    /// <summary>
    /// What a conversation does each tick, after the bodies have moved (<c>run_dialougemode_funcs1</c>):
    /// the wanderer is held again and both stand, ending a talk's tick. A script's timer counts down.
    /// </summary>
    /// <returns>Whether the script moved on, its timer run out, so there's something new to show.</returns>
    public bool Tick()
    {
        var moved = false;
        if (Runner.Wait == ScriptWait.Timer)
        {
            Runner.Step(1);
            moved = Runner.Wait != ScriptWait.Timer;
        }
        if (With is not null)
        {
            Hold();
            Stand();
        }
        return moved;
    }

    /// <summary>
    /// Frames the two talking, each tick in place of the follow camera (<c>ProcessPlayers</c>). A sign
    /// leaves the camera be, so this does nothing.
    /// </summary>
    public void Frame(FollowCamera camera, CollisionWorld world, VisibleWorld? visible = null, IReadOnlyList<Wanderer>? nearby = null)
    {
        if (With is null)
            return;
        if (Director is not { } director)
        {
            camera.Frame(world, _player.Sphere.Position, With.Body.Sphere.Position);
            return;
        }
        var others = new List<ShotSubject>();
        foreach (var w in nearby ?? [])
        {
            if (w != With && w.Pose is not { Lies: true } && w.Body.Sphere.Position is var at && Vector3.DistanceSquared(at, With.Body.Sphere.Position) < 400)
                others.Add(new ShotSubject(at, w.Body.ScaledRadius));
        }
        // Each placed facing the other, as they will once they've turned, so the first shot is right while they turn.
        var (p, n) = (_player.Sphere.Position, With.Body.Sphere.Position);
        var toNpc = SafeNormalize.Of(new Vector2(n.X - p.X, n.Z - p.Z), _player.Heading);
        var scene = new DialogueScene(world, visible,
            TalkingBody.At(p, _player.Body.ScaledRadius, toNpc, _game.LeaderRecord?.Body),
            With.Pose switch
            {
                null => TalkingBody.At(n, With.Body.ScaledRadius, -toNpc, With.Look),
                { Lies: true } => TalkingBody.Lying(n, With.Body.ScaledRadius),
                _ => TalkingBody.At(n, With.Body.ScaledRadius, With.Body.Heading, With.Look),
            }, others);
        var page = Runner.Page is { } shown
            ? DialoguePlanner.PageOf(shown, _game.Leader)
            : (DialoguePage?)null;
        director.Step(camera, scene, page, Runner.Page?.Line);
    }

    /// <summary>
    /// The enhanced conversation camera directing this conversation (Camera: Enhanced), or null for the original's framing. Only a
    /// conversation with a body has one. It takes the camera from a room's camera object until the end (<see cref="TrekLoop"/>
    /// doesn't step camera objects meanwhile).
    /// </summary>
    public DialogueCamera? Director { get; private set; }

    /// <summary>Hands the camera to the enhanced conversation camera for this conversation, if it's a conversation script with someone to talk to.</summary>
    /// <param name="conversation">How many conversations this session has had before this one, which with the npc and its script seeds the camera's variety (<see cref="DialoguePlanner.SeedOf"/>).</param>
    /// <param name="last">How the conversation before this one opened, which this one doesn't repeat where it can.</param>
    public void Direct(DialogueTuning? tuning = null, int conversation = 0, DialogueOpening? last = null)
    {
        if (With is not null && Runner.Script.Mode == ScriptMode.Conversation)
        {
            var seed = DialoguePlanner.SeedOf(With.Map.Record.ObjectId(With.Party), Runner.Script.Id, conversation);
            Director = new DialogueCamera(new DialoguePlanner(Runner.Script, _game.Leader, tuning, seed, last), tuning);
        }
    }

    /// <summary>
    /// The end (<c>0x80051ccc</c> in 1.0): the camera goes back to the player, and the wanderer is let
    /// go and sets off for its node again, or if someone joined the party, its body goes. The runtime
    /// carries out a shop, training, battle or camp the script ended in.
    /// </summary>
    public void End(Wanderers wanderers, FollowCamera camera)
    {
        // What's on their faces was for the talk.
        _face?.Tell(null, 0, ExpressionCues.UsualTicks);
        With?.Shows.Tell(null, 0, ExpressionCues.UsualTicks);
        if (With is not null)
        {
            camera.Release(_player.Sphere.Position);
            With.Body.Held = false;
            if (Runner.Ending?.PartnerJoined == true)
                wanderers.Free(With);
            else
                With.Resume();
        }
        _player.Asked = null;
    }

    private void Hold()
    {
        With!.Calmed = true;
        With.Body.Held = true;
    }

    /// <summary>
    /// Asks a speaker's body for a request until the bodies next step: the player's for the party leader's lines
    /// (<see cref="GameState.Leader"/>; 1.0 tests for Alaron), and the wanderer's for anyone else's (<c>Conversation.Speaker</c>, <c>0x800514CC</c>). A speaker with no sheet, as a sign is, has no body: 1.0 tests
    /// the speaker's ID for the entity DB's type (<c>0x800514EC</c>), so one from the dialogue entity table (docs/systems/characters.md#the-records) animates nobody.
    /// </summary>
    private void Ask(RecordId? speaker, int request)
    {
        if (!HasBody(speaker) || speaker is not { } entity)
            return;
        if (entity == _game.Leader)
            _player.Asked = request;
        else if (With is not null)
            With.Body.Request = request;
    }

    /// <summary>
    /// Asks the speaker's body for an animated line's request in place of the talk, if the speaker's actor has a state for
    /// it (any branch taken for the request). False, and the speaker talks as for any line, if it hasn't, or the speaker
    /// has no body.
    /// </summary>
    private bool Animate(RecordId speaker, int request)
    {
        if (!HasBody(speaker) || (speaker != _game.Leader && With is null)
            || _plugins.TryGet<EntityRecord>(speaker)?.Body?.Actor is not { } actor
            || _plugins.TryGet<ActorRecord>(actor) is not { } record
            || !record.States.Any(s => s.Branches.Any(b => b.Number == request)))
            return false;
        Ask(speaker, request);
        return true;
    }

    /// <summary>Has whoever's body an entity's is here come to an expression: the player's for the party's leader, and the wanderer's for the one talked to. Nobody else is there to have it.</summary>
    private void Express(ExpressCue cue)
    {
        var shows = cue.Actor == _game.Leader ? _face : With is not null && cue.Actor == With.Party.Entity ? With.Shows : null;
        shows?.Tell(cue.Expression, cue.Strength, cue.Ticks);
    }

    // Conversation.Speaker's test: an entity with a sheet, the entity DB's.
    private bool HasBody(RecordId? speaker) =>
        speaker is { Type: RecordTypes.Entity } entity && _plugins.TryGet<EntityRecord>(entity)?.Sheet is not null;

    private void Stand()
    {
        _player.Asked = Body.Idle;
        if (With is not null)
            With.Body.Request = Body.Idle;
    }

    /// <summary>
    /// Passes the script's cues on, noting whether it played an animation (<c>ApplyStimulus</c>, <c>unkac</c>): an animated
    /// line's speaker playing its request takes the place of the talk.
    /// </summary>
    private sealed class Watch(IScriptHost host, Func<RecordId, int, bool> animate, Action<ExpressCue> express) : IScriptHost
    {
        public SpeakerTalk Talk { get; } = new();

        public void Cue(ScriptCue cue)
        {
            if (cue is AnimateCue animation && (animation.Actor is not { } actor || animate(actor, animation.Request)))
                Talk.Animated();
            if (cue is ExpressCue its)
                express(its);
            host.Cue(cue);
        }
    }
}
