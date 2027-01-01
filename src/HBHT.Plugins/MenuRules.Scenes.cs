using System.Numerics;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Plugins;

/// <content>What a menu's tracks, transitions, 3D scenes and clips ask (docs/systems/menus.md#tracks).</content>
internal static partial class MenuRules
{
    private sealed partial class Checker
    {
        private const int MostTracks = 32, MostPieces = 64;

        /// <summary>The menu's own tracks, and what sends them and its parts' anywhere.</summary>
        private IEnumerable<(string, string)> Tracks()
        {
            var tracks = menu.Tracks ?? new Dictionary<string, MenuTrack>();
            if (tracks.Count > MostTracks)
                yield return ("tracks", $"A menu has at most {MostTracks} tracks, and this has {tracks.Count}.");
            foreach (var (name, track) in tracks)
            {
                var path = $"tracks.{name}";
                if (!Name().IsMatch(name))
                    yield return (path, $"\"{name}\" can't be a track's name: it's letters, digits and _, starting with a letter.");
                else if (_model.Values.Any(v => !v.IsTrack && v.Name == name) || _model.List(name) is not null)
                    yield return (path, $"\"{name}\" already means something in {_model.What}, so a track can't be called that.");
                if (track.Round is { } round)
                {
                    if (round is < 2 or > MenuRecord.Longest)
                        yield return ($"{path}.round", $"A track goes round in from 2 to {MenuRecord.Longest} ticks, and there are 60 in a second.");
                    if (track.Stops is { Count: > 0 })
                        yield return ($"{path}.stops", $"{name} goes round by itself, so nothing sends it to a stop: take its stops out, or its round.");
                    if ((track.Out ?? track.Back) is not null)
                        yield return ($"{path}.{(track.Out is null ? "back" : "out")}", $"{name} goes round by itself, and a scene plays along a track with stops. One with no track plays its animation over and over.");
                }
                else if (track.Stops is not { Count: > 0 })
                    yield return ($"{path}.stops", $"{name} has nowhere to stop: give it at least one, such as {{ \"shut\": 0, \"open\": 30 }}, or round, for how many ticks it goes round in by itself.");
                foreach (var (stop, at) in track.Stops ?? new Dictionary<string, int>())
                {
                    if (!Name().IsMatch(stop))
                        yield return ($"{path}.stops.{stop}", $"\"{stop}\" can't be a stop's name: it's letters, digits and _, starting with a letter.");
                    else if (at is < 0 or > MenuRecord.Longest)
                        yield return ($"{path}.stops.{stop}", $"A stop is from 0 to {MenuRecord.Longest}, and {stop} is at {at}.");
                }
                foreach (var (field, pieces) in new[] { ("out", track.Out), ("back", track.Back) })
                {
                    if (pieces?.Count > MostPieces)
                        yield return ($"{path}.{field}", $"A track has at most {MostPieces} animations each way.");
                    for (var i = 0; i < pieces?.Count; i++)
                    {
                        if (pieces[i] is { Request: null, Animation: null } or { Request: not null, Animation: not null })
                            yield return ($"{path}.{field}[{i}]", "It plays either what a request asks of an actor or an animation: give it one of request and animation.");
                        if (pieces[i].From < 1)
                            yield return ($"{path}.{field}[{i}].from", "An animation's frames are counted from 1.");
                    }
                }
            }
            foreach (var (name, transition) in menu.Transitions ?? new Dictionary<string, MenuTransition>())
            {
                var path = $"transitions.{name}";
                var known = MenuModels.TransitionsOf(menu.Kind);
                if (menu.Kind == MenuKind.Part)
                    yield return (path, "A part's tracks are sent along by the menu that holds it, in whose transitions they're called by the element's name and the track's, such as scroll.unroll.");
                else if (!known.Contains(name))
                    yield return (path, $"{_model.What[..1].ToUpperInvariant()}{_model.What[1..]} has no transition called \"{name}\". There's {string.Join(", ", known)}.");
                if (transition.Input is < 0 or > MenuTransition.Longest)
                    yield return ($"{path}.input", $"A menu takes presses within {MenuTransition.Longest} ticks of coming up, and there are 60 in a second.");
                foreach (var move in transition.Moves ?? [])
                {
                    var at = $"{path}.moves[{move.Track}]";
                    if (TrackAt(menu, move.Track, MenuRecord.MostDeep) is not { } track)
                    {
                        yield return (at, $"Neither the menu nor a part in it has a track called \"{move.Track}\".{Forms.TypedPath.Likely(move.Track, [.. TracksOf(menu, "", MenuRecord.MostDeep).Take(MenuRecord.MostElements)])}");
                        continue;
                    }
                    foreach (var (field, stop) in new[] { ("to", move.To), ("from", move.From) })
                    {
                        if (stop is not null && track.Stops?.ContainsKey(stop) != true)
                            yield return ($"{at}.{field}", $"{move.Track} has no stop called \"{stop}\".{Forms.TypedPath.Likely(stop, [.. track.Stops?.Keys ?? []])}");
                    }
                    if (move.Wait is < 0 or > MenuTransition.Longest)
                        yield return ($"{at}.wait", $"A track waits from 0 to {MenuTransition.Longest} ticks.");
                    else if (move.To is not null && track.Stops?.TryGetValue(move.To, out var to) == true && move.Wait + (track.Stops.TryGetValue(move.From ?? "", out var from) ? Math.Abs(to - from) : 0) > MenuTransition.Longest)
                        yield return (at, $"It would take more than {MenuTransition.Longest} ticks, ten seconds, which is the most: the menu is open or closed by then wherever its tracks are.");
                }
            }
        }

