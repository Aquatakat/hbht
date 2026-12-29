using HBHT.Plugins.Forms;
using Godot;

namespace HBHT.Editor;

/// <summary>Notes for whoever changes a script next (docs/systems/editor.md#notes): a line's is written on its card, and the script's own is over the page.</summary>
public partial class ScriptView
{
    private readonly PanelContainer _paper = new() { Visible = false };
    private readonly TextEdit _scriptNote = new()
    {
        WrapMode = TextEdit.LineWrappingMode.Boundary, ScrollFitContentHeight = true, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter, CaretBlink = true,
        PlaceholderText = "What should whoever changes this script next know? The game never shows this.",
        TooltipText = "A note on the whole script, for whoever changes it next. The game never shows it.",
    };
    private string? _noting;

    private void MakeNote()
    {
        _paper.AddThemeStyleboxOverride("panel", ScriptCanvas.NotePaper(0.13f, 5));
        foreach (var box in new[] { "normal", "focus", "read_only" })
            _scriptNote.AddThemeStyleboxOverride(box, new StyleBoxEmpty());
        foreach (var colour in new[] { "font_color", "font_readonly_color" })
            _scriptNote.AddThemeColorOverride(colour, ScriptCards.Remarks);
        var row = new HBoxContainer();
        row.AddChild(new TextureRect { Texture = Icons.Note.At(16), StretchMode = TextureRect.StretchModeEnum.KeepCentered, SizeFlagsVertical = SizeFlags.ShrinkBegin, CustomMinimumSize = new Vector2(18, 22) });
        row.AddChild(_scriptNote);
        _paper.AddChild(row);
        AddChild(_paper);
        _scriptNote.GuiInput += e => OnNoteKey(e, _scriptNote);
        _scriptNote.FocusExited += () => LeaveOnceGone(_scriptNote);
        var note = _canvas.Note;
        note.GuiInput += e => OnNoteKey(e, note);
        note.TextChanged += NoteTyped;
        note.FocusExited += () => LeaveOnceGone(note);
    }

    private void LeaveOnceGone(TextEdit box) => Callable.From(() =>
    {
        if (IsInstanceValid(box) && IsInsideTree() && !box.HasFocus())
            LeaveNote();
    }).CallDeferred();

    private void OnNoteKey(InputEvent e, TextEdit box)
    {
        if (e is not InputEventKey { Pressed: true } key)
            return;
        if (key.Keycode is Key.Enter or Key.KpEnter && key.ShiftPressed)
            box.InsertTextAtCaret("\n");
        else if (key.Keycode is Key.Enter or Key.KpEnter or Key.Escape)
            _canvas.GrabFocus();
        else
            return;
        box.AcceptEvent();
        if (!box.HasFocus())
            LeaveNote();
    }

    private float NoteHeight => Math.Max(1, _canvas.Note.GetTotalVisibleLineCount()) * _canvas.Note.GetLineHeight() + 2;

    private void NoteTyped()
    {
        if (_noting is null || _canvas.Cards is not { } cards)
            return;
        if (cards.Noting is not { } noting || noting.Key != _noting || Math.Abs(noting.Height - NoteHeight) > 0.5f)
        {
            Redraw();
            _canvas.Bring(_noting);
        }
    }

    /// <summary>Writes the note on a line.</summary>
    private void NoteOn(string? at = null)
    {
        if (!CanChange() || Leave() is null || (at ?? Here) is not { } key || _graph?[key] is not { } step)
            return;
        var box = _canvas.Note;
        box.Size = new Vector2(ScriptCards.TextWidth - ScriptCards.IconWidth + 14, 30);
        box.Text = step.Note ?? "";
        box.ClearUndoHistory();
        _noting = key;
        Redraw();
        Choose(key);
        _canvas.WriteNote(key);
        ToItsEnd(box);
        // How its text breaks is known only once it's been laid out at its width.
        Callable.From(NoteTyped).CallDeferred();
    }

    /// <summary>Writes the note on the whole script.</summary>
    private void NoteOnScript()
    {
        if (!CanChange())
            return;
        Leave();
        _paper.Visible = true;
        ToItsEnd(_scriptNote);
    }

    private static void ToItsEnd(TextEdit box)
    {
        box.GrabFocus();
        box.SetCaretLine(box.GetLineCount() - 1);
        box.SetCaretColumn(box.GetLine(box.GetLineCount() - 1).Length);
    }

    private void RemoveNote(string key) => Do(() =>
    {
        _form!.WriteNote(key, "");
        return key;
    });

    /// <summary>Takes in the note that's being written.</summary>
    private void LeaveNote()
    {
        if (_form is null)
            return;
        if (_noting is { } key)
        {
            _noting = null;
            var (text, had) = (_canvas.Note.Text, _canvas.Note.HasFocus());
            if (_form.Graph[key] is { } step && (step.Note ?? "") != text.Trim())
                Try(() =>
                {
                    _form.WriteNote(key, text);
                    return null;
                });
            Redraw();
            _canvas.WriteNote(null);
            if (had)
                _canvas.GrabFocus();
        }
        if (_paper.Visible && _form.WhyNot is null && (_form.Note ?? "") != _scriptNote.Text.Trim())
            Try(() =>
            {
                _form.WriteNote(null, _scriptNote.Text);
                return null;
            });
        ShowNote();
    }

    /// <summary>Shows the script's own note, unless it's being written.</summary>
    private void ShowNote()
    {
        if (_scriptNote.HasFocus())
            return;
        var note = _form?.Note;
        if (_scriptNote.Text != (note ?? ""))
            _scriptNote.Text = note ?? "";
        _scriptNote.Editable = _form?.WhyNot is null;
        _paper.Visible = note is not null;
    }
}
