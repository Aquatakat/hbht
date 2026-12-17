using HBHT.Core.Combat;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Game;

/// <summary>
/// The marker on the ground while a spell, its area or a flask is aimed (<c>Combat.DrawTargetCounts</c>, <c>0x80021448</c>): the
/// translucent cylinder of the combat record's aim (<see cref="CombatVisuals.Aim"/>, 1.0's scene <c>0x0797</c>, <c>CombatSpellFx.DrawNumber</c>,
/// <c>0x8008ABD8</c>) at the aim (<c>Battle.Aim</c>), set on the floor, as wide as the aim's radius and 2 tall, unturned.
/// Its scene's own tint (<c>Zones.SetSceneColors(scene, 0x40, 0, colour)</c>, then <c>Scene.SetTint</c>) is red for a spell and green
/// for a flask, scaled by the screen's fade, and alpha 64: the prim colour of its draws in place of the scenery's tint, and prim alpha
/// 64, so its texels' alpha × 64 / 255, blended, depth tested and not written (<c>G_RM_AA_ZB_XLU_SURF2</c>).
/// </summary>
public partial class AimMarkerView : Node3D
{
    /// <summary>The scene's alpha (<c>Combat.DrawTargetCounts</c>'s 0x40).</summary>
    public const byte Alpha = 0x40;

    private readonly Node3D? _cylinder;
    private readonly Level? _level;
    private readonly ScrollingScene? _scrolling;
    private float _floor;

    public AimMarkerView(Models models, HBHT.Plugins.RecordId cylinder)
    {
        Name = "Aim";
        _cylinder = models.Instantiate(cylinder);
        if (_cylinder is not null)
        {
            AddChild(_cylinder);
            _level = new Level(_cylinder, null);
            _scrolling = models.Scrolls.Attach(cylinder, _cylinder);
        }
        Visible = false;
    }

    /// <summary>Draws the marker where the battle's recording has the aim on the tick drawn (<paramref name="frame"/>), on <paramref name="battle"/>'s arena.</summary>
    public void Sync(BattleFrame frame, Battle battle)
    {
        if (frame.Aim is not { } aim || _cylinder is null)
        {
            Visible = false;
            return;
        }
        var at = battle.Origin + new System.Numerics.Vector3(aim.Centre.X, 0, aim.Centre.Y);
        // Its floor: a sphere of 1 swept from 50 down to -10, or the height it last found.
        if (Core.Physics.SpherePhysics.Sweep(battle.World, at with { Y = battle.Origin.Y + 50 }, at with { Y = battle.Origin.Y - 10 }, 1f,
                skipSeeThrough: false, out var floor, out _))
            _floor = floor.Y;
        Position = (at with { Y = _floor }).ToGodot();
        Scale = new Vector3(aim.Radius + 0.2f, 2.0f, aim.Radius + 0.2f);
        // PointLight.Scale(colour, ScreenFade.Alpha): each channel × the fade, truncated to a byte.
        var on = (int)(255 * frame.Fade) / 255f;
        N64Material.SetSceneTint(_cylinder, aim.Spell ? new Color(on, 0, 0) : new Color(0, on, 0));
        _level!.Show(Alpha);
        Visible = true;
    }

    /// <summary>Moves its scrolling texture on, as each draw of it does (<c>Scene.Draw</c>), at the textures' frame.</summary>
    public void Draw()
    {
        if (Visible)
            _scrolling?.Draw();
    }
}
