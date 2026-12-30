using HBHT.Core.Playtest;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

// What's done to what's on the map from the menu at the mouse: copies, cutting and pasting, taking out, and playing from there.
public partial class MapSetView
{
    private static MapCopy? _copied;
    // What's cut stays where it is until it's put down, and is moved then, so that what names it goes on naming it.
    private static (IReadOnlyList<RecordId> Ids, ModSession In)? _cut;

    /// <summary>What can be done at a point: to what's there, which is picked, or else to the ground.</summary>
    private void ShowMenu(Vector2 point)
    {
        if (_chooses)
            return;
        var seen = At(point);
        // Ground is often a scene object too, so one that isn't picked is as good as the ground it may be, and can be picked from here.
        var on = seen is { Object: SceneObject } && !_picks.Contains(seen.Id) ? null : seen;
        if (on is not null && !_picks.Contains(on.Id))
            Pick(on.Id);
        var (menu, hasMod) = (new PopupMenu(), Session?.Mod is not null);
        menu.AddSeparator(on is not null ? MapEdits.NameOf(_catalog!, _picks) : hasMod ? "Put here" : "No mod is open to change");
        if (on is not null)
        {
            if (_picks.Any(IsLocked))
                Do(Item.Take, "Move it in this mod\tM");
            if (WhyStill() is null)
                Do(Item.SetDown, "Set down on the ground\tF");
            if (hasMod && _picks.Any(p => !MapEdits.IsOwn(Mod, p) && MapEdits.IsMoved(Session!, p)))
                Do(Item.PutBack, "Put back where it was");
            if (on.Object is WanderNodeObject or PartyObject { Home: not null })
                Do(Item.GoOn, "Where they go next…");
            Do(Item.Another, "Make another\tCtrl+D");
            Do(Item.Copy, "Copy\tCtrl+C");
            if (WhyStill() is null)
            {
                Do(Item.Cut, "Cut\tCtrl+X");
                Do(Item.TakeOut, "Take out\tDel");
            }
            Do(Item.Frame, "Look at it\tC");
            menu.AddSeparator();
        }
        if (_copied is { } copied)
            Do(Item.Paste, $"Paste {copied.Name} here\tCtrl+V");
        if (on is not null)
        {
            var adding = new PopupMenu();
            FillAdding(adding);
            adding.IdPressed += Chosen;
            menu.AddSubmenuNodeItem("Put here", adding);
        }
        else if (hasMod)
        {
            FillAdding(menu);
        }
        if (on is null && seen is not null)
        {
            menu.AddSeparator();
            menu.AddItem($"Pick {MapEdits.NameOf(_catalog!, seen.Id)}", (int)Item.Pick);
        }
        menu.AddSeparator();
        menu.AddItem("Play here\tP", (int)Item.Play);
        if (hasMod)
        {
            menu.AddItem("Have a new game start here", (int)Item.Start);
            if (MapEdits.StartIsMoved(Session!))
                menu.AddItem("Put back where a new game starts", (int)Item.StartBack);
        }
        menu.IdPressed += Chosen;
        Show(menu);

        void Do(Item item, string text)
        {
            menu.AddItem(text, (int)item);
            menu.SetItemDisabled(menu.ItemCount - 1, !hasMod && item is not (Item.Copy or Item.Frame));
        }

        // Once the menu has gone, as what it leads to may open a list.
        void Chosen(long id) => Callable.From(() => DoAt((Item)id, point)).CallDeferred();
    }

    private void DoAt(Item item, Vector2 point)
    {
        _container.GrabFocus();
        switch (item)
        {
            case Item.Pick when At(point) is { } marked:
                Pick(marked.Id);
                break;
            case Item.Take:
                Take();
                break;
            case Item.SetDown:
                Nudge(d => d.Drop());
                FinishNudging();
                break;
            case Item.PutBack:
                PutBack();
                break;
            case Item.GoOn:
                PutNext();
                break;
            case Item.Another:
                MakeAnother();
                break;
            case Item.Copy or Item.Cut:
                CopyPicked(cuts: item == Item.Cut);
                break;
            case Item.Paste:
                Paste(point);
                break;
            case Item.Play:
                PlayAt(point);
                break;
            case Item.Start:
                StartAt(point);
                break;
            case Item.StartBack:
                PutStartBack();
                break;
            case Item.TakeOut:
                TakeOut();
                break;
            case Item.Frame when _selected is { } selected:
                RememberView();
                Frame(selected);
                break;
            case < Item.Another:
                if (!NeedsMod() && SpotAt(point) is { } spot)
                    Add(item, spot);
                break;
        }
    }

    /// <summary>A spot on the ground is to be played from.</summary>
    public event Action<PlaytestSpot>? PlayPressed;

    /// <summary>Plays the game from the ground seen at a point, with the player facing the way the map is looked at.</summary>
    private void PlayAt(Vector2 point)
    {
        if (SpotAt(point) is not { } spot)
            return;
        var ahead = -_camera.GlobalBasis.Z;
        PlayPressed?.Invoke(new PlaytestSpot(_set!, spot.At, HasHeight: true, new System.Numerics.Vector2(ahead.X, ahead.Z)));
    }

