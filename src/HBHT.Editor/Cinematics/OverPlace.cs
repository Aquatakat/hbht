using Godot;

namespace HBHT.Editor;

/// <summary>Draws marks over a view of a place, on a control that lies over its picture: lines that are cut where they go behind the view, dots, and words that keep clear of each other.</summary>
internal readonly struct OverPlace(Control on, Camera3D camera)
{
    public static readonly Color Shadow = new(0, 0, 0, 0.75f);

    private readonly List<Rect2> _words = [];

    /// <summary>Where a place is on the picture, or null for one behind the view.</summary>
    public Vector2? Seen(Vector3 at) => camera.IsPositionBehind(at) ? null : camera.UnprojectPosition(at);

    public void Line(Vector3 from, Vector3 to, Color colour, float width)
    {
        var plane = new Plane(-camera.GlobalBasis.Z, camera.GlobalPosition - camera.GlobalBasis.Z * 0.06f);
        var (a, b) = (plane.DistanceTo(from), plane.DistanceTo(to));
        if (a < 0 && b < 0)
            return;
        if (a < 0)
            from = from.Lerp(to, a / (a - b));
        else if (b < 0)
            to = to.Lerp(from, b / (b - a));
        on.DrawLine(camera.UnprojectPosition(from), camera.UnprojectPosition(to), colour, width, true);
    }

    public void Dot(Vector3 at, float r, Color colour)
    {
        if (Seen(at) is not { } dot)
            return;
        on.DrawCircle(dot, r + 1.5f, Shadow);
        on.DrawCircle(dot, r, colour);
    }

    /// <summary>What a camera sees, as far as <paramref name="far"/>: its four edges and the frame at their end, with which way is up.</summary>
    /// <param name="basis">How it's turned, its lean among that.</param>
    /// <param name="fov">From top to bottom, in degrees.</param>
    /// <param name="aspect">Its width over its height.</param>
    public void Sight(Vector3 eye, Basis basis, float fov, float aspect, float far, Color colour, float width)
    {
        var high = Mathf.Tan(Mathf.DegToRad(fov / 2)) * far;
        var (up, right) = (basis.Y * high, basis.X * high * aspect);
        var middle = eye - basis.Z * far;
        Vector3[] corners = [middle + right + up, middle - right + up, middle - right - up, middle + right - up];
        for (var i = 0; i < 4; i++)
        {
            Line(eye, corners[i], colour, width);
            Line(corners[i], corners[(i + 1) % 4], colour, width);
        }
        Line(corners[0].Lerp(corners[1], 0.35f), middle + up * 1.25f, colour, width);
        Line(corners[0].Lerp(corners[1], 0.65f), middle + up * 1.25f, colour, width);
    }

    public void Ring(Vector3 at, float r, Color colour, float width)
    {
        const int Parts = 28;
        for (var i = 0; i < Parts; i++)
            Line(at + new Vector3(r, 0, 0).Rotated(Vector3.Up, Mathf.Tau * i / Parts), at + new Vector3(r, 0, 0).Rotated(Vector3.Up, Mathf.Tau * (i + 1) / Parts), colour, width);
    }

    /// <summary>Writes something, further down where there's something written already.</summary>
    /// <param name="givesWay">Whether it's left out there instead.</param>
    public void Say(Vector2 at, string text, Color colour, int size, bool givesWay = false)
    {
        var font = on.GetThemeDefaultFont();
        var wide = font.GetStringSize(text, fontSize: size);
        var place = new Rect2(at - new Vector2(0, wide.Y * 0.75f), wide);
        for (var tries = 0; tries < 6 && _words.Exists(l => l.Intersects(place)); tries++)
        {
            if (givesWay)
                return;
            place.Position += new Vector2(0, wide.Y * 0.8f);
        }
        _words.Add(place);
        at = place.Position + new Vector2(0, wide.Y * 0.75f);
        on.DrawStringOutline(font, at, text, fontSize: size, size: 5, modulate: Shadow with { A = Shadow.A * colour.A });
        on.DrawString(font, at, text, fontSize: size, modulate: colour);
    }

    /// <summary>The middle of a view, as four strokes about it.</summary>
    public static void Cross(Control on, Vector2 middle, Color colour)
    {
        foreach (var side in new[] { Vector2.Left, Vector2.Right, Vector2.Up, Vector2.Down })
        {
            on.DrawLine(middle + side * 5, middle + side * 13, Shadow, 4, true);
            on.DrawLine(middle + side * 5, middle + side * 13, colour, 2, true);
        }
    }

    /// <summary>How a camera's turned that looks from one place at another, leant over to its right by degrees.</summary>
    public static Basis Turned(Vector3 eye, Vector3 aim, float roll)
    {
        var way = (aim - eye).Normalized();
        return Basis.LookingAt(way, Mathf.Abs(way.Y) > 0.9999f ? Vector3.Forward : Vector3.Up) * new Basis(Vector3.Back, -Mathf.DegToRad(roll));
    }
}
