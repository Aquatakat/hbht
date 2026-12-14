using System.Text.Json.Serialization;

namespace HBHT.Plugins.Records;

/// <summary>
/// How a backdrop's page is dressed (<c>aidyn:backdrop/n</c>, keyed by the original's picture number, <c>libraryType</c>): the picture
/// under the text, the text's colour and shadow, what the cursor's choice pulses between, and whether the text is narrowed
/// (<c>Backdrop.Page</c>, <c>0x80047930</c> in 1.0, docs/systems/ui.md#books-and-the-help-menu). A backdrop or the help menu names
/// one (<see cref="ScriptRecord.Backdrop"/>). Where the text, the choices and the picture are laid out stays the page's.
/// </summary>
/// <param name="Picture">The image under the text, drawn opaque over the 320 × 240 frame.</param>
/// <param name="TextColor">The text's colour, and the choices' off the cursor.</param>
/// <param name="PulseFrom">The colour the cursor's choice pulses from (<c>WidgetScrollMenu.SetPulse</c>).</param>
/// <param name="PulseTo">The colour it pulses toward, a step a frame, 20 steps, never quite reaching it.</param>
/// <param name="Shadow">A shadow under the text and the choices off the cursor (<c>WidgetShadowText</c>), or none.</param>
/// <param name="Narrow">
/// The text wraps 16 short of the page's right edge, at x 240 rather than 256 (<c>0x80046ea0</c>), and the choices don't. Left out
/// when false.
/// </param>
public sealed record BackdropRecord(RecordId Id, [property: RefersTo(RecordTypes.Image)] RecordId Picture, Rgba TextColor, Rgba PulseFrom, Rgba PulseTo, TextShadow? Shadow = null,
    bool Narrow = false);

/// <summary>A shadow drawn under text, in its colour and offset by so many pixels (<c>WidgetShadowText</c>).</summary>
/// <param name="Color">The shadow's colour.</param>
/// <param name="X">How many pixels right of the text it's drawn.</param>
/// <param name="Y">How many pixels below the text it's drawn.</param>
public readonly record struct TextShadow(Rgba Color, int X, int Y);
