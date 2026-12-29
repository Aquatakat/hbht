using System.Globalization;
using HBHT.Core.Actors;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// An actor's states and branches, with the controls to drive its state machine by a request.
/// <see cref="ModelView"/> does the playing; this only shows and asks. For a model with a head, eyes that turn or a face, it has what tries those: an expression and how much of it, and where it looks.
/// </summary>
public partial class ActorPanel : VBoxContainer
{
    /// <summary>The requests' names, from their records (<c>aidyn:request/n</c>); a request with none shows as its number.</summary>
    public Func<int, string?>? RequestNames { get; set; }

    private static readonly Color Interrupting = new(1f, 0.75f, 0.4f);

    private readonly CheckBox _drive = new() { Text = "Drive", TooltipText = "Run the actor's state machine, asking for this request." };
    private readonly OptionButton _request = new() { TooltipText = "The request" };
    private readonly CheckBox _inPlace = new()
    {
        Text = "Root in place",
        TooltipText = "Draw the root transform with its position zeroed, as the game does. Driving always does, and moves the actor instead.",
    };
    private readonly Button _home = new() { Text = "⟲", TooltipText = "Put the actor back at the origin." };
    private readonly Label _clock = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly Tree _states = new() { SizeFlagsVertical = SizeFlags.ExpandFill };
    private readonly List<TreeItem> _rows = [];
    private bool _selecting;
    private readonly HBoxContainer _faceBar = new() { Visible = false };
    private readonly OptionButton _expression = new() { TooltipText = "What's on its face, over whatever it's doing. These are the ones its model has, by the names of its shape keys and animations or by what's set under Expressions." };
    private readonly HSlider _strength = new() { MinValue = 0, MaxValue = 1, Step = 0.05, Value = 1, CustomMinimumSize = new Vector2(90, 0), SizeFlagsVertical = SizeFlags.ShrinkCenter, TooltipText = "How much of it" };
    private readonly OptionButton _looks = new() { TooltipText = "Where it looks. Go round it to see how far its head and its eyes go." };
    private readonly Label _blinks = new() { Modulate = new Color(1, 1, 1, 0.6f) };
    private List<HBHT.Plugins.RecordId> _expressions = [];

    public ActorPanel()
    {
        var bar = new HBoxContainer();
        bar.AddChild(_drive);
        bar.AddChild(_request);
        bar.AddChild(_home);
        bar.AddChild(_inPlace);
        bar.AddChild(_clock);
        AddChild(bar);
        _faceBar.AddChild(new Label { Text = "Face" });
        _faceBar.AddChild(_expression);
        _faceBar.AddChild(_strength);
        _faceBar.AddChild(new Label { Text = "Looks" });
        _faceBar.AddChild(_looks);
        var closeUp = new Button { Text = "Close up", TooltipText = "Brings the camera in to the head, from in front of it. Scroll to come back out." };
        closeUp.Pressed += () => CloseUp?.Invoke();
        _faceBar.AddChild(closeUp);
        _faceBar.AddChild(_blinks);
        AddChild(_faceBar);
        _expression.ItemSelected += _ => FaceTried?.Invoke();
        _strength.ValueChanged += _ => FaceTried?.Invoke();
        _looks.ItemSelected += _ => FaceTried?.Invoke();

        _states.Columns = 4;
        _states.HideRoot = true;
        _states.ColumnTitlesVisible = true;
        _states.SelectMode = Tree.SelectModeEnum.Row;
        string[] titles = ["State", "Animation", "Ticks", "Branches (request, chance → state; orange interrupts)"];
        for (var c = 0; c < titles.Length; c++)
            _states.SetColumnTitle(c, titles[c]);
        for (var c = 0; c < 3; c++)
        {
            _states.SetColumnExpand(c, false);
            _states.SetColumnCustomMinimumWidth(c, c == 1 ? 110 : c == 0 ? 90 : 60);
        }
        _states.SetColumnClipContent(3, true);
        _states.ItemSelected += () =>
        {
            if (!_selecting && _states.GetSelected() is { } row)
                StateClicked?.Invoke(row.GetMetadata(0).AsInt32());
        };
        AddChild(_states);

        _drive.Toggled += on => DriveChanged?.Invoke(on);
        _request.ItemSelected += _ => RequestChanged?.Invoke(Request);
        _inPlace.Toggled += on => InPlaceChanged?.Invoke(on);
        _home.Pressed += () => HomePressed?.Invoke();
    }

    /// <summary>An expression or a way to look was picked, which only an actor that's driven has.</summary>
    public event Action? FaceTried;

    /// <summary>To see the head close.</summary>
    public event Action? CloseUp;

    /// <summary>Which expression is tried and how much of it, or null for none.</summary>
    public FaceMix? Expression => _expression.Selected > 0 && _expression.Selected <= _expressions.Count ? new FaceMix([(_expressions[_expression.Selected - 1], (float)_strength.Value)]) : null;

    /// <summary>Whether it looks at whoever's looking, and whether with its eyes alone.</summary>
    public (bool Looks, bool EyesOnly) Looking => (_looks.GetSelectedId() > 0, _looks.GetSelectedId() == 2);

