namespace HBHT.Core.Menus;

/// <summary>
/// Where the view of a list that's scrolled freely is (docs/systems/menus.md#a-list-thats-scrolled-freely), a tick at a time. It gets up to its pace while a way is held and slows to a stop once that's let go, or as it comes to
/// an end of the list, so it never starts, stops or meets an end with a jolt. The wheel sends it on by so much besides, fast at first.
/// </summary>
/// <param name="pace">How far it goes in a tick, once it's up to that.</param>
internal sealed class MenuFreeScroll(float pace)
{
    /// <summary>How many ticks it takes to be up to its pace, and to stop.</summary>
    private const int ToPace = 6;

    /// <summary>How much of what the wheel has left to go it goes in a tick.</summary>
    private const float ByWheel = 0.25f;

    private readonly float _gain = pace / ToPace;
    private float _speed, _wheel;

    /// <summary>How far down the list it is.</summary>
    public float At { get; private set; }

    /// <summary>Puts it somewhere, at rest.</summary>
    public void Put(float at) => (At, _speed, _wheel) = (at, 0, 0);

    /// <summary>Has it be no further than a list goes, which may have become shorter.</summary>
    public void Keep(float furthest)
    {
        if (At > furthest)
            Put(furthest);
    }

    /// <summary>The wheel sends it on, down or for less than 0 up. Whether there was anywhere to go.</summary>
    public bool Send(float by, float furthest)
    {
        var to = Math.Clamp(At + _wheel + by, 0, furthest);
        var isOn = to != At + _wheel;
        _wheel = to - At;
        return isOn;
    }

    /// <summary>A tick, with which way is held: 1 is down, −1 up and 0 neither.</summary>
    public void Step(int held, float furthest)
    {
        if (held == 0 && _speed == 0 && _wheel == 0)
            return;
        _speed += Math.Clamp(held * pace - _speed, -_gain, _gain);
        var byWheel = Math.Abs(_wheel) < 1 ? _wheel : _wheel * ByWheel;
        _wheel -= byWheel;
        if (_speed != 0)
        {
            var room = _speed > 0 ? furthest - At - Math.Max(byWheel + _wheel, 0) : At + Math.Min(byWheel + _wheel, 0);
            _speed = Math.Sign(_speed) * Math.Min(Math.Abs(_speed), Within(Math.Max(room, 0)));
        }
        var to = At + _speed + byWheel;
        At = Math.Clamp(to, 0, furthest);
        if (At != to)
            (_speed, _wheel) = (0, 0);
    }

    /// <summary>The fastest it can go and still slow to a stop in so much room: at a speed, and then a step less at each tick, it goes speed × (speed + a step) / (2 steps) in all.</summary>
    private float Within(float room) => room <= _gain ? room : (MathF.Sqrt(_gain * _gain + 8 * _gain * room) - _gain) / 2;
}
