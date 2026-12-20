using Godot;

namespace HBHT.Editor;

/// <summary>A page's own control among the rows of its form.</summary>
/// <param name="Control">What it is. The form puts it where it goes and frees it.</param>
/// <param name="HeightAt">How tall it is at a width, asked before it's that wide.</param>
public sealed record FormPanel(Control Control, Func<float, float> HeightAt);
