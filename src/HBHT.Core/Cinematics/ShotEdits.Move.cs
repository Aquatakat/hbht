using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

// A composed shot's camera's move, brought in from an artist's program (docs/systems/cinematics.md#a-move-from-blender).
public sealed partial class ShotEdits
{
    // How many keys stand for a move whose shot had none before it.
    private const int KeysOfMove = 5;

    /// <summary>Has the camera go by a move that's just come from an artist's file, which goes into the mod in the same step, in place of the file it had where it's there already.</summary>
    /// <param name="last">The tick of the shot's last picture, or null where nothing plays it yet.</param>
    /// <returns>What there is to say of how it goes with the shot, a sentence each.</returns>
    public IReadOnlyList<string> Bring(RecordId id, ReadMove move, int? last)
    {
        var (camera, its) = (Read(Json)?.Camera, CameraMove.Read(move.File));
        var says = new List<string> { move.Says };
        // One that's brought in again stays where it was put; another begins when its own file has it.
        var start = camera?.Move == id ? camera.MoveStart : null;
        if (last is { } end && (start ?? its.Begins) > end)
        {
            says.Add($"Its file has it begin at {At(start ?? its.Begins)}, after the shot's last picture, so it begins with the shot instead.");
            start = 1;
        }
        if (camera?.Move is { } was && was != id)
            says.Add($"It's in place of {was}, which is still in the mod.");
        else if (camera is { Move: null, Path.Count: > 0 })
            says.Add($"The camera's {(camera.Path.Count == 1 ? "key is" : $"{camera.Path.Count} keys are")} kept, and gone by again once the move is taken out.");
        if (last is { } pictures && Fits((start ?? its.Begins), its.Length, pictures) is { } fits)
            says.Add(fits);
        Edit($"Bring in {id} for the camera of {Name}", r => SetMove(r, id, start), mod => mod.SetAsset(id, move.File));
        return says;
    }

    /// <summary>How a move's length goes with its shot's, in words, or null where they're the same.</summary>
    /// <param name="last">The tick of the shot's last picture.</param>
    public static string? Fits(int start, int length, int last)
    {
        List<string> says = [];
        if (start > 1)
            says.Add($"the camera waits where it begins for {CinematicTimeline.Seconds(start - 1)}");
        else if (start < 0)
            says.Add($"its first {CinematicTimeline.Seconds(1 - start)} aren't seen");
        var end = start + length - 1;
        // A tick or two at the end of a shot is nothing to speak of.
        if (end > last + 3)
            says.Add($"its last {CinematicTimeline.Seconds(end - last)} aren't seen, as the shot is over");
        else if (end < last - 3)
            says.Add($"{(length == 1 ? "the camera stands still" : "the camera stays where it ends")} for the last {CinematicTimeline.Seconds(last - Math.Max(end, 0))}");
        return says.Count == 0 ? null : string.Join(", and ", says) is var all ? $"{char.ToUpperInvariant(all[0])}{all[1..]}." : null;
    }

    private static void SetMove(JsonObject record, RecordId id, int? start)
    {
        Path(record);
        var camera = record["camera"]!.AsObject();
        // With no keys beside it there's nothing to say of them.
        if (camera["path"] is JsonArray { Count: 0 })
            camera.Remove("path");
        camera["move"] = id.ToString();
        camera.Remove("moveStart");
        if (start is { } tick)
            camera["moveStart"] = tick;
    }

    /// <summary>Has the camera's move begin on another tick of the shot, which may be before its first, for one that's come in on.</summary>
    public void StartMove(int tick) => Edit($"Have the camera's move begin at {At(tick)} of {Name}", r => StartMove(r, tick));

    public static void StartMove(JsonObject record, int tick)
    {
        if (record["camera"] is not JsonObject { } camera || camera["move"] is null)
            throw new ModEditException("The camera's move isn't there any more.");
        camera["moveStart"] = tick;
    }