        /// <summary>A track by its name in a menu: its own, or one of a part's by the elements that hold it.</summary>
        private MenuTrack? TrackAt(MenuRecord of, string name, int deep)
        {
            if (of.Tracks?.TryGetValue(name, out var own) == true)
                return own;
            return deep > 0 && name.IndexOf('.') is > 0 and var dot && PartIn(of, name[..dot]) is { } part ? TrackAt(part, name[(dot + 1)..], deep - 1) : null;
        }

        private IEnumerable<string> TracksOf(MenuRecord of, string prefix, int deep) => (of.Tracks?.Keys ?? []).Select(t => prefix + t)
            .Concat(deep <= 0 ? [] : of.Elements.Keys.SelectMany(e => PartIn(of, e) is { } part ? TracksOf(part, $"{prefix}{e}.", deep - 1) : []));

        private MenuRecord? PartIn(MenuRecord of, string element) =>
            of.Elements.GetValueOrDefault(element)?.Menu is { Type: RecordTypes.Menu } id && set.TryGet<MenuRecord>(id) is { Kind: MenuKind.Part, Elements: not null } part ? part : null;

        /// <summary>An element by its name in a menu, or one of a part's by the elements that hold it, with the menu that has it.</summary>
        private MenuElement? ElementAt(MenuRecord of, string name, int deep)
        {
            if (of.Elements.TryGetValue(name, out var own))
                return own;
            return deep > 0 && name.IndexOf('.') is > 0 and var dot && PartIn(of, name[..dot]) is { } part ? ElementAt(part, name[(dot + 1)..], deep - 1) : null;
        }

