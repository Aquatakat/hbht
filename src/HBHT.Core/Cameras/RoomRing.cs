using System.Numerics;

namespace HBHT.Core.Cameras;

/// <summary>
/// One reading of the room about the boom's pivot, taken once a tick: how far the boom is free at the place's pitch at a ring of
/// <see cref="Bearings"/> bearings starting at the boom's own yaw, from the pivot now and from where the pivot is going. A bearing is swept the first time a
/// reader asks for it within the tick, so a tick costs only the bearings asked for; between bearings the room is interpolated, so
/// every reader sees one continuous room.
/// </summary>
public sealed class RoomRing
{
    /// <summary>How many bearings the ring has, evenly round.</summary>
    public const int Bearings = 72;

    /// <summary>The angle between bearings, radians.</summary>
    public const float Spacing = 2 * MathF.PI / Bearings;

    private readonly float[] _now = new float[Bearings];
    private readonly float[] _ahead = new float[Bearings];
    private Func<Vector3, Vector3, float>? _free;
    private Vector3 _pivot, _goes;
    private float _sin, _cos, _yaw;

    /// <summary>How many sweeps the ring has made since it was made, for the rig.</summary>
    public long Sweeps { get; private set; }

    /// <summary>
    /// A new reading, its bearings counted from <paramref name="yaw"/> radians (the boom's, so the readers that ask about the boom's
    /// own yaw and square to it read a bearing whole): about <paramref name="pivot"/>, and about <paramref name="pivot"/> plus <paramref name="ahead"/> where the pivot
    /// is going (nothing there with <paramref name="ahead"/> zero), at <paramref name="pitch"/> degrees. <paramref name="free"/> is how
    /// far the boom is free from a pivot along a way.
    /// </summary>
    public void Take(Vector3 pivot, Vector3 ahead, float yaw, float pitch, Func<Vector3, Vector3, float> free)
    {
        (_pivot, _goes, _free, _yaw) = (pivot, ahead.LengthSquared() > 1e-4f ? ahead : Vector3.Zero, free, yaw);
        (_sin, _cos) = MathF.SinCos(pitch * MathF.PI / 180);
        Array.Fill(_now, float.NaN);
        Array.Fill(_ahead, float.NaN);
    }

    /// <summary>The room at bearing <paramref name="i"/>, now, or with <paramref name="ahead"/> the less of now and where the pivot is going.</summary>
    private float Sample(int i, bool ahead)
    {
        i = ((i % Bearings) + Bearings) % Bearings;
        if (float.IsNaN(_now[i]))
            _now[i] = Sweep(_pivot, i);
        if (!ahead || _goes == Vector3.Zero)
            return _now[i];
        if (float.IsNaN(_ahead[i]))
            _ahead[i] = Sweep(_pivot + _goes, i);
        return MathF.Min(_now[i], _ahead[i]);
    }

    /// <summary>How far round from the ring's first bearing <paramref name="yaw"/> is, radians, 0 to a whole turn.</summary>
    private float Off(float yaw)
    {
        var off = (yaw - _yaw) % (2 * MathF.PI);
        return off < 0 ? off + 2 * MathF.PI : off;
    }

    private float Sweep(Vector3 pivot, int i)
    {
        Sweeps++;
        var (sin, cos) = MathF.SinCos(_yaw + i * Spacing);
        return _free!(pivot, new Vector3(cos * _cos, _sin, sin * _cos));
    }

    /// <summary>The room at <paramref name="yaw"/> radians, between the bearings either side of it; with <paramref name="ahead"/> the less of now and where the pivot is going.</summary>
    public float At(float yaw, bool ahead = false)
    {
        var x = Off(yaw) / Spacing;
        var i = (int)MathF.Floor(x);
        var f = x - i;
        if (f > 1 - 1e-4f)
            (i, f) = (i + 1, 0);
        return f < 1e-4f ? Sample(i, ahead) : Sample(i, ahead) * (1 - f) + Sample(i + 1, ahead) * f;
    }

    /// <summary>
    /// The least room along an arc from <paramref name="from"/> radians <paramref name="span"/> round that way (<paramref name="side"/>,
    /// ±1), not counting where it starts, and how far round that least is: the arc's end and every bearing inside it, so the least of
    /// the room <see cref="At"/> reads along it.
    /// </summary>
    public (float Least, float At) Least(float from, int side, float span, bool ahead = false)
    {
        var (least, at) = (At(from + side * span, ahead), span);
        if (span <= 0)
            return (least, at);
        var x = Off(from) / Spacing;
        var first = side > 0 ? (int)MathF.Floor(x) + 1 : (int)MathF.Ceiling(x) - 1;
        for (var k = 0; ; k++)
        {
            var i = first + side * k;
            var off = MathF.Abs(i * Spacing - Off(from));
            if (off >= span)
                break;
            var room = Sample(i, ahead);
            if (room < least)
                (least, at) = (room, off);
        }
        return (least, at);
    }
}
