using System.Numerics;
using HBHT.Core.Movement;
using HBHT.Core.Physics;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Actors;

/// <summary>
/// How an npc is found and stays (<see cref="NpcObject.Pose"/>, docs/systems/wanderers.md#a-pose): the end of a request's animation, held, or the animation played on and on. The port's own.
/// </summary>
/// <param name="Request">The request's number (<see cref="Requests.Number"/>), which their actor has a state for.</param>
/// <param name="Repeats">Whether they go on playing it.</param>
/// <param name="OnGround">Whether the request says that whoever is found in it is on the ground (<see cref="RequestRecord.OnGround"/>), which a mod's own may.</param>
/// <param name="Solid">Whether they're in the way though they're on the ground (<see cref="NpcPose.Solid"/>). Whoever isn't on the ground always is.</param>
/// <param name="Middle">Where the middle of someone solid on the ground is from where they're placed, to their left and ahead of them, which others are pushed out of.</param>
public sealed record BodyPose(int Request, bool Repeats, bool OnGround = false, bool Solid = false, Vector2 Middle = default)
{
    /// <summary>Whether they're on the ground, a death held or what their request says is: nobody is pushed out of them unless they're <see cref="Solid"/>, and the camera looks for them down there.</summary>
    public bool Lies => OnGround || Request == Body.Dying && !Repeats;

    /// <summary>The pose someone placed has, or null with none, or where their actor can't take it, who stands and wanders as anyone does.</summary>
    public static BodyPose? Of(PluginSet plugins, PartyObject party)
    {
        if (party is not NpcObject { Pose: { } pose } || plugins.TryGet<DbRecord>(party.Entity)?.Body is not { } look
            || plugins.TryGet<ActorRecord>(look.Actor) is not { } actor || actor.StateFor(Requests.Number(pose.Request)) is null)
            return null;
        var its = new BodyPose(Requests.Number(pose.Request), pose.Repeats, plugins.TryGet<RequestRecord>(pose.Request)?.OnGround == true, pose.Solid);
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