        /// <summary>What's wrong with what an element cuts off, and with its 3D scene.</summary>
        private IEnumerable<(string, string)> Scenes(string name, MenuElement e, MenuRows? scope)
        {
            if (e.Clip is { } clip)
            {
                foreach (var (field, side, follows) in new[] { ("left", clip.Left, clip.Follow?.Left), ("top", clip.Top, clip.Follow?.Top), ("right", clip.Right, clip.Follow?.Right), ("bottom", clip.Bottom, clip.Follow?.Bottom) })
                {
                    foreach (var problem in Value(name, $"clip.{field}", side, scope, IsFarOff, far))
                        yield return problem;
                    if (follows is null)
                        continue;
                    var dot = follows.LastIndexOf('.');
                    if (dot <= 0 || ElementAt(menu, follows[..dot], MenuRecord.MostDeep) is not { } holder)
                        yield return ($"clip.follow.{field}", $"\"{follows}\" is no part of a scene here: it's the name of an element with a scene, a dot, and the part's name, such as left_end.roller.");
                    else if (holder.Scene is not { } scene)
                        yield return ($"clip.follow.{field}", $"{follows[..dot]} has no scene, so there's no {follows[(dot + 1)..]} to go by.");
                    else if (NoPart(scene, follows[(dot + 1)..]) is { } none)
                        yield return ($"clip.follow.{field}", none);
                }
            }
            if (e.Screen is { } screen)
            {
                var can = MenuModels.ScreensOf(menu.Kind);
                if (can.Count == 0)
                    yield return ("screen", $"{name} shows one of the game's own screens, which only {string.Join(", ", MenuModels.Used.Where(m => MenuModels.ScreensOf(m.Kind).Count > 0).Select(m => m.What))} and a part in one can.");
                if (scope is not null)
                    yield return ("screen", $"{name} is in a list's row, and there's one of each of the game's screens: put it outside the list.");
                if (!MenuModels.Screens.Any(s => s.Name == screen.Show))
                    yield return ("screen.show", $"The game has no screen called \"{screen.Show}\". There's {string.Join(", ", can.Count > 0 ? can : MenuModels.Screens.Select(s => s.Name))}.");
                else if (can.Count > 0 && !can.Contains(screen.Show))
                    yield return ("screen.show", $"{_model.What[..1].ToUpperInvariant()}{_model.What[1..]} hasn't got the {screen.Show} screen. It has {string.Join(" and ", can)}.");
                foreach (var problem in Value(name, "screen.veil", screen.Veil, scope, n => InRange(n, 0, 1), "from 0 to 1"))
                    yield return problem;
            }
            if (e.Scene is not { } its)
                yield break;
            if (scope is not null)
                yield return ("scene", $"{name} is in a list's row, and a scene is drawn by itself, not for each: put it outside the list.");
            foreach (var (field, bound) in new[] { ("width", e.Width), ("height", e.Height) })
            {
                if ((MenuSize.KindOf(bound) ?? MenuSizeKind.Content) == MenuSizeKind.Content)
                    yield return ("scene", $"{name} shows a scene, which has no size of its own: give {name} a {field}.");
            }
            // One that isn't there is a problem of its own.
            var isActor = its.Of.Type == RecordTypes.Actor;
            foreach (var part in its.Show ?? [])
            {
                if (NoPart(its, part) is { } none)
                    yield return ("scene.show", none);
            }
            if (its.Track is { } track)
            {
                if (menu.Tracks?.ContainsKey(track) != true)
                    yield return ("scene.track", $"{(menu.Kind == MenuKind.Part ? "The part" : "The menu")} has no track called \"{track}\".{Forms.TypedPath.Likely(track, [.. menu.Tracks?.Keys ?? []])}");
                else if (menu.Tracks[track] is { Out: not { Count: > 0 }, Back: not { Count: > 0 } })
                    yield return ("scene.track", $"{track} says no animations for {name} to play along it: give it an out.");
                else if (!isActor && (menu.Tracks[track].Out ?? []).Concat(menu.Tracks[track].Back ?? []).Any(p => p.Request is not null))
                    yield return ("scene.track", $"{track} asks for requests, which only an actor takes, and {its.Of} is a scene: have it name animations.");
                if (its is { Request: not null } or { Animation: not null })
                    yield return (its.Request is not null ? "scene.request" : "scene.animation", $"{name} plays what its track says, so take this out, or the track.");
            }
            else if (its is { Request: not null, Animation: not null })
                yield return ("scene.animation", $"{name} plays either what a request asks or an animation, not both.");
            else if (its.Request is not null && !isActor)
                yield return ("scene.request", $"Only an actor takes requests, and {its.Of} is a scene: give it an animation.");
            if (its.Holds is { } holds)
            {
                if (its.Track is null)
                    yield return ("scene.holds", $"{name} is on no track, so it has no stop to be held at.");
                else if (menu.Tracks?.GetValueOrDefault(its.Track)?.Stops?.ContainsKey(holds.At) == false)
                    yield return ("scene.holds.at", $"{its.Track} has no stop called \"{holds.At}\".{Forms.TypedPath.Likely(holds.At, [.. menu.Tracks[its.Track].Stops!.Keys])}");
                if (holds.While is { } gate)
                {
                    if (Find(gate.Bind, scope) is not { } value)
                    {
                        if (_model.List(gate.Bind) is null)
                            yield return ("scene.holds.while.bind", Unknown(name, gate.Bind, scope, null));
                    }
                    else if (value.IsMoving)
                        yield return ("scene.holds.while.bind", $"{gate.Bind} changes all the time, and what a scene is held by can't.");
                }
            }
            foreach (var problem in Value(name, "scene.x", its.X, scope, IsFarOff, "at most 4096 either way").Concat(Value(name, "scene.turn", its.Turn, scope, IsAngle, angle)))
                yield return problem;
            if (its.Camera is { } camera)
            {
                if (!IsPlace(camera.At) || !IsPlace(camera.Aim ?? default))
                    yield return ("scene.camera", $"A camera and what it looks at are at most {MostAway:0} of the scene's units away.");
                else if (camera.At == (camera.Aim ?? default))
                    yield return ("scene.camera.at", "The camera is where it's looking, so there's no telling which way that is: move one of them.");
                if (!InRange(camera.Fov, 1, 170))
                    yield return ("scene.camera.fov", "A camera sees from 1 to 170 degrees.");
                if (camera.Tall is < 1 or > MenuRecord.MostHeight)
                    yield return ("scene.camera.tall", $"It's from 1 to {MenuRecord.MostHeight} pixels.");
                if (camera.Follow is { } follow)
                {
                    if (NoPart(its, follow.Part) is { } none)
                        yield return ("scene.camera.follow.part", none);
                    foreach (var (field, number) in new[] { ("left", follow.Left), ("right", follow.Right), ("scale", follow.Scale) })
                    {
                        if (number is { } n && !IsFarOff(n))
                            yield return ($"scene.camera.follow.{field}", "It's at most 4096 either way.");
                    }
                }
            }
            if (its.Light?.Lamps is { } lamps)
            {
                if (lamps.Count > MenuLight.MostLamps)
                    yield return ("scene.light.lamps", $"A scene has at most {MenuLight.MostLamps} lamps, and this has {lamps.Count}.");
                for (var i = 0; i < lamps.Count; i++)
                {
                    if (!IsPlace(lamps[i].From) || lamps[i].From == Vector3.Zero)
                        yield return ($"scene.light.lamps[{i}].from", "It's which way the lamp shines from, such as [0, 1, 0] for from above.");
                }
            }
        }

