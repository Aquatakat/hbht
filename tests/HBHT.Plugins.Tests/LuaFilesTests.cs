using HBHT.Plugins.Records;

namespace HBHT.Plugins.Tests;

/// <summary>
/// A plugin's Lua as the plugins see it (docs/systems/lua.md): a <c>lua</c> op names its file by plugin and path, which validation finds and
/// compiles, blaming the plugin for a file that isn't there or doesn't compile; it declares what its handler touches, which the references'
/// check holds to the records' types and the quest atlas reads.
/// </summary>
public sealed class LuaFilesTests : IDisposable
{
    private readonly TempPlugins _temp = new();

    public void Dispose() => _temp.Dispose();

    private string Base() => _temp.Add("aidyn", null, ("flags.json", """
        [{ "id": "aidyn:flag/0" }, { "id": "aidyn:flag/1", "initial": true }, { "id": "aidyn:flag/2" }, { "id": "aidyn:flag/3" }]
        """));

    private PluginSet Load(string triggers, params (string Path, string Source)[] files)
    {
        var mod = _temp.Add("mymod", ["aidyn"], ("triggers.json", triggers));
        foreach (var (path, source) in files)
            TempPlugins.Lua(mod, path, source);
        return PluginSet.Load([Base(), mod]);
    }

    [Theory]
    [InlineData("mymod:quest.lua", "mymod", "quest.lua")]
    [InlineData("mymod:quests/maren-2.lua", "mymod", "quests/maren-2.lua")]
    public void AFilesNameIsItsPluginAndItsPathInTheLuaFolder(string name, string plugin, string path)
    {
        Assert.True(LuaFiles.TryParse(name, out var p, out var f));
        Assert.Equal((plugin, path), (p, f));
    }

    [Theory]
    [InlineData("quest.lua")]
    [InlineData("mymod:quest")]
    [InlineData("mymod:../aidyn/x.lua")]
    [InlineData("mymod:/abs.lua")]
    [InlineData("MyMod:quest.lua")]
    [InlineData("mymod:a//b.lua")]
    public void ANameOutsideItsPluginsLuaFolderIsNone(string name) => Assert.False(LuaFiles.TryParse(name, out _, out _));

    [Fact]
    public void AGoodOpValidatesAndItsCodeIsCompiledOnceForTheSet()
    {
        var set = Load("""
            [{ "id": "mymod:trigger/0", "on": "game.started",
               "do": [{ "op": "lua", "file": "mymod:quest.lua", "handler": "started", "reads": ["aidyn:flag/1"], "writes": ["aidyn:flag/2"] }] }]
            """, ("quest.lua", "function started(e) flag.set('aidyn:flag/2') end"));

        var report = set.ValidateHeld();
        Assert.True(report.IsClean, report.Describe());
        var lua = Assert.IsType<ScriptOp.Lua>(Assert.Single(set.Get<TriggerRecord>(RecordId.Parse("mymod:trigger/0")).Do));
        Assert.Equal([RecordId.Parse("aidyn:flag/1")], lua.Reads);
        Assert.Equal([RecordId.Parse("aidyn:flag/2")], lua.Writes);
        var file = set.Lua.Get("mymod:quest.lua");
        Assert.Equal(("mymod", "mymod/lua/quest.lua", null), (file.Plugin, file.Chunk, file.Problem));
        Assert.Same(file.Code, set.Lua.Get("mymod:quest.lua").Code);
    }

