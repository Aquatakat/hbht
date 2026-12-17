namespace HBHT.Views;

/// <summary>The visual layers the port draws on besides Godot's first.</summary>
public static class RenderLayers
{
    /// <summary>The layer bodies and particles are drawn on, which the shadow's decal leaves out (<c>ShadowView</c>).</summary>
    public const int Body = 2;

    /// <summary><see cref="Body"/> as a layer mask.</summary>
    public const uint BodyMask = 1u << (Body - 1);
}
