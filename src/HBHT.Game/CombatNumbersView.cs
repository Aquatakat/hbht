using HBHT.Core.Combat;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Game;

/// <summary>
/// Draws the numbers over heads (<see cref="CombatNumbers"/>, <c>CombatStatIndicator.Frame</c>, <c>0x8008A630</c>): each a quad
/// facing the camera, its texture the number's digits put together from the combat record's ten digit textures
/// (<see cref="CombatVisuals.Digits"/>) into 64 × 16, centred, tinted
/// yellowish white for damage and blue for healing, and rising, growing and fading as the core says. Filtered bilinearly, as
/// the original's are (docs/systems/combat.md, the numbers over heads).
/// </summary>
public partial class CombatNumbersView : Node3D
{
    private readonly Image?[] _digits = new Image?[10];
    private readonly Dictionary<CombatNumber, (MeshInstance3D Mesh, StandardMaterial3D Material)> _shown = [];

    public CombatNumbersView(PluginSet plugins, IReadOnlyList<RecordId> digits)
    {
        Name = "Numbers";
        for (var d = 0; d < Math.Min(digits.Count, _digits.Length); d++)
        {
            if (plugins.FindAsset(digits[d], "png") is { } path && Png.Load(path) is { } image)
            {
                // The digit glyphs are upside down (docs/formats/textures.md).
                image.FlipY();
                image.Convert(Image.Format.Rgba8);
                _digits[d] = image;
            }
        }
    }

    /// <summary>A number starts showing (<see cref="NumberShown"/>).</summary>
    public void Show(CombatNumber number) => _shown.TryAdd(number, Make(number));

    /// <summary>A number has gone (<see cref="NumberGone"/>).</summary>
    public void Remove(CombatNumber number)
    {
        if (_shown.Remove(number, out var drawn))
            drawn.Mesh.QueueFree();
    }

    /// <summary>Draws the numbers showing as the battle's recording has them on the tick drawn, seen from a camera at <paramref name="eye"/>.</summary>
    public void Sync(IEnumerable<DrawnNumber> numbers, System.Numerics.Vector3 eye)
    {
        foreach (var (number, ticks) in numbers)
        {
            if (!_shown.TryGetValue(number, out var drawn))
                continue;
            var (y, width, height) = number.Place(number.Scale(eye), ticks);
            drawn.Mesh.Position = new System.Numerics.Vector3(number.At.X, y, number.At.Z).ToGodot();
            ((QuadMesh)drawn.Mesh.Mesh).Size = new Vector2(Math.Max(width, 0.01f), Math.Max(height, 0.01f));
            var c = number.ColorAt(ticks);
            drawn.Material.AlbedoColor = Color.Color8(c.R, c.G, c.B, c.A);
        }
    }

    private (MeshInstance3D, StandardMaterial3D) Make(CombatNumber number)
    {
        var image = Image.CreateEmpty(64, 16, false, Image.Format.Rgba8);
        var digits = number.Digits;
        for (var k = 0; k < digits.Length; k++)
        {
            if (_digits[digits[k] - '0'] is { } digit)
                image.BlitRect(digit, new Rect2I(0, 0, 16, 16), new Vector2I(32 - 8 * digits.Length + 16 * k, 0));
        }
        var material = new StandardMaterial3D
        {
            AlbedoTexture = ImageTexture.CreateFromImage(image),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
            // Bilinear with no mip levels and clamped, as Plane.SetDrawState's state list (0x800DFCC0, G_TF_BILERP) and
            // Scene.SetTextureTiles (G_TL_TILE, T clamped; S wraps, but the texture's first and last columns are always clear).
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear,
            TextureRepeat = false,
            // G_RM_ZB_XLU_SURF: tested against what's drawn, not written, and drawn after the world and its bodies.
            RenderPriority = 10,
        };
        var mesh = new MeshInstance3D { Mesh = new QuadMesh(), MaterialOverride = material };
        AddChild(mesh);
        return (mesh, material);
    }
}
