using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>What everything that moves in a menu is worked out by at a tick.</summary>
/// <param name="Tick">The ticks that the menu has been up for.</param>
/// <param name="OnLines">Whether it's drawn at the menus' lines, so that pictures go on quarters of a unit, and lists and pages on whole ones.</param>
/// <param name="Scenes">What poses its 3D scenes, or null for nothing.</param>
internal readonly record struct MenuStep(MenuMoving Moving, int Tick, bool OnLines, IMenuScenes? Scenes);

/// <summary>How much of each of a menu's lists had been made at some point of laying it out.</summary>
internal readonly record struct MenuMark(int Pieces, int Groups, int Scenes, int Screens);

/// <summary>
/// What a layout draws and all that moves it, each after what it's in: the menu's own (<see cref="MenuLayout.Laid"/>), or what an element that changes keeps of what it showed (<see cref="MenuChanger"/>),
/// which goes on by the same steps.
/// </summary>
internal class MenuMade
{
    /// <summary>What it draws, in order.</summary>
    public List<MenuPiece> Pieces { get; } = [];

    /// <summary>What isn't simply drawn where it's laid out.</summary>
    public List<MenuMover> Movers { get; } = [];

    /// <summary>What cuts off what's in it. Empty where nothing moves.</summary>
    public List<MenuClip> Clips { get; } = [];

    /// <summary>What keeps what it showed as it changes.</summary>
    public List<MenuChanger> Changers { get; } = [];

    /// <summary>What fades as one picture.</summary>
    public List<MenuGroup> Groups { get; } = [];

    /// <summary>The pieces with a 3D scene.</summary>
    public List<MenuPiece> Scenes { get; } = [];

    /// <summary>The game's own screens.</summary>
    public List<MenuShownScreen> Screens { get; } = [];

    /// <summary>For what's kept, what it's cut by from outside, and what it was in, whose scenes its edges may go by.</summary>
    public MenuClip? Cut { get; set; }
    public MenuMade? In { get; set; }

    public virtual void Clear()
    {
        Pieces.Clear();
        Movers.Clear();
        Clips.Clear();
        Changers.Clear();
        Groups.Clear();
        Scenes.Clear();
        Screens.Clear();
    }

    public MenuMark Mark() => new(Pieces.Count, Groups.Count, Scenes.Count, Screens.Count);

    /// <summary>Works out where all of it is at a tick. Whether any of it is on its way, and so is to be looked at again at the next.</summary>
    /// <param name="isOther">Set where something is otherwise that its pieces' places don't say (<see cref="MenuDrawn"/>): a scene, a screen's veil, how solid a group is.</param>
    public bool Step(in MenuStep by, ref bool isOther)
    {
        var isMoving = false;
        for (var i = 0; i < Changers.Count; i++)
            isMoving |= Changers[i].Step(by.Tick, by.OnLines);
        for (var i = 0; i < Movers.Count; i++)
            isMoving |= Movers[i].Step(by.Moving, by.Tick, by.OnLines);
        for (var i = 0; i < Scenes.Count; i++)
            isOther |= Scenes[i].Scene!.Step(by.Moving, by.Tick, MenuDrawn.Moved(Scenes[i].Inside, Scenes[i].Mover, Scenes[i].MovesItself, by.OnLines));
        for (var i = 0; i < Screens.Count; i++)
            isOther |= Screens[i].Step(by.Moving);
        // Once the scenes are posed, as an edge may go by one.
        Cut?.Step(by, this);
        for (var i = 0; i < Clips.Count; i++)
            Clips[i].Step(by, this);
        for (var i = 0; i < Groups.Count; i++)
            isOther |= Groups[i].Step();
        for (var i = 0; i < Changers.Count; i++)
            isMoving |= Changers[i].StepLeaving(by, this, ref isOther);
        return isMoving;
    }

    /// <summary>Gives each scene a copy of its model that none that's going has, where an element shows it on both.</summary>
    public void CopyScenes()
    {
        if (Scenes.Count == 0 || Changers.Count == 0)
            return;
        List<MenuShownScene> going = [.. Going(this)];
        foreach (var scene in Scenes.Select(p => p.Scene!))
        {
            while (going.Exists(g => g.Element == scene.Element && g.Copy == scene.Copy))
                scene.Copy++;
        }

        static IEnumerable<MenuShownScene> Going(MenuMade its) =>
            its.Changers.SelectMany(c => c.Leaving).SelectMany(p => p.Its.Scenes.Select(s => s.Scene!).Concat(Going(p.Its)));
    }

    /// <summary>Where a part of an element's scene is drawn, or null where nothing's to be had of it.</summary>
    public System.Numerics.Vector2? PlaceOf(IMenuScenes? scenes, string element, string part)
    {
        for (var i = 0; i < Scenes.Count && scenes is not null; i++)
        {
            if (Scenes[i].Element == element)
                return scenes.PlaceOf(Scenes[i].Scene!, part);
        }
        return In?.PlaceOf(scenes, element, part);
    }
}