    /// <summary>Gives it what there is to try of a model's face and head, or nothing for one with neither.</summary>
    public void ShowFace(FaceRig? face, HeadRig? head, Func<HBHT.Plugins.RecordId, string> nameOf)
    {
        // One tried stays so through an edit.
        var (was, looked) = (_expression.Selected > 0 && _expression.Selected <= _expressions.Count ? _expressions[_expression.Selected - 1] : (HBHT.Plugins.RecordId?)null, _looks.GetSelectedId());
        _expressions = [.. face?.Face.Expressions.Keys.OrderBy(e => Expressions.Is(e) ? 0 : 1).ThenBy(e => e.ToString(), StringComparer.Ordinal) ?? Enumerable.Empty<HBHT.Plugins.RecordId>()];
        _expression.Clear();
        _expression.AddItem(_expressions.Count == 0 ? "no expressions" : "as it is");
        foreach (var expression in _expressions)
            _expression.AddItem(nameOf(expression));
        _expression.Select(was is { } its ? _expressions.IndexOf(its) + 1 : 0);
        _expression.Disabled = _expressions.Count == 0;
        _strength.Editable = _expressions.Count > 0;
        _looks.Clear();
        _looks.AddItem("ahead", 0);
        if (head is not null)
            _looks.AddItem("at you", 1);
        if (head?.HasEyes == true)
            _looks.AddItem("at you, eyes only", 2);
        _looks.Select(Math.Max(0, _looks.GetItemIndex(looked)));
        _looks.Disabled = head is null;
        _blinks.Text = face?.Blinks == true ? "Blinks" : "";
        _faceBar.Visible = face is not null || head is not null;
    }

    /// <summary>Picks an expression by its name, and where it looks, as if by hand.</summary>
    public void TryFace(string? expression, int looks)
    {
        if (expression is not null && Enumerable.Range(0, _expression.ItemCount).FirstOrDefault(i => _expression.GetItemText(i) == expression || i > 0 && _expressions[i - 1].ToString() == expression, -1) is >= 0 and var at)
            _expression.Select(at);
        if (_looks.GetItemIndex(looks) is >= 0 and var way)
            _looks.Select(way);
        FaceTried?.Invoke();
    }

    public event Action<int>? StateClicked;
    public event Action<bool>? DriveChanged;
    public event Action<int>? RequestChanged;
    public event Action<bool>? InPlaceChanged;
    public event Action? HomePressed;

    public int Request => _request.GetSelectedId();

    /// <summary>Turns driving on with a request, as if picked.</summary>
    public void Drive(int request)
    {
        if (_request.GetItemIndex(request) is >= 0 and var i)
            _request.Select(i);
        _drive.ButtonPressed = true;
    }
    public bool InPlace => _inPlace.ButtonPressed;

    public void Show(ActorRecord actor, Func<int, int> length)
    {
        _drive.SetPressedNoSignal(false);
        _states.Clear();
        _rows.Clear();
        var root = _states.CreateItem();
        foreach (var state in actor.States)
        {
            var n = state.Index;
            var row = _states.CreateItem(root);
            row.SetText(0, n == actor.InitialState ? $"{n} initial" : n.ToString(CultureInfo.InvariantCulture));
            row.SetText(1, state.Animation.Key);
            row.SetTooltipText(1, state.Animation.ToString());
            row.SetText(2, length(n).ToString(CultureInfo.InvariantCulture));
            row.SetText(3, string.Join(", ", state.Branches.Select(Branch)));
            row.SetTooltipText(3, string.Join("\n", state.Branches.Select(b => Branch(b) + (b.Interrupts ? " (interrupts)" : ""))));
            if (state.Branches.Any(b => b.Interrupts))
                row.SetCustomColor(3, Interrupting);
            row.SetMetadata(0, n);
            _rows.Add(row);
        }

        // Idle, and every request a branch answers.
        _request.Clear();
        foreach (var r in actor.States.SelectMany(s => s.Branches).Select(b => b.Number).Where(r => r != ActorStateMachine.AnyRequest)
                     .Append(0).Distinct().Order())
            _request.AddItem(RequestName(r), r);
        _request.Select(0);
        _clock.Text = "";
    }

    /// <summary>Highlights a state, and shows the clock.</summary>
    public void Mark(int state, string clock)
    {
        _clock.Text = clock;
        if (state < 0 || state >= _rows.Count || _states.GetSelected() == _rows[state])
            return;
        _selecting = true;
        _rows[state].Select(0);
        _states.ScrollToItem(_rows[state]);
        _selecting = false;
    }

    private string Branch(ActorBranch b) =>
        $"{RequestName(b.Number)}{(b.Chance < 100 ? $" {b.Chance}%" : "")} → {b.State}";

    private string RequestName(int request) =>
        request == ActorStateMachine.AnyRequest ? "any" : RequestNames?.Invoke(request) is { } name ? name.ToLowerInvariant() : request.ToString(CultureInfo.InvariantCulture);
}
