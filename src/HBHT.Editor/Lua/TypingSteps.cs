namespace HBHT.Editor;

/// <summary>
/// Makes what's typed in a text box the mod's as steps, so that undoing is one thing to whoever types (docs/systems/editor.md#lua): the box takes its own typing back a word or a line at a time, and
/// where that goes back over what was made a step, the step is undone rather than another made that undoes it. Once the box has nothing more to take back, the mod's last step is what came before.
/// </summary>
/// <remarks>The box says where it is in its own undoing by a version: a number that only rises as something's typed, and is what it was again once that's taken back, as Godot's has it.</remarks>
/// <param name="now">The text as the mod has it, as the box would.</param>
/// <param name="write">Makes the mod's text another, as a step.</param>
/// <param name="undo">Undoes the mod's last step.</param>
public sealed class TypingSteps(Func<string> now, Action<string> write, Action undo)
{
    // The box's versions before and after each of the mod's last steps that are its typing, with nothing of anyone else's between or after.
    private readonly List<(uint From, uint To)> _steps = [];
    private uint _at;

    /// <summary>Whether it's the one changing the mod now, so that whoever hears of it leaves the box alone.</summary>
    public bool IsTaking { get; private set; }

    /// <summary>Whether there's typing that the mod hasn't got.</summary>
    public bool IsBehind(string typed) => typed != now();

    /// <summary>Makes the mod's text what's typed.</summary>
    public void Take(string typed, uint version)
    {
        if (IsTaking)
            return;
        IsTaking = true;
        try
        {
            while (_steps is [.., var last] && version < last.To && typed != now())
            {
                undo();
                _at = last.From;
                _steps.RemoveAt(_steps.Count - 1);
            }
            if (typed != now())
            {
                write(typed);
                _steps.Add((_at, version));
            }
            _at = version;
        }
        finally
        {
            IsTaking = false;
        }
    }

    /// <summary>Something else has changed the mod since, or the box's own undoing is gone: what's typed from now on comes after that.</summary>
    public void Forget(uint version)
    {
        _steps.Clear();
        _at = version;
    }
}
