using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <summary>
/// What's asked of a composed shot and of the cinematic's shot that plays it (docs/systems/cinematics.md#composed-shots): that it's somewhere, that everyone in it can be drawn, put and moved as it says, that the
/// camera has a place and an aim, and that nothing's keyed past its end.
/// </summary>
internal static class ShotRules
{
    /// <summary>The narrowest and the widest a camera sees, in degrees.</summary>
    private const float NarrowestFov = 1, WidestFov = 170;

    public static IEnumerable<(string Path, string Message)> Problems(object? record, PluginSet set) => record switch
    {
        CinematicRecord cinematic => cinematic.Shots.SelectMany(Of).Concat(DissolveProblems(cinematic.Shots)).Concat(cinematic.Shots.SelectMany((s, i) => SoundProblems(s, i, set))),
        ShotRecord shot => PlaceProblems(shot.Place).Concat(SupposedProblems(shot)).Concat(shot.Cast.SelectMany(m => MemberProblems(m, shot, set))).Concat(CameraProblems(shot)).Concat(ShakeProblems(shot)).Concat(shot.Effects?.SelectMany(e => EffectProblems(e, shot, set)) ?? []).Concat(WeatherProblems(shot, set)).Concat(PastTheEnd(shot, set)),
        _ => [],
    };

    private static IEnumerable<(string, string)> Of(CinematicShot shot, int i)
    {
        var at = $"shots[{i}]";
        if (shot.Shot is null)
        {
            if (shot.Scene is null && shot.Animation is null)
                yield return (at, "It shows nothing: a shot needs a scene with the animation that plays on it, or a composed shot of its own (shot).");
            else if (shot.Scene is null)
                yield return ($"{at}.scene", "An animation needs the scene that it plays on.");
            else if (shot.Animation is null)
                yield return ($"{at}.animation", "A scene needs the animation that plays on it, which its camera goes by.");
            yield break;
        }
        if (shot.Scene is not null)
            yield return ($"{at}.scene", "A shot is a scene with an animation or a composed shot, not both.");
        if (shot.Animation is not null)
            yield return ($"{at}.animation", "A shot is a scene with an animation or a composed shot, not both.");
        if (shot.Near != 0)
            yield return ($"{at}.near", "A composed shot's camera sees as far as the game's does: near is for a scene's.");
        if (shot.Far != 0)
            yield return ($"{at}.far", "A composed shot's camera sees as far as the game's does: far is for a scene's.");
    }

    /// <summary>A dissolve that's longer than there are pictures for, on either side of it. It's played over as many as there are (<see cref="CinematicShot.Dissolves"/>).</summary>
    private static IEnumerable<(string, string)> DissolveProblems(IReadOnlyList<CinematicShot> shots)
    {
        var plays = CinematicShot.Dissolves(shots);
        for (var i = 0; i < shots.Count; i++)
        {
            var (at, wants, its) = ($"shots[{i}].dissolve", shots[i].Dissolve, shots[i].Pictures());
            if (wants < 0)
                yield return (at, "A dissolve is as many ticks as it takes. Leave it out for a cut.");
            if (wants <= plays[i])
                continue;
            var before = i == 0 ? 0 : shots[i - 1].Pictures();
            var why = its == plays[i] ? $"the shot itself has only {its} pictures"
                : plays[i - 1] == 0 ? $"the shot before it has only {before} pictures, and is to be seen first"
                : $"the shot before it has only {plays[i]} of its {before} pictures left once it has dissolved in itself";
            yield return (at, string.Create(CultureInfo.InvariantCulture, $"It's to dissolve in over {wants} ticks, and {why}, so it's {(plays[i] == 0 ? "a cut" : $"played over {plays[i]}")}. Make the dissolve shorter, or that shot longer."));
        }
    }

