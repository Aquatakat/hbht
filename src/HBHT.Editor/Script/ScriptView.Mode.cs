using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>What a script is, a conversation, a cut-scene or another kind, at the start of its page's toolbar (docs/systems/editor.md#what-a-script-is).</summary>
public partial class ScriptView
{
    private readonly OptionButton _mode = new() { FocusMode = FocusModeEnum.None };

    private void MakeMode()
    {
        ScriptMode? last = null;
        foreach (var mode in ScriptLimits.Modes)
        {
            // The two that most are, then the rest.
            if (last == ScriptMode.Cutscene)
                _mode.AddSeparator();
            last = mode;
            _mode.AddIconItem(Icons.OfMode(mode).At(14), ScriptLimits.TitleOf(mode), (int)mode);
            _mode.SetItemTooltip(_mode.ItemCount - 1, PickList.Wrapped(ScriptLimits.About(mode), 60));
        }
        _mode.ItemSelected += at => { _ = BackgroundTask.Report(PickMode((ScriptMode)_mode.GetItemId((int)at))); };
        _bar.AddChild(_mode);
    }

    private void ShowMode()
    {
        var mode = _form!.Mode;
        _mode.Select(_mode.GetItemIndex((int)mode));
        _mode.Disabled = _form.WhyNot is not null;
        _mode.TooltipText = PickList.Wrapped($"This is {FieldWords.A(ScriptLimits.NameOf(mode))}. {ScriptLimits.About(mode)}{(_form.WhyNot is { } why ? $"\n{why}" : "\nPick another kind here to change it.")}", 60);
    }

    /// <summary>Makes the script of another kind, once it's been said what of it wouldn't work any more.</summary>
    private async Task PickMode(ScriptMode mode)
    {
        Leave();
        if (_form is not { } form || form.Mode == mode)
            return;
        var name = FieldWords.A(ScriptLimits.NameOf(mode));
        if (form.LossesAs(mode) is { Count: > 0 } losses)
        {
            var parts = new List<string>();
            foreach (var (stops, says) in new[] { (true, "You'd have to put these right before the game will start:"), (false, "These would do nothing any more:") })
            {
                if (losses.Where(l => l.Stops == stops).Select(l => $"•  {l.Says}").ToList() is { Count: > 0 } those)
                    parts.Add($"{says}\n{string.Join('\n', those)}");
            }
            var change = $"Make it {name}";
            if (await ModDialogs.Ask(GetWindow(), $"Make this {name}?", $"{string.Join("\n\n", parts)}\n\nNothing is deleted, and Ctrl+Z changes it back.", change, "Leave it") != change || _form != form)
            {
                if (IsInstanceValid(this) && _form is not null)
                    ShowMode();
                return;
            }
        }
        Try(() =>
        {
            form.SetMode(mode);
            return null;
        });
        ShowMode();
    }
}
