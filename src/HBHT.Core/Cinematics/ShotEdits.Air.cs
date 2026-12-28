using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>A change of a shot's weather or wind that's picked by its name: what isn't said stays as it is.</summary>
/// <param name="Name">What it's called: "Rain".</param>
public sealed record ShotAirKind(string Name, ShotWeather? Weather = null, float? Hard = null, float? Wind = null, float? Gusts = null)
{
    /// <summary>What there is to pick, the weathers and then the winds.</summary>
    public static IReadOnlyList<ShotAirKind> All { get; } =
    [
        new("Clear", ShotWeather.Clear), new("Fog", ShotWeather.Fog), new("A little rain", ShotWeather.Rain, 0.3f), new("Rain", ShotWeather.Rain, 1), new("A storm", ShotWeather.Rain, 3, 0.8f, 0.7f),
        new("A little snow", ShotWeather.Snow, 0.3f), new("Snow", ShotWeather.Snow, 1), new("A blizzard", ShotWeather.Snow, 3, 0.7f, 0.7f),
        new("Still air", Wind: 0, Gusts: 0), new("A breeze", Wind: 0.3f, Gusts: 0.3f), new("A strong wind", Wind: 0.8f, Gusts: 0.5f),
    ];

    /// <summary>Whether it's a wind, whose way is to be said too.</summary>
    public bool IsWind => Weather is null;

    /// <summary>What a key of a shot's weather says, in words.</summary>
    public static string Says(ShotWeatherKey key)
    {
        var says = new List<string>();
        var hard = key.Hard is { } h and not 1 ? $"{Number(h)} times as hard" : "as hard";
        if (key.Weather is { } weather)
            says.Add(ShotAir.Falls(weather) == Calendar.Precipitation.None ? weather == ShotWeather.Fog ? "fog" : "clear" : $"{weather.ToString().ToLowerInvariant()}, {hard} as the game's hardest");
        else if (key.Hard is not null)
            says.Add($"what falls is {hard} as the game's hardest");
        if (key.Fog is { } fog)
            says.Add($"fog at {Number(fog)}");
        if (key.Wind is { } wind)
            says.Add(wind <= 0 ? "no wind" : $"wind at {Number(wind)} of the game's strongest");
        else if (key.WindToward is not null)
            says.Add("the wind turns");
        if (key.Gusts is { } gusts and > 0)
            says.Add($"gusts at {Number(gusts)}");
        return says.Count == 0 ? "nothing" : string.Join(", ", says);

        static string Number(float n) => n.ToString("0.##", CultureInfo.InvariantCulture);
    }
}

/// <summary>What a composed shot is heard to do by itself, that an author may have it not be: a field of <see cref="ShotSilence"/>.</summary>
/// <param name="Name">What it's called: "Rain".</param>
public sealed record ShotHeardKind(string Field, string Name, Func<ShotSilence, bool> IsSilent)
{
    public static IReadOnlyList<ShotHeardKind> All { get; } =
    [
        new("rain", "Its rain", s => s.Rain), new("thunder", "Thunder after its lightning", s => s.Thunder), new("steps", "Its cast's footsteps", s => s.Steps), new("voices", "Their voices and weapons", s => s.Voices),
        new("effects", "Its explosions and spells", s => s.Effects), new("place", "What its place is heard to do", s => s.Place),
    ];
}

// What burns and bursts in a composed shot, and its weather (docs/systems/cinematics.md#effects).
public sealed partial class ShotEdits
{
    // ---- What it's heard to do ---------------------------------------------------------------------------------------------------------

    /// <summary>Has something that the shot is heard to do by itself be silent, or be heard again.</summary>
    public void SetSilent(ShotHeardKind what, bool isSilent) =>
        Edit($"Have {char.ToLowerInvariant(what.Name[0])}{what.Name[1..]} be {(isSilent ? "silent" : "heard")} in {Name}", r => SetSilent(r, what, isSilent));

    public static void SetSilent(JsonObject record, ShotHeardKind what, bool isSilent)
    {
        var silent = record["silent"] as JsonObject ?? [];
        if (isSilent)
            silent[what.Field] = true;
        else
            silent.Remove(what.Field);
        if (silent.Count == 0)
            record.Remove("silent");
        else if (silent.Parent is null)
            record["silent"] = silent;
    }

    /// <summary>Has one of the cast's steps, voice and weapon be silent, or be heard again.</summary>
    public void SetSilent(string who, bool isSilent) => Edit($"Have {Called(who)} be {(isSilent ? "silent" : "heard")} in {Name}", r =>
    {
        if (isSilent)
            Member(r, who)["silent"] = true;
        else
            Member(r, who).Remove("silent");
    });

