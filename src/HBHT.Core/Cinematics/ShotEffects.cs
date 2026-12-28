using System.Globalization;
using HBHT.Core.Actors;
using HBHT.Core.Combat;
using HBHT.Core.Rng;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>Something that can be put in a composed shot to burn, burst or glow.</summary>
/// <param name="Name">What it's known by: "Fireball".</param>
/// <param name="Kind">What sort of thing it is, which others of its sort are listed with.</param>
/// <param name="Looks">What it looks like, as far as its particles say: "orange, 4 s".</param>
/// <param name="GoesToAnother">Whether some of it is at or goes to another of the cast.</param>
/// <param name="IsHeadHigh">Whether it's made to be over someone's head, rather than at their feet.</param>
public sealed record ShotEffectChoice(RecordId Effect, ShotEffectPart? Part, string Name, string Kind, string Looks, bool GoesToAnother, bool IsHeadHigh);

/// <summary>When effects are over, of shots that aren't being played. An actor's animation is read once.</summary>
/// <param name="assets">What the actors' scenes are read from.</param>
public sealed class ShotEffectTimes(PluginSet assets)
{
    private readonly Dictionary<RecordId, int> _own = [];

    /// <summary>The tick from which no more of one comes (<see cref="ShotBurst.End"/>).</summary>
    public int EndOf(PluginSet plugins, ShotEffect effect) => ShotBurst.EndOf(plugins, effect, actor =>
    {
        if (!_own.TryGetValue(actor.Id, out var own))
            _own[actor.Id] = own = actor.StateFor(Battle.CastRequest) is { } state && ActorMotion.AsDrawn(assets, actor, new Lcg(0)) is { } motion ? motion.Machine.Length(state) : 0;
        return own;
    });
}

/// <summary>What there is to put in a composed shot (docs/systems/cinematics.md#effects): the game's explosion in its parts, what its spells, potions and flasks show, and mods' own emitters.</summary>
public static class ShotEffects
{
    public const string Fires = "Fire and explosions", Spells = "Spells", Potions = "Potions and flasks", Own = "Mods' own emitters", Others = "Others that the game has";

