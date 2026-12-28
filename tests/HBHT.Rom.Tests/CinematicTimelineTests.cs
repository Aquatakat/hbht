using HBHT.Core.Cinematics;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>The timelines of the game's own four cinematics (docs/systems/editor.md#a-cinematics-timeline), over NA 1.0's import: that they're what the game shows.</summary>
public sealed class CinematicTimelineTests(Na10Import fixture)
{
    private ModSession Session() => ModSession.New(Path.GetDirectoryName(fixture.Data.Dir)!, new PluginManifest("cuts", "Cuts", "1.0.0", ["aidyn"]));

    /// <summary>Every tick of all four is what a player that's stepped to it has, and the shots begin where the player begins them.</summary>
    [Fact]
    public void EveryTickIsWhatPlayingToItShows()
    {
        var cinematics = Session().Plugins.All<CinematicRecord>(RecordTypes.Cinematic).ToList();
        Assert.Equal(4, cinematics.Count);
        foreach (var cinematic in cinematics)
        {
            var timeline = new CinematicTimeline(cinematic, "Brian");
            var player = new CinematicPlayer(cinematic, "Brian");
            var (starts, began) = (new List<int>(), 0);
            for (var tick = 0; tick < timeline.Length; tick++)
            {
                Assert.False(player.Ended);
                player.Step();
                var now = timeline.At(tick)!.Value;
                if (player.ShotStarted)
                    starts.Add(tick);
                Assert.Equal(player.Drew, now.Drew);
                // The picture, the caption and the fade are the last that were drawn, as they are here.
                Assert.Equal((player.ShotIndex, player.Time, player.Caption, player.Fade), (now.Shot, now.Time, now.Caption, now.Fade));
                Assert.Equal(starts.Count - 1, timeline.ShotAt(tick));
                began = player.MusicStarted ? tick : began;
                Assert.Equal(new CinematicMusic(player.Music, player.Music is null ? 0 : tick - began), timeline.MusicAt(tick));
            }
            Assert.True(player.Ended && timeline.IsWhole);
            Assert.Equal(starts, timeline.Shots.Select(s => s.First));
            // Each draws from its scene's time 2 to its length less 2, with a tick after that draws none.
            Assert.Equal(cinematic.Shots.Select(s => (s.Length - 3, s.Length - 2)), timeline.Shots.Select(s => (s.Drawn, s.Ticks)));
        }
    }

    /// <summary>Of all their captions and fades, only the ending's two that start after their shot's end don't show as they're set.</summary>
    [Fact]
    public void OnlyTheEndingsTwoCaptionsNeverShow()
    {
        var faults = Session().Plugins.All<CinematicRecord>(RecordTypes.Cinematic).Select(c => new CinematicTimeline(c, "Brian"))
            .SelectMany(t => t.Captions.Concat(t.Fades).Where(m => m.Fault != CinematicFault.None).Select(m => (t.Cinematic.Id.Key, m.Shot, m.At, m.Fault)));
        Assert.Equal([("3", 3, 0, CinematicFault.Never), ("3", 3, 1, CinematicFault.Never)], faults);
    }

    /// <summary>Each of the game's captions and fades is put a little later and back, and what's shown moves with it by as much.</summary>
    [Fact]
    public void WhatsMovedShowsWhereItsPut()
    {
        var s = Session();
        foreach (var id in s.Plugins.All<CinematicRecord>(RecordTypes.Cinematic).Select(c => c.Id).ToList())
        {
            var before = new CinematicTimeline(s.Plugins.Get<CinematicRecord>(id), "Brian");
            var edits = new CinematicEdits(s, id);
            var mark = before.Captions.First(c => c.Shot > 0 || before.Cinematic.Shots.Count == 1 || c.At == 0);
            var pick = new CinematicPick(CinematicLane.Captions, mark.Shot, mark.At);
            var timing = CinematicEdits.TimingOf(before.Cinematic, pick);
            var now = edits.Retime(pick, timing with { Start = timing.Start + 7 });
            var after = new CinematicTimeline(s.Plugins.Get<CinematicRecord>(id), "Brian");
            Assert.Equal(mark.First + 7, after.Captions.First(c => (c.Shot, c.At) == now.Place).First);
            Assert.Equal(before.Length, after.Length);
            s.Undo();
            Assert.Equal(before.Moments, new CinematicTimeline(s.Plugins.Get<CinematicRecord>(id), "Brian").Moments);
        }
    }
}
