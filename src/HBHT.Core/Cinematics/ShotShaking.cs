using System.Numerics;
using HBHT.Plugins.Records;

namespace HBHT.Core.Cinematics;

/// <summary>A shake that's put in as a whole, to be changed after.</summary>
/// <param name="IsThroughout">Whether it's for as long as the shot is, there already as that begins and still there as it's over.</param>
public sealed record ShotShakeKind(string Name, float Strength, float Speed, bool IsThroughout);

/// <summary>
/// How far a composed shot's shakes turn its camera (docs/systems/cinematics.md#a-camera-that-shakes): swings from one side to the other, no two as far, come to rest at each end as something heavy does, with a little of a quicker
/// tremble over them. By the tick alone, from numbers that are always the same, so that a tick that's gone straight to is as playing to it has it, on any machine.
/// </summary>
public static class ShotShaking
{
    /// <summary>How many times one swings there and back in a second, where it doesn't say.</summary>
    public const float UsualSpeed = 2;

    /// <summary>What can be put in, in the order of the keys that do.</summary>
    public static IReadOnlyList<ShotShakeKind> Kinds { get; } =
        [new("Held by hand", 0.6f, 0.4f, true), new("On a ship", 4, 0.2f, true), new("The ground shaking", 2.5f, 4, false)];

    /// <summary>How long one takes to come in at the most, and to die away, in ticks, and what share of one that's short.</summary>
    private const int InMost = 30, OutMost = 120;

    private const float InShare = 0.15f, OutShare = 0.4f;

    /// <summary>How far each way goes at the most, of the strength: up and down, to the sides, and leaning over. The way it looks is never turned by more than the strength.</summary>
    private const float Pitch = 0.85f, Yaw = 0.5f, Roll = 0.5f;

    // How much of a tremble there is over the swings, and how much quicker that is.
    private const float Tremble = 0.18f, TrembleSpeed = 2.7f;

    /// <summary>How many ticks one takes to come in, and to die away.</summary>
    public static (int In, int Out) Ends(int length) => (Math.Clamp((int)(length * InShare), 1, InMost), Math.Clamp((int)(length * OutShare), 1, OutMost));

    /// <summary>When one is to be that's for all of a shot: come in by its first picture, and dying away only after its last.</summary>
    /// <param name="last">The tick of the shot's last picture.</param>
    public static (int Tick, int Length) Throughout(int last) => (1 - InMost, InMost + Math.Max(1, last) + OutMost);

    /// <summary>How much of one there is on a tick, from 0 to 1.</summary>
    public static float ShareAt(ShotShake shake, int tick)
    {
        var at = tick - shake.Tick;
        if (at < 0 || at >= shake.Length)
            return 0;
        var (comes, goes) = Ends(shake.Length);
        return Smooth(Math.Min(1, (at + 1f) / (comes + 1))) * Smooth(Math.Min(1, (shake.Length - at) / (goes + 1f)));
    }

    /// <summary>How far they turn the camera on a tick, in degrees, those that are on together: up (X), to its left (Y), and over to its left (Z).</summary>
    public static Vector3 At(IReadOnlyList<ShotShake>? shakes, int tick)
    {
        var turn = Vector3.Zero;
        foreach (var shake in shakes ?? [])
        {
            if (ShareAt(shake, tick) is not (> 0 and var share))
                continue;
            // A swing is to one side, so there and back is two. Each way goes at a pace of its own, so that they're never seen to go together.
            var swings = (tick - shake.Tick) / 60f * (shake.Speed ?? UsualSpeed) * 2;
            turn += new Vector3(Pitch * Way(swings, 1), Yaw * Way(swings * 0.83f + 0.5f, 2), Roll * Way(swings * 0.61f + 0.25f, 3)) * (shake.Strength * share);
        }
        return turn;
    }

    /// <summary>One way of it, from −1 to 1. The wind's gusts come and go by it too (<see cref="ShotAir"/>).</summary>
    internal static float Way(float swings, int which) => (Swing(swings, which) + Tremble * Swing(swings * TrembleSpeed, which + 8)) / (1 + Tremble);

    private static float Swing(float swings, int which)
    {
        var from = (int)MathF.Floor(swings);
        return float.Lerp(End(from, which), End(from + 1, which), Smooth(swings - from));
    }

    /// <summary>How far one goes before it turns back: half of all it might at the least, to one side and then the other.</summary>
    private static float End(int swing, int which)
    {
        var mixed = unchecked((uint)swing * 0x9E3779B1u ^ (uint)which * 0x85EBCA77u);
        mixed = unchecked((mixed ^ mixed >> 15) * 0xC2B2AE3Du);
        mixed ^= mixed >> 13;
        return ((swing & 1) == 0 ? 1 : -1) * (0.5f + (mixed & 0xFFFF) / 131072f);
    }

    private static float Smooth(float t) => t * t * (3 - 2 * t);
}
