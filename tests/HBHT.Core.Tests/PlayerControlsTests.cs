using System.Numerics;
using HBHT.Core.Controls;
using HBHT.Core.Trek;

namespace HBHT.Core.Tests;

/// <summary>What the controls mean, read as the runtime reads them (<see cref="PlayerControls.Combine"/>, ADR 0026).</summary>
public class PlayerControlsTests
{
    private static readonly Vector2 Up = new(0, -1), Right = new(1, 0);

    private static PlayerInput Combine(ControlReading read, Settings? settings = null) => PlayerControls.Combine(read, settings ?? new Settings());

    private static ControlReading Reading(Vector2 own = default, Vector2 sharedKeys = default, Vector2 sharedPad = default, Vector2 look = default,
        Vector2 lookPad = default, float turn = 0, Vector2 drag = default, bool hold = false, bool walk = false, bool sneak = false,
        bool mouseSteers = false, bool aiming = false) =>
        new(own, sharedKeys, sharedPad, look, lookPad, turn, drag, hold, walk, sneak, mouseSteers, aiming);

    [Fact]
    public void TheSharedSourcesWalkHimAndStickUpIsPositive()
    {
        var input = Combine(Reading(sharedKeys: Up));
        Assert.Equal(new Vector2(0, 1), input.Stick);
        Assert.False(input.Orbit);
        Assert.True(input.Free);
        Assert.False(input.Locked);
    }

    [Fact]
    public void WhatMovesHimIsHeldToTheStickRim()
    {
        // Move's own and a shared source together are no more than full tilt.
        var input = Combine(Reading(own: Up, sharedKeys: Right));
        Assert.Equal(1, input.Stick.Length(), 5);
        Assert.Equal(input.Stick.X, input.Stick.Y);
        Assert.True(input.Stick.X > 0);
    }

    [Fact]
    public void CameraHoldTurnsTheSharedSourcesFromWalkingToOrbitingAndHoldsHimStill()
    {
        var input = Combine(Reading(sharedKeys: Right, hold: true));
        Assert.Equal(Vector2.Zero, input.Stick);
        Assert.True(input.Orbit);
        Assert.Equal(new Vector2(1, 0), input.OrbitStick);
        Assert.True(input.Held);
        Assert.False(input.Free);
        Assert.True(input.Locked);
    }

    [Fact]
    public void UnderCameraHoldMovesOwnSourceStillWalksHim()
    {
        var input = Combine(Reading(own: Up, sharedPad: Right, hold: true));
        Assert.Equal(new Vector2(0, 1), input.Stick);
        Assert.Equal(new Vector2(1, 0), input.OrbitStick);
        Assert.True(input.Free);
    }

    [Fact]
    public void CameraHoldAloneOrbitsWithoutLockingHim()
    {
        // Held with nothing shared pushed: nothing steers, so he isn't held still.
        var input = Combine(Reading(hold: true));
        Assert.True(input.Orbit);
        Assert.True(input.Free);
        Assert.Equal(Vector2.Zero, input.OrbitStick);
    }

    [Fact]
    public void WalkHoldsTheStickToHalf()
    {
        Assert.Equal(new Vector2(0, 0.5f), Combine(Reading(own: Up, walk: true)).Stick);
        // Under half it's left as it is.
        Assert.Equal(new Vector2(0, 0.3f), Combine(Reading(own: new Vector2(0, -0.3f), walk: true)).Stick);
    }

    [Fact]
    public void SneakIsPassedOn() => Assert.True(Combine(Reading(sneak: true)).Sneak);

    [Fact]
    public void CamerasOwnSourcesAndTurningKeysOrbitWhileHeWalks()
    {
        var input = Combine(Reading(own: Up, look: Up, turn: -1));
        Assert.True(input.Orbit);
        Assert.True(input.Free);
        Assert.Equal(new Vector2(-1, 1), input.OrbitStick);
        Assert.Equal(new Vector2(0, 1), input.Stick);
    }

    [Fact]
    public void InvertCameraYTurnsThePadsLookAndNotWalking()
    {
        var inverted = new Settings { InvertCameraY = true };
        // The pad's own look, and the pad's shared source under Camera Hold, are turned.
        Assert.Equal(new Vector2(0, -1), Combine(Reading(lookPad: Up), inverted).OrbitStick);
        Assert.Equal(new Vector2(0, -1), Combine(Reading(sharedPad: Up, hold: true), inverted).OrbitStick);
        // The keyboard's look isn't, nor is walking by the pad.
        Assert.Equal(new Vector2(0, 1), Combine(Reading(look: Up), inverted).OrbitStick);
        Assert.Equal(new Vector2(0, 1), Combine(Reading(sharedPad: Up), inverted).Stick);
    }

    [Fact]
    public void TheMouseOrbitsByItsSensitivityAndInvertMouseY()
    {
        var drag = new Vector2(10, 20);
        var input = Combine(Reading(drag: drag, mouseSteers: true));
        Assert.True(input.Orbit);
        Assert.Equal(new Vector2(10 * 0.05f, 20 * 0.1f), input.OrbitStick);
        var input2 = Combine(Reading(drag: drag, mouseSteers: true), new Settings { MouseSensitivity = 2, InvertMouseY = true });
        Assert.Equal(new Vector2(10 * (0.05f * 2), 20 * (0.1f * 2 * -1)), input2.OrbitStick);
        // A mouse that doesn't steer, as in the menus, turns nothing.
        Assert.False(Combine(Reading(drag: drag)).Orbit);
    }

    [Fact]
    public void AnAimsFreeCursorTakesTheMouseInsteadOfTheCamera()
    {
        var input = Combine(Reading(drag: new Vector2(128, 256), mouseSteers: true, aiming: true));
        Assert.False(input.Orbit);
        Assert.Equal(Vector2.Zero, input.OrbitStick);
        Assert.Equal(new Vector2(1, -2), input.Aim);
        // Without mouse look the aim takes nothing.
        Assert.Equal(Vector2.Zero, Combine(Reading(drag: new Vector2(128, 0), aiming: true)).Aim);
    }

    [Fact]
    public void LimitLengthIsGodots()
    {
        Assert.Equal(new Vector2(0.6f, 0.8f), PlayerControls.LimitLength(new Vector2(3, 4)));
        Assert.Equal(new Vector2(0.3f, 0.4f), PlayerControls.LimitLength(new Vector2(0.3f, 0.4f)));
        Assert.Equal(Vector2.Zero, PlayerControls.LimitLength(Vector2.Zero));
    }
}
