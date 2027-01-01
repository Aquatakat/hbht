using System.Diagnostics.CodeAnalysis;
using HBHT.Core.Controls;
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
    private readonly bool _keepsPlaces;
    private MenuPlan? _plan;
    // The model with what's the menu's own over it, or as it is.
    private readonly IMenuModel _told;
    private readonly OwnModel? _own;
    private readonly MenuNamed _named;
    private int _namedSeen;
    // What's shown, and the last, which the next is laid out in.
    private MenuLayout.Laid _laid, _spare;
    private IReadOnlyList<MenuMinimap> _maps = [];
    private MenuDrawn[] _drawn = [];
    private MenuScrollers _scrollers = new();
    // Whether the wheel has turned one of its lists since it was laid out, or one that's scrolled freely has other rows in sight.
    private bool _isTurned;
    // Whether it's of another style or record since then, so that what's there isn't only now coming to be.
    private bool _isRemade;
    // Whether any of it goes by a moving value or is on its way somewhere, and so has to be looked at again at every tick.
    private bool _moves, _isGliding;
    // The ticks that it has been up for, which what glides goes by: what's gone stands still, and goes on once it's back.
    private int _clock;
    // How solid it is, from 0 to 1, as a sum of its steps.
    private double _solid;
    private int _ticks, _version = -1, _prompted;
    private (int Width, int Height)? _screen;
    private (int Width, int Height) _laidFor;

    /// <param name="menu">The menu, or null for the one used for the model's kind.</param>
    /// <param name="style">The style that's picked, or null for the first there is.</param>
    /// <param name="keepsPlaces">Whether <see cref="Places"/> is wanted, as the editor does.</param>
    /// <param name="prompts">Which buttons its texts show, or null for the keyboard's by default.</param>
    public MenuRun(PluginSet plugins, IMenuModel model, MenuRecord? menu = null, MenuStyleRecord? style = null, bool keepsPlaces = false, ButtonPrompts? prompts = null)
    {
        Prompts = prompts ?? new ButtonPrompts();
        _keepsPlaces = keepsPlaces;
        _imageSize = image => image.Namespace == RecordId.EngineNamespace ? IMenuModel.PictureSize : plugins.ImageSize(image);
        (_plugins, Model, _ticks) = (plugins, (model as OwnModel)?.Inner ?? model, model.Ticks);
        Picked = style ?? MenuStyles.For(plugins).Offered[0];
        menu ??= MenuPlan.Used(plugins, model.Kind);
        _named = (model as OwnModel)?.Named ?? new MenuNamed(plugins, Model, Prompts.Ties);
        _told = OwnModel.Over(plugins, model, menu, Prompts.Ties, _named);
        // One that's handed over by another menu is that one's to step.
        _own = ReferenceEquals(_told, model) ? null : _told as OwnModel;
        if (menu is { } used)
            _plan = MenuPlan.Of(plugins, used, Picked, model.Declared);
        _tracks = model.Tracks ?? new MenuTracks(plugins, _plan?.Menu);
        _moving = new MenuMoving(_told, _tracks);
        Ready();
        // As solid as it would be by now, had this been here since it came up or went.
        if (model.Version > 0 && Menu is not null)
        {
            _solid = model.Shown ? 0 : 1;
            _isUp = !model.Shown;
            StepTracks(model.Shown);
            for (var i = Math.Min(model.Ticks - model.ShownFrom, FadeTicks(model.Shown) + 1 + MenuTransition.Longest); i > 0; i--)
            {
                StepTracks(model.Shown);
                Fade(model.Shown);
            }
            FadeAtOnce();
            // And a minimap's pieces as bright as they'd be, which takes them a second.
            _late = model.Shown ? Math.Clamp(model.Ticks - model.ShownFrom, 0, Cadence.TicksPerSecond) : 0;
        }
    }

    /// <summary>Has what's shown start with nothing before it, as another style's elements aren't these.</summary>
    [MemberNotNull(nameof(_laid), nameof(_spare))]
    private void Ready()
    {
        _maps = _plan is null || !_plan.Model.HasMap ? []
            : [.. _plan.Maps.Select(p => (p.Name, Scale: Scale * (p.Element.Scale is { } times ? Math.Clamp(MenuBinding.Finite(times), 0, MenuRecord.Furthest) : 1)))
                .Select(p => _maps.FirstOrDefault(m => m.Name == p.Name && m.Scale == p.Scale) ?? new MenuMinimap(p.Name, p.Scale, _imageSize))];
        (_laid, _spare, _scrollers) = (Empty(), Empty(), new());

        MenuLayout.Laid Empty() => new(_maps, _keepsPlaces ? [] : null) { Named = _named };
    }

    public IMenuModel Model { get; }

    /// <summary>That with what the menu's own Lua has set over it, as its elements see it.</summary>
    public IMenuModel Told => _told;

    /// <summary>Which buttons its texts show.</summary>
    public ButtonPrompts Prompts { get; }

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

    /// <summary>Has it be as another style has it, from its next <see cref="Update"/>. It goes on fading and pulsing from where it was.</summary>
    public void Restyle(MenuStyleRecord picked)
    {
        if (ReferenceEquals(picked, Picked))
            return;
        Picked = picked;
        if (_plan is null)
            return;
        (_plan, _version, _isRemade) = (MenuPlan.Of(_plugins, _plan.Menu, picked, Model.Declared), -1, true);
        Ready();
    }

    /// <summary>Has it be another record of the same kind from its next <see cref="Update"/>, as one that's being changed by hand is at every step. It goes on fading and pulsing from where it was, and nothing glides there.</summary>
    /// <param name="scrolled">Where its lists are to be, or null for where they are.</param>
    public void Reshape(MenuRecord menu, IReadOnlyList<MenuScrolled>? scrolled = null)
    {
        if (_plan is null || menu.Kind != _plan.Menu.Kind)
            return;
        scrolled ??= ScrolledTo();
        (_plan, _version, _isRemade) = (MenuPlan.Of(_plugins, menu, Picked, Model.Declared), -1, true);
        Ready();
        _scrollers = new(scrolled);
    }

    /// <summary>Where its lists that scroll are, or are on their way to.</summary>
    /// <param name="row">The row that's to stay where it is in a list that has it in sight, as one that's being changed does, or −1 for the first there is.</param>
    public IReadOnlyList<MenuScrolled> ScrolledTo(int row = -1) => _scrollers.At(row);

    /// <summary>Has one that hasn't been shown yet have its lists where another run of the menu had them.</summary>
    public void ScrollTo(IReadOnlyList<MenuScrolled> there) => _scrollers = new(there);

    /// <summary>What says whether its lists have more rows than are in sight.</summary>
    internal MenuScrollers Scrollers => _scrollers;

    /// <summary>What it knows by a record's ID.</summary>
    internal MenuNamed Named => _named;

    /// <summary>How solid the whole of it is, from 0 to 1.</summary>
    public float Opacity => (float)_solid;

    /// <summary>Whether it's fading in or out.</summary>
    public bool IsFading => Menu is not null && Model.Version > 0 && _solid != (Model.Shown ? 1 : 0);

    /// <summary>What it draws, in order, as of the last <see cref="Update"/>.</summary>
    public IReadOnlyList<MenuPiece> Pieces => _laid.Pieces;

    /// <summary>Where one of <see cref="Pieces"/> is drawn now, and how.</summary>
    public ref readonly MenuDrawn DrawnOf(int piece) => ref _drawn[piece];

    /// <summary>Whether any of a piece's picture is to be seen: it isn't clear, nor cut off by what it's in, nor off the screen.</summary>
    public bool IsInSight(int piece)
    {
        ref readonly var now = ref _drawn[piece];
        var seen = now.Image.Within(new(0, 0, _laidFor.Width, _laidFor.Height));
        if (now.ClipInside is { } clip)
            seen = seen.Within(clip);
        return Opacity * now.Opacity > 0 && seen is { Width: > 0, Height: > 0 };
    }

    /// <summary>The pieces of the minimap that one of <see cref="Pieces"/> draws, in order, cut to where that is. Empty for one that doesn't show it.</summary>
    public static IReadOnlyList<MenuMapPiece> MapOf(MenuPiece piece) => piece.Map?.Drawn ?? [];

    /// <summary>How many times it has been laid out, and how many times something it draws has come to be otherwise.</summary>
    public int Layouts { get; private set; }
    public int Changes { get; private set; }

    /// <summary>Where every element that's there is, those that draw nothing among them, each after what it's in. Empty unless it was asked to keep them.</summary>
    public IReadOnlyList<MenuPlace> Places => _laid.Places is not { } places ? [] : _laid.Movers.Count == 0 ? places : [.. places.Select(NowOf)];

    /// <summary>Where every element was laid out, whatever has moved it since.</summary>
    internal IReadOnlyList<MenuPlace> LaidPlaces => _laid.Places ?? [];

    private static MenuPlace NowOf(MenuPlace place)
    {
        if (place.Mover is not { } mover)
            return place;
        var now = MenuDrawn.Moved(place.Box, mover, place.MovesItself, onQuarters: true);
        return place with { Box = new((int)MathF.Round(now.Left), (int)MathF.Round(now.Top), (int)MathF.Round(now.Right), (int)MathF.Round(now.Bottom)), IsSeen = place.IsSeen && mover.Shown > 0 };
    }

    /// <summary>Where each row of its lists can be pointed at, as they're laid out.</summary>
    public IReadOnlyList<MenuRowPlace> Rows => _laid.Rows;

    /// <summary>Whether a row of a list's is anywhere in what it draws, in sight or only scrolled out of it.</summary>
    public bool Has(string list, int row)
    {
        for (var i = 0; i < _laid.Rows.Count; i++)
        {
            if (_laid.Rows[i] is var its && its.Row == row && its.List == list && !its.HasNone)
                return true;
        }
        for (var i = 0; i < _laid.Windows.Count; i++)
        {
            if (_laid.Windows[i].Scroller is var scroller && scroller.List == list && row < scroller.Count && scroller.HeightOf(row) > 0)
                return true;
        }
        return false;
    }

    /// <summary>Has it laid out for a screen of a size, in its units. Until it's told, that's a 4:3 one of its height.</summary>
    public void Resize(int width, int height) => _screen = (width, height);

    /// <summary>
    /// Brings it up to its model's tick: fades it, lays it out again if anything it shows, the screen or the style has changed, and moves what moves. Whether it's to be drawn again.
    /// </summary>
    public bool Update()
    {
        if (_plan is null)
            return false;
        var (was, before, clock, frames) = (_solid, _ticks, _clock, 0);
        // It may have come up or gone since the last time, some ticks in.
        for (; _ticks < Model.Ticks; _ticks++)
        {
            var isShown = _ticks >= Model.ShownFrom ? Model.Shown : !Model.Shown;
            StepTracks(isShown);
            Fade(isShown);
            _own?.Bring(isShown && Model.Version > 0);
            if (Model.Ticks - _ticks <= MostLuaTicks)
                _own?.Tick();
            if (isShown && ++_clock % Cadence.FrameTicks == 0)
                frames++;
        }
        // It may have come up or gone with no tick since.
        if (Model.Version > 0 && Model.Tracks is null && _isUp != Model.Shown)
            Turn(Model.Shown);
        FadeAtOnce();
        // By when it came up, so that one made late is where it would be. One that's gone stops where it was.
        if (Model.Shown && _tracks.HasRound)
            _tracks.GoRound(Model.Ticks - Model.ShownFrom);
        var hasScrolled = false;
        for (var i = 0; i < _laid.Windows.Count; i++)
        {
            if (_laid.Windows[i].Scroller is { IsFree: true } free)
            {
                hasScrolled |= free.Scroll(_told.Held(free.List), _clock - clock, out var isToBeLaid);
                _isTurned |= isToBeLaid;
            }
        }
        // Its Lua begins again as it comes up, and has read nothing.
        if (_own?.Bring(Model.Shown && Model.Version > 0) == true)
            _readAt = (-1, -1);
        ReadOnward(isTicked: _ticks > before);
        var screen = _screen ?? ((int)Math.Round(Height * 4 / 3.0), Height);
        var version = _told.Version;
        var prompted = _plan.HasButtons ? Prompts.Version : 0;
        var isLaid = _version != version || _laidFor != screen || _prompted != prompted || _isTurned || _named.Version != _namedSeen;
        if (isLaid && version > 0)
        {
            if (_version >= 0 && Model.StartedFrom != _startedFrom)
                _scrollers.Restart();
            // What changes set out as it did, which was since the last look, or a few ticks ago where that's long since.
            Lay(_plan, screen, isAfresh: _version < 0 || Model.StartedFrom != _startedFrom, isSeen: was > 0, Math.Max(clock, _clock - LongestFrame));
            (_version, _laidFor, _startedFrom, _prompted, _shownFrom, _isTurned) = (version, screen, Model.StartedFrom, prompted, Model.ShownFrom, false);
            _namedSeen = _named.Version;
            (frames, _late) = (frames + _late / Cadence.FrameTicks, 0);
        }
        var isOther = (isLaid || was <= 0 && _solid > 0 || _solid > 0 && _moves || hasScrolled || _clock != clock && (_isGliding || HasMovingMap)) && Move(isLaid, frames);
        if (isOther)
            Changes++;
        return (isLaid || isOther) && (_solid > 0 || was > 0) || _solid != was || _solid > 0 && Pulses(before, _ticks);
    }

    /// <summary>The most ticks a drawn frame is taken to have covered: a glide seen after more than that sets out no longer ago.</summary>
    private const int LongestFrame = 4;

    /// <summary>The most ticks that its Lua is stepped at one look, so that one that's seen again after a long while doesn't run it for all of that.</summary>
    private const int MostLuaTicks = 10;

    private int _startedFrom, _shownFrom, _late;

    // What there was to read when its Lua last had a tick, or a look in place of one.
    private (int Model, int Named) _readAt;

    /// <summary>
    /// Has its Lua read what's changed while the game stands still under another menu, as a tick would once it goes on: a job that's taken on a board is on the list beside it at once. It's called once for each change, so
    /// that nothing it moves by the tick goes on.
    /// </summary>
    private void ReadOnward(bool isTicked)
    {
        if (_own is null || !isTicked && !Model.IsStill)
            return;
        var now = (Model.Version, _named.Version);
        if (now == _readAt)
            return;
        _readAt = now;
        if (!isTicked)
            _own.Tick();
    }

    // Where its tracks are, and whether they were last sent somewhere by its coming up.
    private readonly MenuTracks _tracks;
    private readonly MenuMoving _moving;
    private bool _isUp;

    /// <summary>A tick of its tracks, where they're its own: from the tick it comes up or goes, which sends them somewhere.</summary>
    private void StepTracks(bool isShown)
    {
        if (Model.Tracks is not null)
            return;
        if (Model.Kind == MenuKind.Part)
            _tracks.Sweep((Model as MenuSample)?.Swept);
        else if (isShown == _isUp)
            _tracks.Step();
        else
            Turn(isShown);
    }

    private void Turn(bool isShown)
    {
        _isUp = isShown;
        if (Model.Kind == MenuKind.Part)
            _tracks.Sweep((Model as MenuSample)?.Swept);
        else
            _tracks.Begin(isClosing: !isShown, Model.Transitions(isClosing: !isShown));
    }

    /// <summary>What poses its 3D scenes, or null while nothing does, and what goes by a part of one is where it would be without.</summary>
    public IMenuScenes? Scenes { get; set; }

    private bool HasMovingMap
    {
        get
        {
            for (var i = 0; i < _maps.Count; i++)
            {
                if (_maps[i].IsMoving)
                    return true;
            }
            return false;
        }
    }

    /// <summary>Lays it out, and has what glides set out from where it was, unless it's afresh.</summary>
    /// <param name="isSeen">Whether it was there to be seen. What changed while it was gone is where it's to be at once, and what was on its way before goes on.</param>
    private void Lay(MenuPlan plan, (int Width, int Height) screen, bool isAfresh, bool isSeen, int from)
    {
        (_laid, _spare) = (_spare, _laid);
        // What changes does so for a new page too, and not where the menu has come up anew or is on another screen.
        var isComing = !_isRemade && (_version < 0 || Model.Shown && Model.ShownFrom != _shownFrom);
        var isAnew = _version < 0 || screen != _laidFor || Model.Shown && Model.ShownFrom != _shownFrom;
        _laid.Since = new(isAnew ? null : _spare, isSeen, from, isAnew || isAfresh, _scrollers);
        _scrollers.Next();
        for (var i = 0; i < 2; i++)
        {
            _scrollers.Begin();
            MenuLayout.Lay(_plugins, plan, _told, _imageSize, Prompts, screen.Width, screen.Height, _laid);
            if (!_scrollers.IsOtherwise)
                break;
        }
        _laid.Since = _laid.Since with { Before = null };
        Layouts++;
        _moves = false;
        foreach (var mover in _laid.Movers)
        {
            _moves |= mover.IsLive;
            if (mover.Part.Element.Glide <= 0)
                continue;
            var same = mover.IsNew ? null : _spare.Movers.Find(mover.IsOf);
            if (isComing && mover.Entry is not null)
                // As far on its way as it would be by now, had this been here since it came up.
                mover.SetOut(_clock - Math.Max(Model.Ticks - Model.ShownFrom, 0));
            else if (same is null)
            {
                if (isSeen && !isComing && !_isRemade)
                    mover.SetOut(from);
            }
            else if (!isAfresh)
                mover.SetOut(same, from, isPlaced: screen == _laidFor, isSeen);
        }
        _isRemade = false;
        _moves |= _laid.Pieces.Exists(p => p.Image is not null && p.Look?.Picture?.Pulse is not null);
        // An edge can go by a scene, and what's in a scene by the ticks.
        _moves |= _laid.HasSides || _laid.Scenes.Exists(p => p.Scene!.IsLive) || _laid.Screens.Exists(s => s.IsLive);
        if (Model.Map is not { } map)
            return;
        foreach (var shown in _maps)
        {
            var part = plan.Maps.First(p => p.Name == shown.Name);
            // One that isn't there keeps the room that it had.
            var room = _laid.Pieces.Find(p => p.Map == shown) is { } piece ? (piece.Inside.Right - piece.Inside.Left, piece.Inside.Bottom - piece.Inside.Top) : shown.Room;
            shown.Take(map, MenuLayout.IsWhole(plan, part, _told), room, isAfresh, isSeen, from);
        }
    }

    /// <summary>Works out where everything is drawn now. Whether any of it is otherwise than it was.</summary>
    /// <param name="frames">How many of the original's frames have gone by, which the minimap's colours step at.</param>
    private bool Move(bool isLaid, int frames)
    {
        // A menu drawn at the menus' lines is on quarters of those, and its minimap on whole ones, as 1.0's are. One at the window's own pixels goes where it goes.
        var onLines = _plan!.Menu.Resolution == MenuResolution.Lines;
        var isOther = isLaid;
        _isGliding = _laid.Step(new MenuStep(_moving, _clock, onLines, Scenes), ref isOther);
        for (; frames > 0; frames--)
        {
            for (var i = 0; i < _maps.Count; i++)
                _maps[i].StepFrame(_clock);
        }
        if (_drawn.Length < _laid.Pieces.Count)
            _drawn = new MenuDrawn[_laid.Pieces.Count];
        for (var i = 0; i < _laid.Pieces.Count; i++)
        {
            var piece = _laid.Pieces[i];
            var now = MenuDrawn.Of(piece, onLines, TintOf(piece));
            isOther |= now != _drawn[i];
            _drawn[i] = now;
            if (piece.Map is { } map)
                isOther |= map.Lay(now.Inside.Left, now.Inside.Top, _clock, onLines);
        }
        return isOther;
    }

    /// <summary>How many ticks it takes to come up or to go now, by whatever that goes by.</summary>
    private int FadeTicks(bool shown) => (shown ? Menu!.FadeIn : Menu!.FadeOut) is not { } ticks ? 0
        : Math.Clamp((ticks.Bind is null ? ticks.Given : (MenuLayout.ScopeOf(_plan!.Menu, _plan.Model, _told) with { Named = _named }).Whole(ticks)) ?? 0, 0, MenuRecord.Longest);

    /// <summary>A step of the fade: as much each tick, so that from nothing it's whole after just its ticks. Turned back on the way, it goes on from where it was.</summary>
    private void Fade(bool shown)
    {
        // It's there until its closing is done.
        if (_solid == (shown ? 1 : 0) || !shown && !_tracks.HasArrived)
            return;
        var ticks = FadeTicks(shown);
        var next = ticks > 0 ? _solid + (shown ? 1.0 : -1.0) / ticks : shown ? 1 : 0;
        // As near an end as a sum of steps comes to it is that end.
        _solid = next < 1e-9 ? 0 : next > 1 - 1e-9 ? 1 : next;
    }

    /// <summary>One that takes no time to come or go has done so, whether or not the game has stepped since.</summary>
    private void FadeAtOnce()
    {
        if (_solid != (Model.Shown ? 1 : 0) && (Model.Shown || _tracks.HasArrived) && FadeTicks(Model.Shown) == 0)
            _solid = Model.Shown ? 1 : 0;
    }

    /// <summary>Whether a text that's drawn has pulsed to another colour between two ticks.</summary>
    private bool Pulses(int from, int to)
    {
        if (from == to)
            return false;
        foreach (var piece in _laid.Pieces)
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
        var own = color;
        if (!piece.IsChosen || piece.Look?.Chosen is not { } chosen)
            return color;
        color = chosen.Color ?? color;
        return chosen.Pulse is { } pulse ? Pulsed(color, pulse.Color ?? own, pulse.Ticks, tick - Model.StartedFrom) : color;
    }

    /// <summary>What a piece's picture is multiplied by now, by its look. On the cursor's row its pulse starts over with the text's, and elsewhere it goes by the ticks alone.</summary>
    private Rgba TintOf(MenuPiece piece)
    {
        var tint = piece.Look?.Picture?.Tint ?? MenuDrawn.White;
        return piece.Look?.Picture?.Pulse is { } pulse ? Pulsed(tint, pulse, piece.IsChosen ? _ticks - Model.StartedFrom : _ticks) : tint;
    }

    /// <summary>A colour so many ticks into its pulse: evenly to the pulse's and back.</summary>
    public static Rgba Pulsed(Rgba from, ColorPulse pulse, int ticks) => Pulsed(from, pulse.Color ?? from, pulse.Ticks, ticks);

    private static Rgba Pulsed(Rgba from, Rgba to, int length, int ticks)
    {
        var whole = Math.Max(length, 1);
        var into = Math.Max(ticks, 0) % whole;
        var share = 2f * Math.Min(into, whole - into) / whole;
        return new(Mix(from.R, to.R), Mix(from.G, to.G), Mix(from.B, to.B), Mix(from.A, to.A));

        byte Mix(byte a, byte b) => (byte)MathF.Round(a + (b - a) * share);
    }

    /// <summary>The row of a list's that's under a point of the screen, the last drawn first, or null.</summary>
    public MenuRowPlace? RowAt(float x, float y)
    {
        for (var i = _laid.Rows.Count - 1; i >= 0; i--)
        {
            if (_laid.Rows[i].IsAt(x, y))
                return _laid.Rows[i];
        }
        return null;
    }

    /// <summary>Every 3D scene that its elements may show, for a view to have read before they do.</summary>
    public IEnumerable<RecordId> ScenesUsed => _plan?.Scenes.Select(p => MenuShownScene.Drawn(p.Element.Scene!, _plugins)).OfType<RecordId>().Distinct() ?? [];

    /// <summary>Whether any of it asks for something as it's pressed.</summary>
    public bool HasPresses => _laid.Presses.Count > 0;

    /// <summary>Has the menu's own Lua take a press, where that's whose it is. Whether it was: any other is the game's to be asked for.</summary>
    public bool TakePress(MenuPress press) => TakePress(press.Command, press.Number);

    private bool TakePress(string command, int number)
    {
        if (_plan?.Model.Command(command) is not { IsLua: true } its)
            return false;
        _own?.Lua?.Press(its, number);
        return true;
    }

    /// <summary>Has its own Lua take a button, where that has a use for it, with the row that the cursor's on. Whether it did.</summary>
    public bool TakeButton(MenuOwnButton button)
    {
        if (Menu?.Lua?.Presses?.FirstOrDefault(p => p.Value?.Button == button) is not { Key: { } name, Value: { } its } || Menu.Commands?.Values.Any(c => c?.Button == button) == true)
            return false;
        return TakePress(name, its is { Takes: MenuCommandTakes.Row, List: { } list } ? _told.Cursor(list) : 0);
    }

    /// <summary>Tells its own Lua what the pointer is on, or null for off it.</summary>
    public void Point((float X, float Y)? at)
    {
        if (_own?.Lua is not { } lua)
            return;
        var (press, row) = at is var (x, y) ? (PressAt(x, y), RowAt(x, y)) : (null, null);
        lua.Point(press?.Command, row?.List ?? press?.List, row?.Row ?? press?.Row ?? -1);
    }

    /// <summary>What went wrong with its own Lua, or null.</summary>
    public string? LuaProblem => _own?.Lua?.Problem;

    /// <summary>What a press on a point of the screen asks for, of what's drawn last there, or null.</summary>
    public MenuPress? PressAt(float x, float y)
    {
        for (var i = _laid.Presses.Count - 1; i >= 0; i--)
        {
            if (_laid.Presses[i].At(x, y) is { } press)
                return press;
        }
        return null;
    }

    /// <summary>Has a list's view stay where it is while the cursor is on a row, as the pointer put it there, and the row is to stay under it.</summary>
    public void Hold(string list, int row) => _scrollers.Hold(list, row);

    /// <summary>Whether there's a list that scrolls under a point.</summary>
    public bool ScrollsAt(float x, float y) => WindowAt(x, y) is not null;

    /// <summary>Whether the list that scrolls under a point has rows out of sight, one way or the other, so that there's anywhere to turn it.</summary>
    public bool HasMoreAt(float x, float y) => WindowAt(x, y)?.Scroller is { IsAbove: true } or { IsBelow: true };

    /// <summary>
    /// Turns the wheel over a point, so many notches down, or up for less than 0. Whether there was a list there that had anywhere to go. The pointer is then on another of its rows, though it hasn't moved, and that's the
    /// cursor's as any row that's pointed at is.
    /// </summary>
    /// <param name="carried">The row that comes under the point, for the cursor to be put on as a pointer's is, or null where none does.</param>
    public bool Turn(float x, float y, int notches, out MenuCarried? carried)
    {
        carried = null;
        if (WindowAt(x, y)?.Scroller is not { } turned || !Turn(turned, notches, isPointedAt: true, out _))
            return false;
        if (turned.IsFree)
            return true;
        // Its rows may be others once there's more above it, as where one has something under it only while it's the first.
        Update();
        if (WindowAt(x, y) is not (var scroller, var mover))
            return true;
        // Where the list's rows are laid out from, as it's drawn, and so which of them it'll be once the view is there.
        foreach (var row in _laid.Rows)
        {
            if (row.Mover != mover)
                continue;
            if (scroller.RowAt(y - (row.Place.Top - scroller.TopOf(row.Row) + (mover.Above?.Dy ?? 0)) + scroller.Target) is { } on)
                carried = new MenuCarried(scroller.List, on);
            break;
        }
        return true;
    }

    /// <summary>Turns a list by its name, for where there's no pointer on it, as in a menu that's held up while the mouse turns the camera. The cursor stays on its row, unless the list carries it (<see cref="MenuScroll.CarriesCursor"/>).</summary>
    /// <param name="carried">Where the cursor is to be put then, as a pointer's row is, or null for where it is.</param>
    public bool Turn(string list, int notches, out MenuCarried? carried) => Turn(_laid.Windows.Select(w => w.Scroller).FirstOrDefault(s => s.List == list), notches, isPointedAt: false, out carried);

    /// <summary>
    /// Turns the list that the player's cursor moves in, of those that are up, for the wheel where the pointer is on none, or else one that's scrolled freely. The cursor stays, as with one that's turned by its name.
    /// </summary>
    public bool TurnUsed(int notches, out MenuCarried? carried)
    {
        MenuScroller? free = null;
        for (var i = _laid.Windows.Count - 1; i >= 0; i--)
        {
            var (scroller, _, mover) = _laid.Windows[i];
            if (mover.Opacity <= 0 || !scroller.IsAbove && !scroller.IsBelow)
                continue;
            if (scroller.IsFree)
                free ??= scroller;
            else if (Model.IsUsed(scroller.List) && Model.Cursor(scroller.List) >= 0)
                return Turn(scroller, notches, isPointedAt: false, out carried);
        }
        return Turn(free, notches, isPointedAt: false, out carried);
    }

    private bool Turn(MenuScroller? scroller, int notches, bool isPointedAt, out MenuCarried? carried)
    {
        carried = null;
        if (scroller?.Turn(notches, _clock, isPointedAt, out var row) != true)
            return false;
        if (row is { } to)
            carried = new MenuCarried(scroller.List, to);
        // One that's scrolled freely goes on by the tick.
        _isTurned |= !scroller.IsFree;
        return true;
    }

    private (MenuScroller Scroller, MenuMover Mover)? WindowAt(float x, float y)
    {
        for (var i = _laid.Windows.Count - 1; i >= 0; i--)
        {
            var (scroller, window, mover) = _laid.Windows[i];
            if (mover.Opacity > 0 && window.Now is var now && x >= now.Left && x < now.Right && y >= now.Top && y < now.Bottom)
                return (scroller, mover);
        }
        return null;
    }
}
