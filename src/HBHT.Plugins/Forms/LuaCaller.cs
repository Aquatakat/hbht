using System.Text.Json.Nodes;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>An op that calls a function of a Lua file (docs/systems/lua.md#the-op), as its record's JSON has it, so that one that can't be read yet counts too.</summary>
/// <param name="Op">Where the op is in the record.</param>
/// <param name="Json">The op, the plugins' own: read it, don't change it.</param>
/// <param name="Place">What it runs as: a trigger's effect or condition, or a node's setup, condition or effect.</param>
/// <param name="Event">The event that the trigger it's in is on, or null in a script, or where there's none yet.</param>
/// <param name="Node">The node it's in, by its key, or null in a trigger.</param>
public sealed record LuaCaller(RecordId Record, FieldPath Op, JsonObject Json, OpUse Place, string? Event, string? Node)
{
    /// <summary>The file, as the op names it.</summary>
    public string File => Text("file");

    public string Handler => Text("handler");

    public IReadOnlyList<RecordId> Reads => Ids("reads");

    public IReadOnlyList<RecordId> Writes => Ids("writes");

    /// <summary>The names in its <c>args</c>.</summary>
    public IReadOnlyList<string> Args => Json["args"] is JsonObject args ? [.. args.Select(a => a.Key)] : [];

    private string Text(string field) => Json[field] is JsonValue value && value.TryGetValue(out string? text) ? text : "";

    private IReadOnlyList<RecordId> Ids(string field) => Json[field] is JsonArray ids ? [.. ids.Select(i => RecordId.TryParse(i?.ToString(), out var id) ? id : (RecordId?)null).OfType<RecordId>()] : [];

    /// <summary>The op as the game has it, or null for one that can't be read.</summary>
    public ScriptOp.Lua? Read()
    {
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<ScriptOp>(Json, PluginJson.Options) as ScriptOp.Lua;
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Every op that calls a function of a file, as the catalog's references to it have them.</summary>
    public static IReadOnlyList<LuaCaller> Of(PluginCatalog catalog, RecordId file)
    {
        var name = LuaFiles.NameOf(file);
        return [.. catalog.ReferencesTo(file).Select(r => r.From).Distinct().SelectMany(record => In(catalog.Plugins, record)).Where(c => c.File == name)];
    }

    /// <summary>The ops in a record that call Lua.</summary>
    public static IEnumerable<LuaCaller> In(PluginSet plugins, RecordId record)
    {
        if (RecordTypes.ClassOf(record.Type) is not { } type || plugins.GetJson(record) is not { } json)
            return [];
        var on = json["on"] is JsonValue value && value.TryGetValue(out string? name) && name.Length > 0 ? name : null;
        return Within(json, FieldType.Of(type), FieldPath.Root, null);

        IEnumerable<LuaCaller> Within(JsonNode? at, FieldType of, FieldPath path, string? node)
        {
            switch (at, of.Kind)
            {
                case (JsonObject o, FieldKind.Object) when of.Type == typeof(ScriptOp) || of.Type.IsSubclassOf(typeof(ScriptOp)):
                    if (o["op"]?.ToString() == "lua")
                        yield return new LuaCaller(record, path, o, of.Place, record.Type == RecordTypes.Trigger ? on : null, node);
                    break;
                case (JsonObject o, FieldKind.Object):
                    foreach (var (field, inner) in o)
                    {
                        foreach (var found in RecordSchema.Find(of.ConcreteOf(o), field) is { } property ? Within(inner, FieldType.Of(property), path.Field(field), node) : [])
                            yield return found;
                    }
                    break;
                case (JsonArray a, FieldKind.List):
                    for (var i = 0; i < a.Count; i++)
                    {
                        var key = of.Keyed?.KeyOf(a[i]);
                        foreach (var found in Within(a[i], of.Element!, key is null ? path.Item(i) : path.Element(key, of.Keyed!), path.Text == "nodes" ? key : node))
                            yield return found;
                    }
                    break;
            }
        }
    }

    /// <summary>Who calls it and when, in words: "Maren's bounty, as someone dies in a battle".</summary>
    public string InWords(PluginCatalog catalog)
    {
        var name = RecordNames.Of(catalog, Record);
        var when = (Event is null ? null : TriggerEvents.Of(Event)?.Label ?? Event) is { } label ? char.ToLowerInvariant(label[0]) + label[1..] : null;
        // A trigger that has no event yet has nothing to say of when.
        var node = Node is null ? "" : $", node {Node}{((Place & OpUse.Setup) != 0 ? ", setting it up" : "")}";
        return $"{((Place & OpUse.Condition) != 0 ? "a condition of " : "")}{name}{(when is null ? node : $", as {when}")}";
    }
}