    [Fact]
    public void AFileThatIsntThereOrDoesntCompileAndAHandlerThatIsntANameAreTheModsProblems()
    {
        var set = Load("""
            [{ "id": "mymod:trigger/0", "on": "game.started", "do": [
                { "op": "lua", "file": "mymod:missing.lua", "handler": "go" },
                { "op": "lua", "file": "mymod:broken.lua", "handler": "go" },
                { "op": "lua", "file": "mymod:quest.lua", "handler": "end" },
                { "op": "lua", "file": "nomod:quest.lua", "handler": "go" },
                { "op": "lua", "file": "quest.lua", "handler": "go" },
                { "op": "lua", "file": "mymod:quest.lua", "handler": "go", "between": { "min": 1 } }
              ] }]
            """, ("quest.lua", "function go() end"), ("broken.lua", "function go(\n  return 1\nend"));

        var problems = set.ValidateHeld().Problems.ToDictionary(p => p.Path);
        Assert.All(problems.Values, p => Assert.Equal("mymod", p.Plugin));
        Assert.Contains("mymod has no lua/missing.lua", problems["do[0]"].Message, StringComparison.Ordinal);
        Assert.Contains("mymod/lua/broken.lua:2:", problems["do[1]"].Message, StringComparison.Ordinal);
        Assert.Contains("\"end\" isn't a name", problems["do[2]"].Message, StringComparison.Ordinal);
        Assert.Contains("nomod, which isn't loaded", problems["do[3]"].Message, StringComparison.Ordinal);
        Assert.Contains("isn't a Lua file's name", problems["do[4]"].Message, StringComparison.Ordinal);
        Assert.Contains("Only a condition has a between", problems["do[5]"].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ADeclarationNamesFlagsItemsAndEntitiesThatAreThere()
    {
        var set = Load("""
            [{ "id": "mymod:trigger/0", "on": "game.started", "do": [
                { "op": "lua", "file": "mymod:quest.lua", "handler": "go", "reads": ["aidyn:stat/0"], "writes": ["mymod:flag/nope"] }
              ] }]
            """, ("quest.lua", "function go() end"));

        var problems = set.Validate().Problems;
        Assert.Contains(problems, p => p.Path == "do[0].reads[0]" && p.Kind != ProblemKind.Dangling);
        Assert.Contains(problems, p => p.Path == "do[0].writes[0]" && p.Kind == ProblemKind.Dangling);
    }

    [Fact]
    public void ALuaOpRunsAnywhereAnOpCanIncludingInsideABattle()
    {
        var set = Load("""
            [
              { "id": "mymod:trigger/0", "on": "combatant.died",
                "if": [{ "op": "lua", "file": "mymod:quest.lua", "handler": "go", "between": { "min": 1, "max": 3 } }],
                "do": [{ "op": "lua", "file": "mymod:quest.lua", "handler": "go" }] },
              { "id": "mymod:script/talk", "number": 0, "mode": "Conversation", "nodes": [
                { "index": 0, "kind": "If", "condition": { "op": "lua", "file": "mymod:quest.lua", "handler": "go" }, "links": [1, 1],
                  "setup": [{ "op": "lua", "file": "mymod:quest.lua", "handler": "go" }] },
                { "index": 1, "kind": "Line", "text": "Hi.", "effect": { "op": "lua", "file": "mymod:quest.lua", "handler": "go" } }
              ] }
            ]
            """, ("quest.lua", "function go() return 1 end"));

        var report = set.ValidateHeld();
        Assert.True(report.IsClean, report.Describe());
    }

    [Fact]
    public void TheAtlasSeesTheFlagsALuaOpDeclares()
    {
        var set = Load("""
            [
              { "id": "mymod:trigger/0", "on": "game.started",
                "do": [{ "op": "lua", "file": "mymod:quest.lua", "handler": "go", "reads": ["aidyn:flag/3"], "writes": ["aidyn:flag/2"] }] },
              { "id": "mymod:script/talk", "number": 0, "mode": "Conversation", "nodes": [
                { "index": 0, "kind": "Line", "text": "Hi.", "effect": { "op": "lua", "file": "mymod:quest.lua", "handler": "go", "writes": ["aidyn:flag/2"] } }
              ] }
            ]
            """, ("quest.lua", "function go() end"));

        var index = QuestIndex.Build(set);
        var trigger = RecordId.Parse("mymod:trigger/0");
        var script = RecordId.Parse("mymod:script/talk");
        Assert.Contains(new FlagUse(RecordId.Parse("aidyn:flag/3"), trigger, FlagAccess.Read, FlagRole.Lua), index.UsesBy(trigger));
        Assert.Contains(new FlagUse(RecordId.Parse("aidyn:flag/2"), trigger, FlagAccess.Set, FlagRole.Lua), index.UsesBy(trigger));
        Assert.Contains(new FlagUse(RecordId.Parse("aidyn:flag/2"), script, FlagAccess.Set, FlagRole.Lua, 0), index.UsesBy(script));
    }
}
