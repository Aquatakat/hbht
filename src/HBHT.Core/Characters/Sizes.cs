using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;

namespace HBHT.Core.Characters;

/// <summary>
/// How big people are beside what their records say (<see cref="ScriptOp.BodySize"/>, docs/systems/characters.md#sizes): everyone, and someone by themself over that. Whoever makes a
/// body asks here for how it looks, so that all that goes by a body's size goes by this; bodies that are there already are given theirs again once <see cref="Version"/> is another.
/// </summary>
public sealed class Sizes
{
    private readonly record struct Size(float Scale, float Head, float Held)
    {
        public static readonly Size Own = new(1, 1, 1);
    }

    private readonly Dictionary<RecordId, Size> _each = [];
    private readonly Dictionary<(RecordId Entity, EntityBody Look), EntityBody> _looks = [];
    private Size _everyone = Size.Own;

    /// <summary>Goes up with each change.</summary>
    public int Version { get; private set; }

    /// <summary>How someone looks: their record's body at the size they are now, the same one while nothing changes.</summary>
    public EntityBody Of(RecordId entity, EntityBody look)
    {
        var own = _each.GetValueOrDefault(entity, Size.Own);
        if (own == Size.Own && _everyone == Size.Own)
            return look;
        if (!_looks.TryGetValue((entity, look), out var sized))
        {
            _looks[(entity, look)] = sized = look with
            {
                Scale = look.Scale * own.Scale * _everyone.Scale,
                HeadScale = (look.HeadScale ?? 1) * own.Head * _everyone.Head,
                HeldScale = (look.HeldScale ?? 1) * own.Held * _everyone.Held,
            };
        }
        return sized;
    }

    /// <summary>Does what the op asks. False where it asks for what can't be.</summary>
    internal bool Change(ScriptOp.BodySize op)
    {
        if (op.Problem is not null)
            return false;
        var was = op.Entity is { } who ? _each.GetValueOrDefault(who, Size.Own) : _everyone;
        var now = new Size(op.Scale ?? was.Scale, op.Head ?? was.Head, op.Held ?? was.Held);
        if (op.Toggle && now == was)
            now = new Size(op.Scale is null ? was.Scale : 1, op.Head is null ? was.Head : 1, op.Held is null ? was.Held : 1);
        Set(op.Entity, now);
        return true;
    }

    private void Set(RecordId? entity, Size size)
    {
        if (entity is not { } who)
            _everyone = size;
        else if (size == Size.Own)
            _each.Remove(who);
        else
            _each[who] = size;
        _looks.Clear();
        Version++;
    }

    internal IReadOnlyList<SaveSize>? Save()
    {
        List<SaveSize> sizes = [.. _each.OrderBy(e => e.Key.ToString(), StringComparer.Ordinal).Select(e => new SaveSize(e.Key, e.Value.Scale, e.Value.Head, e.Value.Held))];
        if (_everyone != Size.Own)
            sizes.Insert(0, new SaveSize(null, _everyone.Scale, _everyone.Head, _everyone.Held));
        return sizes.Count > 0 ? sizes : null;
    }

    internal void Load(IReadOnlyList<SaveSize>? saved)
    {
        foreach (var size in saved ?? [])
            Change(new ScriptOp.BodySize(size.Entity, size.Scale, size.Head, size.Held));
    }
}
