using System.Numerics;
using System.Text.Json;
using HBHT.Core;
using HBHT.Core.Playthrough;
using HBHT.Core.Recording;
using HBHT.Core.Trek;

namespace HBHT.Rom.Tests;

/// <summary>
/// The camera recordings (docs/systems/cameras.md): a session recorded as it's played, here by the headless host, plays again from its tape
/// to the bit, and the camera log reads what the camera does.
/// </summary>
public sealed class SessionTapeTests(Na10Import fixture, ITestOutputHelper output)
{
    private Na10Import.Loaded Data => fixture.Data;

    /// <summary>
    /// Walks round in the camera's frame, the stick's way turning slowly, with now and then a turn of the camera by the second stick, sneaking,
    /// or the stick let go: the things a player does to a camera.
    /// </summary>
    private sealed class Wander : IInputPolicy
    {
        private int _tick;

        public TickInput Next(PlaythroughHost host)
        {
            var t = _tick++;
            var phase = t / 240 % 4;
            if (phase == 3 && t % 240 > 180)
                return TickInput.None;
            var angle = t / 90f;
            var stick = new Vector2(MathF.Sin(angle), MathF.Cos(angle)) * (phase == 1 ? 0.5f : 1);
            var orbit = phase == 2 && t % 240 < 60;
            return new TickInput(new PlayerInput(stick, Sneak: phase == 1 && t % 240 > 200, Orbit: orbit,
                OrbitStick: orbit ? new Vector2(0.7f, -0.1f) : default, Free: orbit), []);
        }
    }

    [Fact]
    public void ANewGamePlayedUnderEnhancedAndRecordedPlaysAgainFromItsTapeToTheBit()
    {
        var root = Path.Combine(Path.GetTempPath(), "hbht-tape-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var recording = SessionRecording.Start(root);
            var playing = SessionSettings.From(new Settings());
            Assert.Equal(Core.Cameras.CameraStyle.Enhanced, playing.TrekCamera);
            var host = PlaythroughHost.NewGame(Data.Set, PlaythroughOptions.Default with { Settings = playing }, recording);
            Assert.Equal(HostRun.Done, host.RunUntilControl(10_000));
            host.Input = new Wander();
            Assert.Equal(HostRun.OutOfTicks, host.RunUntil(_ => false, 3_000));
            recording.Note(host.Session, "bad", "a note for the replay", null);
            host.RunUntil(_ => false, 60);
            recording.Dispose();

            var tape = Assert.Single(SessionTape.Segments(recording.Folder));
            using var log = new StringWriter();
            var result = TapeReplay.Run(Data.Set, tape, log, logEvery: 60);
            output.WriteLine(result.ToString());
            Assert.True(result.Matched, result.ToString());
            Assert.Empty(result.Problems);
            Assert.Equal(result.OnTape, result.Played);
            Assert.Equal(host.Clock.Ticks, result.Played);

            // The log has a line a second, the note among them, each a JSON object of what the camera did.
            var lines = log.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
            Assert.Contains(lines, l => l.Contains("a note for the replay"));
            var trek = lines.Select(l => JsonDocument.Parse(l).RootElement).Where(e => e.TryGetProperty("trek", out _)).ToList();
            Assert.NotEmpty(trek);
            var last = trek[^1];
            output.WriteLine(last.ToString());
            Assert.Equal("trek", last.GetProperty("cam").GetProperty("source").GetString());
            Assert.True(last.GetProperty("trek").TryGetProperty("enhanced", out _));
            Assert.Equal(8, last.GetProperty("cam").GetProperty("walls").GetProperty("room").GetArrayLength());

            // The live log the recording wrote as it played, ten lines a second.
            var live = File.ReadAllLines(SessionTape.File(recording.Folder, 1, SessionTape.LogSuffix));
            Assert.InRange(live.Length, host.Clock.Ticks / SessionRecording.LogEvery, host.Clock.Ticks / SessionRecording.LogEvery + 3);
            Assert.Single(File.ReadAllLines(Path.Combine(recording.Folder, SessionRecording.NotesFile)));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }
}
