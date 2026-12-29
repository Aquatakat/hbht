using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>Something in the hand of the actor that's shown, with its fingers on it as the game has them (docs/formats/actors.md#grips).</summary>
public partial class ModelView
{
    private readonly OptionButton _holding = new() { Visible = false, TooltipText = "Put something in their hand, one thing for each way of holding there is, and look at the fingers on it" };
    private (RecordId Grip, ItemRecord? Item)? _held;
    private Node3D? _heldNode, _handNode;
    private IReadOnlyList<GripLayer> _fingers = [];

    // The fingers' nodes as they were before anything was held.
    private readonly Dictionary<Node3D, Quaternion> _unheld = [];

    /// <summary>What there is to hold: for each grip, the first of the installed items that's held so, or the hand alone for one that nothing is.</summary>
    private static IEnumerable<(RecordId Grip, ItemRecord? Item)> Things(PluginSet plugins)
    {
        var items = plugins.All<ItemRecord>(HBHT.Plugins.RecordTypes.Item).Where(i => i.Model is not null).OrderBy(i => i.Id.ToString(), StringComparer.Ordinal).ToList();
        foreach (var grip in Grips.All.Concat(plugins.All<GripRecord>(HBHT.Plugins.RecordTypes.Grip).Select(g => g.Id)))
            yield return (grip, items.FirstOrDefault(i => Grips.For(plugins, i.Model!.Value) == grip));
    }

    private void OfferToHold()
    {
        _holding.Clear();
        _holding.Visible = false;
        if (IsBare || _plugins is null || _actor is not { } actor || SceneJoints.For(_plugins, actor.Scene) is not { } joints || !SceneHands.Has(actor, joints, SceneHands.Right))
            return;
        _holding.AddItem("Holding nothing");
        foreach (var (grip, item) in Things(_plugins))
        {
            var name = Grips.LabelOf(_plugins, grip);
            _holding.AddItem($"{char.ToUpperInvariant(name[0])}{name[1..]}: {item?.Name ?? "an empty hand"}");
            _holding.SetItemMetadata(_holding.ItemCount - 1, grip.ToString());
        }
        _holding.Visible = true;
        // One that was held stays so after an edit.
        if (_held is { } held)
            Choose(held.Grip);
    }

    private void Choose(RecordId grip)
    {
        for (var i = 1; i < _holding.ItemCount; i++)
        {
            if (_holding.GetItemMetadata(i).AsString() == grip.ToString())
                _holding.Select(i);
        }
    }

    private void OnHoldingPicked(long at)
    {
        if (at > 0 && RecordId.TryParse(_holding.GetItemMetadata((int)at).AsString(), out var grip))
        {
            PutInHand(grip);
            return;
        }
        Put(null);
        LookAtHand();
    }

    /// <summary>Has them hold an item, or the first there is of a grip, and looks at the hand.</summary>
    public void PutInHand(RecordId itemOrGrip)
    {
        if (_plugins is null)
            return;
        Put(itemOrGrip.Type == HBHT.Plugins.RecordTypes.Grip ? Things(_plugins).FirstOrDefault(t => t.Grip == itemOrGrip) : With(_plugins.TryGet<ItemRecord>(itemOrGrip)));
        if (_held is { } held)
            Choose(held.Grip);
        LookAtHand();
    }

    /// <summary>Has them hold an item, or nothing.</summary>
    public void PutInHand(ItemRecord? item) => Put(With(item));

    private (RecordId, ItemRecord?)? With(ItemRecord? item) => _plugins is not null && item?.Model is { } model ? (Grips.For(_plugins, model), item) : null;

    /// <summary>Puts something where a battle has it, a bow in the left hand and a shield on the arm.</summary>
    private void Put((RecordId Grip, ItemRecord? Item)? held)
    {
        LetGo();
        _held = held;
        if (held is not var (grip, item) || _plugins is null || _actor is not { } actor || _content is null || SceneJoints.For(_plugins, actor.Scene) is not { } joints)
            return;
        var grips = ActorGrips.For(_plugins, actor);
        if (item?.Model is not { } model)
        {
            if (grips?.Hands.FirstOrDefault(h => h.IsRight == !(grip == Grips.Bow || grip == Grips.Shield)) is { } bare && grips.In(bare, grip) is { } closed)
                _fingers = [new GripLayer(bare, closed, 1)];
        }
        else
        {
            var locator = item.Kind == ItemKind.Shield ? SceneHands.Arm : item.Weapon?.Missile?.Scene is not null ? SceneHands.Left : SceneHands.Right;
            var place = SceneHands.For(actor, joints, locator);
            if (BodyView.HoldingNode(_content, locator, place) is { } on && _plugins.SceneFile(model) is { } file)
            {
                using var glb = GlbScene.Parse(file.Read());
                if (GlbFile.Load(glb, Replaced, out _) is { } thing)
                {
                    on.AddChild(thing);
                    (_heldNode, _handNode) = (thing, on);
                }
            }
            if (grips?.On(model, locator, place) is { } pose)
                _fingers = [new GripLayer(pose.Hand, pose, 1)];
        }
        // The hand's own node, where it has fingers to look at: a shield is on the arm.
        if (_fingers is [{ } first] && Nodes.FindAll<Node3D>(_content).FirstOrDefault(n => n.Name == SceneNames.Transform(first.Hand.Hand)) is { } hand)
            _handNode = hand;
        LayFingers();
        _skinned?.Update();
    }

    private void LetGo()
    {
        _animator?.Grip([]);
        foreach (var (node, was) in _unheld)
        {
            if (IsInstanceValid(node))
                node.Quaternion = was;
        }
        _unheld.Clear();
        _fingers = [];
        if (_heldNode is not null && IsInstanceValid(_heldNode))
            _heldNode.QueueFree();
        (_heldNode, _handNode) = (null, null);
        // As the animation has them, which the seek puts back where it moves them.
        if (_player is not null && _animator is null)
        {
            _player.Seek(_player.CurrentAnimationPosition, update: true);
            ShowFrame();
        }
    }

    /// <summary>Lays the fingers over the animation, before what follows its bones does.</summary>
    private void LayFingers()
    {
        if (_fingers.Count == 0 || _content is null)
            return;
        if (_animator is not null)
        {
            _animator.Grip(_fingers);
            return;
        }
        foreach (var node in Nodes.FindAll<Node3D>(_content).Where(n => _fingers.Any(l => l.Hand.Nodes.Contains(n.Name.ToString()))))
        {
            _unheld.TryAdd(node, node.Quaternion);
            node.Quaternion = GripLayer.Turn(_fingers, node.Name.ToString(), node.Quaternion.ToNumerics()).ToGodot();
        }
    }

    /// <summary>Goes up to the hand that holds something, from in front of it, or back to see all of them.</summary>
    private void LookAtHand()
    {
        if (_content is null)
            return;
        if (_handNode is null || Bounds(_content) is not { } box)
        {
            Frame(_content);
            return;
        }
        var at = _handNode.GlobalPosition;
        _orbit.Pitch = -0.25f;
        _orbit.Yaw = at.X - box.GetCenter().X < 0 ? -0.85f : 0.85f;
        _orbit.Frame(_camera, at, box.Size.Y * 0.11f);
    }
}
