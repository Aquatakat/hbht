using System.Text.Json.Nodes;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

// A composed shot's camera's shakes (docs/systems/cinematics.md#a-camera-that-shakes).
public sealed partial class ShotEdits
{
    /// <summary>The weakest and the strongest there's any use for, in degrees.</summary>
    private const float WeakestShake = 0.1f, StrongestShake = 30;

    /// <summary>Puts one in, on the nearest tick to its own that has none.</summary>
    /// <returns>The tick.</returns>
    public int AddShake(ShotShake shake)
    {
        var taken = Shakes(Read(Json)).Select(s => s.Tick).ToHashSet();
        while (taken.Contains(shake.Tick))
            shake = shake with { Tick = shake.Tick + 1 };
        Edit($"Shake the camera at {At(shake.Tick)} of {Name}", r =>
        {
            var its = new JsonObject { ["tick"] = shake.Tick, ["length"] = shake.Length, ["strength"] = Number(shake.Strength) };
            SetSpeed(its, shake.Speed);
            PutIn(ShakesOf(r), its);
        });
        return shake.Tick;
    }

    /// <summary>Has one begin at another time, or be longer or shorter.</summary>
    public void TimeShake(int tick, int to, int length)
    {
        if (Shake(tick) is var was && (was.Tick, was.Length) != (to, length))
            Edit($"Have the camera of {Name} shake from {At(to)}, for {At(length)}", r => TimeShake(r, tick, to, length));
    }

    public static void TimeShake(JsonObject record, int tick, int to, int length)
    {
        var shakes = ShakesOf(record);
        var its = Key(shakes, tick);
        shakes.Remove(its);
        its["length"] = Math.Max(1, length);
        PutIn(shakes, its, to);
    }

    /// <summary>Has one be as strong and as quick as this.</summary>
    /// <param name="speed">How often it swings in a second, or null for as often as it does where that isn't said.</param>
    public void SetShake(int tick, float strength, float? speed)
    {
        strength = Math.Clamp(MathF.Round(strength, 2), WeakestShake, StrongestShake);
        if (Shake(tick) is var was && (was.Strength, was.Speed) == (strength, speed))
            return;
        Edit($"Shake the camera at {At(tick)} of {Name} by {strength:0.##}°", r =>
        {
            var its = Key(ShakesOf(r), tick);
            its["strength"] = Number(strength);
            SetSpeed(its, speed);
        });
    }

    /// <summary>Has one be a step stronger or weaker, by about a seventh.</summary>
    public void StepShake(int tick, int steps)
    {
        var was = Shake(tick);
        var to = was.Strength * MathF.Pow(1.15f, steps);
        // Never so little that it's rounded away.
        SetShake(tick, MathF.Abs(to - was.Strength) < 0.05f ? was.Strength + 0.05f * Math.Sign(steps) : MathF.Round(to, to < 1 ? 2 : 1), was.Speed);
    }

    public void CopyShake(int tick, int to) => Edit($"Copy a shake of the camera to {At(to)} of {Name}", r => PutIn(ShakesOf(r), (JsonObject)Key(ShakesOf(r), tick).DeepClone(), to));

    public void RemoveShake(int tick) => Edit($"Take out a shake of the camera at {At(tick)} of {Name}", r =>
    {
        var shakes = ShakesOf(r);
        shakes.Remove(Key(shakes, tick));
        if (shakes.Count == 0)
            r["camera"]!.AsObject().Remove("shakes");
    });

    /// <summary>Where one is in the record, for its fields.</summary>
    public static FieldPath PathOfShake(int tick) => FieldPath.Root.Field("camera").Field("shakes").Element(tick.ToString(System.Globalization.CultureInfo.InvariantCulture), RecordSchema.Find(typeof(ShotCamera), "shakes")!.Keyed!);

    private static IReadOnlyList<ShotShake> Shakes(ShotRecord? shot) => shot?.Camera.Shakes ?? [];

    private ShotShake Shake(int tick) => Shakes(Read(Json)).FirstOrDefault(s => s.Tick == tick) ?? throw new ModEditException("That shake isn't there any more.");

    private static JsonArray ShakesOf(JsonObject record)
    {
        if (record["camera"] is not JsonObject camera)
            record["camera"] = camera = [];
        if (camera["shakes"] is not JsonArray shakes)
            camera["shakes"] = shakes = [];
        return shakes;
    }

    private static void SetSpeed(JsonObject shake, float? speed)
    {
        if (speed is { } swings)
            shake["speed"] = Number(swings);
        else
            shake.Remove("speed");
    }
}