    private void PutBack() => Try(() => Said?.Invoke($"{MapEdits.PutBack(Session!, MapEdits.With(_catalog!.Plugins, _picks.Where(p => !MapEdits.IsOwn(Mod, p)))).What}."));

    /// <summary>What's picked, the one the panel is about first.</summary>
    private RecordId[] Picks => _selected is { } selected ? [selected.Id, .. _picks.Where(p => p != selected.Id)] : [];

    /// <summary>Puts a copy of what's picked beside it, on the ground, and picks that.</summary>
    private void MakeAnother()
    {
        FinishNudging();
        if (NeedsMod() || _selected is not { } selected)
            return;
        Try(() =>
        {
            var copy = MapEdits.Copy(Session!, Picks);
            var (stood, aside) = (copy.Objects[0].At, (_camera.GlobalBasis.X with { Y = 0 }).Normalized().ToNumerics() * 2);
            var itself = MapEdits.With(_catalog!.Plugins, Picks).ToHashSet();
            var floor = Ground.FloorUnder(stood, itself) ?? stood.Y;
            var to = new System.Numerics.Vector3(stood.X + aside.X, 0, stood.Z + aside.Z);
            to.Y = Ground.Follow(stood with { Y = floor }, to.X, to.Z, itself).Height + (selected.Object is PartyObject ? 0 : stood.Y - floor);
            PickCopies(copy, MapEdits.Paste(Session!, copy, _set!, to, "Make another"));
        });
    }

    private void PickCopies(MapCopy copy, IReadOnlyList<RecordId> made)
    {
        // Of each, the thing itself: what only goes along with another is picked with it.
        var along = made.SelectMany(m => MapEdits.With(Session!.Plugins, m).Skip(1)).ToHashSet();
        var things = made.Where(m => m == made[0] || !along.Contains(m)).ToList();
        _picks.Clear();
        _picks.AddRange(things.Skip(1));
        _picks.Add(things[0]);
        Select();
        Picked?.Invoke(things[0]);
        Said?.Invoke($"{Session!.Mod!.Undoable}: done. Drag it to move it.");
    }

    private void CopyPicked(bool cuts)
    {
        FinishNudging();
        if (Session is not { } session || _selected is null)
            return;
        if (cuts && WhyStill() is { } why)
        {
            Said?.Invoke(why);
            return;
        }
        var ids = Picks;
        Try(() =>
        {
            _copied = MapEdits.Copy(session, ids);
            _cut = cuts ? (ids, session) : null;
            Said?.Invoke(cuts ? $"{MapEdits.Capital(MapEdits.NameOf(session.Catalog, ids))} goes where you paste it (Ctrl+V), here or in another map, and what names it follows."
                : $"Copied {_copied.Name}. Ctrl+V puts it where the mouse is.");
        });
    }

    /// <summary>Puts what was copied, or cut, at a point of the view.</summary>
    private void Paste(Vector2 point)
    {
        FinishNudging();
        if (_copied is not { } copy || NeedsMod() || SpotAt(point) is not { } spot)
            return;
        var session = Session!;
        if (_cut is not { } cut || cut.In != session || cut.Ids.Any(i => ChunkRecord.Find(session.Plugins, i) is null))
        {
            Try(() => PickCopies(copy, MapEdits.Paste(session, copy, _set!, spot.At)));
            return;
        }
        Try(() =>
        {
            // Where each is now, about the first of them.
            var places = MapEdits.With(session.Plugins, cut.Ids).ToDictionary(i => i, i => MapEdits.Copy(session, [i]).Objects[0].At);
            var moved = MapEdits.Move(session, places.ToDictionary(p => p.Key, p => new MapPlace(spot.At + p.Value - places[cut.Ids[0]], 0, _set)));
            _cut = null;
            foreach (var (was, now) in moved.Now)
                (_counterparts[was], _counterparts[now]) = (now, was);
            Pick(moved.Now.GetValueOrDefault(cut.Ids[0], cut.Ids[0]));
            Said?.Invoke($"{moved.Change.What}.{(moved.Lost is { } lost ? $" {lost}" : "")}");
        });
    }

    /// <summary>Takes what's picked out, with what went with it, and says what still names it.</summary>
    private void TakeOut()
    {
        FinishNudging();
        if (WhyStill() is { } why)
        {
            Said?.Invoke(why);
            return;
        }
        var ids = Picks;
        Try(() =>
        {
            var still = MapEdits.Remove(Session!, ids).Select(n => RecordNames.Of(Session!.Catalog, n)).ToList();
            Pick(null);
            Said?.Invoke($"{Session!.Mod!.Undoable}: done.{(still.Count == 0 ? "" : $" {string.Join(", ", still.Take(3))}{(still.Count > 3 ? $" and {still.Count - 3} more" : "")} still name{(still.Count == 1 ? "s" : "")} it, which is a problem now.")} Ctrl+Z brings it back.");
        });
    }
}
