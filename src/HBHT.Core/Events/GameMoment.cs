using System.Globalization;
using HBHT.Core.Characters;
using HBHT.Plugins;
using HBHT.Plugins.Forms;

namespace HBHT.Core.Events;

/// <summary>
/// What a game is like at one time, as far as scripts and triggers change it, to say in words what something tried on it has done (<see cref="Since"/>): its flags, its journal, the party's gold and
/// items, and its members' experience, hit points and sheets.
/// </summary>
public sealed class GameMoment
{
    private sealed record Sheet(string Name, uint Experience, int Hp, int Protection, Dictionary<RecordId, int> Levels);

    private readonly GameState _game;
    private readonly HashSet<RecordId> _set;
    private readonly uint _gold;
    private readonly Dictionary<RecordId, int> _items;
    private readonly Dictionary<RecordId, Sheet> _members;
    private readonly HashSet<RecordId> _journal;

    private GameMoment(GameState game)
    {
        _game = game;
        _set = [.. Enumerable.Range(0, game.Flags.Count).Where(h => game.Flags.IsFlag(h) && !game.Flags.IsDerived(h) && game.Flags.Peek(h)).Select(game.Flags.Id)];
        _gold = game.Party.Gold;
        _items = game.Party.Inventory.Stacks.GroupBy(s => s.Item.Id).ToDictionary(g => g.Key, g => g.Sum(s => s.Quantity));
        _members = game.Party.Members.ToDictionary(m => m.Entity, Read);
        _journal = [.. game.Flags.JournalOrder];
    }

    public static GameMoment Of(GameState game) => new(game);

    private static Sheet Read(Character member)
    {
        var levels = new Dictionary<RecordId, int>();
        foreach (var stat in member.Rules.StatIds)
            levels[stat.Record] = member.Stats.Base(stat);
        foreach (var skill in member.Rules.SkillIds.Where(member.Skills.CanLearn))
            levels[skill.Record] = member.Skills.Base(skill);
        foreach (var spell in member.Spells)
            levels[spell.Spell.Id] = spell.Level;
        return new Sheet(member.Name, member.TotalExp, member.Hp, member.Protection, levels);
    }

    /// <summary>What the game has that it hadn't then, a line each: "set sample:flag/asked (Maren asked for her bow)", "gold 100 → 104".</summary>
    public IEnumerable<string> Since(GameMoment was, PluginCatalog catalog)
    {
        string Name(RecordId id) => RecordNames.Of(catalog, id);
        foreach (var flag in _set.Except(was._set).OrderBy(f => f.ToString(), StringComparer.Ordinal))
            yield return $"set {flag} ({Name(flag)})";
        foreach (var flag in was._set.Except(_set).OrderBy(f => f.ToString(), StringComparer.Ordinal))
            yield return $"cleared {flag} ({Name(flag)})";
        foreach (var entry in _game.Flags.JournalOrder.Where(e => !was._journal.Contains(e)))
            yield return $"added to the journal: “{PluginCatalog.Truncate(Name(entry), 80)}”";
        if (_gold != was._gold)
            yield return $"gold {was._gold} → {_gold}";
        foreach (var item in _items.Keys.Union(was._items.Keys))
        {
            var (a, b) = (was._items.GetValueOrDefault(item), _items.GetValueOrDefault(item));
            if (a != b)
                yield return $"{(b > a ? "gave" : "took")} {Name(item)}{(Math.Abs(b - a) > 1 ? $" × {Math.Abs(b - a)}" : "")} ({item})";
        }
        foreach (var member in _members.Keys.Except(was._members.Keys))
            yield return $"{Name(member)} joined the party";
        foreach (var member in was._members.Keys.Except(_members.Keys))
            yield return $"{Name(member)} left the party";
        foreach (var (member, now) in _members)
        {
            if (!was._members.TryGetValue(member, out var before))
                continue;
            if (now.Experience != before.Experience)
                yield return $"{now.Name}'s experience {before.Experience} → {now.Experience}{(_game.Rules.Progression.ExperienceAward is var award && award != 1 ? $", as every award counts × {award.ToString(CultureInfo.InvariantCulture)}" : "")}";
            if (now.Hp != before.Hp)
                yield return $"{now.Name}'s hit points {before.Hp} → {now.Hp}";
            if (now.Protection != before.Protection)
                yield return $"{now.Name}'s protection {before.Protection} → {now.Protection}";
            foreach (var (what, level) in now.Levels.Where(l => before.Levels.GetValueOrDefault(l.Key) != l.Value))
                yield return before.Levels.TryGetValue(what, out var old) ? $"{now.Name}'s {Name(what)} {old} → {level}" : $"{now.Name} learnt {Name(what)}, at {level}";
        }
    }
}
