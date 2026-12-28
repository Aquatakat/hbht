using System.Globalization;
using HBHT.Core.Physics;
using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>A sound that can be put in a cinematic.</summary>
/// <param name="Name">What it's known by: "Step on wood 2".</param>
/// <param name="Kind">What sort of sound it is, which others of its sort are listed with.</param>
/// <param name="Of">What else is to be said of it: whose it is, or where it's heard.</param>
/// <param name="GoesOn">Whether it's one that the game plays over and over, as rain is, so that it's put in to go on for a time.</param>
/// <param name="Ticks">How long it plays for once through.</param>
public sealed record CinematicSoundChoice(RecordId Sound, string Name, string Kind, string Of, bool GoesOn, int Ticks)
{
    /// <summary>All that's said of it beside its name.</summary>
    public string Says => $"{Kind.ToLowerInvariant()}{(Of.Length > 0 ? $" · {Of}" : "")} · {(Ticks / (float)Cadence.TicksPerSecond).ToString("0.#", CultureInfo.InvariantCulture)} s{(GoesOn ? ", goes on" : "")}";
}

/// <summary>
/// What sounds there are to put in a cinematic (docs/systems/cinematics.md#sounds). The game's have only numbers, so each is known by the first thing that plays it, whether that's the weather, somebody's feet or a chest. What mods have brought in comes first, by its name, and those that
/// nothing is known to play come last, by their numbers.
/// </summary>
public static class CinematicSoundChoices
{
    public const string Weather = "Weather", Blasts = "Explosions", Steps = "Footsteps", Voices = "Voices", Weapons = "Weapons", Spells = "Spells", Things = "Things and money", Menus = "Menus", Places = "Places",
        Music = "Music", Own = "Mods' own", Others = "By number";

    /// <summary>All of them, in the order they're to be picked from.</summary>
    /// <param name="lengthOf">How many ticks a sound plays for, or null for none there is.</param>
    public static IReadOnlyList<CinematicSoundChoice> Of(PluginCatalog catalog, Func<RecordId, int?> lengthOf)
    {
        var plugins = catalog.Plugins;
        var (choices, seen) = (new List<CinematicSoundChoice>(), new HashSet<RecordId>());
        var sounds = plugins.All<SoundsRecord>(RecordTypes.Sounds).FirstOrDefault();
        // What was brought in is what's looked for.
        foreach (var (id, _) in plugins.Recordings().Where(r => r.Id.Namespace != RecordId.BaseNamespace).OrderBy(r => RecordNames.Of(catalog, r.Id), StringComparer.OrdinalIgnoreCase))
        {
            var isMusic = plugins.TryGet<SequenceRecord>(id)?.Recording?.Music == true;
            Add(id, RecordNames.Of(catalog, id), Own, isMusic ? "music" : "", isMusic);
        }
        if (sounds is not null)
        {
            Add(sounds.Rain, "Rain", Weather, "", true);
            AddAll(sounds.Thunder.Select(t => t.Sound), "Thunder", Weather);
            AddAll(sounds.Explosions, "Explosion", Blasts);
        }
        AddSteps();
        AddVoices();
        foreach (var byWeapon in plugins.All<ItemRecord>(RecordTypes.Item).SelectMany(i => (i.Weapon?.Sounds ?? []).Distinct().Select(s => (Sound: s, i.Name))).GroupBy(s => s.Sound))
        {
            var names = byWeapon.Select(w => w.Name).Distinct().Order(StringComparer.OrdinalIgnoreCase).ToList();
            Add(byWeapon.Key, names[0], Weapons, Also(names), false);
        }
        foreach (var spell in plugins.All<SpellRecord>(RecordTypes.Spell).OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase))
            Add(spell.Presentation?.Sound, spell.Name, Spells, "", false);
        foreach (var kind in plugins.All<ContainerKindRecord>(RecordTypes.ContainerKind))
            Add(kind.Sound, $"{kind.Name} opens", Things, "", false);
        if (sounds is not null)
        {
            Add(sounds.GoldGained, "Gold is gained", Things, "", false);
            Add(sounds.GoldPaid, "Gold is paid", Things, "", false);
            Add(sounds.Experience, "Experience is gained", Things, "", false);
            foreach (var (sound, name) in new[]
            {
                (sounds.Menu.Cursor, "Up and down"), (sounds.Menu.PageCursor, "Along a page"), (sounds.Menu.Accept, "Accept"), (sounds.Menu.Back, "Back"), (sounds.Menu.TabBack, "A tab slides back"),
                (sounds.Menu.TabForward, "A tab slides on"), (sounds.Menu.Member, "Another of the party"), (sounds.Menu.LevelUp, "Gone up a level"), (sounds.Menu.CheatAccepted, "A code's right"), (sounds.Menu.CheatRejected, "A code's wrong"),
            })
                Add(sound, name, Menus, "", false);
        }
        AddPlaces();
        foreach (var (music, where) in Pieces())
            Add(music, RecordNames.Of(catalog, music), Music, where, true);
        foreach (var id in plugins.IdsOf(RecordTypes.Sequence).OrderBy(id => id.Namespace == RecordId.BaseNamespace ? 1 : 0).ThenBy(id => id.Key, StringComparer.Ordinal))
            Add(id, id.Namespace == RecordId.BaseNamespace ? $"Sound {id.Key}" : RecordNames.Of(catalog, id), Others, "", false);
        return choices;

