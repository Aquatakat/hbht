using System.Globalization;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// An entity with no character sheet (docs/systems/characters.md#the-records): one from the original's dialogue entity table, a sign, an animal or a passer-by. It
/// talks and walks, but can't fight or join the party.
/// </summary>
public partial class SpeakerPanel : PagePanel
{
    public SpeakerPanel(PluginCatalog catalog, EntityRecord entity, Action<RecordId> open) : base(catalog, open)
    {
        var name = new Label { Text = entity.Name };
        name.AddThemeFontSizeOverride("font_size", 20);
        Body.AddChild(name);
        Line("No character sheet: it talks and walks, but can't fight or join the party.", Dim);
        Line($"Notices the party at {entity.Perception}.");
        if (entity.Body is { } body)
            Body.AddChild(LinkButton(body.Actor, $"Its actor, at scale {body.Scale.ToString(CultureInfo.InvariantCulture)}"));
        if (entity.Portrait is { } portrait)
            Body.AddChild(LinkButton(portrait, "Its portrait"));
        Line(entity.Sounds is null ? "Silent." : entity.Sounds.Footsteps is { } steps ? $"Its footsteps are {steps}." : "It makes no footsteps.", Dim);
    }
}
