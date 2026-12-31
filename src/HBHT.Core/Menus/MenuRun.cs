using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>
/// A menu as it's shown: its record over a model (<see cref="IMenuModel"/>), laid out for a screen, faded and pulsing by the model's ticks, and what of it is under a point
/// (docs/systems/menus.md). It's a view's: it reads the core and never changes it, and no save or tape has any of it.
/// </summary>
/// <remarks>What it draws is worked out again only when the model, the screen or the menu has changed (<see cref="Update"/>), so one that stands still costs nothing.</remarks>
public sealed class MenuRun
{
    private readonly PluginSet _plugins;
    private readonly Func<RecordId, (int Width, int Height)> _imageSize;
    private MenuPlan? _plan;
    private readonly List<MenuPiece> _pieces = [];
    private readonly List<MenuRowPlace> _rows = [];
    private readonly List<MenuPlace>? _places;
    // From 0 to 255, which the game's own fades step whole numbers of.
    private float _alpha;
    private int _ticks, _version = -1;
    private (int Width, int Height)? _screen;
    private (int Width, int Height) _laidFor;

    /// <param name="menu">The menu, or null for the one used for the model's kind.</param>
    /// <param name="style">The style that's picked, or null for the first there is.</param>
    /// <param name="keepsPlaces">Whether <see cref="Places"/> is wanted, as the editor does.</param>
    public MenuRun(PluginSet plugins, IMenuModel model, MenuRecord? menu = null, MenuStyleRecord? style = null, bool keepsPlaces = false)
    {
        _places = keepsPlaces ? [] : null;
        _imageSize = ImageSize;
        (_plugins, Model, _ticks) = (plugins, model, model.Ticks);
        Picked = style ?? MenuStyles.For(plugins).Offered[0];
        if ((menu ?? MenuPlan.Used(plugins, model.Kind)) is { } used)
            _plan = MenuPlan.Of(plugins, used, Picked);
        // As solid as it would be by now, had this been here since it came up or went.
        if (model.Version > 0 && Menu is { } its)
        {
            _alpha = model.Shown ? 0 : WidgetFade.Opaque;
            for (var i = Math.Min(model.Ticks - model.ShownFrom, (int)Math.Min(model.Shown ? its.FadeIn : its.FadeOut, MenuRecord.Longest) + 1); i > 0; i--)
                Fade(model.Shown);
        }
    }

    public IMenuModel Model { get; }

    /// <summary>The menu's record, or null where no plugin has one, and nothing is drawn.</summary>
    public MenuRecord? Menu => _plan?.Menu;

    /// <summary>The style that's picked.</summary>
    public MenuStyleRecord Picked { get; private set; }

    /// <summary>The style of the menu's own that answers to that, which is it if the menu has it.</summary>
    public MenuStyleRecord Style => _plan?.Style ?? Picked;

    /// <summary>How many units tall the menu's screen is, which it's laid out in.</summary>
    public int Height => _plan?.Height ?? Picked.Lines;

    /// <summary>How many of its units there are to a pixel of a screen of its style's lines, which its pictures and their cuts are drawn at.</summary>
    public float Scale => _plan?.Scale ?? 1;

    private (int Width, int Height) ImageSize(RecordId image)
    {
        var (width, height) = _plugins.ImageSize(image);
        return (Scaled(width), Scaled(height));

        int Scaled(int size) => (int)MathF.Round(size * Scale, MidpointRounding.AwayFromZero);
    }

    /// <summary>Has it be as another style has it, from its next <see cref="Update"/>. It goes on fading and pulsing from where it was.</summary>
    public void Restyle(MenuStyleRecord picked)
    {
        if (ReferenceEquals(picked, Picked))
            return;
        Picked = picked;
        if (_plan is not null)
            (_plan, _version) = (MenuPlan.Of(_plugins, _plan.Menu, picked), -1);
    }

    /// <summary>How solid the whole of it is, from 0 to 1.</summary>
    public float Opacity => _alpha / WidgetFade.Opaque;

    /// <summary>Whether it's fading in or out.</summary>
    public bool IsFading => Menu is not null && Model.Version > 0 && _alpha != (Model.Shown ? WidgetFade.Opaque : 0);

    /// <summary>What it draws, in order, as of the last <see cref="Update"/>.</summary>
    public IReadOnlyList<MenuPiece> Pieces => _pieces;

