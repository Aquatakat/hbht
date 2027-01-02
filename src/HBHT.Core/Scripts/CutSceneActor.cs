using System.Numerics;
using HBHT.Core.Actors;
using HBHT.Core.Movement;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Scripts;

/// <summary>
/// One of a cut-scene's actors once <see cref="ScriptOp.ActorSpawn"/> has spawned it
/// (<c>ActorAndID</c> and its <c>playerData</c>): a body with its entity's look, which the script walks,
/// turns, animates and hands items to.
/// </summary>
public sealed class CutSceneActor
{
    /// <summary>How far in front of its face a point-of-view camera sits (<c>0xBE19999A</c>, −0.15 along the original's reversed facing).</summary>
    public const float EyeForward = 0.15f;

    /// <summary>How far below the top of its height its eyes are (<c>GetHeightMinPoint2</c>, <c>0x800d2cf0</c>).</summary>
    public const float EyeBelowTop = 0.2f;

    /// <summary>Ticks left that it keeps a request the script asked for.</summary>
    private int _stimulus;

    internal CutSceneActor(RecordId entity, EntityBody look, Body body)
    {
        Entity = entity;
        Look = look;
        Body = body;
    }

    /// <summary>The entity it is, with a sheet or without: one of the script's actors.</summary>
    public RecordId Entity { get; }

    /// <summary>Its entity's actor, radius, scale and height.</summary>
    public EntityBody Look { get; private set; }

    /// <summary>Gives it how it looks now that sizes have changed (<see cref="Characters.Sizes"/>).</summary>
    internal void Fit(EntityBody look)
    {
        Look = look;
        Body.Fit(look);
    }

    public Body Body { get; }

    /// <summary>The side track that last sent or turned it (docs/systems/scripts.md#tracks), whose wait it's now, or null for the script itself.</summary>
    public ScriptTrack? SentBy { get; internal set; }

    /// <summary>What its footsteps and voice keep between ticks.</summary>
    public Audio.BodyAudio Audio { get; } = new();

    /// <summary>
    /// Not drawn, as the camera looks out of its eyes (<c>ACTOR_2000</c>, which only
    /// <see cref="ScriptOp.CameraCutTo"/> sets). Its shadow and what it holds still are.
    /// </summary>
    public bool Hidden { get; internal set; }

    /// <summary>The scene of the item it holds at its scene's locator 0, if any (<c>AttachItemToPlayer</c>, slot 0).</summary>
    public RecordId? Held { get; internal set; }

    /// <summary>How many times its own size what it holds is (<see cref="ScriptOp.ActorHold.Scale"/>).</summary>
    public float HeldScale { get; internal set; } = 1;

    /// <summary>How much of it is seen, 0 for none to 255 for all, as the script has faded it (<see cref="ScriptOp.ActorFade"/>), with its shadow and what it holds. Its distance fades it further.</summary>
    public byte Alpha { get; internal set; } = byte.MaxValue;

    /// <summary>The fade it's in: from an alpha to one, over so many ticks, and how many have gone.</summary>
    private (byte From, byte To, int Ticks, int Gone)? _fade;

    /// <summary>
    /// Fades it from what's seen of it now. One asked for again while it's under way goes on, as a menu's setup is run again each time the talk comes back to it.
    /// </summary>
    internal void FadeTo(byte alpha, int ticks)
    {
        if (_fade is { } now && (now.To, now.Ticks) == (alpha, ticks))
            return;
        _fade = ticks > 0 && alpha != Alpha ? (Alpha, alpha, ticks, 0) : null;
        if (ticks <= 0)
            Alpha = alpha;
    }

    /// <summary>A tick of its fade, wherever it is: one too far off to move fades all the same.</summary>
    internal void StepFade()
    {
        if (_fade is not { } fade)
            return;
        fade.Gone++;
        Alpha = (byte)(fade.From + (fade.To - fade.From) * fade.Gone / fade.Ticks);
        _fade = fade.Gone < fade.Ticks ? fade : null;
    }

    /// <summary>Which way its head and its eyes are turned over its animation (<see cref="ScriptOp.ActorLook"/>), as they all are now, or null for as the animation has it.</summary>
    public Gaze? Gaze { get; internal set; }

    /// <summary>What's on its face (<see cref="ScriptOp.ActorExpress"/>).</summary>
    public FaceShown Shows { get; } = new();

    /// <summary>Which of the scene's actors it is, by when it came in, which with its entity is whose blinking it has; and the tick it blinks by, from when it did.</summary>
    internal int Number { get; init; }

    public uint BlinkSeed => _blinkSeed ??= Blinking.SeedOf($"{Entity} {Number}");

    private uint? _blinkSeed;

    /// <summary>How many ticks it has been in the scene.</summary>
    public int Age { get => _ticks; internal set => _ticks = value; }

