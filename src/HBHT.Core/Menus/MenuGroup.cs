namespace HBHT.Core.Menus;

/// <summary>
/// An element that fades with all that's in it as one picture (<see cref="Plugins.Records.MenuElement.Group"/>), which its pieces are drawn on as if it were wholly solid. One in another fades by itself, piece by
/// piece, as there's one such picture at a time.
/// </summary>
public sealed class MenuGroup
{
    private readonly float _opacity;
    private readonly MenuMover _mover;

    internal MenuGroup(string element, float opacity, MenuMover mover) => (Element, _opacity, _mover) = (element, opacity, mover);

    /// <summary>The element's name.</summary>
    public string Element { get; }

    /// <summary>How solid the whole of it is now, from 0 to 1.</summary>
    public float Opacity { get; private set; }

    /// <summary>Works that out, once what moves it has been. Whether it's otherwise than it was.</summary>
    internal bool Step()
    {
        var was = Opacity;
        Opacity = _opacity * _mover.Opacity;
        return was != Opacity;
    }
}