    private static IEnumerable<(string, string)> SoundProblems(CinematicShot shot, int i, PluginSet set)
    {
        var its = shot.Shot is { } id ? set.TryGet<ShotRecord>(id) : null;
        foreach (var (sound, n) in (shot.Sounds ?? []).Select((s, n) => (s, n)))
        {
            var at = $"shots[{i}].sounds[{n}]";
            if (sound.Start < 0)
                yield return ($"{at}.start", "A sound begins with its shot at the soonest. For one that's heard before the cut, give it to the shot before.");
            else if (sound.Start > shot.Pictures())
                yield return ($"{at}.start", string.Create(CultureInfo.InvariantCulture, $"It's never heard: it's to begin at tick {sound.Start}, and the shot's last picture is at {shot.Pictures()}."));
            if (sound.Length < 1)
                yield return ($"{at}.length", "A sound goes on for a tick at the least. Left out, it plays once, for as long as it lasts.");
            if (sound.Volume is { } volume && volume is not (>= 0 and <= 1))
                yield return ($"{at}.volume", "It's a share, from 0 for silence to 1 for as loud as the game's own sounds are.");
            if (sound.FadeIn < 0)
                yield return ($"{at}.fadeIn", "It comes in over so many ticks, or none.");
            if (sound.FadeOut < 0)
                yield return ($"{at}.fadeOut", "It dies away over so many ticks, or none.");
            if (sound.Length is { } length && length >= 1 && (long)Math.Max(0, sound.FadeIn) + Math.Max(0, sound.FadeOut) > length)
                yield return (at, string.Create(CultureInfo.InvariantCulture, $"It's never as loud as it's to be: it comes in and dies away over {(long)Math.Max(0, sound.FadeIn) + Math.Max(0, sound.FadeOut)} ticks, and goes on for {length}."));
            if (shot.Shot is null)
            {
                foreach (var (field, isSaid) in new[] { ("on", sound.On is not null), ("position", sound.Position is not null) })
                {
                    if (isSaid)
                        yield return ($"{at}.{field}", "Only a shot you compose has a place for a sound to come from. In one of the game's it's heard everywhere the same.");
                }
                continue;
            }
            if (sound.On is { } who && its is not null && its.Cast.All(m => m.Key != who))
                yield return ($"{at}.on", NoOneCalled(who, its));
            if (sound.Position is { } p && !IsFinite(p))
                yield return ($"{at}.position", "A position is three ordinary numbers.");
        }
    }

    private static IEnumerable<(string, string)> PlaceProblems(ShotPlace place)
    {
        if (place.Chunk is null && place.Scene is null)
            yield return ("place", "It has to be somewhere: a chunk of the map, or a scene by itself.");
        if (place is { Chunk: not null, Scene: not null })
            yield return ("place.scene", "It's in a chunk or in a scene, not both.");
        if (place.Hour is < 0 or > 24 or float.NaN)
            yield return ("place.hour", "An hour is from 0, midnight, to 24.");
        if (place.Chunk is null && place.Scene is not null)
        {
            if (place.Hour is not null)
                yield return ("place.hour", "A scene by itself has no sky, so no time of day.");
            if (place.Weather is not null)
                yield return ("place.weather", "A scene by itself has no sky, so no weather.");
        }
    }

    private static IEnumerable<(string, string)> SupposedProblems(ShotRecord shot)
    {
        foreach (var flag in (shot.Supposes ?? new Dictionary<RecordId, bool>()).Keys.Where(f => f.Namespace == RecordId.BaseNamespace && f.Key is "0" or "1"))
            yield return ($"supposes.{flag}", $"{flag} is always {(flag.Key == "0" ? "clear" : "set")}, so nothing else can be supposed of it.");
    }

