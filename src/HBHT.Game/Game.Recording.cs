using HBHT.Core;
using HBHT.Core.Recording;
using HBHT.Core.Ui;
using Godot;
using HBHT.Plugins.Records;

namespace HBHT.Game;

/// <summary>
/// The camera recordings (docs/systems/recordings.md): under <c>--record</c>, every tick's input, the presses and
/// what else the runtime asks of the session go on a tape a headless replay plays again (<see cref="SessionRecording"/>), with the camera
/// log beside it; and the player's notes and marks, each with a screenshot. N pauses the game to type a note; minus and equals mark the
/// moment bad or good without stopping; a controller's Back is N.
/// </summary>
public partial class Game
{
    /// <summary>The recording, kept across the scene's reloads (a save loaded, the title), which each start a segment of it.</summary>
    private static SessionRecording? _recording;

    /// <summary>The settings and the free camera the tick being stepped had, for the tape once the tick is over; null if none ticked.</summary>
    private (SessionSettings Playing, bool Frozen)? _taped;

    private CanvasLayer? _noteLayer;
    private LineEdit? _noteEdit;
    private Label? _noteToast;
    private Tween? _toastFade;
    private string? _noteShot;
    private Input.MouseModeEnum _noteMouse;

    /// <summary>Starts recording if the command line asks for it, once a run, as the scene first starts.</summary>
    private static void DecideRecording(LaunchOptions options)
    {
        if (options.Record is not { } root)
            return;
        _recording = SessionRecording.Start(root.Length == 0 ? SessionRecording.DefaultRoot(ProjectSettings.GlobalizePath("res://")) : root);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => _recording?.Dispose();
        GD.Print($"Recording to {_recording.Folder}. N: a note; minus: bad; equals: good.");
    }

    /// <summary>The tick just stepped, on the tape, after the runtime has carried out its ending as the replay's host does.</summary>
    private void TapeTicked()
    {
        if (_taped is not var (playing, frozen) || _session is not { } session)
            return;
        _taped = null;
        _recording!.Ticked(session, playing, frozen);
    }

    /// <summary>A press to the session, on the tape with what it came to.</summary>
    private static PressOutcome Pressed(GameSession session, MenuAction action, bool keyboard = false)
    {
        var outcome = session.Press(action, keyboard);
        _recording?.Press(action, keyboard, outcome);
        return outcome;
    }

    /// <summary>The pointer on something with a cursor (<see cref="GameSession.Point"/>), on the tape if it was up. Whether it was.</summary>
    private static bool Pointed(GameSession session, Pointed on, int at, string? list = null)
    {
        if (!session.Point(on, at, list))
            return false;
        _recording?.Event(TapeEvent.Pointing(on, at, list));
        return true;
    }

    /// <summary>What a menu asks for (<see cref="GameSession.Ask"/>), on the tape with what it came to, as a press is.</summary>
    private static PressOutcome Asked(GameSession session, MenuKind menu, string command, int number)
    {
        var outcome = session.Ask(menu, command, number);
        _recording?.Event(TapeEvent.Asking(menu, command, number, outcome));
        return outcome;
    }

    /// <summary>Something done to the game that the replay can't do again, on the tape for the replay to say.</summary>
    private static void Unreplayable(string what) => _recording?.Event(new TapeEvent(TapeEventKind.Unreplayable, what));

