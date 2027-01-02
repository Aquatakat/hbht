using System.Text.Json.Nodes;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>What can be done with a line of a script from its right-click menu.</summary>
public enum ScriptGesture
{
    Write,
    Speaker,
    Note,
    RemoveNote,
    LineAfter,
    LineBefore,
    Choice,
    Test,
    Action,
    /// <summary>The line's camera, picked from pictures of the shots that fit it.</summary>
    Shots,
    Run,
    /// <summary>What can be done to each script that the line runs: a menu of its own for each.</summary>
    Called,
    StopEarly,
    DontStop,
    Track,
    /// <summary>The side tracks that can be stopped at the line: a menu of its own, where there are any.</summary>
    StopTrack,
    RemoveAction,
    /// <summary>For a test, where it goes when it holds.</summary>
    GoesSo,
    Goes,
    Copy,
    Up,
    Down,
    Remove,
    SetBack,
    /// <summary>Stands for all of them in a script that can't be changed.</summary>
    Change,
    Play,
}

/// <summary>One item of a line's menu.</summary>
/// <param name="WhyNot">Why it can't be done here, for one that's shown greyed, with what to do about it. Null for one that can.</param>
public sealed record ScriptMenuItem(ScriptGesture Gesture, string Text, string? WhyNot = null);

/// <summary>
/// A line's right-click menu (docs/systems/editor.md#what-cant-be-done-here). What can't be done with the line as things stand, and could be were something changed, is there with the reason, so that it's
/// known to exist. What makes no sense on such a line, as writing in a test, isn't there at all.
/// </summary>
public static class ScriptMenu
{
    /// <summary>The menu, in groups to have a line between them.</summary>
    /// <param name="isOnSetup">Whether it was asked for on an op of the line's setup, which is then the action to remove.</param>
    public static IReadOnlyList<IReadOnlyList<ScriptMenuItem>> Of(ScriptForm form, string key, bool isOnSetup = false)
    {
        List<ScriptMenuItem> play = [new(ScriptGesture.Play, "Play from here")];
        if (form.Graph[key] is not { } step)
            return [play];
        if (form.WhyNot is { } readOnly)
            return [[new(ScriptGesture.Change, "Change this line", readOnly)], play];
        var limits = form.LimitsAt(key);
        var (isTest, isLine) = (step.Kind == ScriptNodeKind.If, step.Kind == ScriptNodeKind.Line);
        var isEnd = isLine && step.Ends && step.Does != "script.end";
        // A line's words that are there already can always be changed, a side track's too, as that's how they're got rid of.
        var whyNotSay = step.Text.Length > 0 || step.Speaker is not null ? null : limits.WhyNotSay;
        List<ScriptMenuItem> say = [], add = [], goes = [], move = [];
        if (!isTest)
        {
            say.Add(new(ScriptGesture.Write, "Write", whyNotSay));
            say.Add(new(ScriptGesture.Speaker, "Speaker…", whyNotSay));
        }
        say.Add(new(ScriptGesture.Note, step.Note is null ? "Add note…" : "Edit note…"));
        if (step.Note is not null)
            say.Add(new(ScriptGesture.RemoveNote, "Delete note"));

        var noLine = limits.WhyNotSay is null ? null : "Nobody speaks on a side track. To add a step here, use Add action…, or Setup in the Line tab.";
        add.Add(new(ScriptGesture.LineAfter, "Insert line after", noLine));
        add.Add(new(ScriptGesture.LineBefore, "Insert line before", noLine));
        if (!isTest)
        {
            // Beside a choice it's the next one.
            var menu = ScriptEdits.ChoiceOf(form.Graph.Json, key)?.Menu ?? key;
            add.Add(new(ScriptGesture.Choice, "Insert choice after", limits.WhyNotSay ?? Refused(r => ScriptEdits.AddChoice(r, menu, form.Names))));
        }
        // Either sort will do: the list that it opens greys the other (WhyNoTest).
        add.Add(new(ScriptGesture.Test, "Insert test…", WhyNoTest(form, key, byNumber: true) is null ? null : WhyNoTest(form, key, byNumber: false)));
        if (!isTest)
        {
            var whyNotDo = isLine ? null : Refused(r => ScriptEdits.AddEffect(r, key, new JsonObject { ["op"] = "script.wait", ["ticks"] = 1 }, form.Names));
            add.Add(new(ScriptGesture.Action, "Add action…", whyNotDo));
            add.Add(new(ScriptGesture.Run, step.IsCall ? "Run another script…" : "Run script…", whyNotDo));
        }
        if (!isTest)
            add.Add(new(ScriptGesture.Shots, "Shots…", limits.WhyNot("camera.cutTo", OpUse.Setup)));
        if (step.IsCall)
        {
            if (step.Calls.Count > 0)
                add.Add(new(ScriptGesture.Called, "Scripts it runs"));
            add.Add(new(ScriptGesture.StopEarly, step.StopWhen is null ? "Stop early if…" : "Stop early if something else…"));
            if (step.StopWhen is not null)
                add.Add(new(ScriptGesture.DontStop, "Don't stop early"));
        }
        add.Add(new(ScriptGesture.Track, "Start a side track", limits.WhyNot("track.start", OpUse.Setup)));
        add.Add(new(ScriptGesture.StopTrack, "Stop side track", limits.WhyNot("track.stop", OpUse.Setup) ?? (form.TracksToStop(key).Count == 0 ? "There's no other side track to stop here. One also ends by itself after its last line, unless it loops." : null)));
        if (!isTest)
        {
            add.Add(new(ScriptGesture.RemoveAction, "Remove action", isOnSetup ? null : step.Effect is null ? "This line has no action yet. Use Add action… to give it one."
                : step.Does == "script.end" ? "Its only action is to end the script. To carry on instead, use Set next line…." : null));
        }

        var whyNotGo = isEnd ? $"“{OpWords.Name(step.Does!)}” ends the script, so nothing comes after it. Remove that action first." : null;
        if (isTest)
            goes.Add(new(ScriptGesture.GoesSo, "If true, go to…"));
        goes.Add(new(ScriptGesture.Goes, isTest ? "If false, go to…" : isLine ? "Set next line…" : step.Kind == ScriptNodeKind.Menu ? "Link another choice…" : "Link another branch…", whyNotGo));

        move.Add(new(ScriptGesture.Copy, "Copy", isLine ? null : isTest ? "A test can't be copied, only a line." : "A line with choices can't be copied, only one that goes straight on."));
        move.Add(new(ScriptGesture.Up, "Move up", Refused(r => _ = ScriptEdits.Move(r, key, -1, form.Names) ?? throw new ModEditException("There's nothing above it to change places with."))));
        move.Add(new(ScriptGesture.Down, "Move down", Refused(r => _ = ScriptEdits.Move(r, key, 1, form.Names) ?? throw new ModEditException("There's nothing below it to change places with."))));
        move.Add(new(ScriptGesture.Remove, "Delete", Refused(r => ScriptEdits.Remove(r, key))));
        // A mod's own has nothing beneath to go back to.
        if (!form.IsOwn)
        {
            move.Add(new(ScriptGesture.SetBack, "Revert", form.Form.Mark(ScriptForm.PathOf(key))?.Kind switch
            {
                null => "Your mod hasn't changed this line.",
                ChangeKind.Added => "Your mod added this line, so there's nothing to revert to. Use Delete instead.",
                _ => null,
            }));
        }
        return [say, add, goes, move, play];

        string? Refused(Action<JsonObject> edit) => WhyRefused(form, edit);
    }