        /// <summary>The furthest anything of a scene's is, in its units.</summary>
        private const float MostAway = 1e5f;

        private static bool IsPlace(Vector3 at) => InRange(at.X, -MostAway, MostAway) && InRange(at.Y, -MostAway, MostAway) && InRange(at.Z, -MostAway, MostAway);

        /// <summary>What to say of a part that a scene hasn't got, or null for one it has or that there's no telling of.</summary>
        private string? NoPart(MenuScene scene, string part)
        {
            var actor = scene.Of.Type == RecordTypes.Actor ? set.TryGet<ActorRecord>(scene.Of) : null;
            if ((actor?.Scene ?? scene.Of) is not { Type: RecordTypes.Scene } id || SceneJoints.For(set, id) is not { All.Count: > 0 } joints)
                return null;
            if (joints.Named(actor?.Parts?.GetValueOrDefault(part) ?? part) is not null)
                return null;
            List<string> names = [.. actor?.Parts?.Keys ?? [], .. joints.All.Values.Where(j => j.Transform != SceneJoints.Root).Select(j => j.Name)];
            return $"{scene.Of} has no part called \"{part}\".{Forms.TypedPath.Likely(part, names)}";
        }
    }

    /// <summary>What an actor's record calls the parts of its model, each of which it has to have.</summary>
    internal static IEnumerable<(string Path, string Message)> OfParts(ActorRecord actor, PluginSet set)
    {
        if (actor.Parts is not { Count: > 0 } parts || SceneJoints.For(set, actor.Scene) is not { All.Count: > 0 } joints)
            yield break;
        foreach (var (name, part) in parts)
        {
            if (!Name().IsMatch(name))
                yield return ($"parts.{name}", $"\"{name}\" can't be a part's name: it's letters, digits and _, starting with a letter.");
            else if (part is null || joints.Named(part) is null)
                yield return ($"parts.{name}", $"{actor.Scene} has no part called \"{part}\".{Forms.TypedPath.Likely(part ?? "", [.. joints.All.Values.Where(j => j.Transform != SceneJoints.Root).Select(j => j.Name)])}");
        }
    }
}
