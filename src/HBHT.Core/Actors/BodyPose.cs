using HBHT.Core.Movement;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Actors;

/// <summary>
/// How an npc is found and stays (<see cref="NpcObject.Pose"/>, docs/systems/wanderers.md#a-pose): the end of a request's animation, held, or the animation played on and on. The port's own.
/// </summary>
/// <param name="Request">The request's number (<see cref="Requests.Number"/>), which their actor has a state for.</param>
/// <param name="Repeats">Whether they go on playing it.</param>
public sealed record BodyPose(int Request, bool Repeats)
{
    /// <summary>Whether they lie on the ground, a death held: nobody is pushed out of them, and the camera looks for them down there.</summary>
    public bool Lies => Request == Body.Dying && !Repeats;

    /// <summary>The pose someone placed has, or null with none, or where their actor can't take it, who stands and wanders as anyone does.</summary>
    public static BodyPose? Of(PluginSet plugins, PartyObject party) =>
        party is NpcObject { Pose: { } pose } && plugins.TryGet<DbRecord>(party.Entity)?.Body is { } look
        && plugins.TryGet<ActorRecord>(look.Actor)?.StateFor(Requests.Number(pose.Request)) is not null
            ? new BodyPose(Requests.Number(pose.Request), pose.Repeats) : null;
}
