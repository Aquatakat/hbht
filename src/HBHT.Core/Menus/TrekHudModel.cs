using System.Numerics;
using HBHT.Core.Characters;
using HBHT.Core.Trek;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>The trek HUD's model, from its rules (<see cref="TrekHud"/>), the party, the clock and the camera.</summary>
/// <remarks>What it shows is changed all over the game, so it's looked over as it's asked for its <see cref="Version"/>, which allocates nothing.</remarks>
/// <param name="look">Which way the camera looks.</param>
/// <param name="isSeen">Whether the HUD is up.</param>
public sealed class TrekHudModel(GameState game, TrekHud hud, Func<Vector3> look, Func<bool> isSeen) : IMenuModel
{
    /// <summary>What it shows but for the party: when any of it is otherwise, the menu is laid out again.</summary>
    private readonly record struct Shows(bool Raised, bool Outdoors, bool Sky, MapSetRecord? Set, int? Section, (int, bool) Moon, uint Gold, int Minute, int Date);

    private readonly record struct Member(Character? Who, string? Name, RecordId? Portrait, int Health, int Most);

    private readonly Member[] _party = new Member[Party.MaxSize];
    private Shows _shows;
    private int _version, _shownFrom;
    private bool _wasShown = true;
    // The time and the date are gone by only once a menu has them in it, as few do, and the time changes every second or so.
    private bool _hasTime, _hasDate;

    public static TrekHudModel For(TrekLoop trek) => new(trek.Game, trek.Hud, () => trek.Camera.Look, () => trek.HudSeen);

    public MenuKind Kind => MenuKind.TrekHud;

    public int Ticks => hud.Ticks;

    public bool IsStill => game.Menus.IsHeld;

    public bool Shown
    {
        get
        {
            var shown = isSeen();
            if (shown != _wasShown)
                (_wasShown, _shownFrom) = (shown, hud.Ticks);
            return shown;
        }
    }

    public int ShownFrom
    {
        get
        {
            // Which it is by now.
            _ = Shown;
            return _shownFrom;
        }
    }

    public int StartedFrom => 0;

    public int Version
    {
        get
        {
            var isOther = _version == 0;
            var shows = new Shows(IsRaised, hud.Outdoors, hud.SunAndMoon, hud.Minimap.Set, hud.Minimap.Section, game.Clock.Moon, game.Party.Gold, _hasTime ? Minutes : 0,
                _hasDate ? game.Clock.Date.Season * 2 + (game.Clock.DayOfSeason >= game.Clock.DaysPerHalf ? 1 : 0) : 0);
            if (shows != _shows)
                (_shows, isOther) = (shows, true);
            for (var i = 0; i < _party.Length; i++)
            {
                var who = game.Party.Slots[i];
                var member = who is null ? default : new Member(who, who.Name,
                    who == _party[i].Who ? _party[i].Portrait : game.Plugins.TryGet<EntityRecord>(who.Entity)?.Portrait, who.Hp, who.MaxHp);
                if (member != _party[i])
                    (_party[i], isOther) = (member, true);
            }
            if (isOther)
                _version++;
            return _version;
        }
    }

    /// <summary>The portraits are down until the HUD's first tick, so that they come up as the game starts.</summary>
    private bool IsRaised => hud.Raised && hud.Ticks > 0;

    /// <summary>The minutes since midnight.</summary>
    private int Minutes => (int)(game.Clock.Time % Calendar.GameClock.Day / (Calendar.GameClock.Day / (24 * 60)));

    public IMinimap Map => hud.Minimap;

    public bool? Flag(RecordId flag) => game.Flags.IsSet(flag);

    public object? Value(string name)
    {
        switch (name)
        {
            case MenuModels.Raised:
                return IsRaised;
            case MenuModels.Outdoors:
                return hud.Outdoors;
            case MenuModels.Sky:
                return hud.SunAndMoon;
            case MenuModels.Minimap:
                return hud.Minimap.Showing;
            case MenuModels.Time:
                _hasTime = true;
                return $"{Minutes / 60:00}:{Minutes % 60:00}";
            case MenuModels.Date:
                _hasDate = true;
                return game.Clock.SeasonName;
            case MenuModels.MoonPhase:
                return MenuModels.MoonPhaseOf(game.Clock.Moon.Phase);
            case MenuModels.MoonWaxing:
                return game.Clock.Moon.Waxing;
            case MenuModels.MoonPicture:
                return PictureOf(game.Clock.Moon);
            case MenuModels.Gold:
                return (int)Math.Min(game.Party.Gold, int.MaxValue);
            default:
                return Moving(name);
        }
    }

    public float Moving(string name) => name switch
    {
        MenuModels.Hour => HourOf(game.Clock.TimeOfDay),
        MenuModels.Heading => HeadingOf(look()),
        MenuModels.HeadingNorth => -Flat(look()).Y,
        MenuModels.HeadingEast => Flat(look()).X,
        MenuModels.HeadingSouth => Flat(look()).Y,
        MenuModels.HeadingWest => -Flat(look()).X,
        _ => throw new ArgumentException($"The trek HUD has nothing called {name}.", nameof(name)),
    };

    /// <summary>The hour as the sundial has it, whose sun goes by whole degrees of the 720 it goes round in a day (<c>Sundial::Draw</c>, <c>0x800248a4</c> in 1.0).</summary>
    public static float HourOf(float timeOfDay) => (int)(timeOfDay * 720) % 720 / 30f;

    /// <summary>The way a camera looks in degrees clockwise from north, which is −Z, as east is +X.</summary>
    public static float HeadingOf(Vector3 look)
    {
        var flat = Flat(look);
        var degrees = MathF.Atan2(flat.X, -flat.Y) * (180 / MathF.PI);
        return degrees < 0 ? degrees + 360 : degrees;
    }

    /// <summary>A camera's look across the ground, its x and z, made a unit, or north when it looks straight up or down.</summary>
    public static Vector2 Flat(Vector3 look)
    {
        var flat = new Vector2(look.X, look.Z);
        return flat.LengthSquared() < 1e-6f ? new Vector2(0, -1) : Vector2.Normalize(flat);
    }

    /// <summary>The moon's image by its phase (<see cref="Calendar.GameClock.Moon"/>), whatever the hour.</summary>
    public static RecordId PictureOf((int Phase, bool Waxing) moon) => moon switch
    {
        (0, _) => MenuImages.NewMoon,
        (1, true) => MenuImages.CrescentEarly,
        (1, false) => MenuImages.CrescentLate,
        (2, true) => MenuImages.QuarterEarly,
        (2, false) => MenuImages.QuarterLate,
        _ => MenuImages.FullMoon,
    };

    public int Rows(string list) => list == MenuModels.Party ? _party.Length : throw new ArgumentException($"The trek HUD has no list called {list}.", nameof(list));

    public int Cursor(string list) => -1;

    public object? Value(string list, int row, string name)
    {
        var member = _party[row];
        return name switch
        {
            MenuModels.MemberThere => member.Who is not null,
            MenuModels.MemberName => member.Name ?? "",
            MenuModels.MemberPortrait => member.Portrait,
            MenuModels.MemberHealth => member.Most > 0 ? (float)member.Health / member.Most : 0f,
            MenuModels.MemberHealthNow => member.Health,
            MenuModels.MemberHealthMost => member.Most,
            MenuModels.MemberDead => member is { Who: not null, Health: 0 },
            MenuModels.MemberNumber => row + 1,
            _ => throw new ArgumentException($"The trek HUD has no {name} in {list}.", nameof(name)),
        };
    }
}
