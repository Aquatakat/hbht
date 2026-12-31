using System.Numerics;
using HBHT.Core.Combat;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>
/// The battle screen's model (docs/systems/menu-models.md#battle), from the frame of the battle that's drawn (<see cref="BattleDrawing.Frame"/>) and nothing else of it: under Start Early the battle itself is
/// ahead of what's seen. It counts the ticks drawn, so what glides in its menu goes on at the drawing's pace.
/// </summary>
public sealed class BattleModel : IMenuModel
{
    /// <summary>What it's told of a frame.</summary>
    /// <param name="Turn">The slot whose turn it is.</param>
    internal readonly record struct Seen(CombatGuiFrame Gui, CombatState State, int? Turn);

    private readonly PluginSet? _plugins;
    private readonly Func<Seen>? _look;
    private readonly Func<int> _drawn;
    private readonly Func<RecordId, bool>? _isSet;

    /// <param name="drawing">What draws the battle.</param>
    public BattleModel(PluginSet plugins, BattleDrawing drawing) : this(plugins, () => new(drawing.Frame.Gui, drawing.Frame.State, drawing.Frame.Current?.Slot), () => drawing.Drawn, drawing.Battle.Game is { } game ? game.Flags.IsSet : null)
    {
    }

    /// <param name="look">What the frame drawn now says, or null for no battle, which shows nothing.</param>
    /// <param name="drawn">How many ticks have been drawn.</param>
    /// <param name="isSet">Whether a flag of the game's is set, or null for a battle in no game.</param>
    internal BattleModel(PluginSet? plugins, Func<Seen>? look, Func<int> drawn, Func<RecordId, bool>? isSet = null)
    {
        (_plugins, _look, _drawn, _isSet) = (plugins, look, drawn, isSet);
        // The first frame drawn may be some ticks into the battle's.
        ShownFrom = look is null ? 0 : drawn() - look().Gui.Ticks;
    }

    /// <summary>No battle.</summary>
    public static BattleModel None { get; } = new(null, null, () => 0);

    /// <summary>What a place shows, but for when it came to be so.</summary>
    private readonly record struct Place(int Key, bool There, RecordId? Entity, int Number, bool Reserve, bool Guest, bool Hostile, bool Fighting, bool Turn, bool Down, bool Fled, bool Fleeing, BattleMark Mark,
        CombatHealth Health, bool Known, IReadOnlyList<RecordId> Effects);

    private readonly record struct Body(int Slot, BattleBody Side, BattleAimedAt AimedAt);

    private readonly record struct Rest(string Line, RecordId? Speaker, BattleAiming Aiming, int Targets, RecordId? Target, float TargetHealth, RecordId? Next, bool Radar, bool RadarAiming, int Party, int Enemies, int Bodies);

    // How long ago each went down, by the frame's own clock.
    private Place[] _party = [], _enemies = [];
    private int[] _partyDown = [], _enemiesDown = [];
    private Body[] _bodies = [];
    private (float Bearing, float Distance)[] _where = [];
    private Rest _rest;
    private CombatGuiFrame? _seen;
    private int _version;

    public MenuKind Kind => MenuKind.Battle;

    public int Ticks => _drawn();

    public bool Shown => _look is not null;

    public int ShownFrom { get; }

    public int StartedFrom => ShownFrom;

    /// <summary>As the game has it now, which under Start Early may be a little ahead of what's drawn.</summary>
    public bool? Flag(RecordId flag) => _isSet?.Invoke(flag) ?? false;

    public int Version
    {
        get
        {
            Look();
            return _version;
        }
    }

    /// <summary>Takes what the frame drawn now says, if that's another.</summary>
    private void Look()
    {
        if (_look?.Invoke() is not var (gui, state, turn) || ReferenceEquals(gui, _seen))
            return;
        _seen = gui;
        var isOther = _version == 0;
        var (own, theirs) = (gui.Places.Party + gui.Places.Spares, gui.Places.Enemies);
        if (_party.Length < own)
            (_party, _partyDown) = (new Place[own], new int[own]);
        if (_enemies.Length < theirs)
            (_enemies, _enemiesDown) = (new Place[theirs], new int[theirs]);
        for (var i = 0; i < own; i++)
            isOther |= Take(gui, turn, new CombatPlace(true, i), ref _party[i], ref _partyDown[i]);
        for (var i = 0; i < theirs; i++)
            isOther |= Take(gui, turn, new CombatPlace(false, i), ref _enemies[i], ref _enemiesDown[i]);
        isOther |= TakeRadar(gui.Radar);

        var (targets, target) = (0, default(CombatPortrait));
        for (var i = 0; i < gui.Portraits.Count; i++)
        {
            if ((gui.Portraits[i].Marks & (TargetMarks.AttackSelected | TargetMarks.SpellSelected)) != 0 && targets++ == 0)
                target = gui.Portraits[i];
        }
        var rest = new Rest(gui.Log, gui.LogPortrait, AimingIn(state), targets, target.Entity, Share(target.Health), gui.Next is { } next ? gui.InPlay(next)?.Entity : null, gui.Radar is not null, gui.Radar is { Aiming: true },
            own, theirs, gui.Radar?.Bodies.Count ?? 0);
        isOther |= rest != _rest;
        _rest = rest;
        if (isOther)
            _version++;
    }

