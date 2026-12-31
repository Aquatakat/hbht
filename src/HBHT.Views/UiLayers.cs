using HBHT.Core.Ui;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Views;

/// <summary>
/// Views drawn one over another in one order, whatever screens they're on (docs/systems/menus.md#the-order-theyre-drawn-in). They share a screen at the menus' lines. A menu that's native, or whose height
/// is another, is on a screen of its own, and those over it that would share are on another one then, over that. A menu that the shared screen is as tall and drawn as (<see cref="MenuView.IsAlone"/>), as the
/// pause menu is, stays there.
/// </summary>
public sealed partial class UiLayers : Node
{
    private sealed class Layer(Control view)
    {
        public Control View { get; } = view;
        public MenuView? Menu => View as MenuView;
        public UiScreen? Own { get; set; }
        public UiScreen? On { get; set; }

        /// <summary>Whether it may draw anything now.</summary>
        public bool IsSeen => View.Visible && Menu is not { Menu.Opacity: <= 0 };
    }

    private readonly UiScreen _shared;
    private readonly List<Layer> _layers = [];
    // More screens at the menus' lines, for as long as one in between keeps those over it from the shared one.
    private readonly List<UiScreen> _more = [];

    /// <param name="shared">The screen they share, which is in what they're all to be drawn in.</param>
    public UiLayers(UiScreen shared)
    {
        (_shared, Name) = (shared, "Layers");
        // Once the menus have caught up with the frame.
        ProcessPriority = 1;
    }

    /// <summary>Puts a view over those there are.</summary>
    public void Add(Control view)
    {
        _layers.Add(new Layer(view));
        Arrange();
    }

    /// <summary>Puts a view in just under another that's there.</summary>
    public void Insert(Control view, Control under)
    {
        var at = _layers.FindIndex(l => l.View == under);
        _layers.Insert(at < 0 ? _layers.Count : at, new Layer(view));
        Arrange();
    }

    /// <summary>Takes a view out, which whoever had it then frees.</summary>
    public void Remove(Control view)
    {
        if (_layers.Find(l => l.View == view) is not { } layer)
            return;
        _layers.Remove(layer);
        view.GetParent()?.RemoveChild(view);
        layer.Own?.QueueFree();
        Arrange();
    }

    /// <summary>Shows the menus as another style has them, once the shared screen is as that and the settings have it.</summary>
    public void Restyle(MenuStyleRecord picked)
    {
        foreach (var layer in _layers)
            layer.Menu?.Restyle(picked);
        Arrange();
    }

    /// <summary>Puts each on the screen that it's to be on as it is now, and those in order.</summary>
    private void Arrange()
    {
        var (screens, more) = (new List<UiScreen>(), 0);
        UiScreen? last = null;
        var count = 0;
        foreach (var layer in _layers)
        {
            if (layer.Menu is { IsAlone: false } menu && (menu.IsNative != _shared.IsNative || menu.Menu.Height != _shared.Lines))
            {
                screens.Add(layer.Own ??= Make($"{menu.Name} screen"));
                (layer.Own.IsNative, layer.Own.Lines, layer.Own.Filter) = (menu.IsNative, menu.Menu.Height, _shared.Filter);
                Put(layer, layer.Own, 0);
                last = null;
                continue;
            }
            if (last is null)
            {
                if (!screens.Contains(_shared))
                    last = _shared;
                else
                {
                    if (more == _more.Count)
                        _more.Add(Make($"UI screen {more + 2}"));
                    last = _more[more++];
                    (last.IsNative, last.Lines, last.Filter) = (_shared.IsNative, _shared.Lines, _shared.Filter);
                }
                screens.Add(last);
                count = 0;
            }
            Put(layer, last, count++);
            layer.Own?.QueueFree();
            layer.Own = null;
        }
        foreach (var unused in _more.Skip(more))
            unused.QueueFree();
        _more.RemoveRange(more, _more.Count - more);
        // The shared one keeps its place with nothing on it, as points of the window are found by it.
        if (!screens.Contains(_shared))
            screens.Insert(0, _shared);
        var under = screens.Where(s => s.GetParent() is not null).Min(s => s.GetIndex());
        foreach (var screen in screens)
        {
            if (screen.GetParent() is null)
                _shared.GetParent().AddChild(screen);
            _shared.GetParent().MoveChild(screen, under++);
        }

        static UiScreen Make(string name)
        {
            var screen = new UiScreen { Name = name, MouseFilter = Control.MouseFilterEnum.Ignore };
            screen.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            return screen;
        }
    }

    private static void Put(Layer layer, UiScreen screen, int place)
    {
        var (view, on) = (layer.View, screen.Canvas);
        layer.On = screen;
        layer.Menu?.Screen = screen;
        if (view.GetParent() != on)
        {
            view.GetParent()?.RemoveChild(view);
            on.AddChild(view);
        }
        // Over the screen's own backdrop.
        on.MoveChild(view, place + 1);
    }

    /// <summary>A screen that's there for a menu or two isn't drawn while there's nothing of them.</summary>
    public override void _Process(double delta)
    {
        for (var i = 0; i < _layers.Count; i++)
        {
            if (_layers[i].On is not { } screen || screen == _shared)
                continue;
            var isResting = true;
            for (var j = 0; j < _layers.Count; j++)
                isResting &= _layers[j].On != screen || !_layers[j].IsSeen;
            screen.IsResting = isResting;
        }
    }
}