    private static IEnumerable<(string, string)> MemberProblems(ShotMember member, ShotRecord shot, PluginSet set)
    {
        var at = $"cast[{member.Key}]";
        if (string.IsNullOrWhiteSpace(member.Key))
            yield return ($"{at}.key", "Everyone in the cast needs a key to be called by, such as \"oriana\".");
        if (member.Entity is null && member.Model is null)
            yield return (at, $"It doesn't say who or what {member.Key} is: an entity, or the model of a thing.");
        if (member is { Entity: not null, Model: not null })
            yield return ($"{at}.model", "It's an entity or a model, not both.");
        if (member.Scale is { } scale && !(scale > 0))
            yield return ($"{at}.scale", "Its scale is above 0: 1 is its own size.");
        if (member is { Flies: true, Entity: null, Model: not null })
            yield return ($"{at}.flies", "Only an entity flies: a model is always where it's put.");
        if (!member.Path.Any(k => k.Position is not null))
            yield return ($"{at}.path", $"Nothing says where {member.Key} is: its path needs a position.");
        foreach (var key in member.Path)
        {
            if (key.Position is null && key.Facing is null)
                yield return ($"{at}.path[{key.Tick}]", "It says neither where they are nor which way they face.");
            if (key.Position is { } p && !IsFinite(p))
                yield return ($"{at}.path[{key.Tick}].position", "A position is three ordinary numbers.");
            if (key.Facing is { } way && !(new Vector2(way.X, way.Z).Length() > 1e-6f))
                yield return ($"{at}.path[{key.Tick}].facing", "It has to point somewhere across the ground, as [0, 0, 1] does.");
        }

        // What it's drawn by, where that can be known: whoever has a place in the party can be anyone.
        var actor = member.Model is { Type: RecordTypes.Actor } model ? model : null as RecordId?;
        if (member.Entity is { Type: RecordTypes.Entity } entity && set.Contains(entity))
        {
            actor = set.TryGet<DbRecord>(entity)?.Body?.Actor;
            if (actor is null)
                yield return ($"{at}.entity", $"{entity} has no body, so there's nothing to draw.");
        }
        foreach (var problem in CueProblems(member, at, actor, set))
            yield return problem;
        foreach (var hold in member.Holds ?? [])
        {
            if (member.Model is { Type: RecordTypes.Scene })
                yield return ($"{at}.holds[{hold.Tick}]", "A scene has no hands to hold anything in: only an entity or an actor has.");
            else if (hold.Item is { } item && set.TryGet<ItemRecord>(item) is { Model: null })
                yield return ($"{at}.holds[{hold.Tick}].item", $"{item} has no model, so it can't be seen in a hand.");
            if (hold.Scale <= 0)
                yield return ($"{at}.holds[{hold.Tick}].scale", ScriptOp.ActorHold.NoSize);
        }
        foreach (var look in member.Looks ?? [])
        {
            var its = $"{at}.looks[{look.Tick}]";
            if (member.Model is { Type: RecordTypes.Scene })
                yield return (its, "A scene has no head to turn: only an entity or an actor has.");
            else if (look is not { At: null, Position: null, Turn: 0, Nod: 0, Tilt: 0 } && actor is { } drawn && set.TryGet<ActorRecord>(drawn) is { } record && set.FindAsset(record.Scene, "glb") is not null && SceneHead.For(set, record) is null)
                yield return (its, $"No part of {drawn} can be told to be a head. If one is, its record can say so, by look.head.");
            if (look is { At: not null, Position: not null })
                yield return (its, "They look at one of the cast or at a spot: one of the two.");
            if (look.At is { } who && (who == member.Key || shot.Cast.All(m => m.Key != who)))
                yield return ($"{its}.at", who == member.Key ? "They can't look at themselves." : $"There's no one called {who} in the cast.");
            if (look.Position is { } spot && !IsFinite(spot))
                yield return ($"{its}.position", "A position is three ordinary numbers.");
            if (look.Ticks < 0)
                yield return ($"{its}.ticks", "Coming to look at something takes 0 ticks or more.");
            if (look is { EyesOnly: true, Tilt: not 0 })
                yield return ($"{its}.tilt", ScriptOp.ActorLook.NoTilt);
        }
        foreach (var face in member.Expressions ?? [])
        {
            var its = $"{at}.expressions[{face.Tick}]";
            if (member.Model is { Type: RecordTypes.Scene })
                yield return (its, "A scene has no face: only an entity or an actor has.");
            if (face.Strength is < 0 or > 1 or float.NaN)
                yield return ($"{its}.strength", ScriptOp.ActorExpress.NoStrength);
            if (face.Ticks < 0)
                yield return ($"{its}.ticks", ScriptOp.ActorExpress.NoTime);
        }
    }

    private static IEnumerable<(string, string)> CueProblems(ShotMember member, string at, RecordId? actor, PluginSet set)
    {
        var played = actor is { } a ? set.TryGet<ActorRecord>(a) : null;
        HashSet<RecordId>? clips = null;
        foreach (var cue in member.Cues ?? [])
        {
            var its = $"{at}.cues[{cue.Tick}]";
            if (member.Model is { Type: RecordTypes.Scene } scene)
            {
                if (cue.Request is not null)
                    yield return ($"{its}.request", "Only an entity or an actor takes a request: a scene's cue names an animation.");
                if (cue.Animation is not { } animation)
                    yield return ($"{its}.animation", "It doesn't say which of the scene's animations to play.");
                else if (set.SceneFile(scene) is { } file && !(clips ??= AnimationsOf(file)).Contains(animation))
                    yield return ($"{its}.animation", $"{scene} has no {animation}.");
                if (cue.Carries is not null)
                    yield return ($"{its}.carries", "A scene is never carried: its animation moves it about where it's put. Only an entity or an actor is.");
                continue;
            }
            if (cue.Animation is not null)
                yield return ($"{its}.animation", "Only a scene plays an animation by its name: an entity or an actor is asked for a request.");
            if (cue.Request is not { } request)
                yield return ($"{its}.request", "It doesn't say what they do: a request, such as aidyn:request/4 to talk.");
            else if (played is not null && set.TryGet<RequestRecord>(request) is not null && !set.CanPlay(played, Requests.Number(request)))
                yield return ($"{its}.request", $"{member.Key} can't do that: {played.Id} has no animation for {request}.");
        }
    }