    /// <summary>All of it, in the order it's to be picked from.</summary>
    public static IReadOnlyList<ShotEffectChoice> Of(PluginSet plugins)
    {
        var (choices, seen) = (new List<ShotEffectChoice>(), new HashSet<RecordId>());
        foreach (var explosion in plugins.All<ExplosionRecord>(RecordTypes.Explosion))
        {
            choices.Add(new(explosion.Id, ShotEffectPart.Fire, "Fire", Fires, $"{Hue([explosion.Flames.Color])}, goes on, gives light", false, false));
            choices.Add(new(explosion.Id, null, "Explosion", Fires, $"fire, fires thrown out and sparks, {Seconds(explosion.Burst.Ticks)}, gives light", false, false));
            choices.Add(new(explosion.Id, ShotEffectPart.Burst, "Burst of sparks", Fires, $"{Hue([explosion.Burst.Color])}, {Seconds(explosion.Burst.Ticks)}, gives light", false, false));
        }
        foreach (var spell in plugins.All<SpellRecord>(RecordTypes.Spell).OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase))
        {
            var both = spell.Presentation is { Caster: not null, Target: not null };
            Add(spell.Presentation?.Caster, both ? $"{spell.Name}, on the caster" : spell.Name, Spells, false);
            Add(spell.Presentation?.Target, both ? $"{spell.Name}, on its target" : spell.Name, Spells, spell.Presentation?.HeadHigh == true);
        }
        foreach (var item in plugins.All<ItemRecord>(RecordTypes.Item).OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase))
            Add(item.Presentation?.Target, item.Name, Potions, false);
        var bodies = plugins.All<DbRecord>(RecordTypes.Entity).Select(e => e.Body?.Actor).OfType<RecordId>().ToHashSet();
        var actors = plugins.All<ActorRecord>(RecordTypes.Actor).ToList();
        foreach (var actor in actors.Where(a => !bodies.Contains(a.Id) && EmittersOf(a) is { } its && its.Emitters.Any(IsCast)))
            Add(actor.Id, actor.Id.Namespace == RecordId.BaseNamespace ? $"Effect {actor.Id.Key}" : actor.Id.Key, Others, false);
        var scenes = actors.Select(a => EmittersRecord.IdOf(a.Scene)).ToHashSet();
        foreach (var emitters in plugins.All<EmittersRecord>(RecordTypes.Emitters).Where(e => e.Id.Namespace != RecordId.BaseNamespace && !scenes.Contains(e.Id)))
            choices.Add(new(emitters.Id, null, emitters.Id.Key, Own, LooksOf(emitters.Emitters, emitters.Emitters.Select(e => e.Delay + e.Lifetime).DefaultIfEmpty(0).Max()), emitters.Emitters.Any(e => e.Target.Scene == 2), false));
        return choices;

        EmittersRecord? EmittersOf(ActorRecord actor) => plugins.TryGet<EmittersRecord>(EmittersRecord.IdOf(actor.Scene));

        void Add(RecordId? id, string name, string kind, bool isHeadHigh)
        {
            if (id is not { } effect || !seen.Add(effect) || plugins.TryGet<ActorRecord>(effect) is not { } actor || actor.StateFor(Battle.CastRequest) is null)
                return;
            var its = EmittersOf(actor)?.Emitters.Where(IsCast).ToList() ?? [];
            choices.Add(new(effect, null, name, kind, its.Count == 0 ? "a model that moves" : LooksOf(its, its.Max(e => e.Delay + e.Lifetime + e.ParticleLifetime)), its.Any(e => e.Locator.Scene == 2 || e.Flags.HasFlag(ParticleEmitterFlags.Target) && e.Target.Scene == 2), isHeadHigh));
        }
    }

    /// <summary>The choice that an effect is, or null for one that isn't among them.</summary>
    public static ShotEffectChoice? For(IEnumerable<ShotEffectChoice> choices, ShotEffect effect) =>
        choices.Where(c => c.Effect == effect.Effect).OrderBy(c => c.Part != effect.Part).FirstOrDefault();

    private static bool IsCast(ParticleEmitter e) => e.Flags.HasFlag(ParticleEmitterFlags.ActorRequest) && e.Request is { } r && Requests.Number(r) == Battle.CastRequest;

    private static string LooksOf(IReadOnlyList<ParticleEmitter> emitters, int ticks) =>
        $"{Hue(emitters.Select(e => new FloatColor((e.MinColor.R + e.MaxColor.R) / 510f, (e.MinColor.G + e.MaxColor.G) / 510f, (e.MinColor.B + e.MaxColor.B) / 510f, 1)))}, {Seconds(ticks)}";

    private static string Seconds(int ticks) => string.Create(CultureInfo.InvariantCulture, $"{ticks / (float)Cadence.TicksPerSecond:0.#} s");

    /// <summary>The colours of some particles in a word or two, the most of them first.</summary>
    private static string Hue(IEnumerable<FloatColor> colours) =>
        string.Join(" and ", colours.Select(Word).GroupBy(w => w).OrderByDescending(g => g.Count()).Take(2).Select(g => g.Key));

    private static string Word(FloatColor c)
    {
        var (most, least) = (MathF.Max(c.R, MathF.Max(c.G, c.B)), MathF.Min(c.R, MathF.Min(c.G, c.B)));
        if (most < 0.2f)
            return "dark";
        if (most - least < 0.2f * most)
            return most > 0.7f ? "white" : "grey";
        var hue = 60 * (most == c.R ? (c.G - c.B) / (most - least) : most == c.G ? 2 + (c.B - c.R) / (most - least) : 4 + (c.R - c.G) / (most - least));
        return (hue < 0 ? hue + 360 : hue) switch { < 15 => "red", < 42 => "orange", < 70 => "yellow", < 165 => "green", < 200 => "light blue", < 260 => "blue", < 330 => "purple", _ => "red" };
    }
}
