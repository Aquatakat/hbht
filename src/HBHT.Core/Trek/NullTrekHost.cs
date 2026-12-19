using HBHT.Core.Actors;
using HBHT.Core.MapObjects;
using HBHT.Core.Movement;
using HBHT.Core.Scripts;
using HBHT.Plugins.Records;

namespace HBHT.Core.Trek;

/// <summary>
/// A trek host that shows nothing: every member does nothing, and wanderers stand still. For running trek where no one
/// watches, such as a measurement or a test; derive from it to keep what a member is told.
/// </summary>
public class NullTrekHost : ITrekHost
{
    public virtual void Transition(Transition next)
    {
    }

    public virtual void Cue(ScriptCue cue)
    {
    }

    public virtual void Arrived()
    {
    }

    public virtual void ConversationChanged()
    {
    }

    public virtual IRootMotion Motion(Wanderer wanderer) => IActorMotion.Still;

    public virtual void Regated(LoadedMap map)
    {
    }

    public virtual void GatedAgain(IReadOnlyList<(LoadedMap Map, IReadOnlyList<SceneObject> Scenery)> changed)
    {
    }

    public virtual void Animate(LoadedMap map, SceneObject actor, int request)
    {
    }

    public virtual void Changed(LoadedMap map, SceneObject scene)
    {
    }

    /// <inheritdoc cref="ITrekHost.PutOut"/>
    public virtual void PutOut(LoadedMap map, SceneObject scene) => Changed(map, scene);

    public virtual void Log(string text)
    {
    }

    public virtual void Warn(string text)
    {
    }
}