    /// <summary>The animations a scene's file has.</summary>
    private static HashSet<RecordId> AnimationsOf(SceneFile file)
    {
        try
        {
            using var asset = SceneAsset.Parse(file.Read());
            return [.. asset.Animations];
        }
        catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException)
        {
            // Its file is a problem of its own.
            return [];
        }
    }

    private static IEnumerable<(string, string)> CameraProblems(ShotRecord shot)
    {
        var path = shot.Camera.Path;
        // A move is all of what a camera needs, and the keys beside it wait till it's gone.
        var hasMove = shot.Camera.Move is not null;
        if (!hasMove && shot.Camera.MoveStart is not null)
            yield return ("camera.moveStart", "It says when the camera's move begins, and there's none: name one in move.");
        if (!hasMove && !path.Any(k => k.Position is not null))
            yield return ("camera.path", "Nothing says where the camera is: one of its keys needs a position.");
        if (!hasMove && !path.Any(k => k.Aim is not null || k.AimAt is not null))
            yield return ("camera.path", "Nothing says what the camera looks at: one of its keys needs an aim, or someone to aimAt.");
        foreach (var key in path)
        {
            var at = $"camera.path[{key.Tick}]";
            if (key is { Position: null, Aim: null, AimAt: null, Fov: null, Roll: null } && !key.Cut)
                yield return (at, "It says nothing of the camera.");
            if (key is { Aim: not null, AimAt: not null })
                yield return ($"{at}.aimAt", "It's aimed at a spot or at someone, not both.");
            if (key.AimAt is { } who && shot.Cast.All(m => m.Key != who))
                yield return ($"{at}.aimAt", NoOneCalled(who, shot));
            if (key.Fov is { } fov && !(fov is >= NarrowestFov and <= WidestFov))
                yield return ($"{at}.fov", string.Create(CultureInfo.InvariantCulture, $"A camera sees from {NarrowestFov} to {WidestFov} degrees from top to bottom."));
            if (key.Position is { } p && !IsFinite(p) || key.Aim is { } q && !IsFinite(q))
                yield return (at, "A place is three ordinary numbers.");
        }
    }

    /// <summary>The most a camera is turned by a shake, in degrees, and the most times it swings in a second: any quicker, and it's no swing that's seen but a blur of ticks.</summary>
    private const float StrongestShake = 30, QuickestShake = 10;

    private static IEnumerable<(string, string)> ShakeProblems(ShotRecord shot)
    {
        foreach (var shake in shot.Camera.Shakes ?? [])
        {
            var at = $"camera.shakes[{shake.Tick}]";
            if (shake.Length < 1)
                yield return ($"{at}.length", "A shake lasts for a tick at the least.");
            else if (shake.Tick + shake.Length <= 1)
                yield return (at, string.Create(CultureInfo.InvariantCulture, $"It's over at tick {shake.Tick + shake.Length - 1}, before the shot's first picture, so nothing of it is seen."));
            if (!(shake.Strength is > 0 and <= StrongestShake))
                yield return ($"{at}.strength", string.Create(CultureInfo.InvariantCulture, $"A shake turns the view by more than 0 degrees, and by {StrongestShake} at the most."));
            if (shake.Speed is { } speed && !(speed is > 0 and <= QuickestShake))
                yield return ($"{at}.speed", string.Create(CultureInfo.InvariantCulture, $"A shake swings more than 0 times in a second, and {QuickestShake} at the most."));
        }
    }

    private static IEnumerable<(string, string)> EffectProblems(ShotEffect effect, ShotRecord shot, PluginSet set)
    {
        var at = $"effects[{effect.Key}]";
        if (string.IsNullOrWhiteSpace(effect.Key))
            yield return ($"{at}.key", "Every effect needs a key to be called by, such as \"hearth\".");
        if (effect.On is null && effect.Position is null)
            yield return (at, $"Nothing says where {effect.Key} is: it needs a position, or someone or something of the cast to be on.");
        if (effect.Position is { } p && !IsFinite(p))
            yield return ($"{at}.position", "A position is three ordinary numbers.");
        if (effect.Tick < -3600)
            yield return ($"{at}.tick", "An effect begins no longer than a minute, 3600 ticks, before the shot.");
        foreach (var (field, who) in new[] { ("on", effect.On), ("toward", effect.Toward) })
        {
            if (who is not null && shot.Cast.All(m => m.Key != who))
                yield return ($"{at}.{field}", NoOneCalled(who, shot));
        }
        if (effect.Length is { } length)
        {
            if (length < 1)
                yield return ($"{at}.length", "An effect goes on for a tick at the least. Left out, it plays once.");
            else if (effect.Tick + length <= 1)
                yield return (at, string.Create(CultureInfo.InvariantCulture, $"It's over at tick {effect.Tick + length - 1}, before the shot's first picture, so nothing of it is seen but what's still in the air."));
        }
        if (effect.Scale is { } scale && !(scale > 0 && float.IsFinite(scale)))
            yield return ($"{at}.scale", "Its scale is above 0: 1 is its own size.");
        if (effect.Part is not null && effect.Effect.Type != RecordTypes.Explosion)
            yield return ($"{at}.part", "Only an explosion has parts.");
        if (effect.Effect.Type == RecordTypes.Actor && set.TryGet<ActorRecord>(effect.Effect) is { } actor && !set.CanPlay(actor, CastRequest))
            yield return ($"{at}.effect", $"{effect.Effect} plays nothing: an effect's actor has an animation for aidyn:request/{CastRequest}, as a spell's has.");
        if (effect.Effect.Type == RecordTypes.Emitters && set.TryGet<EmittersRecord>(effect.Effect) is { Emitters: var emitters } && !emitters.Any(e => e is { Lifetime: >= 1, ParticleLifetime: >= 1 }))
            yield return ($"{at}.effect", $"{effect.Effect} has nothing in it that gives off any particles: an emitter needs a lifetime and a particleLifetime.");
    }

    /// <summary>The request that a spell's actor plays, and starts its emitters for.</summary>
    private const int CastRequest = 5;

    private static string NoOneCalled(string who, ShotRecord shot) => $"There's no one called \"{who}\" in the cast{(shot.Cast.Count == 0 ? "" : $", which has {string.Join(", ", shot.Cast.Select(m => $"\"{m.Key}\""))}")}.";

    private static IEnumerable<(string, string)> WeatherProblems(ShotRecord shot, PluginSet set)
    {
        if (shot.Weather is not { } weather || weather is { Path.Count: 0, Lightning: null or { Count: 0 } })
            yield break;
        if (shot.Place.Chunk is null)
        {
            if (shot.Place.Scene is not null)
                yield return ("weather", "A scene by itself has no sky, so no weather.");
            yield break;
        }
        // Where the terrain has none, nothing of the weather is drawn in the game either.
        if (set.TryGet<ChunkRecord>(shot.Place.Chunk.Value) is { Terrain: var terrain } && set.TryGet<TerrainRecord>(terrain) is { SkyDrawn: false })
            yield return ("weather", $"{shot.Place.Chunk} has no sky over it, so nothing falls there, no wind's seen and no lightning strikes: it's inside or under ground.");
        foreach (var stroke in weather.Lightning ?? [])
        {
            if (stroke.Thunder < 0)
                yield return ($"weather.lightning[{stroke.Tick}].thunder", "Thunder comes with its lightning or after it, by so many ticks. Leave it out for thunder that's near.");
        }
        foreach (var key in weather.Path)
        {
            var at = $"weather.path[{key.Tick}]";
            if (key is { Weather: null, Hard: null, Fog: null, Wind: null, WindToward: null, Gusts: null } && !key.Cut)
                yield return (at, "It says nothing of the weather.");
            foreach (var (field, share) in new[] { ("fog", key.Fog), ("wind", key.Wind), ("gusts", key.Gusts) })
            {
                if (share is { } its && its is not (>= 0 and <= 1))
                    yield return ($"{at}.{field}", "It's a share, from 0 for none to 1 for the most there is.");
            }
            if (key.Hard is { } hard && hard is not (>= 0 and <= ShotWeatherKey.Hardest))
                yield return ($"{at}.hard", "How hard it falls is from 0 for nothing to 4: 1 is the game's hardest.");
            if (key.WindToward is { } way && !(new Vector2(way.X, way.Z).Length() > 1e-6f && IsFinite(way)))
                yield return ($"{at}.windToward", "It has to point somewhere across the ground, as [0, 0, 1] does.");
            if (key.Hard > 0 && (key.Weather ?? weather.Path.Where(k => k.Weather is not null && k.Tick < key.Tick).MaxBy(k => k.Tick)?.Weather ?? shot.Place.Weather ?? ShotWeather.Clear) is ShotWeather.Clear or ShotWeather.Fog)
                yield return ($"{at}.hard", "Nothing falls there for it to be how hard: its weather is neither rain nor snow.");
        }
    }

    /// <summary>What's keyed after the shot is over, by the longest that any cinematic plays it for.</summary>
    private static IEnumerable<(string, string)> PastTheEnd(ShotRecord shot, PluginSet set)
    {
        if (LengthOf(shot.Id, set) is not { } length)
            yield break;
        foreach (var (path, tick) in Ticks(shot))
        {
            if (tick > length)
                yield return (path, string.Create(CultureInfo.InvariantCulture, $"It's at tick {tick}, and the shot is over at {length}."));
        }
        if (shot.Camera.Move is not { } id || CameraMove.For(set, id) is not { } move)
            yield break;
        var (at, starts) = (shot.Camera.MoveStart is null ? "camera.move" : "camera.moveStart", shot.Camera.MoveStart ?? move.Begins);
        if (starts > length)
            yield return (at, string.Create(CultureInfo.InvariantCulture, $"The move begins at tick {starts}{(shot.Camera.MoveStart is null ? ", as its file has it" : "")}, and the shot is over at {length}: moveStart says when it's to begin."));
        else if (move.Length > 1 && starts + move.Length <= 1)
            yield return (at, string.Create(CultureInfo.InvariantCulture, $"The move is over at tick {starts + move.Length - 1}, before the shot's first picture, so nothing of it is seen: moveStart says when it's to begin."));
    }

    /// <summary>How long the longest of the cinematics' shots that play one is, or null where none does. As JSON, as one that can't be read is a problem of its own.</summary>
    private static int? LengthOf(RecordId shot, PluginSet set)
    {
        int? longest = null;
        foreach (var id in set.IdsOf(RecordTypes.Cinematic))
        {
            foreach (var its in (set.GetJson(id)?["shots"] as JsonArray ?? []).OfType<JsonObject>())
            {
                if (its["shot"] is JsonValue named && named.TryGetValue(out string? text) && text == shot.ToString() && its["length"] is JsonValue value && value.TryGetValue(out int length))
                    longest = Math.Max(longest ?? 0, length);
            }
        }
        return longest;
    }

    private static IEnumerable<(string Path, int Tick)> Ticks(ShotRecord shot)
    {
        foreach (var member in shot.Cast)
        {
            var at = $"cast[{member.Key}]";
            foreach (var key in member.Path)
                yield return ($"{at}.path[{key.Tick}]", key.Tick);
            foreach (var cue in member.Cues ?? [])
                yield return ($"{at}.cues[{cue.Tick}]", cue.Tick);
            foreach (var hold in member.Holds ?? [])
                yield return ($"{at}.holds[{hold.Tick}]", hold.Tick);
            foreach (var look in member.Looks ?? [])
                yield return ($"{at}.looks[{look.Tick}]", look.Tick);
            foreach (var face in member.Expressions ?? [])
                yield return ($"{at}.expressions[{face.Tick}]", face.Tick);
        }
        foreach (var key in shot.Camera.Path)
            yield return ($"camera.path[{key.Tick}]", key.Tick);
        foreach (var shake in shot.Camera.Shakes ?? [])
            yield return ($"camera.shakes[{shake.Tick}]", shake.Tick);
        foreach (var effect in shot.Effects ?? [])
            yield return ($"effects[{effect.Key}].tick", effect.Tick);
        foreach (var key in shot.Weather?.Path ?? [])
            yield return ($"weather.path[{key.Tick}]", key.Tick);
        foreach (var stroke in shot.Weather?.Lightning ?? [])
            yield return ($"weather.lightning[{stroke.Tick}]", stroke.Tick);
    }

    private static bool IsFinite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
