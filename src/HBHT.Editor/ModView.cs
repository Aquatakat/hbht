using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using Godot;

namespace HBHT.Editor;

/// <summary>What the mod says of itself (<see cref="ModDetails"/>): its name, version, author and description to type, and the mods installed to tick as those it needs. Each change is a step that undoes.</summary>
public partial class ModView : ScrollContainer
{
    private static readonly Color Dim = new(1, 1, 1, 0.6f), Wrong = new(1, 0.6f, 0.45f);

    private readonly LineEdit _name = Box("What players and other authors know it by."), _version = Box("Yours to count by, such as 1.0.0."),
        _author = Box("Who made it. Players see it on the game's Mods page."), _description = Box("What it does, in a sentence or two. Players see it on the game's Mods page.");
    private readonly Label _id = new() { ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, MouseFilter = MouseFilterEnum.Pass, Modulate = Dim };
    private readonly Label _refused = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, Modulate = Wrong, Visible = false };
    private readonly VBoxContainer _needs = new();
    private ModSession? _session;
    private bool _isStale, _filling;

    public ModView()
    {
        HorizontalScrollMode = ScrollMode.Disabled;
        var sides = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        sides.AddThemeConstantOverride("h_separation", 28);
        sides.AddThemeConstantOverride("v_separation", 10);
        var about = new GridContainer { Columns = 2, CustomMinimumSize = new Vector2(300, 0), SizeFlagsHorizontal = SizeFlags.ExpandFill, Theme = EditorTheme.Form };
        about.AddThemeConstantOverride("h_separation", 12);
        about.AddThemeConstantOverride("v_separation", 4);
        foreach (var (label, control) in new (string, Control)[] { ("Name", _name), ("Version", _version), ("Author", _author), ("Description", _description), ("ID", _id) })
        {
            about.AddChild(new Label { Text = label });
            control.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            about.AddChild(control);
        }
        about.AddChild(new Control());
        _refused.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        about.AddChild(_refused);
        _needs.CustomMinimumSize = new Vector2(300, 0);
        _needs.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _needs.AddThemeConstantOverride("separation", 2);
        sides.AddChild(about);
        sides.AddChild(_needs);
        AddChild(sides);
        Take(_name, (details, text) => details.SetName(text), m => m.Name);
        Take(_version, (details, text) => details.SetVersion(text), m => m.Version);
        Take(_author, (details, text) => details.SetAuthor(text), m => m.Author ?? "");
        Take(_description, (details, text) => details.SetDescription(text), m => m.Description ?? "");
        VisibilityChanged += CatchUp;
    }

    /// <summary>The list of what's wrong is wanted.</summary>
    public event Action? ProblemsPressed;

    private static LineEdit Box(string tooltip) => new() { SelectAllOnFocus = true, TooltipText = tooltip, KeepEditingOnTextSubmit = true };

    private void Take(LineEdit box, Action<ModDetails, string> set, Func<HBHT.Plugins.PluginManifest, string> now)
    {
        void Commit()
        {
            if (!_filling && _session is { Mod: { } mod } session && box.Text != now(mod.Manifest))
                Try(() => set(new ModDetails(session), box.Text));
        }
        box.FocusExited += Commit;
        box.TextSubmitted += _ => Commit();
        box.GuiInput += e =>
        {
            if (e is not InputEventKey { Pressed: true, Keycode: Key.Escape } || _session?.Mod is not { } mod)
                return;
            box.Text = now(mod.Manifest);
            _refused.Visible = false;
            box.AcceptEvent();
        };
    }

    private void Try(Action act)
    {
        _refused.Visible = false;
        try
        {
            act();
        }
        catch (ModEditException e)
        {
            (_refused.Text, _refused.Visible) = (e.Message, true);
        }
    }

    /// <summary>Takes what's being typed, as leaving the box would.</summary>
    public void CommitTyping()
    {
        foreach (var box in new[] { _name, _version, _author, _description }.Where(b => b.HasFocus()))
            box.EmitSignal(LineEdit.SignalName.TextSubmitted, box.Text);
    }

    /// <summary>Puts the keys in the name's box.</summary>
    public void Start() => _name.GrabFocus();

    /// <summary>Shows a session's mod, or what it is now, once it's in sight.</summary>
    public void Show(ModSession? session)
    {
        if (_session != session)
            _refused.Visible = false;
        (_session, _isStale) = (session, true);
        CatchUp();
    }

    private void CatchUp()
    {
        if (!_isStale || !IsVisibleInTree() || _session is not { Mod: { } mod } session)
            return;
        _isStale = false;
        _filling = true;
        foreach (var (box, text) in new[] { (_name, mod.Manifest.Name), (_version, mod.Manifest.Version), (_author, mod.Manifest.Author ?? ""), (_description, mod.Manifest.Description ?? "") })
        {
            // What was refused stays until it's put right.
            if (box.Text != text && !(_refused.Visible && box.HasFocus()))
                box.Text = text;
        }
        _filling = false;
        (_id.Text, _id.TooltipText) = (mod.Id, $"It names the mod's folder and each of its records, so it can't change.\n{mod.Directory}");
        foreach (var old in _needs.GetChildren())
        {
            _needs.RemoveChild(old);
            old.QueueFree();
        }
        _needs.AddChild(new Label { Text = "Needs, and can change and name the records of", Modulate = Dim });
        var lacks = false;
        foreach (var need in new ModDetails(session).Needs())
        {
            var row = new HBoxContainer();
            var tick = new CheckBox
            {
                Text = need.Version.Length == 0 ? need.Name : $"{need.Name} ({need.Id}, {need.Version})", ButtonPressed = need.IsNeeded, Disabled = need.WhyNot is not null, TooltipText = need.WhyNot ?? need.Id, ClipText = true,
                SizeFlagsHorizontal = SizeFlags.ExpandFill, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, FocusMode = FocusModeEnum.All,
            };
            // Once the click is over, as everything here is made again.
            tick.Toggled += on => Callable.From(() =>
            {
                Try(() => new ModDetails(session).Need(need.Id, on));
                _isStale = true;
                CatchUp();
            }).CallDeferred();
            row.AddChild(tick);
            if (need.Uses > 0 && need.WhyNot is null)
                row.AddChild(new Label { Text = $"{need.Uses:N0} of the mod's records use it", Modulate = need.IsNeeded ? Dim : Wrong });
            lacks |= need.Uses > 0 && !need.IsNeeded;
            _needs.AddChild(row);
        }
        if (!lacks)
            return;
        var see = new LinkButton { Text = "What's wrong without it", Modulate = Wrong, TooltipText = "The mod says things of records that aren't there any more. Tick it again, undo, or put them right." };
        see.Pressed += () => ProblemsPressed?.Invoke();
        _needs.AddChild(see);
    }
}