    /// <summary>Has the camera go by its keys again, with its move left in the mod. Where it has none, a few are made of the move.</summary>
    /// <returns>How many were made.</returns>
    public int BackToKeys()
    {
        if (Read(Json)?.Camera is not { Move: { } id } camera)
            throw new ModEditException("The camera goes by its keys already.");
        var made = camera.Path.Any(k => k.Position is not null) && camera.Path.Any(k => k.Aim is not null || k.AimAt is not null) ? [] : CameraMove.For(session.Plugins, id) is { } move ? KeysOf(move, camera.MoveStart ?? move.Begins)
            : throw new ModEditException($"{id} can't be read, and the camera has no keys of its own to go back to. Set its camera's path in the fields.");
        Edit($"Have the camera of {Name} go by keys", r =>
        {
            var path = Path(r);
            foreach (var key in made)
            {
                // One that's there says less, or nothing would have been made.
                if (path.FirstOrDefault(k => TickOf(k) == key.Tick) is { } there)
                    path.Remove(there);
                Set(r, new ShotKeyPlan(key.Tick, null, key.Position, key.Aim, null, key.Fov, key.Roll, true, default));
            }
            var its = r["camera"]!.AsObject();
            its.Remove("move");
            its.Remove("moveStart");
        });
        return made.Count;
    }

    /// <summary>A few keys along a move, from its beginning to its end, one steadily after another.</summary>
    private static List<ShotCameraKey> KeysOf(CameraMove move, int start)
    {
        var (from, to) = (Math.Max(1, start), Math.Max(1, start + move.Length - 1));
        return [.. Enumerable.Range(0, KeysOfMove).Select(i => from + (to - from) * i / (KeysOfMove - 1)).Distinct().Select(tick =>
        {
            var sample = move.At(tick - start);
            var view = ShotView.Of(sample.Place, sample.Turn, sample.Fov);
            var isUsual = move.Samples.All(s => MathF.Abs(s.Fov - ShotPlay.UsualFov) < 0.01f);
            return new ShotCameraKey(tick, ShotSight.Round(view.Eye), ShotSight.Round(view.Aim), Fov: isUsual ? null : MathF.Round(view.Fov, 2), Roll: MathF.Round(view.Roll, 2) is var roll && roll != 0 ? roll : null);
        })];
    }

    /// <summary>What a move is called: its file's name.</summary>
    public static string NameOf(RecordId move) => move.Key;

    /// <summary>What to say where something's to be done to keys that a move is gone by in place of.</summary>
    public static string WhyNoKeys(RecordId move) => $"The camera goes by {NameOf(move)}, which was made in Blender, and not by keys. Change it there and bring it in again, or go back to keys (Delete, with it chosen).";

    /// <summary>The name for a shot's move that's new, by its file's, in the mod's own namespace.</summary>
    public static RecordId SuggestMove(ModSession session, string file) => BringIn.Suggest(session, file, RecordTypes.CameraMove);

    /// <summary>The last tick that a shot has anything to do on, for one that nothing plays yet.</summary>
    public static int LastOfKeys(PluginSet plugins, ShotRecord shot)
    {
        var ticks = shot.Camera.Path.Select(k => k.Tick).Concat(shot.Cast.SelectMany(m => m.Path.Select(k => k.Tick).Concat((m.Cues ?? []).Select(c => c.Tick)).Concat((m.Looks ?? []).Select(l => l.Tick)))).ToList();
        if (shot.Camera.Move is { } id && CameraMove.For(plugins, id) is { } move)
            ticks.Add((shot.Camera.MoveStart ?? move.Begins) + move.Length - 1);
        return Math.Max(300, ticks.DefaultIfEmpty(0).Max());
    }

    /// <summary>The last picture of the longest that any cinematic has of a shot, or null where none plays it.</summary>
    public static int? LastOf(PluginSet plugins, RecordId shot) => UsesOf(plugins, shot).Select(u => (int?)plugins.GetJson(u.Cinematic)!["shots"]![u.Shot]!["length"] - 3).Max() is { } last ? Math.Max(1, last) : null;
}
