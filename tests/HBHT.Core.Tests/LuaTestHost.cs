using HBHT.Core.Lua;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Tests;

/// <summary>
/// A Lua host over a plugin of hand-written Lua files, <c>t</c>, with flags 0–9 and the script tests' world: each body given runs as a
/// handler, <c>function probe(e) … end</c>, in a file of its own, and what it prints is kept.
/// </summary>
internal sealed class LuaTestHost : IDisposable
{
    private readonly TempPlugins _temp = new();
    private readonly string _plugin;
    private int _files;

    public LuaTestHost()
    {
        _plugin = _temp.Add("t", null);
        Set = PluginSet.Load([_plugin]);
        Host = new LuaHost(Set, World, Flags, Random) { Output = Printed.Add };
    }

    public PluginSet Set { get; }
    public ScriptRunnerTests.World World { get; } = new();
    public Flags.FlagNetwork Flags { get; } = ScriptRunnerTests.Flags();
    public Lcg Random { get; } = new();
    public LuaHost Host { get; }
    public List<string> Printed { get; } = [];

    /// <summary>Writes a file of the plugin, and returns its name.</summary>
    public string File(string source) => TempPlugins.Lua(_plugin, $"f{_files++}.lua", source);

    /// <summary>A <c>lua</c> op calling <c>probe</c> in a new file with this body.</summary>
    public ScriptOp.Lua Op(string body, IReadOnlyList<RecordId>? reads = null, IReadOnlyList<RecordId>? writes = null) =>
        new(File($"function probe(e)\n{body}\nend\n"), "probe") { Reads = reads, Writes = writes };

    /// <summary>Runs a body as a trigger's effect on no event, or where <paramref name="call"/> says.</summary>
    public LuaResult Run(string body, LuaCall? call = null, IReadOnlyList<RecordId>? reads = null, IReadOnlyList<RecordId>? writes = null) =>
        Host.Run(Op(body, reads, writes), call ?? new LuaCall(OpUse.Trigger));

    /// <summary>Runs a body and returns what it printed, one line per <c>print</c>, failing if the handler failed.</summary>
    public string Print(string body, IReadOnlyList<RecordId>? reads = null, IReadOnlyList<RecordId>? writes = null)
    {
        Printed.Clear();
        var result = Run(body, null, reads, writes);
        Assert.True(result.Completed, result.Problem);
        return string.Join("\n", Printed);
    }

    public void Dispose() => _temp.Dispose();
}