    // ---- Effects ---------------------------------------------------------------------------------------------------------------------

    /// <summary>Puts one in.</summary>
    /// <param name="name">What it's called, which its key is made of.</param>
    /// <returns>Its key.</returns>
    public string AddEffect(ShotEffect effect, string name)
    {
        var key = EffectKeyFor(name);
        Edit($"Put {name} in {Name} at {At(effect.Tick)}", r => AddEffect(r, effect with { Key = key }));
        return key;
    }

    /// <summary>What a new one is called in the shot. In another's shot it's in the mod's namespace, as any mod may put one in.</summary>
    private string EffectKeyFor(string name)
    {
        var (effects, id) = (Read(Json)?.Effects ?? [], ModSession.IdFor(name));
        var first = $"{(_own is not null || Shot.Namespace == session.Mod?.Id ? "" : $"{session.Mod?.Id}:")}{(id.Length == 0 ? "effect" : id)}";
        var free = first;
        for (var n = 2; effects.Any(e => e.Key == free); n++)
            free = $"{first}_{n}";
        return free;
    }

    public static void AddEffect(JsonObject record, ShotEffect effect)
    {
        if (record["effects"] is not JsonArray effects)
            record["effects"] = effects = [];
        var its = new JsonObject { ["key"] = effect.Key, ["effect"] = effect.Effect.ToString(), ["tick"] = effect.Tick };
        if (effect.Length is { } length)
            its["length"] = length;
        SetPart(its, effect.Part);
        if (effect.Position is { } at)
            its["position"] = Place(at);
        if (effect.On is { } on)
            its["on"] = on;
        if (effect.Toward is { } toward)
            its["toward"] = toward;
        if (effect.Scale is { } scale)
            its["scale"] = Number(scale);
        effects.Add((JsonNode)its);
    }

    /// <summary>Has one begin at another time, or go on for longer or shorter.</summary>
    /// <param name="length">How many ticks, or null to play once.</param>
    public void TimeEffect(string key, int to, int? length)
    {
        if (Effect(key) is var was && (was.Tick, was.Length) != (to, length))
            Edit(length is { } its ? $"Have {key} go on from {At(to)} of {Name}, for {At(its)}" : $"Have {key} play once at {At(to)} of {Name}", r => TimeEffect(r, key, to, length));
    }

    public static void TimeEffect(JsonObject record, string key, int to, int? length)
    {
        var its = EffectIn(record, key);
        its["tick"] = to;
        if (length is { } ticks)
            its["length"] = Math.Max(1, ticks);
        else
            its.Remove("length");
    }

    /// <summary>Has one be somewhere else.</summary>
    /// <param name="to">Where, in the shot's coordinates, or beside whom it's on, how far from them, turned as they are.</param>
    public void PutEffect(string key, Vector3 to) => Edit($"Move {key} of {Name}", r => PutEffect(r, key, to));

    public static void PutEffect(JsonObject record, string key, Vector3 to) => EffectIn(record, key)["position"] = Place(to);

    /// <summary>Has one be on someone of the cast, or with null, at a place.</summary>
    /// <param name="at">How far from them it is, or where it is.</param>
    public void GiveEffect(string key, string? on, Vector3? at)
    {
        if (Effect(key).On != on)
            Edit(on is null ? $"Have {key} of {Name} be where it is" : $"Have {key} of {Name} be on {Called(on)}", r => GiveEffect(r, key, on, at));
    }

    public static void GiveEffect(JsonObject record, string key, string? on, Vector3? at)
    {
        var its = EffectIn(record, key);
        if (on is null)
            its.Remove("on");
        else
            its["on"] = on;
        if (at is { } place && (on is null || place != Vector3.Zero))
            its["position"] = Place(place);
        else
            its.Remove("position");
    }

    /// <summary>Has one go to someone of the cast, or with null, to no one.</summary>
    public void SendEffect(string key, string? toward)
    {
        if (Effect(key).Toward == toward)
            return;
        Edit(toward is null ? $"Have {key} of {Name} go to no one" : $"Have {key} of {Name} go to {Called(toward)}", r =>
        {
            if (toward is null)
                EffectIn(r, key).Remove("toward");
            else
                EffectIn(r, key)["toward"] = toward;
        });
    }

