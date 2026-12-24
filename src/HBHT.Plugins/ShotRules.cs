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
        CinematicRecord cinematic => cinematic.Shots.SelectMany(Of).Concat(DissolveProblems(cinematic.Shots)),
        ShotRecord shot => PlaceProblems(shot.Place).Concat(SupposedProblems(shot)).Concat(shot.Cast.SelectMany(m => MemberProblems(m, set))).Concat(CameraProblems(shot)).Concat(ShakeProblems(shot)).Concat(PastTheEnd(shot, set)),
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

    private static IEnumerable<(string, string)> MemberProblems(ShotMember member, PluginSet set)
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
            else if (played is not null && set.TryGet<RequestRecord>(request) is not null && played.StateFor(Requests.Number(request)) is null)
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
                yield return ($"{at}.aimAt", $"There's no one called \"{who}\" in the cast{(shot.Cast.Count == 0 ? "" : $", which has {string.Join(", ", shot.Cast.Select(m => $"\"{m.Key}\""))}")}.");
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
        }
        foreach (var key in shot.Camera.Path)
            yield return ($"camera.path[{key.Tick}]", key.Tick);
        foreach (var shake in shot.Camera.Shakes ?? [])
            yield return ($"camera.shakes[{shake.Tick}]", shake.Tick);
    }

    private static bool IsFinite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
