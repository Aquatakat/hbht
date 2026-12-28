using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;

namespace HBHT.Rom.Tests;

/// <summary>The base plugin's references against what its record types say they refer to (docs/systems/plugins.md#references).</summary>
public sealed class ReferenceImportTests(Na10Import fixture)
{
    [Fact]
    public void EveryReferenceNamesATypeItsFieldAllows()
    {
        var set = fixture.Data.Set;
        var wrong = new List<string>();
        var count = 0;
        foreach (var id in set.Ids.ToList())
        {
            if (RecordTypes.ClassOf(id.Type) is not { } type)
                continue;
            foreach (var reference in RecordSchema.References(set.GetJson(id)!, type))
            {
                count++;
                var targets = reference.Property.Targets ?? [];
                if (!RecordId.TryParse(reference.Text, out var to) || !targets.Contains(to.Type))
                    wrong.Add($"{id} {reference.Path}: {reference.Text}");
            }
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong.Take(50)));
        Assert.True(count > 90_000, $"{count} references");
    }

    /// <summary>
    /// An animation has no file of its own, so validation holds it to its type alone: each is a clip of the scene beside it, as a glTF
    /// animation or a still one (the 13 actors whose Borg6s move nothing, docs/formats/animation.md).
    /// </summary>
    [Fact]
    public void EveryAnimationIsAClipOfItsScene()
    {
        var set = fixture.Data.Set;
        var clips = new Dictionary<RecordId, ActorClips>();
        ActorClips Of(RecordId scene) => clips.TryGetValue(scene, out var c) ? c : clips[scene] = ActorClips.For(set, scene, 0)!;
        var named = set.All<ActorRecord>().SelectMany(a => a.States.Select(s => (a.Scene, s.Animation)))
            .Concat(set.All<CinematicRecord>().SelectMany(c => c.Shots.Select(s => (Scene: s.Scene!.Value, Animation: s.Animation!.Value))))
            .Concat(set.Singleton<TitleRecord>().Flycams.Select(f => (f.Scene, f.Animation)))
            .ToList();
        Assert.True(named.Count > 1_950, $"{named.Count} clips");
        Assert.DoesNotContain(named, n => Of(n.Scene).Clip(n.Animation) is null);
    }
}