        void Add(RecordId? id, string name, string kind, string of, bool goesOn)
        {
            if (id is { } sound && !seen.Contains(sound) && lengthOf(sound) is { } ticks && seen.Add(sound))
                choices.Add(new CinematicSoundChoice(sound, name, kind, of, goesOn, ticks));
        }

        // Several that are for the one thing, one of which the game plays at random, are told apart by a number.
        void AddAll(IEnumerable<RecordId> all, string name, string kind, string of = "", bool goesOn = false)
        {
            var its = all.Distinct().Where(s => !seen.Contains(s)).ToList();
            for (var i = 0; i < its.Count; i++)
                Add(its[i], its.Count == 1 ? name : $"{name} {i + 1}", kind, of, goesOn);
        }

        void AddSteps()
        {
            var users = plugins.All<DbRecord>(RecordTypes.Entity).Where(e => e.Sounds?.Footsteps is not null).ToLookup(e => e.Sounds!.Footsteps!.Value, e => e.Name);
            var kinds = plugins.All<FootstepsRecord>(RecordTypes.Footsteps).ToList();
            var (steps, others) = (0, 0);
            // By the kinds of feet that the most have, whose are what one looks for.
            foreach (var feet in kinds.OrderByDescending(k => users[k.Id].Count()))
            {
                var whose = Names(users[feet.Id]);
                // The most have the first, so those need no more said.
                var kind = steps++ == 0 ? "" : users[feet.Id].Order(StringComparer.OrdinalIgnoreCase).FirstOrDefault() is { } one ? $", as {one}'s" : $", other feet {(char)('A' + others++)}";
                // The first three aren't the ground's own.
                foreach (var surface in Enumerable.Range(3, Math.Max(0, feet.Surfaces.Count - 3)).Append(0).Where(s => s < feet.Surfaces.Count))
                    AddAll(feet.Surfaces[surface].Keys.SelectMany(k => k.Sounds), surface == 0 ? $"Step{kind}" : $"Step on {Ground(surface)}{kind}", Steps, whose);
            }
        }

        void AddVoices()
        {
            var by = plugins.All<DbRecord>(RecordTypes.Entity).SelectMany(e => (e.Sounds?.Keys ?? []).SelectMany(k => k.Sounds.Select(s => (k.Request, Sound: s, e.Name))))
                .GroupBy(v => (v.Request, v.Sound)).Select(g => (g.Key.Request, g.Key.Sound, Names: g.Select(v => v.Name).Distinct().Order(StringComparer.OrdinalIgnoreCase).ToList()));
            // Those that the same ones have for the same thing are the one voice.
            foreach (var voice in by.GroupBy(v => (v.Request, First: v.Names[0])).OrderBy(g => g.Key.First, StringComparer.OrdinalIgnoreCase).ThenBy(g => g.Key.Request.Key, StringComparer.Ordinal))
                AddAll(voice.OrderBy(v => v.Sound.Key, StringComparer.Ordinal).Select(v => v.Sound), $"{voice.Key.First}, {(plugins.TryGet<RequestRecord>(voice.Key.Request)?.Label ?? voice.Key.Request.Key).ToLowerInvariant()}", Voices, Also(voice.First().Names));
        }

