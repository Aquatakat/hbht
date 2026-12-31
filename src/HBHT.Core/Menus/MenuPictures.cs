using HBHT.Plugins;

namespace HBHT.Core.Menus;

/// <summary>
/// Which of the engine's own pictures a menu has in hand, such as the saves', each a file of the player's (<see cref="IMenuModel.FileOf"/>). A list may have hundreds, so one is only read once it's in sight, one at each time
/// the menu's drawn, and those that have been out of sight the longest are let go of.
/// </summary>
public sealed class MenuPictures
{
    /// <summary>How many that are out of sight are kept, for a list that's gone back through.</summary>
    public const int Kept = 16;

    // Those in hand, the one that has been out of sight the longest first.
    private readonly List<RecordId> _had = [];
    private readonly HashSet<RecordId> _seen = [];
    private readonly List<RecordId> _left = [];

    /// <summary>Whether there's one in sight still to be read, so that the menu's to be drawn again.</summary>
    public bool IsWaiting { get; private set; }

    /// <summary>Those let go of as the menu was last looked at.</summary>
    public IReadOnlyList<RecordId> Left => _left;

    public bool Has(RecordId image) => _had.Contains(image);

    /// <summary>Looks at what's in sight of a menu as it's about to be drawn, and takes in hand the first of those that it hasn't.</summary>
    public void Look(MenuRun menu)
    {
        _left.Clear();
        _seen.Clear();
        IsWaiting = false;
        var hasRead = false;
        for (var i = 0; i < menu.Pieces.Count; i++)
        {
            if (menu.Pieces[i].Image is not { Namespace: RecordId.EngineNamespace } image || !menu.IsInSight(i) || !_seen.Add(image))
                continue;
            if (!_had.Remove(image))
            {
                if (hasRead)
                {
                    IsWaiting = _seen.Remove(image);
                    continue;
                }
                hasRead = true;
            }
            _had.Add(image);
        }
        if (_had.Count - _seen.Count - Kept is > 0 and var over)
        {
            _left.AddRange(_had.Take(over));
            _had.RemoveRange(0, over);
        }
    }
}
