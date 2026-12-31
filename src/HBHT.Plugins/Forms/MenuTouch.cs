using System.Text.Json;
using System.Text.Json.Nodes;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>What a gesture on a menu makes of its elements (docs/systems/editor.md#editing-a-menu-by-sight), to be shown while it goes on and then written as one step.</summary>
/// <param name="What">What it does, for the step's words: "Move box".</param>
/// <param name="Elements">The elements that aren't what they were, as they come to be.</param>
public sealed record MenuTouch(string What, IReadOnlyDictionary<string, MenuElement> Elements)
{
    /// <summary>What there is to say of it, in a sentence or two, or nothing.</summary>
    public string Says { get; init; } = "";

    /// <summary>The menu with it done.</summary>
    public MenuRecord On(MenuRecord menu) => Elements.Count == 0 ? menu
        : menu with { Elements = new Dictionary<string, MenuElement>(menu.Elements.Select(e => KeyValuePair.Create(e.Key, Elements.GetValueOrDefault(e.Key, e.Value))), StringComparer.Ordinal) };

    /// <summary>Whether it changes anything a record says.</summary>
    public bool IsChange(MenuRecord menu) => Elements.Any(e => !menu.Elements.TryGetValue(e.Key, out var was) || Differing(was, e.Value).Count > 0);

    /// <summary>Writes it in a menu's JSON: the fields that differ and no others, so that what couldn't be read of the rest stays as its author left it.</summary>
    public void Write(JsonObject json, MenuRecord was)
    {
        foreach (var (name, element) in Elements)
        {
            foreach (var (field, value) in Differing(was.Elements[name], element))
                FormEdits.Set(json, Menu, FieldPath.Root.Field("elements").Entry(name).Field(field), value);
        }
    }

    private static readonly FieldType Menu = FieldType.Of(typeof(MenuRecord));

    /// <summary>The fields that two elements differ in, as the second has them.</summary>
    private static List<(string Field, JsonNode? Value)> Differing(MenuElement was, MenuElement now)
    {
        if (ReferenceEquals(was, now) || was == now)
            return [];
        var (before, after) = (JsonSerializer.SerializeToNode(was, PluginJson.Options)!.AsObject(), JsonSerializer.SerializeToNode(now, PluginJson.Options)!.AsObject());
        return [.. before.Select(f => f.Key).Union(after.Select(f => f.Key)).Where(f => !RecordJson.Identical(before[f], after[f])).Select(f => (f, after[f]))];
    }
}