        void AddPlaces()
        {
            var by = plugins.All<ChunkRecord>(RecordTypes.Chunk).SelectMany(c => c.Objects.OfType<SoundObject>().Where(o => !o.Flags.HasFlag(SoundFlags.Music)).Select(o => (c.MapSet, Its: o))).GroupBy(s => s.Its.Sound)
                .Select(g => (Sound: g.Key, When: When(g.Select(s => s.Its)), IsOn: g.Any(s => s.Its.Flags.HasFlag(SoundFlags.Loop)), Where: g.GroupBy(s => s.MapSet).OrderByDescending(s => s.Count()).Select(s => FieldWords.Member(RecordNames.Of(catalog, s.Key))).ToList(), Many: g.Count()));
            foreach (var alike in by.GroupBy(p => (Where: p.Where[0], p.When, p.IsOn)).OrderBy(g => g.Key.Where, StringComparer.OrdinalIgnoreCase).ThenBy(g => g.Key.IsOn).ThenBy(g => g.Key.When, StringComparer.Ordinal))
            {
                var (n, all) = (0, alike.Where(p => !seen.Contains(p.Sound)).OrderByDescending(p => p.Many).ToList());
                foreach (var place in all)
                    Add(place.Sound, $"{alike.Key.Where}, {(place.IsOn ? "all the time" : "now and then")}{alike.Key.When}{(all.Count > 1 ? $" {++n}" : "")}", Places, $"in {place.Many} {(place.Many == 1 ? "place" : "places")}{(place.Where.Count > 1 ? $", {string.Join(", ", place.Where.Skip(1).Take(3))} among them" : "")}", place.IsOn);
            }
        }

        // By most of the places that have it.
        static string When(IEnumerable<SoundObject> all)
        {
            var gates = all.Select(o => o.Visible is { Inverted: false } gate ? gate.Flag : (RecordId?)null).ToList();
            bool Most(int flag) => gates.Count(g => g == RecordId.Decimal(RecordTypes.Flag, flag)) * 2 > gates.Count;
            return Most(DayFlag) ? " by day" : Most(NightFlag) ? " by night" : "";
        }

        IEnumerable<(RecordId, string)> Pieces()
        {
            foreach (var film in plugins.All<CinematicRecord>(RecordTypes.Cinematic))
            {
                foreach (var shot in film.Shots)
                {
                    if (shot.Music is { } music)
                        yield return (music, $"of {film.Name}");
                }
            }
            foreach (var set in plugins.All<MapSetRecord>(RecordTypes.MapSet))
            {
                foreach (var music in set.Music ?? [])
                    yield return (music, $"of {RecordNames.Of(catalog, set.Id)}");
            }
            foreach (var chunk in plugins.All<ChunkRecord>(RecordTypes.Chunk))
            {
                foreach (var music in chunk.Objects.OfType<SoundObject>().Where(o => o.Flags.HasFlag(SoundFlags.Music)).Select(o => o.Sound).Prepend(chunk.Music ?? default).Where(m => m != default))
                    yield return (music, $"of {RecordNames.Of(catalog, chunk.MapSet)}");
            }
            if (sounds is not null)
            {
                yield return (sounds.TitleMusic, "of the title screen");
                yield return (sounds.CreditsMusic, "of the credits");
            }
        }
    }

    /// <summary>A ground as one would say it. Those that something's laid over sound as those by themselves do.</summary>
    private static string Ground(int surface)
    {
        var name = SurfaceNames.Of(surface).ToLowerInvariant().Replace("mucky", "mud", StringComparison.Ordinal).Replace("sizzle", "sizzling ground", StringComparison.Ordinal).Replace("cave", "a cave's floor", StringComparison.Ordinal);
        return name.EndsWith(" huge echo", StringComparison.Ordinal) ? $"{name[..^10]} that echoes far" : name.EndsWith(" echo", StringComparison.Ordinal) ? $"{name[..^5]} that echoes" : name;
    }

    private const int NightFlag = 5283, DayFlag = 5284;

    private static string Names(IEnumerable<string> names) => string.Join(", ", names.Distinct().Order(StringComparer.OrdinalIgnoreCase).ToList() is var all && all.Count > 5 ? [.. all.Take(4), $"{all.Count - 4} more"] : all);

    private static string Also(IReadOnlyList<string> names) => names.Count > 1 ? $"also {Names(names.Skip(1))}" : "";
}
