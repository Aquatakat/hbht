using System.Globalization;
using System.Numerics;
using HBHT.Core.Events;
using HBHT.Core.MapObjects;
using HBHT.Core.Movement;
using HBHT.Core.Scripts;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;

namespace HBHT.Core.Playtest;

/// <summary>A spot to play from.</summary>
/// <param name="At">In the map set.</param>
/// <param name="HasHeight">Whether the height says which floor is meant, the one nearest it; else it's the highest.</param>
/// <param name="Heading">Which way the player faces, in X and Z.</param>
public sealed record PlaytestSpot(MapSetRecord Set, Vector3 At, bool HasHeight, Vector2 Heading);

/// <summary>Why a play test can't start where it was asked to, as its author should read it.</summary>
public sealed class PlaytestException(string message) : Exception(message);

/// <summary>The game a play test starts from: another, such as the editor's, with the player standing somewhere, and with no cut-scene to sit through at every try but the mod's own.</summary>
/// <param name="Save">What the game loads.</param>
/// <param name="Passed">The cut-scenes passed over as if they'd been seen, as the player stands where they'd start.</param>
/// <param name="Warnings">What went wrong in them, such as in a mod's Lua handler on the game's start, which the game will have no more to say of.</param>
public sealed record PlaytestStart(SaveGame Save, IReadOnlyList<RecordId> Passed, IReadOnlyList<string> Warnings)
{
    /// <summary>Most cut-scenes passed over, one after another, so that some that set each other off end.</summary>
    private const int MostTurns = 20;

    /// <summary>How far from the spot he may come to rest, as beside a wall or on a slope, and still be there.</summary>
    private const float Near = 3;

    /// <summary>Most moves one of them is played for.</summary>
    private const int MostMoves = 5000;

    /// <summary>
    /// The game as it is with the player at a spot, or with none, where it stands: where a new game arrives, for one that stands nowhere yet. He's set down there as trek would, with
    /// the doors and floors that the game's flags say are there. A spot where nobody can stand is a <see cref="PlaytestException"/>.
    /// </summary>
    public static PlaytestStart Of(PluginSet plugins, SaveGame save, PlaytestSpot? spot = null)
    {
        // They're the plugins to be played, whatever it was saved with.
        var game = GameState.Load(plugins, save with { Plugins = [] });
        var warnings = new List<string>();
        game.Lua.Warn = warnings.Add;
        if (game.StartsAsNewGame)
        {
            PassOver(game, GameEvents.GameStarted, null, warnings.Add);
            if (spot is null)
            {
                var (set, name, at) = GameSession.Arrival(plugins, GameSession.NewGame(plugins));
                var (row, column) = ChunkRecord.CellOf(name)!.Value;
                spot = new PlaytestSpot(set, set.Origin(row, column) + at, false, default);
            }
        }
        var passed = spot is null ? [] : Stand(game, spot, warnings.Add);
        return new PlaytestStart(game.Save(), passed, warnings);
    }

    /// <summary>Puts the player at a spot, and returns the cut-scenes passed over there.</summary>
    private static List<RecordId> Stand(GameState game, PlaytestSpot spot, Action<string> warn)
    {
        var ground = new Footing(game.Plugins, spot.Set, game);
        var stand = ground.Under(spot.At, spot.HasHeight ? spot.At.Y : null);
        if (stand.Feet is not { } feet)
            throw new PlaytestException("Nobody can stand there: there's no ground for them.");
        if (stand.Rests is not { } rests)
            throw new PlaytestException("Nobody can stand there: they slide off or fall.");
        if (Vector2.Distance(new(feet.X, feet.Z), new(rests.X, rests.Z)) is > Near and var far)
            throw new PlaytestException(string.Create(CultureInfo.InvariantCulture, $"Nobody can stand there: they slide or are pushed {far:0.#} away."));
        // A save's place is the middle of his sphere, not his feet.
        var (chunk, at) = ground.ChunkAt(rests with { Y = rests.Y + PlayerMotion.RadiusFor(game.LeaderRecord?.Body, spot.Set) }) ?? throw new PlaytestException("No chunk is there to stand in.");
        game.Place = new SavePlace(spot.Set.Id, chunk.Name, at, spot.Heading == default ? GameStart.Facing(0) : Vector2.Normalize(spot.Heading));

        var passed = new List<RecordId>();
        while (ground.MapAt(rests) is { } map && passed.Count < MostTurns && Starting(game, map, at) is { } launch && !passed.Contains(launch.Script.Id))
        {
            passed.Add(launch.Script.Id);
            PlayOut(game, launch);
            PassOver(game, GameEvents.ScriptEnded, launch.Script.Id, warn);
        }
        return passed;
    }

    /// <summary>The cut-scene that would start as the player stands at a place in a chunk, but for one the mods have a hand in, which may be what's being tried.</summary>
    private static CutSceneLaunch? Starting(GameState game, LoadedMap map, Vector3 at) => map.Record.Objects.OfType<ScriptObject>()
        .Where(o => MapObjectUse.Touches(game.Flags, map, at, o))
        .Select(o => (Id: map.Record.ObjectId(o), Object: o)).Where(o => !game.Plugins.IsModded(o.Id) && !game.Plugins.IsModded(o.Object.Plays))
        .Select(o => CutSceneLaunch.Of(game.Plugins, o.Object, o.Id)).FirstOrDefault(l => l is not null);

    /// <summary>
    /// Leaves the game as the cut-scenes an event starts would, a new game's opening among them: its triggers go off, and the cinematics and scripts they play are over at once, with
    /// their flags set and what the scripts do done, the first of their choices taken.
    /// </summary>
    private static void PassOver(GameState game, string name, RecordId? subject, Action<string> warn)
    {
        for (var turns = 0; turns < MostTurns; turns++)
        {
            switch (game.Triggers.Fire(game, name, subject, warn, show: _ => { }, returnTo: _ => { }))
            {
                case ScriptOp.CinematicPlay { Cinematic: var id } when game.Plugins.TryGet<CinematicRecord>(id) is { } cinematic:
                    game.Flags.TrySet(cinematic.Done, true);
                    (name, subject) = (GameEvents.CinematicEnded, id);
                    break;
                case ScriptOp.StartScript { ScriptObject: var from } when ChunkRecord.Find(game.Plugins, from) is ScriptObject staged && CutSceneLaunch.Of(game.Plugins, staged, from) is { } launch:
                    PlayOut(game, launch);
                    (name, subject) = (GameEvents.ScriptEnded, launch.Script.Id);
                    break;
                default:
                    game.Flags.Process();
                    return;
            }
        }
    }

    private static void PlayOut(GameState game, CutSceneLaunch launch)
    {
        var runner = game.RunScript(launch.Script, new Unseen(), launch.Start);
        runner.Start();
        for (var moves = 0; runner.Status != ScriptStatus.Ended && moves < MostMoves; moves++)
        {
            if (runner.Status == ScriptStatus.Waiting && runner.Wait == ScriptWait.Timer)
                runner.Step(int.MaxValue);
            else if (runner.Status == ScriptStatus.Waiting)
                runner.Resume();
            else if (runner.Page is { Choices.Count: > 0 } && runner.Wait != ScriptWait.Player)
                runner.Choose(0);
            else
                runner.Continue();
        }
    }

    private sealed class Unseen : IScriptHost
    {
        public void Cue(ScriptCue cue)
        {
        }
    }
}