    /// <summary>
    /// Why a test can't go at a line, or null where it can. One that's so or not goes before the line (<see cref="ScriptEdits.AddTest"/>), and one of a number is the line's own, which then branches on it
    /// (<see cref="ScriptEdits.TurnToCase"/>).
    /// </summary>
    public static string? WhyNoTest(ScriptForm form, string key, bool byNumber)
    {
        var asks = new JsonObject { ["op"] = "check.gold" };
        if (!byNumber)
            return WhyRefused(form, r => ScriptEdits.AddTest(r, key, asks, form.Names));
        return form.Graph[key] is not { } step ? "It isn't there any more." : form.LimitsAt(key).WhyNotSay ?? step.Kind switch
        {
            ScriptNodeKind.If => "This is a test already. Insert this on a line.",
            ScriptNodeKind.Case => "This line branches on a number already.",
            ScriptNodeKind.Menu => "This line has choices, so it branches on those.",
            _ when step.Text.Length == 0 => "This line has no text yet. Write it first.",
            _ => WhyRefused(form, r => ScriptEdits.TurnToCase(r, key, asks, form.Names)),
        };
    }

    /// <summary>What a gesture would say were it made, tried on a copy.</summary>
    private static string? WhyRefused(ScriptForm form, Action<JsonObject> edit)
    {
        try
        {
            edit((JsonObject)form.Graph.Json.DeepClone());
            return null;
        }
        catch (ModEditException e)
        {
            return e.Message;
        }
    }
}
