using HBHT.Core.Controls;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>
/// A button in a menu's text, as it's drawn from its top left (docs/systems/menus.md#buttons-in-a-text): a picture as large as it is, or the button's name in a small box.
/// </summary>
/// <param name="Name">What a look calls it (<see cref="MenuButtonNames"/>).</param>
/// <param name="Cap">The look of its box, or null for a line round it in the text's colour.</param>
/// <param name="Text">Its name laid out from (0, 0), or null where it has a picture.</param>
/// <param name="TextX">Where that goes in it.</param>
/// <param name="Color">The name's colour, or null for the text's.</param>
public sealed record MenuButton(string Name, int Width, int Height, RecordId? Image, MenuLookRecord? Cap, TextRun? Text, int TextX, int TextY, RecordId Font, float FontScale, Rgba? Color)
{
    private BoxStyle? _plain;

    /// <summary>The box round it where its look has none: a line in a colour, of the text's height.</summary>
    public BoxStyle PlainBox(Rgba color) => _plain?.BorderColor == color ? _plain
        : _plain = new BoxStyle(color with { A = 0 }, Corners: BoxCorners.All(Math.Max(1, MathF.Round(Height / 4f))), Border: Math.Max(1, MathF.Round(Height / 12f)), BorderColor: color);

    /// <summary>What a control's button is now in a text, or null where it's bound to nothing.</summary>
    internal static MenuButton? Of(string action, MenuPlan.Part part, ButtonPrompts prompts, Func<RecordId, (int Width, int Height)> imageSize)
    {
        if (prompts.Of(action) is not { } binding || part.Layout is not { } its)
            return null;
        var (name, look) = (Binding.ButtonOf(binding), part.Look?.Buttons);
        var cap = part.Cap is { Layout: { } layout } own ? own : new MenuPlan.CapParts(null, part.Font, part.FontScale, its);
        var height = Math.Clamp(look?.Height ?? Math.Max(its.LineHeight(), cap.Layout!.LineHeight()), 1, MenuRecord.MostTextSize);
        if (look?.Pictures?.TryGetValue(name, out var picture) == true && picture.Type == RecordTypes.Image && imageSize(picture) is { Width: > 0, Height: > 0 } size)
            return new(name, Math.Clamp((int)MathF.Round((float)size.Width * height / size.Height), 1, MenuRecord.Furthest), height, picture, null, null, 0, 0, cap.Font, cap.FontScale, null);
        var says = Binding.Name(binding);
        var wide = cap.Layout!.Width(says);
        var width = Math.Max(height, wide + 2 * (int)MathF.Ceiling(height / 4f));
        return new(name, width, height, null, cap.Look, cap.Layout.Print(says, 0, 0, new ScreenRect(0, 0, int.MaxValue / 2, int.MaxValue / 2), new Rgba(255, 255, 255, 255)),
            (width - wide) / 2, (int)Math.Ceiling((height - cap.Layout.Faces[0].Height) / 2f), cap.Font, cap.FontScale, look?.Colors?.TryGetValue(name, out var color) == true ? color : cap.Look?.Color);
    }
}