    /// <summary>What a place of a frame shows. Whether it's other than it was.</summary>
    private static bool Take(CombatGuiFrame gui, int? turn, CombatPlace at, ref Place place, ref int downFor)
    {
        // A place that no one has is known by its own number, below every portrait's.
        var now = new Place(-1 - at.Index, false, null, at.Index + 1, at.Reserve, at.Party && at.Index >= gui.Places.Party, !at.Party, false, false, false, false, false, BattleMark.Nothing, default, false, []);
        downFor = 0;
        for (var i = 0; i < gui.Portraits.Count; i++)
        {
            if (gui.Portraits[i] is not { Entity: { } entity } p || p.Place != at)
                continue;
            // Under Start Early someone's own body may have fallen before the screen's tick has them out of play.
            var isFighting = p is { InPlay: true, Health: not null };
            now = now with
            {
                Key = p.Index, There = true, Entity = entity, Hostile = p.State is PortraitState.Enemy or PortraitState.Fallen || !p.Party && p.State != PortraitState.Party, Fighting = isFighting,
                Turn = isFighting && turn is not null && turn == p.Slot, Down = p.DownAt is not null, Fled = p.Fled, Fleeing = p.Fleeing, Mark = MarkOf(p), Health = p.Health ?? default, Known = p.Known, Effects = p.Effects,
            };
            downFor = p.DownAt is { } down ? Math.Max(gui.Ticks - down, 0) : 0;
            break;
        }
        var isOther = now != place;
        place = now;
        return isOther;
    }

    /// <summary>
    /// What marks a portrait (<c>CombatGui.TintAll</c>, <c>0x8008713C</c>), each over the one before: one that has fled or is fleeing, whom an attack could be at, whom a spell could, and those chosen. Side doesn't
    /// matter: a party member that a healing spell could reach is marked as an enemy is.
    /// </summary>
    private static BattleMark MarkOf(in CombatPortrait p) =>
        (p.Marks & TargetMarks.SpellSelected) != 0 ? BattleMark.Cast
        : (p.Marks & TargetMarks.AttackSelected) != 0 ? BattleMark.Attacked
        : (p.Marks & TargetMarks.SpellCandidate) != 0 ? BattleMark.CanCast
        : (p.Marks & TargetMarks.AttackCandidate) != 0 ? BattleMark.CanAttack
        : p.Fled || p.Fleeing ? BattleMark.Fleeing
        : BattleMark.Nothing;

    private static BattleAiming AimingIn(CombatState state) => state switch
    {
        CombatState.TargetAttack => BattleAiming.Attack,
        CombatState.TargetThrown => BattleAiming.Throw,
        CombatState.TargetSpell => BattleAiming.Spell,
        CombatState.PlaceArea => BattleAiming.Area,
        _ => BattleAiming.Nothing,
    };

    private bool TakeRadar(CombatRadarEntries? radar)
    {
        if (radar is null)
            return false;
        if (_bodies.Length < radar.Bodies.Count)
            (_bodies, _where) = (new Body[radar.Bodies.Count], new (float, float)[radar.Bodies.Count]);
        var isOther = false;
        for (var i = 0; i < radar.Bodies.Count; i++)
        {
            var its = radar.Bodies[i];
            var body = new Body(its.Slot, its.Side switch { RadarSide.Owner => BattleBody.Middle, RadarSide.Party => BattleBody.Party, _ => BattleBody.Others },
                !radar.Aiming ? BattleAimedAt.Unaimed : its.Targeted ? BattleAimedAt.Taken : BattleAimedAt.Passed);
            isOther |= body != _bodies[i];
            _bodies[i] = body;
            var (off, look) = (its.Centre - radar.Centre, radar.Look);
            var (right, ahead) = (off.Z * look.X - off.X * look.Y, off.X * look.X + off.Z * look.Y);
            var distance = new Vector2(right, ahead).Length();
            _where[i] = (distance > 0 ? MathF.Atan2(right, ahead) * (180 / MathF.PI) : 0, distance);
        }
        return isOther;
    }

