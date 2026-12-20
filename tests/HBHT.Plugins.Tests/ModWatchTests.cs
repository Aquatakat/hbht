using HBHT.Plugins.Editing;

namespace HBHT.Plugins.Tests;

/// <summary>Files changed outside are told of once they've stopped changing (<see cref="ModWatch"/>).</summary>
public sealed class ModWatchTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("hbht-watch").FullName;
    private TimeSpan _now;

    private string Mod => Path.Combine(_root, "mm");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private void Write(string file, string text)
    {
        var path = Path.Combine(Mod, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private bool Look(ModWatch watch, double after = 0.3)
    {
        _now += TimeSpan.FromSeconds(after);
        return watch.Look(_now);
    }

    [Fact]
    public void AChangeIsToldOfOnceItRests()
    {
        // The folder isn't there until the mod's first saved.
        var watch = new ModWatch(Mod);
        Assert.False(Look(watch));
        Write("plugin.json", "{}");
        Assert.False(Look(watch));
        Assert.True(Look(watch));
        Assert.False(Look(watch));

        // One that's still being changed is waited for.
        Write("records/a.json", "[]");
        Assert.False(Look(watch));
        Write("records/b.json", "[1]");
        Assert.False(Look(watch));
        Assert.True(Look(watch));
        Write("lua/a.lua", "x");
        Assert.False(Look(watch));
        File.Delete(Path.Combine(Mod, "lua", "a.lua"));
        // It's as it was told of.
        Assert.False(Look(watch));
        Assert.False(Look(watch));

        // But not for ever.
        var looks = 0;
        do
        {
            Write("records/a.json", $"[{new string('1', looks + 1)}]");
            looks++;
        }
        while (!Look(watch));
        Assert.InRange(looks * 0.3, 6, 7);

        // What's beside the mod's files isn't the mod's.
        Write(".git/index", "x");
        Write("records/a.json.0.tmp", "x");
        Assert.False(Look(watch));
        Assert.False(Look(watch));
    }

    [Fact]
    public void AFileHalfWrittenIsWaitedForAWhile()
    {
        Write("records/a.json", "[]");
        var watch = new ModWatch(Mod);
        Write("records/a.json", "[ { \"id\": ");
        Assert.False(Look(watch));
        Assert.False(Look(watch));
        Write("records/a.json", "[ { \"id\": \"mm:flag/a\" } ]");
        Assert.False(Look(watch));
        Assert.True(Look(watch));
        // A mistake is told of too.
        Write("records/a.json", "[ { \"id\": ");
        Assert.False(Look(watch));
        Assert.False(Look(watch, 2));
        Assert.True(Look(watch, 2));
        Assert.False(Look(watch));
    }

    [Fact]
    public void AFolderThatGoesAndComesBackIsToldOf()
    {
        Write("plugin.json", "{}");
        var watch = new ModWatch(Mod);
        Directory.Move(Mod, Mod + "2");
        Assert.False(Look(watch));
        Assert.True(Look(watch));
        Directory.Move(Mod + "2", Mod);
        Assert.False(Look(watch));
        Assert.True(Look(watch));
    }
}
