namespace HBHT.Core.Ui;

/// <summary>
/// The original's 320 × 240 screen, which its menus and HUD are laid out in. The port draws that frame at the
/// centre of a UI screen at least as large (<see cref="Origin"/>), or at its foot for what sits at the bottom.
/// </summary>
public static class UiFrame
{
    public const int Width = 320, Height = 240;

    /// <summary>Where the frame's top-left sits when it's centred on a screen of this size.</summary>
    public static (int X, int Y) Origin(int screenWidth, int screenHeight) => ((screenWidth - Width) / 2, (screenHeight - Height) / 2);
}
