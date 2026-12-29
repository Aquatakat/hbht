using System.Numerics;
using HBHT.Core.Movement;
using HBHT.Core.Physics;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Actors;

/// <summary>
/// How an npc is found and stays (<see cref="NpcObject.Pose"/>, docs/systems/wanderers.md#a-pose): a request's animation held at a place in it, or a stretch of it played over and over. The port's own.
/// </summary>
/// <param name="Request">The request's number (<see cref="Requests.Number"/>), which their actor has a state for.</param>
/// <param name="Start">Where in the animation they are, as a share of it (<see cref="AnimationShare"/>): held there, or with a stop, where they play from.</param>
/// <param name="Stop">Where they go back to the start from, or null for one that's held.</param>
/// <param name="OnGround">Whether the request says that whoever is found in it is on the ground (<see cref="RequestRecord.OnGround"/>), which a mod's own may.</param>
/// <param name="Solid">Whether they're in the way though they're on the ground (<see cref="NpcPose.Solid"/>). Whoever isn't on the ground always is.</param>
/// <param name="Middle">Where the middle of someone solid on the ground is from where they're placed, to their left and ahead of them, which others are pushed out of.</param>
public sealed record BodyPose(int Request, float Start = 1, float? Stop = null, bool OnGround = false, bool Solid = false, Vector2 Middle = default)
{
    // How far into a death whoever's found in it is down.
    private const float Down = 0.5f;

    /// <summary>Whether they go on playing it, rather than hold still.</summary>
    public bool Plays => Stop is not null;

    /// <summary>Whether they play all of it, which their actor goes on with as it does with anything it's asked for again and again, by its own states.</summary>
    public bool PlaysAll => Start <= 0 && Stop >= 1;

    /// <summary>Whether they're on the ground, in the second half of a death or what their request says is: nobody is pushed out of them unless they're <see cref="Solid"/>, and the camera looks for them down there.</summary>
    public bool Lies => OnGround || Request == Body.Dying && Start >= Down;

    /// <summary>The pose someone placed has, or null with none, or where their actor can't take it, who stands and wanders as anyone does.</summary>
    public static BodyPose? Of(PluginSet plugins, PartyObject party)
    {
        if (party is not NpcObject { Pose: { } pose } || plugins.TryGet<DbRecord>(party.Entity)?.Body is not { } look
            || plugins.TryGet<ActorRecord>(look.Actor) is not { } actor || actor.StateFor(Requests.Number(pose.Request)) is null)
            return null;
        var its = new BodyPose(Requests.Number(pose.Request), pose.From, pose.Stop, plugins.TryGet<RequestRecord>(pose.Request)?.OnGround == true, pose.Solid);
        return its is { Lies: true, Solid: true } ? its with { Middle = ActorMotion.MiddleIn(plugins, actor, its) * look.Scale } : its;
    }

    /// <summary>
    /// The sphere that others are pushed out of: a body's own, but for someone solid on the ground, whose own is where they were placed, at their feet if that's how they fell. It's as big, about the middle
    /// of them, as a body that lies is about as long as its sphere and whoever comes up to it are wide.
    /// </summary>
    public CollisionSphere InTheWay(CollisionSphere body, Vector2 heading) => Middle == default ? body : new CollisionSphere
    {
        Radius = body.Radius,
        Keep = body.Keep,
        Position = body.Position + new Vector3(Middle.X * heading.Y + Middle.Y * heading.X, 0, Middle.Y * heading.Y - Middle.X * heading.X),
    };
}
