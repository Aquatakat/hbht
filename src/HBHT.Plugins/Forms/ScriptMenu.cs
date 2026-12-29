using System.Text.Json.Nodes;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Plugins.Forms;

/// <summary>What can be done with a line of a script from its right-click menu.</summary>
public enum ScriptGesture
{
    Write,
    Speaker,
    Mark,
    Note,
    RemoveNote,
    LineAfter,
    LineBefore,
    Choice,
    Test,
    ByNumber,
    Does,
    Run,
    /// <summary>What can be done to each script that the line runs: a menu of its own for each.</summary>
    Called,
    StopEarly,
    DontStop,
    Camera,
    Track,
    RemoveEffect,
    /// <summary>For a test, where it goes when it holds.</summary>
    GoesSo,
    Goes,
    Ends,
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
    /// <param name="whyNoView">Why the camera can't be set from the view, or null where it can.</param>
    public static IReadOnlyList<IReadOnlyList<ScriptMenuItem>> Of(ScriptForm form, string key, string? whyNoView)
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
            say.Add(new(ScriptGesture.Write, "Write in it", whyNotSay));
            say.Add(new(ScriptGesture.Speaker, "Who speaks…", whyNotSay));
            say.Add(new(ScriptGesture.Mark, "Put in a mark or a name…", whyNotSay));
        }
        say.Add(new(ScriptGesture.Note, step.Note is null ? "Write a note…" : "Change the note…"));
        if (step.Note is not null)
            say.Add(new(ScriptGesture.RemoveNote, "Take out the note"));

        var noLine = limits.WhyNotSay is null ? null : "Nobody speaks on a side track. To add a step here, use Does…, or Setup in the Line tab.";
        add.Add(new(ScriptGesture.LineAfter, "Line after", noLine));
        add.Add(new(ScriptGesture.LineBefore, "Line before", noLine));
        if (!isTest)
        {
            // Beside a choice it's the next one.
            var menu = ScriptEdits.ChoiceOf(form.Graph.Json, key)?.Menu ?? key;
            add.Add(new(ScriptGesture.Choice, "Choice", limits.WhyNotSay ?? Refused(r => ScriptEdits.AddChoice(r, menu, form.Names))));
        }
        add.Add(new(ScriptGesture.Test, "Test before it…", Refused(r => ScriptEdits.AddTest(r, key, new JsonObject { ["op"] = "check.gold" }, form.Names))));
        if (!isTest && step.Kind != ScriptNodeKind.Case)
        {
            add.Add(new(ScriptGesture.ByNumber, "Go on by a number…", limits.WhyNotSay ?? (step.Kind == ScriptNodeKind.Menu ? "This line has choices, so it goes on by those."
                : step.Text.Length == 0 ? "This line says nothing yet. Write what it says first." : Refused(r => ScriptEdits.TurnToCase(r, key, new JsonObject { ["op"] = "check.gold" }, form.Names)))));
        }
        if (!isTest)
        {
            var whyNotDo = isLine ? null : Refused(r => ScriptEdits.AddEffect(r, key, new JsonObject { ["op"] = "script.wait", ["ticks"] = 1 }, form.Names));
            add.Add(new(ScriptGesture.Does, "Does…", whyNotDo));
            add.Add(new(ScriptGesture.Run, step.IsCall ? "Run another script…" : "Run a script…", whyNotDo));
        }
        if (step.IsCall)
        {
            if (step.Calls.Count > 0)
                add.Add(new(ScriptGesture.Called, "Scripts it runs"));
            add.Add(new(ScriptGesture.StopEarly, step.StopWhen is null ? "Stop early if…" : "Stop early if something else…"));
            if (step.StopWhen is not null)
                add.Add(new(ScriptGesture.DontStop, "Don't stop early"));
        }
        add.Add(new(ScriptGesture.Camera, "Set its camera from the view", limits.WhyNot("camera.cutTo", OpUse.Setup) ?? whyNoView));
        add.Add(new(ScriptGesture.Track, "Start a side track", limits.WhyNot("track.start", OpUse.Setup)));
        if (!isTest)
        {
            add.Add(new(ScriptGesture.RemoveEffect, "Take out what it does", step.Effect is null ? "This line does nothing yet. To have it do something, use Does…."
                : step.Does == "script.end" ? "All it does is end the script. To have it go on, use Goes to…." : null));
        }

        var whyNotGo = isEnd ? $"“{OpWords.Name(step.Does!)}” ends the script, so nothing comes after it. Take out what it does first." : null;
        if (isTest)
            goes.Add(new(ScriptGesture.GoesSo, "Goes, where it's so, to…"));
        goes.Add(new(ScriptGesture.Goes, isTest ? "Goes, where it isn't, to…" : isLine ? "Goes to…" : "Offers also…", whyNotGo));
        if (!isTest)
        {
            goes.Add(new(ScriptGesture.Ends, "Ends after it", step.Kind == ScriptNodeKind.Menu ? "This line has choices. Have one of the choices end the script."
                : step.Kind == ScriptNodeKind.Case ? "This line goes on by a number. Have what it goes on to end the script."
                : isEnd ? $"“{OpWords.Name(step.Does!)}” ends the script already." : step.Ends ? "The script ends after this line already." : null));
        }

        move.Add(new(ScriptGesture.Copy, "Copy", isLine ? null : isTest ? "A test can't be copied, only a line." : "A line with choices can't be copied, only one that goes straight on."));
        move.Add(new(ScriptGesture.Up, "Move up", Refused(r => _ = ScriptEdits.Move(r, key, -1, form.Names) ?? throw new ModEditException("There's nothing above it to change places with."))));
        move.Add(new(ScriptGesture.Down, "Move down", Refused(r => _ = ScriptEdits.Move(r, key, 1, form.Names) ?? throw new ModEditException("There's nothing below it to change places with."))));
        move.Add(new(ScriptGesture.Remove, "Take out", Refused(r => ScriptEdits.Remove(r, key))));
        // A mod's own has nothing beneath to go back to.
        if (!form.IsOwn)
        {
            move.Add(new(ScriptGesture.SetBack, "Set back to what it was", form.Form.Mark(ScriptForm.PathOf(key))?.Kind switch
            {
                null => "Your mod hasn't changed this line.",
                ChangeKind.Added => "Your mod added this line, so there's nothing to set it back to. Use Take out instead.",
                _ => null,
            }));
        }
        return [say, add, goes, move, play];

        // What a gesture would say were it made, tried on a copy.
        string? Refused(Action<JsonObject> edit)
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
}