    /// <summary>Has one be so many times its own size.</summary>
    public void ScaleEffect(string key, float scale)
    {
        scale = Math.Clamp(MathF.Round(scale, 2), 0.05f, 20);
        if ((Effect(key).Scale ?? 1) == scale)
            return;
        Edit($"Have {key} of {Name} be {scale.ToString("0.##", CultureInfo.InvariantCulture)} times its size", r =>
        {
            if (scale == 1)
                EffectIn(r, key).Remove("scale");
            else
                EffectIn(r, key)["scale"] = Number(scale);
        });
    }

    /// <summary>Has one be another, where and when it is.</summary>
    /// <param name="length">How many ticks it goes on for, or null to play once.</param>
    public void ChangeEffect(string key, RecordId effect, ShotEffectPart? part, int? length)
    {
        var was = Effect(key);
        if ((was.Effect, was.Part) == (effect, part))
            return;
        Edit($"Have {key} of {Name} be something else", r =>
        {
            var its = EffectIn(r, key);
            its["effect"] = effect.ToString();
            SetPart(its, part);
            TimeEffect(r, key, was.Tick, length);
        });
    }

    /// <summary>Puts a copy of one in at another time.</summary>
    /// <returns>The copy's key.</returns>
    public string CopyEffect(string key, int to)
    {
        var free = EffectKeyFor(key[(key.IndexOf(':') + 1)..]);
        Edit($"Copy {key} to {At(to)} of {Name}", r =>
        {
            var copy = (JsonObject)EffectIn(r, key).DeepClone();
            (copy["key"], copy["tick"]) = (free, to);
            r["effects"]!.AsArray().Add((JsonNode)copy);
        });
        return free;
    }

    public void RemoveEffect(string key) => Edit($"Take {key} out of {Name}", r => TakeEffect(r, key));

    public static void TakeEffect(JsonObject record, string key)
    {
        var its = EffectIn(record, key);
        var effects = record["effects"]!.AsArray();
        effects.Remove(its);
        if (effects.Count == 0)
            record.Remove("effects");
    }

    /// <summary>Where one is in the record, for its fields.</summary>
    public static FieldPath PathOfEffect(string key) => FieldPath.Root.Field("effects").Element(key, RecordSchema.Find(typeof(ShotRecord), "effects")!.Keyed!);

    private ShotEffect Effect(string key) => Read(Json)?.Effects?.FirstOrDefault(e => e.Key == key) ?? throw new ModEditException("That effect isn't there any more.");

    private static JsonObject EffectIn(JsonObject record, string key) =>
        (record["effects"] as JsonArray ?? []).OfType<JsonObject>().FirstOrDefault(e => (string?)e["key"] == key) ?? throw new ModEditException("That effect isn't there any more.");

    private static void SetPart(JsonObject effect, ShotEffectPart? part)
    {
        if (part is { } its)
            effect["part"] = its.ToString();
        else
            effect.Remove("part");
    }

    // ---- Weather and wind --------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Has the weather or the wind come to something from a tick on, over so many: a key where it begins to, which holds it as it is till then, and one where it has. From the shot's first picture, or over none, it's so at once.
    /// </summary>
    /// <param name="now">How it is on the tick.</param>
    /// <param name="toward">For a wind, the way it's to blow.</param>
    /// <returns>The tick it has come to it.</returns>
    public int TurnAir(int tick, ShotAirKind to, int over, ShotAir now, Vector3? toward = null)
    {
        var (at, holds) = (Math.Max(1, tick), tick > 1 && over > 0);
        var until = holds ? at + over : at;
        Edit($"{to.Name} from {At(at)} of {Name}", r =>
        {
            var path = AirPath(r);
            if (holds)
            {
                var (was, key) = (now.At(at), AirKey(path, at));
                if (to.Weather is not null)
                {
                    key["weather"] ??= now.WeatherAt(at).ToString();
                    if (was.Falls != Calendar.Precipitation.None)
                        key["hard"] ??= Number(was.Hard);
                }
                if (to.Wind is not null)
                    (key["wind"], key["windToward"], key["gusts"]) = (key["wind"] ?? Number(now.StrengthAt(at)), key["windToward"] ?? Place(now.WayAt(at)), key["gusts"] ?? Number(now.GustsAt(at)));
            }
            var its = AirKey(path, until);
            if (to.Weather is { } weather)
            {
                its["weather"] = weather.ToString();
                its.Remove("fog");
                if (to.Hard is { } hard)
                    its["hard"] = Number(hard);
                else
                    its.Remove("hard");
            }
            if (to.Wind is { } wind)
                its["wind"] = Number(wind);
            if (to.Gusts is { } gusts)
                its["gusts"] = Number(gusts);
            if (toward is { } way)
                its["windToward"] = Place(way);
            if (!holds && at > 1)
                its["cut"] = true;
        });
        return until;
    }