    /// <summary>
    /// N (or a controller's Back) for a note, minus and equals for marks, while recording and no name is being typed. Whether it was one.
    /// </summary>
    private bool RecordingKey(InputEvent e)
    {
        if (_recording is null || _session is not { } session || _noteLayer is { Visible: true })
            return false;
        if (session.Title is { NameEntryOpen: true } || session.Menu.NameEntryOpen)
            return false;
        if (e is InputEventKey { Pressed: true, Echo: false } key)
        {
            switch (key.PhysicalKeycode != Key.None ? key.PhysicalKeycode : key.Keycode)
            {
                case Key.N:
                    OpenNote(session);
                    break;
                case Key.Minus:
                    Mark(session, "bad");
                    break;
                case Key.Equal:
                    Mark(session, "good");
                    break;
                default:
                    return false;
            }
        }
        else if (e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Back })
            OpenNote(session);
        else
            return false;
        GetViewport().SetInputAsHandled();
        return true;
    }

    /// <summary>A mark at once, with a screenshot, and a word on screen that it was taken.</summary>
    private void Mark(GameSession session, string kind)
    {
        var shot = Snap(kind);
        _recording!.Note(session, kind, "", shot);
        Toast(kind == "bad" ? "Marked: felt bad" : "Marked: felt good");
    }

    /// <summary>The screen as it was last drawn, saved in the recording's folder. Its file name, or null if it couldn't be saved.</summary>
    private string? Snap(string kind)
    {
        try
        {
            var name = Path.ChangeExtension(_recording!.ScreenshotName(kind), ".jpg");
            var error = GetViewport().GetTexture().GetImage().SaveJpg(Path.Combine(_recording.Folder, name), 0.85f);
            return error == Error.Ok ? name : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning(e.ToString());
            return null;
        }
    }

    /// <summary>Pauses the game and opens the note's box: Enter keeps it, Escape throws it away, and either carries on.</summary>
    private void OpenNote(GameSession session)
    {
        _noteShot = Snap("note");
        BuildNoteLayer();
        _noteMouse = Input.MouseMode;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        GetTree().Paused = true;
        _noteEdit!.Text = "";
        _noteLayer!.Visible = true;
        _noteEdit.GrabFocus();
        _ = session;
    }

    private void CloseNote(string? text)
    {
        _noteLayer!.Visible = false;
        _noteEdit!.ReleaseFocus();
        GetTree().Paused = false;
        Input.MouseMode = _noteMouse;
        if (text is null)
        {
            if (_noteShot is not null)
                File.Delete(Path.Combine(_recording!.Folder, _noteShot));
            Toast("Note thrown away");
            return;
        }
        if (_session is { } session)
        {
            _recording!.Note(session, "note", text, _noteShot);
            Toast("Note kept");
        }
    }

    private void BuildNoteLayer()
    {
        if (_noteLayer is not null)
            return;
        _noteLayer = new CanvasLayer { Layer = 100, ProcessMode = ProcessModeEnum.Always, Visible = false };
        var panel = new PanelContainer
        {
            AnchorLeft = 0.15f, AnchorRight = 0.85f, AnchorTop = 0.4f, AnchorBottom = 0.4f,
            GrowVertical = Control.GrowDirection.Both,
        };
        var box = new VBoxContainer();
        box.AddChild(new Label { Text = "Camera note (Enter to keep, Escape to throw away). The game is paused." });
        _noteEdit = new LineEdit { PlaceholderText = "What did the camera just do, and how did it feel?", CustomMinimumSize = new Vector2(0, 36) };
        _noteEdit.GuiInput += e =>
        {
            // By the key's code or its place, so a key the command line presses by its place (--press Key:Enter) works as one typed does.
            var code = e is InputEventKey { Pressed: true } key ? key.Keycode != Key.None ? key.Keycode : key.PhysicalKeycode : Key.None;
            if (code == Key.Escape || e.IsActionPressed("ui_cancel"))
            {
                _noteEdit.AcceptEvent();
                CloseNote(null);
            }
            else if (code is Key.Enter or Key.KpEnter)
            {
                _noteEdit.AcceptEvent();
                CloseNote(_noteEdit.Text);
            }
        };
        box.AddChild(_noteEdit);
        panel.AddChild(box);
        _noteLayer.AddChild(panel);
        _noteToast = new Label
        {
            AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0.08f, AnchorBottom = 0.08f,
            GrowHorizontal = Control.GrowDirection.Both, HorizontalAlignment = HorizontalAlignment.Center, Modulate = Colors.Transparent,
        };
        _noteToast.AddThemeFontSizeOverride("font_size", 28);
        _noteToast.AddThemeColorOverride("font_outline_color", Colors.Black);
        _noteToast.AddThemeConstantOverride("outline_size", 6);
        var toasts = new CanvasLayer { Layer = 99, ProcessMode = ProcessModeEnum.Always };
        toasts.AddChild(_noteToast);
        AddChild(toasts);
        AddChild(_noteLayer);
    }

    /// <summary>A word on screen for a second and a half.</summary>
    private void Toast(string text)
    {
        BuildNoteLayer();
        _noteToast!.Text = text;
        _noteToast.Modulate = Colors.White;
        _toastFade?.Kill();
        _toastFade = CreateTween();
        _toastFade.SetPauseMode(Tween.TweenPauseMode.Process);
        _toastFade.TweenInterval(1.0);
        _toastFade.TweenProperty(_noteToast, "modulate", Colors.Transparent, 0.5);
    }
}
