using HBHT.Core.Lua;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;

namespace HBHT.Core.Tests;

/// <summary>A small base game and a mod over it, <c>m</c>, with a trigger that calls <c>onKill</c> in <c>hunt.lua</c> as someone dies in a battle: what the tests of writing Lua are over.</summary>
public abstract class LuaModTest : IDisposable
{
    protected static readonly RecordId Hunt = Id("m:lua/hunt.lua"), Kill = Id("m:trigger/kill");

    private readonly TempPlugins _temp = new();

    protected LuaModTest()
    {
        _temp.Add(BasePlugin.Folder, null, ("base.json", """
            [
              { "id": "aidyn:flag/1", "label": "Met the hermit" }, { "id": "aidyn:flag/2", "label": "Found the cave" },
              { "id": "aidyn:entity/0x0001", "name": "Giant Rat" }, { "id": "aidyn:entity/0x0002", "name": "Alaron" },
              { "id": "aidyn:item/0x0701", "kind": "Weapon", "name": "Long Bow" }, { "id": "aidyn:spell/0x0301", "name": "Flames" },
              { "id": "aidyn:stat/2", "name": "Strength" }, { "id": "aidyn:skill/3", "name": "Theft" }
            ]
            """));
        _temp.AddRaw(BasePlugin.Folder, TempPlugins.Manifest("aidyn"));
        _temp.Add("m", ["aidyn"], ("m.json", """
            [
              { "id": "m:flag/asked", "label": "Maren asked for her bow" }, { "id": "m:flag/hunted", "label": "The first bounty" }, { "id": "m:item/bow", "kind": "Weapon", "name": "Maren's Bow" },
              { "id": "m:entity/maren", "name": "Maren" },
              { "id": "m:trigger/kill", "on": "combatant.died", "do": [{ "op": "lua", "file": "m:hunt.lua", "handler": "onKill", "reads": ["m:flag/asked"], "writes": ["m:flag/hunted"] }] }
            ]
            """));
        TempPlugins.Lua(Path.Combine(_temp.Root, "m"), "hunt.lua", "function onKill(e)\nend\n");
        Session = ModSession.Open(_temp.Root, "m");
    }

    protected ModSession Session { get; private set; }

    protected static RecordId Id(string id) => RecordId.Parse(id);

    /// <summary>What's wrong with the file made this, each as the text that's marked and what's said of it.</summary>
    protected IReadOnlyList<(string At, string Message, LuaFix? Fix)> Wrong(string text) =>
        [.. Report(text).Mistakes.Select(m => (text[m.Start..m.End], m.Message, m.Fix))];

    protected LuaReport Report(string text) => LuaCheck.Of(Session.Catalog, Hunt, text);

    /// <summary>The body of a handler, with what's wrong with it.</summary>
    protected IReadOnlyList<(string At, string Message, LuaFix? Fix)> InHandler(string body) => Wrong($"function onKill(e)\n{body}\nend\n");

    /// <summary>Makes a trigger of the mod's what these fields say.</summary>
    protected void Trigger(string fields, string key = "kill") => Session.SetJson(Id($"m:trigger/{key}"), $$"""{ "id": "m:trigger/{{key}}", {{fields}} }""");

    public void Dispose()
    {
        _temp.Dispose();
        GC.SuppressFinalize(this);
    }
}
