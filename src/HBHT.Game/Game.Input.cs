using HBHT.Core;
using HBHT.Core.Controls;
using HBHT.Core.Menus;
using HBHT.Core.Recording;
using HBHT.Core.Ui;
using HBHT.Plugins;
using Godot;
using HBHT.Plugins.Records;

namespace HBHT.Game;

public partial class Game
{
    /// <summary>Mouse movement across, in pixels at Mouse Sensitivity 1x, that steps an aim's target once.</summary>
    private const float PixelsPerTarget = 320;

    /// <summary>The sideways movement gathered toward the next step of an aim's target.</summary>
    private float _targetDrag;

    /// <summary>The bindings' version the input actions were last made from (<see cref="ControlBindings.Version"/>).</summary>
    private int? _controlsApplied;

    /// <summary>
    /// The input actions: the debug keys', which aren't the player's to bind, and the player's controls', made from the bindings
    /// (<see cref="InputBindings.Apply"/>) now and again whenever they change. A release build has the debug keys' actions with
    /// nothing bound to them (<see cref="Debugging"/>), so the launch options can still press them.
    /// </summary>
    private void AddInputs()
    {
        Add("fly_up", Key.Space);
        Add("fly_down", Key.C);
        Add("toggle_fly", Key.F);
        Add("fast_forward", null, JoyButton.LeftStick);
        if (Debugging && InputMap.ActionGetEvents("fast_forward").Count < 2)
            InputMap.ActionAddEvent("fast_forward", new InputEventJoypadButton { ButtonIndex = JoyButton.RightStick });
        Add("toggle_overlay", Key.F3);
        Add("toggle_pace", Key.F5);
        Add("toggle_sky_placement", Key.F6);
        Add("cycle_ui_lines", Key.F7);
        Add("quick_save", Key.F8);
        Add("toggle_radar_anchor", Key.F9);
        Add("battle_rout", Key.F10);
        Add("battle_collapse", Key.F11);
        ApplyControls();
        _settings.Changed += ApplyControls;

        static void Add(string action, Key? key, JoyButton? button = null)
        {
            if (InputMap.HasAction(action))
                return;
            InputMap.AddAction(action, 0.1f);
            if (!Debugging)
                return;
            if (key is { } k)
                InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = k });
            if (button is { } b)
                InputMap.ActionAddEvent(action, new InputEventJoypadButton { ButtonIndex = b });
        }
    }

    /// <summary>Makes the controls' actions again if the bindings changed.</summary>
    private void ApplyControls()
    {
        var bindings = _settings.Controls;
        if (_controlsApplied == bindings.Version)
            return;
        InputBindings.Apply(bindings);
        _controlsApplied = bindings.Version;
    }

    /// <summary>An input action's name as Godot's, made once: a string handed to Godot is made into one each call, every tick.</summary>
    private static StringName Action(string name)
    {
        if (!ActionNames.TryGetValue(name, out var action))
            ActionNames[name] = action = name;
        return action;
    }

    private static readonly Dictionary<string, StringName> ActionNames = [];

    /// <summary>The controls read from Godot's actions and the mouse, as what they mean makes them the player's input (<see cref="PlayerControls.Combine"/>).</summary>
    private PlayerInput ReadInput()
    {
        var drag = _camera!.TakeDrag();
        var aiming = Battle?.State is Core.Combat.CombatState.TargetThrown or Core.Combat.CombatState.PlaceArea
            && _session is { Mode: GameMode.Combat };
        var read = new ControlReading(Vector(InputBindings.Move), Vector(InputBindings.Steer), Vector(InputBindings.SteerPad),
            Vector(InputBindings.Look), Vector(InputBindings.LookPad), Input.GetAxis(Action(GameControls.CameraLeft), Action(GameControls.CameraRight)),
            drag.ToNumerics(), Hold: Input.IsActionPressed(Action(GameControls.CameraHold)), Walk: Input.IsActionPressed(Action(GameControls.Walk)),
            Sneak: Input.IsActionPressed(Action(GameControls.Sneak)), MouseSteers: _camera.MouseSteers, Aiming: aiming);
        var input = PlayerControls.Combine(read, _settings);
        _stickTilt = input.Stick.Length();
        return input;

        // Up, down, left and right as Godot's vector: up is negative y.
        static System.Numerics.Vector2 Vector(string[] actions) =>
            Input.GetVector(Action(actions[2]), Action(actions[3]), Action(actions[0]), Action(actions[1])).ToNumerics();
    }

    /// <summary>
    /// With the mouse on Camera, the mouse is captured in trek and a battle, where it turns the camera, and let go in the menus,
    /// a conversation, a cut-scene and the free camera, and while the window isn't in front. A run that only takes a picture never
    /// captures it: Windows keeps the user's own pointer inside the window even from a desktop that isn't shown.
    /// </summary>
    private void CaptureMouse()
    {
        // A battle's held menus let it go, so the pointer chooses in them.
        var look = !_takesPicture && InputBindings.MouseLook(_settings.Controls) && _session is { Mode: GameMode.Trek or GameMode.Combat }
            && Battle?.Menu is null && _camera is { Flying: false } && GetWindow().HasFocus();
        var mode = look ? Input.MouseModeEnum.Captured : Input.MouseModeEnum.Visible;
        if (Input.MouseMode != mode)
        {
            Input.MouseMode = mode;
            _mouseModeAt = Time.GetTicksMsec();
        }
        _camera?.MouseLook = look;
    }

    /// <summary>Whether the run was started to take a picture (<c>--screenshot</c>), with nobody at the mouse.</summary>
    private bool _takesPicture;

    /// <summary>When the mouse was last captured or let go, in <see cref="Time.GetTicksMsec"/>'s milliseconds.</summary>
    private ulong _mouseModeAt;

    /// <summary>How long after the mouse is captured or let go its motion is taken for the warp, not the player's hand.</summary>
    private const ulong MouseModeSettleMsec = 150;

    /// <summary>
    /// Keeps <see cref="Views.UiPointer.InUse"/> by the events in the menus alone, so the arrows only the mouse needs show as they
    /// did when the menu last closed: trek's and a battle's mouse look, and a controller there, leave it. The motion the pointer's
    /// warp sends as the mouse is let go isn't the player's.
    /// </summary>
    private void TrackPointer(InputEvent e)
    {
        if (_session is not { Mode: GameMode.Menu or GameMode.ShortPause })
            return;
        if (e is InputEventMouseMotion && Time.GetTicksMsec() - _mouseModeAt < MouseModeSettleMsec)
            return;
        Views.UiPointer.Track(e);
    }

    /// <summary>Which buttons the menus' texts show (docs/systems/menus.md#buttons-in-a-text).</summary>
    private ButtonPrompts? _prompts;

    /// <summary>How far the mouse goes in one event, in pixels, to be the player's hand on it and not a knock to the desk.</summary>
    private const float MovedMouse = 4;

    /// <summary>Has the menus' texts show the buttons of what the player has just used. A stick at rest isn't, nor is the mouse as it's captured or let go.</summary>
    private void TrackDevice(InputEvent e)
    {
        if (_prompts is null)
            return;
        if (e is InputEventJoypadButton { Pressed: true } or InputEventJoypadMotion { AxisValue: > 0.5f or < -0.5f })
            _prompts.Device = ControlDevice.Controller;
        else if (e is InputEventKey { Pressed: true } or InputEventMouseButton { Pressed: true }
            || e is InputEventMouseMotion motion && motion.ScreenRelative.Length() >= MovedMouse && Time.GetTicksMsec() - _mouseModeAt >= MouseModeSettleMsec)
            _prompts.Device = ControlDevice.Keyboard;
    }

    /// <summary>
    /// A press from the pointer (<see cref="Views.UiPointer"/>): a view put the cursor on what was clicked and presses A, which
    /// goes to the session as a key's press would, unless the Controls page's prompt is waiting.
    /// </summary>
    private void PointerPress(MenuAction action)
    {
        if (_session is not { } session || session.Mode is not (GameMode.Menu or GameMode.Title or GameMode.Conversation or GameMode.Popup
            or GameMode.Backdrop or GameMode.CutScene or GameMode.ShortPause or GameMode.Custom))
            return;
        if (session.SystemUp?.Options?.Prompt is not null)
            return;
        if (!TakenByMenu(session, action) && Pressed(session, action) != PressOutcome.Ignored)
            ShowPressed(session);
    }

    /// <summary>Whether a press is one that the Lua of the mod's menu that's up has a use for (<see cref="Core.Menus.MenuRun.TakeButton"/>). The game doesn't hear of it, but of what that asks for.</summary>
    private bool TakenByMenu(GameSession session, MenuAction action) =>
        session.Mode == GameMode.Custom && Core.Menus.CustomMenus.ButtonOf(action) is { } button && _modMenus?.Top?.Menu.TakeButton(button) == true;

    /// <summary>The mods' own settings, whose controls step them.</summary>
    private ModSettings? _modSettings;

    /// <summary>Whether an event is one of the mods' controls, which steps its setting (docs/systems/menus.md#a-players-switches). It's no press of the game's, and no tape has it.</summary>
    private bool SetByControl(InputEvent e)
    {
        foreach (var control in _settings.Controls.Mods)
        {
            if (!_stick.PressedOnce(e, control.Id) || _modSettings?.ByControl(control.Id) is not { } setting)
                continue;
            ModSettings.Set(setting, _settings, ModSettings.At(setting, _settings) + 1);
            _settings.Notify();
            return true;
        }
        return false;
    }

    /// <summary>What a click on a menu's element asks for (<see cref="GameSession.Ask"/>), and what comes of it shown.</summary>
    private void PointerAsk(MenuKind menu, string command, int number)
    {
        if (_session is { } session && session.SystemUp?.Options?.Prompt is null && Asked(session, menu, command, number) != PressOutcome.Ignored)
            ShowPressed(session);
    }

    /// <summary>
    /// The mouse in a conversation, a cut-scene's box, trek's popups and a backdrop's page, which draw on screens of their own
    /// that don't take it (docs/systems/ui.md#input): hovering a choice puts the cursor on it and a click takes it; where there are no choices,
    /// a click anywhere is A, continuing the line or closing the message. A click while choices are up but on none of them does
    /// nothing. Whether it took the event.
    /// </summary>
    private bool TalkPointer(GameSession session, InputEvent e)
    {
        if (e is InputEventMouse on && MenuUp(session.Mode) is var (view, what))
        {
            var pointer = new Views.MenuPointer((list, row) => Pointed(session, what, row, what == Core.Ui.Pointed.Custom ? list : null), (command, number) => PointerAsk(view.Menu.Model.Kind, command, number), () => PointerPress(MenuAction.Accept));
            if (!pointer.Take(view, on))
                return false;
            if (!Views.UiPointer.Clicked(e))
                ShowPressed(session);
            GetViewport().SetInputAsHandled();
            return true;
        }
        var click = Views.UiPointer.Clicked(e);
        if (e is not InputEventMouse mouse || !click && (e is not InputEventMouseMotion || Views.UiPointer.Still))
            return false;
        int? choice = null;
        switch (session.Mode)
        {
            case GameMode.Backdrop when _backdrop?.Page is { Layout: { } page }:
                if (page.Choices.Count == 0)
                    break;
                var screen = _backdrop.Screen;
                var frame = Views.UiScreen.FrameOrigin(screen.CanvasSize);
                choice = Views.UiPointer.BlockAt(page.Choices, screen.ToCanvas(mouse.Position) - frame);
                if (choice is { } row)
                {
                    Pointed(session, Core.Ui.Pointed.Backdrop, row);
                }
                else
                    return click;
                break;
            default:
                return false;
        }
        if (click)
            PointerPress(MenuAction.Accept);
        else if (choice is null)
            return false;
        else
            ShowPressed(session);
        GetViewport().SetInputAsHandled();
        return true;
    }

    /// <summary>The menu that's a record and takes the pointer in a mode, and what a tape calls it, or null while it isn't up.</summary>
    private (Views.MenuView View, Pointed On)? MenuUp(GameMode mode)
    {
        if (mode == GameMode.Custom)
            return _modMenus?.Top is { Visible: true } its ? (its, Core.Ui.Pointed.Custom) : null;
        if (mode is not (GameMode.Conversation or GameMode.CutScene or GameMode.Popup))
            return null;
        var (view, on) = mode == GameMode.Popup ? (_popups?.Up, Core.Ui.Pointed.Popup) : (_box, Core.Ui.Pointed.Box);
        return view is { Visible: true, Menu.Model.Shown: true } ? (view, on) : null;
    }

    /// <summary>
    /// The mouse in a battle (docs/systems/ui.md#input). A held menu lets the mouse go: hovering a row puts the cursor on it, the wheel scrolls the
    /// list, and a click chooses the row, as letting the menu's button go would. Aiming an attack or a spell (states 9 and 10),
    /// moving the mouse across steps the target as the stick's left and right do, every <see cref="PixelsPerTarget"/> pixels,
    /// and the wheel steps it too; a bow's or thrown weapon's (state 18) steps by the wheel as C-left and C-right do, and its
    /// cursor follows the mouse (<see cref="ReadInput"/>). The buttons are the bindings': the left is Attack, which confirms,
    /// and the right Cancel. Whether it took the event.
    /// </summary>
    private bool CombatPointer(GameSession session, InputEvent e)
    {
        if (session.Mode != GameMode.Combat || Battle is not { } battle || e is not InputEventMouse mouse)
            return false;
        var turn = Views.UiPointer.Wheel(e);
        if (battle.Menu is { Empty: null } menu && _battleScreen is { } screen)
        {
            var list = screen.Held(menu);
            var frame = _trekScreen.ToCanvas(mouse.Position) - (Vector2)Views.UiScreen.FrameOrigin(_trekScreen.CanvasSize);
            var row = list.RowAt(frame.X, frame.Y);
            if (turn != 0)
            {
                // The scrolling is the view's; the game hears only of the row that the cursor is left on.
                if (list.ScrollBy(turn) is { } kept)
                    Pointed(session, Core.Ui.Pointed.BattleMenu, kept);
                return Handled();
            }
            // A pointer that hasn't moved hovers nothing, so a mouse left lying over a row doesn't take the cursor back from the keys.
            if (row is not { } at || e is InputEventMouseMotion && Views.UiPointer.Still)
                return false;
            Pointed(session, Core.Ui.Pointed.BattleMenu, at);
            if (Views.UiPointer.Clicked(e) && Pressed(session, menu.Items ? MenuAction.AppraiseRelease : MenuAction.DetailsRelease) != PressOutcome.Ignored)
                ShowPressed(session);
            return Handled();
        }
        if (!InputBindings.MouseLook(_settings.Controls))
            return false;
        var thrown = battle.State == Core.Combat.CombatState.TargetThrown;
        if (battle.State is not (Core.Combat.CombatState.TargetAttack or Core.Combat.CombatState.TargetSpell) && !thrown)
        {
            _targetDrag = 0;
            return false;
        }
        var step = 0;
        if (turn != 0)
            step = turn;
        else if (e is InputEventMouseMotion motion && !thrown)
        {
            _targetDrag += motion.Relative.X * _settings.MouseSensitivity;
            if (Math.Abs(_targetDrag) >= PixelsPerTarget)
            {
                step = Math.Sign(_targetDrag);
                _targetDrag = 0;
            }
        }
        if (step == 0)
            return false;
        // Right is the stick's right, which steps back through the order by angle; C-right likewise for a thrown weapon.
        var action = thrown ? step > 0 ? MenuAction.MemberRight : MenuAction.MemberLeft : step > 0 ? MenuAction.Right : MenuAction.Left;
        if (Pressed(session, action) != PressOutcome.Ignored)
            ShowPressed(session);
        return Handled();

        bool Handled()
        {
            _battleScreen?.QueueRedraw();
            GetViewport().SetInputAsHandled();
            return true;
        }
    }

    /// <summary>How long after the window comes to the front a mouse button is still the click that brought it there.</summary>
    private const ulong FocusClickMsec = 300;

    /// <summary>When the window last came to the front, in <see cref="Time.GetTicksMsec"/>'s milliseconds.</summary>
    private ulong _focusedAt;

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusIn)
            _focusedAt = Time.GetTicksMsec();
    }

    /// <summary>
    /// Whether a mouse button is passed over: in trek and a battle, the click that brings the window back to the front, which
    /// would otherwise use what he stands by or start an attack, and with mouse look, any click while the mouse isn't captured.
    /// It captures the mouse instead, where mouse look is on.
    /// </summary>
    private bool UncapturedClick(GameSession session, InputEvent e)
    {
        // A battle's held menu lets the mouse go on purpose, for the pointer to choose in it.
        if (e is not InputEventMouseButton || session.Mode is not (GameMode.Trek or GameMode.Combat) || _camera is not { Flying: false }
            || Battle?.Menu is not null)
            return false;
        // Windows can hand the game the click before it says the window is in front, so a click while it isn't counts too.
        var focusing = !GetWindow().HasFocus() || Time.GetTicksMsec() - _focusedAt < FocusClickMsec;
        var look = InputBindings.MouseLook(_settings.Controls);
        if (!focusing && (!look || Input.MouseMode == Input.MouseModeEnum.Captured))
            return false;
        CaptureMouse();
        GetViewport().SetInputAsHandled();
        return true;
    }

    /// <summary>
    /// While the options' Controls page waits for an input to bind (<see cref="OptionsMenu.Prompt"/>), it takes every event: one
    /// of its device binds, any other is passed over, and nothing reaches the menus, so the key being bound can't also cancel or
    /// move anything. Whether it took the event.
    /// </summary>
    private bool BindPrompted(GameSession session, InputEvent e)
    {
        if (session.SystemUp is not { Page: SystemPage.Options, Options.Prompt: not null })
            return false;
        if (InputBindings.Of(e) is { } binding && session.Bind(binding))
            _recording?.Event(new TapeEvent(TapeEventKind.Bind, binding));
        _menu!.Redraw();
        _titleLayer?.Redraw();
        _shortPause?.Redraw();
        GetViewport().SetInputAsHandled();
        return true;
    }
}
