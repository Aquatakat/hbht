using System.Text.Json;
using System.Text.Json.Nodes;
using HBHT.Core.Menus;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests.Menus;

/// <summary>What a menu changed by hand comes to in a mod's files: as small a patch as says it, none once it's back, and the file as it was to the byte once it's undone.</summary>
public sealed class MenuSightEditTests(MenuWorld world) : IClassFixture<MenuWorld>
{
    private static readonly RecordId Base = RecordId.Named(RecordTypes.Menu, "conversation");

    private ModSession Open(string id, string? records = null)
    {
        var plugins = Path.GetDirectoryName(world.Folder)!;
        if (records is not null)
        {
            var dir = Path.Combine(plugins, id, "records");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(plugins, id, "plugin.json"), TempPlugins.Manifest(id, "aidyn"));
            File.WriteAllText(Path.Combine(dir, "menus.json"), records);
            return ModSession.Open(plugins, id);
        }
        return ModSession.New(plugins, new PluginManifest(id, id, "1.0.0", ["aidyn"]));
    }

    private static MenuSight Sight(ModSession session, RecordId menu)
    {
        var beneath = session.Mod!.GetJsonBeneath(menu) is { } json ? MenuRecord.WhatReads(json) : null;
        return new(session.Plugins, session.Plugins.Get<MenuRecord>(menu), beneath, MenuStyles.For(session.Plugins).Offered[0], new TestModel { Line = "aab", Speaking = true, Choices = ["a"] }, (320, 240));
    }

    private static void Do(ModSession session, RecordId menu, MenuTouch touch)
    {
        var was = session.Plugins.Get<MenuRecord>(menu);
        new RecordForm(session, menu).Change(touch.What, json => touch.Write(json, was));
    }

    /// <summary>The mod's patch to the base's menu, or null for none.</summary>
    private static string? Patch(ModSession session) =>
        session.ChangeTo(Base) is { } change ? string.Join("; ", change.Fields.Select(f => $"{f.Path} {(f.Now is null ? "none" : JsonSerializer.Serialize(f.Now))}").Order(StringComparer.Ordinal)) : null;

    [Fact]
    public void DraggingWhatsTheBasesWritesOnlyThoseFieldsAndDraggingItBackTakesThemAway()
    {
        var session = Open("drags");
        Do(session, Base, Sight(session, Base).Move("a", -1, 7, 0));
        Assert.Equal("elements.a.x 7", Patch(session));
        Do(session, Base, Sight(session, Base).Move("a", -1, 0, -3));
        Assert.Equal("elements.a.x 7; elements.a.y -3", Patch(session));
        Do(session, Base, Sight(session, Base).Room("a", MenuRoom.Padding, MenuSide.Left, 4));
        Assert.Equal("elements.a.padding {\"left\":4}; elements.a.x 7; elements.a.y -3", Patch(session));
        Do(session, Base, Sight(session, Base).Room("a", MenuRoom.Padding, MenuSide.Left, -4));
        Do(session, Base, Sight(session, Base).Move("a", -1, -7, 3));
        Assert.Null(Patch(session));
        Assert.Empty(session.Mod!.FilesOf(Base));
    }

    [Fact]
    public void WhateverIsDoneToRandomMenusUndoingItGivesTheFileBackToTheByte()
    {
        const int Menus = 24;
        var random = new Random(7);
        var text = new System.Text.StringBuilder("// Menus, made up.\r\n[\r\n").Append("""  { "id": "undoes:menu/frame", "kind": "Part", "resolution": "Lines", "elements": { "in": { "stack": "Column", "gap": 1, "slot": true } } }""").Append(",\r\n");
        for (var m = 0; m < Menus; m++)
        {
            var elements = new JsonObject { ["screen"] = new JsonObject { ["width"] = "100%", ["height"] = "100%" } };
            for (var i = 0; i < 7; i++)
            {
                var e = new JsonObject { ["parent"] = i == 0 || random.Next(3) == 0 ? "screen" : $"e{random.Next(i)}", ["order"] = random.Next(-1, 3), ["width"] = random.Next(3) switch { 0 => "content", _ => random.Next(10, 90) }, ["height"] = random.Next(10, 90) };
                if (random.Next(2) == 0)
                    e["y"] = random.Next(2) == 0 ? random.Next(-20, 20) : JsonNode.Parse("""{ "bind": "speaking", "stops": [[0, 4], [1, -9]] }""");
                if (random.Next(3) == 0)
                    e["stack"] = random.Next(2) == 0 ? "Row" : "Column";
                if (random.Next(3) == 0)
                    e["margin"] = new JsonObject { ["left"] = 2, ["bottom"] = -1 };
                if (random.Next(4) == 0)
                    e["change"] = JsonNode.Parse("""{ "on": "line", "ticks": 9, "how": "Slide", "x": 40 }""");
                if (random.Next(5) == 0)
                    e["clip"] = JsonNode.Parse("""{ "left": 2 }""");
                if (random.Next(5) == 0)
                    e["group"] = true;
                if (random.Next(5) == 0)
                    e["opacity"] = JsonNode.Parse("""{ "bind": "up", "stops": [[0, 0.5], [9, 1]] }""");
                if (random.Next(4) == 0)
                {
                    e.Remove("stack");
                    e["menu"] = "undoes:menu/frame";
                }
                elements[$"e{i}"] = e;
            }
            // Each element on a line of its own, with its author's words about it.
            text.Append($"  {{ \"id\": \"undoes:menu/m{m}\", \"kind\": \"Conversation\", \"resolution\": \"Lines\", /* its styles */ \"styles\": {{ \"aidyn:menustyle/original\": {{ \"height\": 240, \"root\": \"screen\" }} }}, \"tracks\": {{ \"up\": {{ \"stops\": {{ \"away\": 0, \"there\": 9 }} }} }},\r\n    \"elements\": {{\r\n");
            text.AppendJoin(",\r\n", elements.Select(e => $"      \"{e.Key}\":   {JsonSerializer.Serialize(e.Value)} // {e.Key}'s own")).Append("\r\n    } }").Append(m < Menus - 1 ? ",\r\n" : "\r\n");
        }
        // One comment a line, after the comma it would otherwise hide.
        var file = System.Text.RegularExpressions.Regex.Replace(text.Append("]\r\n").ToString(), "( // [^\r\n]*),\r\n", ",$1\r\n");
        var session = Open("undoes", file);
        Assert.Empty(session.Mod!.Unsaved);
        var steps = 0;
        for (var m = 0; m < Menus; m++)
        {
            var menu = RecordId.Parse($"undoes:menu/m{m}");
            for (var step = 0; step < 8; step++)
            {
                var sight = Sight(session, menu);
                var places = sight.Places.Where(p => p.Element != "screen" && !p.Element.Contains('.')).ToList();
                var name = places[random.Next(places.Count)].Element;
                var others = sight.Menu.Elements.Keys.ToList();
                var touch = random.Next(6) switch
                {
                    0 => sight.Move(name, -1, random.Next(-30, 30), random.Next(-30, 30)),
                    1 => sight.Size(name, -1, MenuSide.Left | MenuSide.Bottom, random.Next(-30, 30), random.Next(-30, 30)),
                    2 => sight.Room(name, MenuRoom.Margin, MenuSide.Top, random.Next(-9, 9)),
                    3 => sight.WhyNoPoints(name) is null ? sight.Point(name, -1, new(1, 0.5f), null) : null,
                    4 => sight.HoldOf(name).Offers.FirstOrDefault()?.Touch,
                    _ => sight.Put(name, -1, others[random.Next(others.Count)], random.Next(4)).Touch,
                };
                if (touch is null || !touch.IsChange(sight.Menu))
                    continue;
                Do(session, menu, touch);
                steps++;
                // What was shown while it was dragged is what the file says.
                var (shown, now) = (touch.On(sight.Menu), session.Plugins.Get<MenuRecord>(menu));
                Assert.All(shown.Elements, e => Assert.Equal(JsonSerializer.Serialize(e.Value, PluginJson.Options), JsonSerializer.Serialize(now.Elements[e.Key], PluginJson.Options)));
                Assert.Empty(session.Check.Report.All);
            }
        }
        Assert.True(steps > 100);
        Assert.NotEmpty(session.Mod.Unsaved);
        while (session.Mod.Undoable is not null)
            session.Undo();
        Assert.Empty(session.Mod.Unsaved);
        // And the elements' own words are there after a step.
        Do(session, RecordId.Parse("undoes:menu/m0"), Sight(session, RecordId.Parse("undoes:menu/m0")).Move("e0", -1, 3, 3));
        session.Save();
        var saved = File.ReadAllText(Path.Combine(session.PluginsFolder, "undoes", "records", "menus.json"));
        Assert.Single(file.Split("\r\n").Except(saved.Split("\r\n")));
        Assert.Contains("// e0's own", saved[..saved.IndexOf("\"undoes:menu/m1\"", StringComparison.Ordinal)], StringComparison.Ordinal);
        session.Undo();
        session.Save();
        Assert.Equal(file, File.ReadAllText(Path.Combine(session.PluginsFolder, "undoes", "records", "menus.json")));
    }
}
