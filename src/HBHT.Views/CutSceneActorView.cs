using HBHT.Core.Combat;
using HBHT.Core.Movement;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using Godot;

namespace HBHT.Views;

/// <summary>
/// Draws a cut-scene's actor (<c>renderPlayers</c>): its entity's actor at its scale, standing at its
/// feet and facing its heading, faded by its distance from the camera's aim, with its shadow and the
/// item it holds, which takes the scenery's tint as a combatant's does (<see cref="BodyView.TintHeld"/>). The core steps its animations as the body moves.
/// </summary>
/// <remarks>
/// It's lit as a body is (<c>RenderPlayers</c>, <c>0x800140f0</c>, through <c>Bodies.SetLights</c>, <c>0x80013798</c>):
/// after the sun, the dynamic lights. No cut-scene actor is one of the party's (<c>+0x70a</c>, which only trek's
/// player and combat's party have), Alaron among them, so the stage's light map objects don't reach it.
/// </remarks>
public partial class CutSceneActorView : BodyView
{
    /// <param name="owned">Its motion, for one that's only posed where a film has it (<see cref="Pose"/>), rather than stepped.</param>
    public CutSceneActorView(CutSceneActor actor, PluginSet plugins, Models models, Texture2D? shadow, Core.Actors.ActorMotion? owned = null)
        : base($"Actor {actor.Entity}", actor.Body, actor.Look, plugins, models, shadow, owned: owned)
    {
        Actor = actor;
        Sync();
    }

    public CutSceneActorView()
    {
        Actor = null!;
    }

    public CutSceneActor Actor { get; }

    protected override Core.Actors.FaceMix? Shows => Actor?.Shows.Now;

    protected override uint BlinkSeed => Actor?.BlinkSeed ?? 0;

    /// <summary>Its film's or its scene's, which are the same whenever a tick is shown.</summary>
    protected override int Age
    {
        get => Actor?.Age ?? 0;
        set { }
    }

    /// <summary>Poses it at a state of its animations and a tick of that, as a film has it.</summary>
    public void Pose(int state, int clock)
    {
        if (state >= 0)
            Follow(state, clock, []);
    }

    /// <summary>Moves the node to where the body is, and puts what it holds in its hand. Call after each tick.</summary>
    public override void Sync()
    {
        base.Sync();
        Look(Actor.Gaze);
        // What it holds goes in its right hand (AttachItemToPlayer's slot 0, at its scene's locator 0).
        Hold(Actor.Held is { } scene ? [InHand(scene, Actor.HeldScale)] : []);
    }

    /// <summary>
    /// Fades it by its distance from the camera's aim (<c>PlayerShadowAlpha</c>) and as its script does (<see cref="CutSceneActor.Alpha"/>), hides it while the camera
    /// looks out of its eyes, and places its shadow: the party leader's as the player's, others' within
    /// <see cref="BodyShadow.OthersDistance"/> of the aim.
    /// </summary>
    /// <param name="distance">How far from the aim it's drawn (<see cref="Core.Scenes.ObjectDistance.Actors"/>).</param>
    /// <param name="leader">Whether it's the party's leader (<see cref="Core.Scripts.CutScene.IsLeader"/>).</param>
    /// <param name="eye">The camera's place, which what it holds turns its billboards to.</param>
    /// <param name="scenery">The stage's scenery tint, in on-screen values, which what it holds is tinted by (<see cref="BodyView.TintHeld"/>).</param>
    public void Draw(Core.Physics.CollisionWorld world, System.Numerics.Vector3 aim, float distance, bool leader, System.Numerics.Vector3 eye, System.Numerics.Vector3 scenery)
    {
        // While the script has it part faded it's drawn as one thing, without its insides showing. Its distance alone fades it as the original's does.
        var layer = Actor.Alpha is > 0 and < byte.MaxValue ? N64Material.LayerAt(System.Numerics.Vector3.Distance(eye, Actor.Body.Sphere.Position)) : 0;
        var (_, fromAim) = Fade(aim, Actor.Hidden, distance, Actor.Alpha, layer: layer);
        // By as much as the body, where the original's cap on a shadow's alpha would leave it whole till the body's half gone.
        PlaceShadow(world, BodyShadow.DrawAlpha(distance, fromAim, player: leader) is { } shadow && Actor.Alpha > 0 ? (byte)(shadow * Actor.Alpha / byte.MaxValue) : null);
        FaceHeld(eye.ToGodot());
        TintHeld(new Color(scenery.X, scenery.Y, scenery.Z));
    }
}
