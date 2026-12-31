using System.Numerics;
using HBHT.Core.Flags;
using HBHT.Plugins.Records;

namespace HBHT.Core.Ui;

/// <summary>
/// The rules of trek's HUD (<c>draw_hud_elements</c>, <c>0x80020bd4</c> in 1.0): whether the party's portraits are up, which grow and shrink the minimap with them, whether the sundial shows the sun
/// and the moon, and the minimap's piece. B raises or lowers the portraits, and moving lowers them; standing still doesn't raise them. Where any of it is and what it looks like is a view's.
/// </summary>
public sealed class TrekHud(GameState game)
{
    private readonly FrameGate _frame = new(Cadence.FrameTicks);

    public Minimap Minimap { get; } = new(game.Minimaps);

    /// <summary>Whether the party's portraits are up, and the minimap is whole (<c>show_portaits</c>, <c>toggle_show_minimap</c>). They're down until trek starts.</summary>
    public bool Raised { get; private set; }

    /// <summary>
    /// Whether the sundial shows the moon and the sun (<c>Sundial::ToggleSun</c>, <c>ToggleMoon</c>): under an outdoor
    /// sky, not a cave's. The original decides only on crossing from one to the other (<c>TeleportPlayer</c>,
    /// <c>0x8000bfd0</c> in 1.0), and trek starting shows them wherever it is (<c>Sundial::Init</c>), so they showed in a
    /// cave after loading there until the player left and came back. The port decides by the sky when trek starts too,
    /// which the user chose. The Detect Moon and Sun Phase spells also show them, which aren't ported.
    /// </summary>
    public bool SunAndMoon { get; private set; } = true;

    /// <summary>Whether the player is in a chunk under an outdoor sky, which the compass needs.</summary>
    public bool Outdoors { get; private set; }

    private bool? _outdoors;

    /// <summary>How many ticks it has been up or gone for, which what moves in it goes by. It stands still under a backdrop's page.</summary>
    public int Ticks { get; private set; }

    /// <summary>A tick while it's gone, as a conversation is up.</summary>
    public void Wait() => Ticks++;

    /// <summary>Raises or lowers the portraits, and grows or shrinks the minimap with them.</summary>
    public void Raise(bool up) => Raised = up;

    /// <summary>
    /// Trek starts, or starts again after a cut-scene, a battle, a backdrop or the help menu (<c>InitGameTrek</c>,
    /// <c>0x80020f40</c> in 1.0, which sets the portraits' flag and calls <c>toggle_show_minimap</c> with 1): the portraits
    /// come up, the minimap grows, and the sun and moon show if the player's under an outdoor sky. Nothing else raises
    /// them but B: standing still doesn't.
    /// </summary>
    public void Start()
    {
        SunAndMoon = _outdoors ?? true;
        Raise(true);
    }

    /// <summary>B in trek, with no fade, popup or conversation up (<c>Actor::Move</c>): raises or lowers them.</summary>
    public void PressB() => Raise(!Raised);

    /// <summary>The player has come into a chunk under an outdoor sky or a cave's, which may hide or show the sun and moon.</summary>
    public void Arrive(bool outdoors)
    {
        if (_outdoors is { } was && was != outdoors)
            SunAndMoon = outdoors;
        _outdoors = outdoors;
    }

    /// <summary>
    /// A tick with the HUD up, the player in a map set and in <paramref name="chunk"/>, at <paramref name="at"/> in its coordinates. Once a
    /// frame, the minimap chooses its piece.
    /// </summary>
    public void Tick(MapSetRecord set, ChunkRecord? chunk, Vector3 at, FlagNetwork flags)
    {
        Ticks++;
        Outdoors = chunk is not null && _outdoors == true;
        Minimap.Enter(set);
        if (_frame.Tick() && chunk is not null)
            Minimap.Choose(chunk.Row, chunk.Column, at, flags);
    }
}
