using System.Diagnostics;
using System.Reflection;

namespace HBHT.Views;

/// <summary>
/// A line at startup saying how the core's code runs (docs/systems/runtime.md, "How the core is built"): whether HBHT.Core was built with
/// the JIT's optimiser on, and the tiered compilation settings in force: those the host handed the runtime from a
/// <c>runtimeconfig.json</c> (which the Godot editor's binary doesn't read from the app's) and the environment's, which every host honours.
/// </summary>
public static class JitReport
{
    public static string Line()
    {
        static bool Optimized(Assembly a) => a.GetCustomAttribute<DebuggableAttribute>() is not { IsJITOptimizerDisabled: true };
        static string Setting(string name) => AppContext.GetData(name)?.ToString() ?? "unset";
        var core = typeof(HBHT.Core.GameSession).Assembly;
        var plugins = typeof(HBHT.Plugins.PluginSet).Assembly;
        return $"Code: HBHT.Core {(Optimized(core) ? "optimized" : "NOT optimized")}, HBHT.Plugins {(Optimized(plugins) ? "optimized" : "not optimized")}, "
            + $"HBHT.Views {(Optimized(typeof(JitReport).Assembly) ? "optimized" : "not optimized")}; tiered compilation {Setting("System.Runtime.TieredCompilation")}, "
            + $"its call counting delay {Setting("System.Runtime.TieredCompilation.CallCountingDelayMs")} ms in the runtimeconfig and {Environment.GetEnvironmentVariable("DOTNET_TC_CallCountingDelayMs") ?? "unset"} in the environment, tiered PGO {Setting("System.Runtime.TieredPGO")}; .NET {Environment.Version}.";
    }
}