    private static JsonObject AirKey(JsonArray path, int tick)
    {
        if (path.OfType<JsonObject>().FirstOrDefault(k => TickOf(k) == tick) is { } key)
            return key;
        PutIn(path, key = new JsonObject { ["tick"] = tick });
        return key;
    }

    /// <summary>Has a key have it rain or snow harder or less, by about a fifth.</summary>
    public void StepAir(int tick, int steps)
    {
        var was = Read(Json)?.Weather?.Path.FirstOrDefault(k => k.Tick == tick) ?? throw new ModEditException("That key isn't there any more.");
        if (was.Hard is null && was.Weather is not (ShotWeather.Rain or ShotWeather.Snow))
        {
            if (was.Wind is { } wind)
                Edit($"Change the wind at {At(tick)} of {Name}", r => Key(AirPath(r), tick)["wind"] = Number(Math.Clamp(wind + 0.1f * steps, 0, 1)));
            return;
        }
        var to = MathF.Round(Math.Clamp((was.Hard ?? 1) * MathF.Pow(1.2f, steps), 0.05f, ShotWeatherKey.Hardest), 2);
        Edit($"Change how hard it falls at {At(tick)} of {Name}", r => Key(AirPath(r), tick)["hard"] = Number(to));
    }

    /// <summary>Has a key be so all at once, or be come to evenly from the one before.</summary>
    public void SetAirCut(int tick, bool isCut) => Edit($"Have the weather come to {At(tick)} of {Name} {(isCut ? "all at once" : "evenly")}", r =>
    {
        if (isCut)
            Key(AirPath(r), tick)["cut"] = true;
        else
            Key(AirPath(r), tick).Remove("cut");
    });

    /// <summary>Has lightning strike on a tick.</summary>
    public void AddLightning(int tick) => Edit($"Have lightning strike at {At(tick)} of {Name}", r => PutIn(Strokes(r), new JsonObject { ["tick"] = tick }));

    /// <summary>Has a key of the weather's, or a stroke of lightning, on another tick.</summary>
    public void MoveAir(int tick, int to, bool isLightning)
    {
        if (tick != to)
            Edit($"Move {(isLightning ? "lightning" : "a key of the weather")} to {At(to)} of {Name}", r => MoveAir(r, tick, to, isLightning));
    }

    public static void MoveAir(JsonObject record, int tick, int to, bool isLightning)
    {
        var list = isLightning ? Strokes(record) : AirPath(record);
        var its = Key(list, tick);
        list.Remove(its);
        PutIn(list, its, to);
    }

    public void CopyAir(int tick, int to, bool isLightning) => Edit($"Copy {(isLightning ? "lightning" : "a key of the weather")} to {At(to)} of {Name}", r =>
    {
        var list = isLightning ? Strokes(r) : AirPath(r);
        PutIn(list, (JsonObject)Key(list, tick).DeepClone(), to);
    });

    public void RemoveAir(int tick, bool isLightning) => Edit($"Take {(isLightning ? "lightning" : "a key of the weather")} at {At(tick)} out of {Name}", r =>
    {
        var list = isLightning ? Strokes(r) : AirPath(r);
        list.Remove(Key(list, tick));
        var weather = r["weather"]!.AsObject();
        foreach (var name in new[] { "path", "lightning" })
        {
            if (weather[name] is JsonArray { Count: 0 })
                weather.Remove(name);
        }
        if (weather.Count == 0)
            r.Remove("weather");
    });

    /// <summary>Where a key of the weather's or a stroke is in the record, for its fields.</summary>
    public static FieldPath PathOfAir(int tick, bool isLightning)
    {
        var name = isLightning ? "lightning" : "path";
        return FieldPath.Root.Field("weather").Field(name).Element(tick.ToString(CultureInfo.InvariantCulture), RecordSchema.Find(typeof(ShotWeatherChanges), name)!.Keyed!);
    }

    private static JsonArray AirPath(JsonObject record) => AirList(record, "path");

    private static JsonArray Strokes(JsonObject record) => AirList(record, "lightning");

    private static JsonArray AirList(JsonObject record, string name)
    {
        if (record["weather"] is not JsonObject weather)
            record["weather"] = weather = [];
        if (weather[name] is not JsonArray list)
            weather[name] = list = [];
        return list;
    }
}
