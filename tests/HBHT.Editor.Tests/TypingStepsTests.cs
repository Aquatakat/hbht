using HBHT.Plugins;

namespace HBHT.Editor.Tests;

/// <summary>What's typed in a box and the mod's steps undo as one history (docs/systems/editor.md#lua), whenever the typing is taken in.</summary>
public sealed class TypingStepsTests
{
    /// <summary>The mod's history of one text, and others' edits, each a step.</summary>
    private sealed class Mod
    {
        private readonly List<string> _done = [""];
        private readonly List<string> _undone = [];

        public string Text => _done[^1];
        public int Steps => _done.Count - 1;
        public void Write(string text)
        {
            _undone.Clear();
            _done.Add(text);
        }

        public bool Undo()
        {
            if (_done.Count == 1)
                return false;
            _undone.Add(_done[^1]);
            _done.RemoveAt(_done.Count - 1);
            return true;
        }
    }

    /// <summary>A text box as Godot's is: each thing typed has a version of its own, and taking it back is the version before.</summary>
    private sealed class Box
    {
        private readonly List<(string Text, uint Version)> _states = [("", 0)];
        private int _at;
        private uint _last;

        public string Text => _states[_at].Text;
        public uint Version => _states[_at].Version;
        public bool HasUndo => _at > 0;
        public bool HasRedo => _at < _states.Count - 1;
        public void Type(string more)
        {
            _states.RemoveRange(_at + 1, _states.Count - _at - 1);
            _states.Add((Text + more, ++_last));
            _at++;
        }

        public void Undo() => _at--;
        public void Redo() => _at++;
        public void Put(string text)
        {
            (_states[0], _at) = ((text, Version), 0);
            _states.RemoveRange(1, _states.Count - 1);
        }
    }

    private readonly Mod _mod = new();
    private readonly Box _box = new();
    private readonly TypingSteps _steps;

    public TypingStepsTests() => _steps = new TypingSteps(() => _mod.Text, _mod.Write, () => _mod.Undo());

    private void Take() => _steps.Take(_box.Text, _box.Version);

    [Fact]
    public void TakingBackInTheBoxGoesBackOverTheModsSteps()
    {
        _box.Type("a");
        _box.Type("b");
        Take();
        _box.Type("c");
        Take();
        Take();
        Assert.Equal(("abc", 2), (_mod.Text, _mod.Steps));

        // Part of the way back over a step, it's that step with less in it.
        _box.Undo();
        _box.Undo();
        Take();
        Assert.Equal(("a", 1), (_mod.Text, _mod.Steps));
        _box.Undo();
        Take();
        Assert.Equal(("", 0), (_mod.Text, _mod.Steps));
        // And forward again.
        _box.Redo();
        _box.Redo();
        Take();
        Assert.Equal(("ab", 1), (_mod.Text, _mod.Steps));
    }

    [Fact]
    public void SomeoneElsesStepIsntTakenBackByTyping()
    {
        _box.Type("a");
        Take();
        _mod.Write("a, and more");
        _box.Put(_mod.Text);
        _steps.Forget(_box.Version);
        _box.Type("!");
        Take();
        _box.Undo();
        Take();
        Assert.Equal(("a, and more", 2), (_mod.Text, _mod.Steps));
        // With nothing more of the box's, the mod's own last step is next.
        Assert.False(_box.HasUndo);
    }

    /// <summary>However it goes, what's typed is what the mod has once it's taken, and undoing all of it ends where it began with no step left.</summary>
    [Fact]
    public void AnyTypingUndoesWhole()
    {
        var random = new Random(7);
        for (var round = 0; round < 200; round++)
        {
            for (var i = 0; i < 40; i++)
            {
                switch (random.Next(5))
                {
                    case 0 when _box.HasUndo:
                        _box.Undo();
                        break;
                    case 1 when _box.HasRedo:
                        _box.Redo();
                        break;
                    case 2:
                        Take();
                        Assert.Equal(_box.Text, _mod.Text);
                        break;
                    default:
                        _box.Type(((char)('a' + random.Next(26))).ToString());
                        break;
                }
            }
            while (_box.HasUndo)
            {
                _box.Undo();
                if (random.Next(3) == 0)
                    Take();
            }
            Take();
            Assert.Equal(("", 0), (_mod.Text, _mod.Steps));
        }
    }

    [Fact]
    public void AFileThatsRenamedKeepsItsTabs()
    {
        var layout = new WorkspaceLayout();
        var (was, now) = (RecordId.Parse("m:lua/a.lua"), RecordId.Parse("m:lua/quests/b.lua"));
        var tab = layout.Open(was, OpenIn.Kept);
        layout.Open(RecordId.Parse("m:flag/a"), OpenIn.Kept);
        layout.Rename(id => id == was ? now : null);
        Assert.Equal((now, now), (tab.Record, tab.Home));
        Assert.Same(tab, layout.Find(now));
        // And it comes back by its name.
        var saved = System.Text.Json.JsonSerializer.Serialize(layout.Save(_ => null));
        Assert.Contains("m:lua/quests/b.lua", saved, StringComparison.Ordinal);
        Assert.True(RecordId.TryParse("m:lua/quests/b.lua", out _));
        Assert.False(RecordId.TryParse("m:lua/../b.lua", out _));
    }
}
