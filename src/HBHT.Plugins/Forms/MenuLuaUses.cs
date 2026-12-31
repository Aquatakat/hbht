using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>What of a mod's Lua is a menu's own (docs/systems/menus.md#a-menus-lua), which draws, rather than a handler's, which plays.</summary>
public static class MenuLuaUses
{
    /// <summary>The menus that have a file for their own.</summary>
    public static IReadOnlyList<MenuRecord> Of(PluginCatalog catalog, RecordId file)
    {
        var name = LuaFiles.NameOf(file);
        return [.. catalog.ReferencesTo(file).Select(r => r.From).Where(r => r.Type == RecordTypes.Menu).Distinct().Select(catalog.Plugins.GetJson).OfType<System.Text.Json.Nodes.JsonObject>()
            .Select(MenuRecord.WhatReads).OfType<MenuRecord>().Where(m => m.Lua?.File == name)];
    }

    /// <summary>
    /// Where a menu's own Lua, that of its commands' and its <c>opens</c>, and their ops have a name written by itself or before a dot, for whoever has called what has that name something else.
    /// </summary>
    public static IReadOnlyList<string> StillSaying(Editing.ModSession session, RecordId menu, string name)
    {
        if (session.Plugins.TryGet<MenuRecord>(menu) is not { } its || session.GetJson(menu) is not { } json)
            return [];
        List<string> found = [];
        HashSet<string> files = [];
        if (its.Lua is { File: { } own })
            files.Add(own);
        foreach (var part in (string[])["opens", "commands"])
            In(json[part], part);
        foreach (var file in files)
        {
            var lines = (LuaFiles.IdOf(file) is { } id ? session.Plugins.Lua.SourceOf(id) : null)?.Split('\n') ?? [];
            var on = Enumerable.Range(1, lines.Length).Where(i => System.Text.RegularExpressions.Regex.IsMatch(lines[i - 1], $@"(['""]){System.Text.RegularExpressions.Regex.Escape(name)}(\.|\1)")).ToList();
            if (on.Count > 0)
                found.Add($"{file} on line{(on.Count == 1 ? "" : "s")} {string.Join(", ", on)}");
        }
        return found;

        void In(System.Text.Json.Nodes.JsonNode? node, string path)
        {
            switch (node)
            {
                case System.Text.Json.Nodes.JsonObject its:
                    if (its["op"]?.ToString() == "lua" && its["file"]?.ToString() is { } file)
                        files.Add(file);
                    foreach (var (key, value) in its.Where(i => i.Key is not ("op" or "file" or "handler")))
                        In(value, $"{path}.{key}");
                    break;
                case System.Text.Json.Nodes.JsonArray list:
                    for (var i = 0; i < list.Count; i++)
                        In(list[i], $"{path}[{i}]");
                    break;
                case System.Text.Json.Nodes.JsonValue value when value.TryGetValue(out string? said) && (said == name || said.StartsWith(name + ".", StringComparison.Ordinal)):
                    found.Add(path);
                    break;
            }
        }
    }

    /// <summary>What a function of a menu's is given, its one argument, by the function's name.</summary>
    public static IReadOnlyList<LuaFact> FactsOf(string function) => function switch
    {
        "pressed" => [new("press", "which of the menu's presses it is", [], []), new("row", "the row it was pressed in, from 1, for one that takes a row", [], [], IsNumber: true),
            new("values", "what that row has, by name", [], []), new("share", "how far across it was pressed, from 0 to 1, for one that takes a share", [], [], IsNumber: true)],
        "pointed" => [new("press", "what a click there would ask for, or nil", [], []), new("list", "the list whose row the pointer's on, or nil", [], []), new("row", "that row, from 1", [], [], IsNumber: true)],
        _ => [],
    };

    /// <summary>
    /// Gives a menu a file of its own, in one step: made, with each function in it that it says it has, and named by the menu, whose <c>own</c> has a first value for it to set.
    /// </summary>
    public static RecordId Begin(Editing.ModSession session, RecordId menu)
    {
        var mod = session.Mod ?? throw new Editing.ModEditException("There's no mod open to put it in.");
        if (session.Plugins.GetJson(menu)?["lua"] is not null)
            throw new Editing.ModEditException("The menu has a file of its own already.");
        var path = LuaEdits.PathFor(session, "", menu);
        var file = LuaEdits.FileOf(session, path);
        var hasOwn = session.Plugins.GetJson(menu)?["own"] is System.Text.Json.Nodes.JsonObject { Count: > 0 };
        session.Edit($"Give {RecordNames.Of(session.Catalog, menu)} Lua of its own", m =>
        {
            m.Change(menu, record =>
            {
                record["lua"] = new System.Text.Json.Nodes.JsonObject { ["file"] = LuaFiles.NameOf(file), ["has"] = new System.Text.Json.Nodes.JsonArray(nameof(MenuLuaCall.Opened), nameof(MenuLuaCall.Tick)) };
                if (!hasOwn)
                    record["own"] = new System.Text.Json.Nodes.JsonObject { ["ticks"] = new System.Text.Json.Nodes.JsonObject { ["kind"] = nameof(MenuValueKind.Number), ["label"] = "How long the menu has been up, to begin with" } };
            });
            m.SetLua(path, hasOwn ? Starts.Replace("  menu.set('ticks', menu.ticks())\n", "", StringComparison.Ordinal) : Starts);
        });
        return file;
    }

    private const string Starts = """
        -- The menu's own Lua: it draws, and can't touch the game. What it sets are the menu's "own" values, which elements bind.

        -- The menu has come up.
        function opened()
        end

        -- Sixty times a second while it's up.
        function tick()
          menu.set('ticks', menu.ticks())
        end

        """;
}