    private static float Share(CombatHealth? health) => health is { Most: > 0 } its ? Math.Clamp((float)its.Now / its.Most, 0, 1) : 0;

    private EntityRecord? Who(RecordId? entity) => entity is { } id ? _plugins?.TryGet<EntityRecord>(id) : null;

    public object? Value(string name) => name switch
    {
        MenuModels.Line => _rest.Line ?? "",
        MenuModels.Speaking => _rest.Speaker is not null,
        MenuModels.SpeakerName => Who(_rest.Speaker)?.Name ?? "",
        MenuModels.SpeakerPortrait => Who(_rest.Speaker)?.Portrait,
        MenuModels.Aiming => _rest.Aiming.ToString(),
        MenuModels.Targets => _rest.Targets,
        MenuModels.TargetName => Who(_rest.Target)?.Name ?? "",
        MenuModels.TargetPortrait => Who(_rest.Target)?.Portrait,
        MenuModels.TargetHealth => _rest.TargetHealth,
        MenuModels.NextName => Who(_rest.Next)?.Name ?? "",
        MenuModels.NextPortrait => Who(_rest.Next)?.Portrait,
        MenuModels.Radar => _rest.Radar,
        MenuModels.RadarAiming => _rest.RadarAiming,
        _ => throw new ArgumentException($"The battle screen has nothing called {name}.", nameof(name)),
    };

    public int Rows(string list) => list switch
    {
        MenuModels.Party => _rest.Party,
        MenuModels.Enemies => _rest.Enemies,
        MenuModels.Bodies => _rest.Bodies,
        _ => throw new ArgumentException($"The battle screen has no list called {list}.", nameof(list)),
    };

    public int Cursor(string list) => -1;

    public object? Value(string list, int row, string name)
    {
        if (list == MenuModels.Bodies)
        {
            return name switch
            {
                MenuModels.BodyKey => _bodies[row].Slot,
                MenuModels.BodySide => _bodies[row].Side.ToString(),
                MenuModels.BodyAimedAt => _bodies[row].AimedAt.ToString(),
                _ => Moving(list, row, name),
            };
        }
        ref readonly var p = ref (list == MenuModels.Party ? _party : _enemies)[row];
        return name switch
        {
            MenuModels.FighterKey => p.Key,
            MenuModels.MemberThere => p.There,
            MenuModels.MemberName => Who(p.Entity)?.Name ?? "",
            MenuModels.MemberPortrait => Who(p.Entity)?.Portrait,
            MenuModels.MemberNumber => p.Number,
            MenuModels.FighterReserve => p.Reserve,
            MenuModels.FighterGuest => p.Guest,
            MenuModels.FighterHostile => p.Hostile,
            MenuModels.FighterFighting => p.Fighting,
            MenuModels.FighterTurn => p.Turn,
            MenuModels.MemberHealth => Share(p.Health),
            MenuModels.MemberHealthNow or MenuModels.HiddenHealthNow => p.Health.Now,
            MenuModels.MemberHealthMost or MenuModels.HiddenHealthMost => p.Health.Most,
            MenuModels.HealthKnown => p.Known,
            MenuModels.FighterEffects or MenuModels.HiddenEffects => string.Join(", ", p.Effects.Select(NameOf).Where(n => n is not null)),
            MenuModels.FighterDown => p.Down,
            MenuModels.FighterFled => p.Fled,
            MenuModels.FighterFleeing => p.Fleeing,
            MenuModels.FighterMark => p.Mark.ToString(),
            _ => Moving(list, row, name),
        };
    }

    private string? NameOf(RecordId source) => _plugins?.TryGet<SpellRecord>(source)?.Name ?? _plugins?.TryGet<ItemRecord>(source)?.Name;

    public float Moving(string list, int row, string name) => (list, name) switch
    {
        (MenuModels.Bodies, MenuModels.BodyBearing) => _where[row].Bearing,
        (MenuModels.Bodies, MenuModels.BodyDistance) => _where[row].Distance,
        (MenuModels.Party, MenuModels.FighterDownFor) => _partyDown[row],
        (MenuModels.Enemies, MenuModels.FighterDownFor) => _enemiesDown[row],
        _ => throw new ArgumentException($"The battle screen has no {name} in {list}.", nameof(name)),
    };
}