    /// <summary>Where every element that's there is, those that draw nothing among them, each after what it's in. Empty unless it was asked to keep them.</summary>
    public IReadOnlyList<MenuPlace> Places => _places ?? [];

    /// <summary>Where each row of its lists can be pointed at.</summary>
    public IReadOnlyList<MenuRowPlace> Rows => _rows;

    /// <summary>Has it laid out for a screen of a size, in its units. Until it's told, that's a 4:3 one of its height.</summary>
    public void Resize(int width, int height) => _screen = (width, height);

    /// <summary>
    /// Brings it up to its model's tick: fades it, and lays it out again if anything it shows, the screen or the style has changed. Whether it's to be drawn again.
    /// </summary>
    public bool Update()
    {
        if (_plan is null)
            return false;
        var (was, before) = (_alpha, _ticks);
        // It may have come up or gone since the last time, some ticks in.
        for (; _ticks < Model.Ticks; _ticks++)
            Fade(_ticks >= Model.ShownFrom ? Model.Shown : !Model.Shown);
        var screen = _screen ?? ((int)Math.Round(Height * 4 / 3.0), Height);
        var isLaid = _version != Model.Version || _laidFor != screen;
        if (isLaid && Model.Version > 0)
        {
            MenuLayout.Lay(_plan, Model, _imageSize, screen.Width, screen.Height, _pieces, _rows, _places);
            (_version, _laidFor) = (Model.Version, screen);
        }
        return isLaid && (_alpha > 0 || was > 0) || _alpha != was || _alpha > 0 && Pulses(before, _ticks);
    }

    /// <summary>A step of the fade: so much of 255 a tick, and to the end once there's no more than a step to go, as the original's widgets fade (<see cref="WidgetFade"/>).</summary>
    private void Fade(bool shown)
    {
        var ticks = shown ? Menu!.FadeIn : Menu!.FadeOut;
        var step = ticks > 0 ? WidgetFade.Opaque / ticks : WidgetFade.Opaque;
        _alpha = shown ? _alpha < WidgetFade.Opaque - step ? _alpha + step : WidgetFade.Opaque : _alpha <= step ? 0 : _alpha - step;
    }

    /// <summary>Whether a text that's drawn has pulsed to another colour between two ticks.</summary>
    private bool Pulses(int from, int to)
    {
        if (from == to)
            return false;
        foreach (var piece in _pieces)
        {
            if (piece is { IsChosen: true, Text: not null, Look.Chosen.Pulse: not null } && ColorAt(piece, from) != ColorAt(piece, to))
                return true;
        }
        return false;
    }

    /// <summary>The colour of a piece's text now: its look's, or in the cursor's row, what the look says it is there.</summary>
    public Rgba ColorOf(MenuPiece piece) => ColorAt(piece, _ticks);

    private Rgba ColorAt(MenuPiece piece, int tick)
    {
        var color = piece.Look?.Color ?? default;
        if (!piece.IsChosen || piece.Look?.Chosen is not { } chosen)
            return color;
        color = chosen.Color ?? color;
        return chosen.Pulse is { } pulse ? Pulsed(color, pulse, tick - Model.StartedFrom) : color;
    }

    /// <summary>A colour so many ticks into its pulse: evenly to the pulse's and back.</summary>
    private static Rgba Pulsed(Rgba from, ColorPulse pulse, int ticks)
    {
        var whole = Math.Max(pulse.Ticks, 1);
        var into = Math.Max(ticks, 0) % whole;
        var share = 2f * Math.Min(into, whole - into) / whole;
        return new(Mix(from.R, pulse.Color.R), Mix(from.G, pulse.Color.G), Mix(from.B, pulse.Color.B), Mix(from.A, pulse.Color.A));

        byte Mix(byte a, byte b) => (byte)MathF.Round(a + (b - a) * share);
    }

    /// <summary>The row of a list's that's under a point of the screen, the last drawn first, or null.</summary>
    public MenuRowPlace? RowAt(float x, float y)
    {
        for (var i = _rows.Count - 1; i >= 0; i--)
        {
            var place = _rows[i].Place;
            if (x >= place.Left && x < place.Right && y >= place.Top && y < place.Bottom)
                return _rows[i];
        }
        return null;
    }
}