    /// <summary>What its head is and how it goes, once something has been asked of it or of whom it's looked at by, or null for none.</summary>
    internal HeadRig? Rig { get; private set; }

    private readonly List<HeadLook> _looks = [], _eyes = [];
    private object? _lookedAt;
    private bool _isRigged;
    private int _ticks;

    /// <summary>The state and clock its scene was last posed at, as a still animation leaves it be.</summary>
    private (int State, int Clock) _posed = (-1, 0);

    internal HeadRig? RigIn(PluginSet plugins)
    {
        if (!_isRigged)
            (Rig, _isRigged) = (HeadRig.For(plugins, Look), true);
        return Rig;
    }

    /// <summary>
    /// Has it look at something from now on. One asked for again while it's the last goes on, as with a fade.
    /// </summary>
    /// <param name="what">What says that it's the same again.</param>
    /// <param name="at">Where that is now, in the map set, or null for nowhere.</param>
    /// <param name="eyesOnly">For its eyes alone.</param>
    internal void LookTo(object what, Func<Vector3?>? at, HeadTurn by, int ticks, bool eyesOnly = false)
    {
        if (_eyes.Count > 0 && what.Equals(_lookedAt))
            return;
        _lookedAt = what;
        var look = new HeadLook(_ticks, Math.Max(0, ticks), at is null ? null : _ => at() is { } place ? InScene(place) : null, by, eyesOnly);
        _eyes.Add(HeadLooks.ForEyes(look, _looks.Count > 0 ? _looks[^1] : null));
        if (!eyesOnly)
            _looks.Add(look);
    }

    /// <summary>After everyone's tick: which way it looks as they are now.</summary>
    internal void StepGaze(IActorMotion motion)
    {
        if (_isRigged && Rig is { } rig)
        {
            if (rig.Moves(motion.State))
                _posed = (motion.State, motion.Frame);
            if (_eyes.Count > 0)
                Gaze = Stand is { } stand ? HeadLooks.At(_looks, _eyes, _ticks, rig, stand) : null;
            Forget(_looks);
            Forget(_eyes);
        }
        Shows.Step();
        _ticks++;
    }

    /// <summary>What has been come to since is all that counts.</summary>
    private void Forget(List<HeadLook> looks)
    {
        while (looks.Count > 1 && _ticks >= looks[1].Tick + looks[1].Ticks)
            looks.RemoveAt(0);
    }

    private HeadStand? Stand => Rig?.Stand(_posed.State, _posed.Clock);

    /// <summary>Where whoever looks at it looks: its eyes, as its animation has them.</summary>
    internal Vector3 Face => (_posed.State < 0 ? Rig?.AtFirst : Stand) is { } stand ? Vector3.Transform(stand.Eyes, Placed) : Head;

    /// <summary>Where its scene is drawn: its size, the way it faces, and its feet.</summary>
    private Matrix4x4 Placed => Matrix4x4.CreateScale(Body.Scale) * Matrix4x4.CreateRotationY(MathF.Atan2(Body.Heading.X, Body.Heading.Y))
        * Matrix4x4.CreateTranslation(Body.Sphere.Position - new Vector3(0, Body.Sphere.Radius, 0));

    private Vector3 InScene(Vector3 place) => Matrix4x4.Invert(Placed, out var back) ? Vector3.Transform(place, back) : place;

    /// <summary>
    /// Where a point-of-view camera looks from: 0.15 in front of it, at its sphere's centre raised by its
    /// height less 0.2 and its scaled radius (<c>DialoguePreCallback</c>, <c>positionMirror</c>), which puts
    /// it at its eyes.
    /// </summary>
    public Vector3 Eyes
    {
        get
        {
            return Head + new Vector3(Body.Heading.X * EyeForward, 0, Body.Heading.Y * EyeForward);
        }
    }

    /// <summary>Over its middle at the height of its eyes, which doesn't move as it turns.</summary>
    public Vector3 Head => Body.Sphere.Position + new Vector3(0, Look.Height * Look.Scale - EyeBelowTop - Body.ScaledRadius, 0);

    /// <summary>Asks it for an animation the script plays, which it keeps for <paramref name="ticks"/> (<c>ApplyStimulus</c>).</summary>
    internal void Stimulate(int request, int ticks)
    {
        Body.Request = request;
        _stimulus = ticks;
    }

    /// <summary>
    /// After a tick: it's asked to stand again, unless it's keeping what the script asked for
    /// (<c>FUN_80059b50</c>). A steered body's walk or run is asked for afresh as it steps.
    /// </summary>
    internal void Settle()
    {
        if (_stimulus > 0)
            _stimulus--;
        else
            Body.Request = Body.Idle;
    }
}
