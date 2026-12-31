using System.Globalization;
using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>
/// What an author can have a menu's Preview show otherwise than its situation does (docs/systems/editor.md#a-menus-page): its model's values, the flags it goes by and the player's switches; and what its
/// commands would do in the game.
/// </summary>
public static class MenuMadeUp
{
    /// <summary>What can be otherwise: the menu's values that hold still and are in no list, those a mod's menu declares first, then the settings and flags that it or its own Lua names, and then the rest.</summary>
    public static IReadOnlyList<MenuValueInfo> Of(PluginSet plugins, MenuRecord menu)
    {
        var model = MenuModels.For(menu);
        var its = model.Values.Where(v => !v.IsMoving && !model.OfLists.Contains(v) && menu.Own?.ContainsKey(v.Name) != true).ToLookup(v => menu.Values?.ContainsKey(v.Name) == true);
        var texts = new[] { plugins.GetJson(menu.Id)?.ToJsonString(), menu.Lua is { } lua && LuaFiles.IdOf(lua.File) is { } file ? plugins.Lua.SourceOf(file) : null };
        var named = texts.OfType<string>().SelectMany(MenuModels.NamedIn).Distinct().Select(MenuModels.NameOf).Select(n => MenuModels.NamedValue(plugins, menu.Kind, n)).OfType<MenuValueInfo>();
        return [.. its[true], .. named, .. its[false]];
    }

    /// <summary>Reads one of them from words. Whether it can be that.</summary>
    public static bool TryRead(PluginSet plugins, MenuValueInfo value, string words, out object? read)
    {
        read = words;
        switch (value.Kind)
        {
            case MenuValueKind.Flag:
                read = words == "true";
                return words is "true" or "false";
            case MenuValueKind.Number:
                (var isWhole, read) = (int.TryParse(words, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var whole), whole);
                return isWhole;
            case MenuValueKind.Measure:
                (var isNumber, read) = (float.TryParse(words, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && float.IsFinite(number), number);
                return isNumber;
            case MenuValueKind.Choice:
                return value.Names?.Contains(words) == true;
            case MenuValueKind.Image:
                read = RecordId.TryParse(words, out var id) ? id : null;
                return words.Length == 0 || read is not null && plugins.FindAsset(id, "png") is not null;
            default:
                return true;
        }
    }

    /// <summary>What a press or a menu's own Lua asks the game for, in words: which command it is, with what, and what it'd do.</summary>
    public static string WordsOf(MenuRecord menu, string command, int number)
    {
        if (MenuModels.For(menu).Command(command) is not { } its)
            return $"It asks for {command}, which the menu hasn't got.";
        var with = its.Takes switch { MenuCommandTakes.Row => $" with row {number + 1} of {its.List}", MenuCommandTakes.Share => $" with {number / (float)MenuCommandInfo.Whole:0.##}", _ => "" };
        if (menu.Commands?.GetValueOrDefault(command) is not { } own)
            return $"It asks the game for {command}{with}.{(its.Description.Length > 0 ? $" {its.Description}" : "")}";
        var does = (own.Do ?? []).Select(WordsOf).ToList();
        return $"It asks the game for {command}{with}, which {(own.If is { Count: > 0 } ? "where its if holds " : "")}{(does.Count == 0 ? "does nothing yet" : $"would do this: {string.Join("; ", does)}")}.";
    }

    private static string WordsOf(ScriptOp op)
    {
        if (op is ScriptOp.Lua lua)
            return $"Call {lua.Handler} in {lua.File}";
        if (System.Text.Json.JsonSerializer.SerializeToNode(op, PluginJson.Options) is not System.Text.Json.Nodes.JsonObject json)
            return op.ToString();
        var said = string.Join(", ", json.Where(f => f.Key != "op" && f.Value is not null).Select(f => f.Value is System.Text.Json.Nodes.JsonValue value ? value.ToString() : FieldWords.Label(f.Key)));
        return $"{OpWords.Name(json["op"]!.ToString())}{(said.Length == 0 ? "" : $" ({said})")}";
    }
}
