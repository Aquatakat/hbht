using System.Collections.Concurrent;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using HBHT.Rom.Borg;
using HBHT.Rom.Engine;
using HBHT.Rom.Graphics;

namespace HBHT.Rom.Import;

/// <summary>
/// The archive's graphics: actors, every scene as glTF with its particle emitters, and the textures and UI images
/// the engine draws with.
/// </summary>
internal static class GraphicsImporter
{
    /// <summary>
    /// Alaron's actor (<c>BORG7_Alaron</c>) and the head scene the game draws on its locator 3
    /// (<c>some_borg5</c>, <c>Actor::ChangeAppearance</c>). Engine code holds both as literals; see
    /// <c>docs/formats/code-tables.md#the-world</c>.
    /// </summary>
    internal const int AlaronActor = 0x25F9;
    private const int AlaronHead = 0x25AA;

    public static void Import(ImportContext ctx)
    {
        var archive = ctx.Archive;

        ctx.Report("Actors");
        var actorRecords = new List<ActorRecord>();
        foreach (var index in archive.Listings.Where(l => l.Type == BorgType.Actor).Select(l => l.Index).Order())
        {
            var actor = Borg7Actor.Parse(archive.Read(index));
            var scene = Borg6Animation.Parse(archive.Read(actor.States[0].Animation)).Scene;
            actorRecords.Add(new ActorRecord(RecordId.Hex(RecordTypes.Actor, index), RecordId.Hex(RecordTypes.Scene, scene),
                actor.RootTransform, actor.InitialState,
                [.. actor.States.Select(s => new ActorState(RecordId.Hex(RecordTypes.Animation, s.Animation),
                    [.. s.Branches.Select(b => new ActorBranch(b.Request == Requests.Any ? null : Requests.Id(b.Request), b.Chance, b.Interrupts, b.State))]))],
                index == AlaronActor ? new ActorHead(RecordId.Hex(RecordTypes.Scene, AlaronHead), 3) : null));
        }
        ctx.WriteRecords("actors.json", actorRecords);

        ctx.Report("Scenes");
        var animations = ctx.Animations;
        var scenes = archive.Listings.Where(l => l.Type == BorgType.Scene).Select(l => l.Index).ToList();
        // The chunks' seams are welded together, a map set at a time, and a lit scene the zone engine swaps in (ToggledScenes)
        // as its chunk's; every other scene's, on its own.
        var chunkScenes = ctx.Chunks.SelectMany(c => new[] { c.Scene, c.AltScene }).Concat(ctx.Swaps.Select(s => s.Scene)).ToHashSet();
        var chunkWelds = ctx.ChunkWelds;
        // The Overworld's chunk scenes draw nothing over other chunks' cells: it's in the chunks that draw it, or their fills.
        var cuts = ctx.OverworldCuts;
        var done = 0;
        var particleTextures = ctx.ParticleSlots;
        var emitters = new ConcurrentBag<EmittersRecord>();
        Parallel.ForEach(scenes, index =>
        {
            var scene = Borg5Scene.Parse(archive.Read(index));
            var welds = !ctx.Options.WeldSeams ? null
                : chunkScenes.Contains(index) ? chunkWelds.GetValueOrDefault(index)
                : SeamWelds.ForScene(index, scene, archive.Read);
            ctx.WriteAsset(RecordId.Hex(RecordTypes.Scene, index), "glb",
                SceneGltf.Export(scene, archive.Read, index, animations[index].ToList(), welds, cuts.Scenes.GetValueOrDefault(index)));
            if (scene.ParticleEmitters.Count > 0)
                emitters.Add(new EmittersRecord(RecordId.Hex(RecordTypes.Emitters, index), [.. scene.ParticleEmitters.Select(e => Emitter(e, particleTextures))]));
            if (Interlocked.Increment(ref done) % 200 == 0)
                ctx.Report($"Scenes {done}/{scenes.Count}");
        });

        ctx.Report("Fills");
        Parallel.For(0, cuts.Fills.Count, i =>
            ctx.WriteAsset(WorldImporter.FillId(i), "glb", SceneGltf.ExportFill(cuts.Fills[i].Pieces, archive.Read)));

        ctx.WriteRecords("emitters.json", emitters.OrderBy(e => e.Id.Key, StringComparer.Ordinal).ToList());
        ctx.WriteRecords("explosion.json", new[] { Explosion(particleTextures) });

        // Scenes carry their own textures. These are for what the engine draws with a texture
        // alone, such as bodies' shadows and particles. Only the full-size level is kept.
        ctx.Report("Textures");
        var textures = archive.Listings.Where(l => l.Type == BorgType.Texture).Select(l => l.Index).ToList();
        Parallel.ForEach(textures, index =>
            ctx.WriteAsset(RecordId.Hex(RecordTypes.Texture, index), "png", Png.Encode(Borg1Texture.Parse(archive.Read(index)).Decode())));

        // UI images, and the sky gradients the scenery's colours come from.
        ctx.Report("Images");
        var images = archive.Listings.Where(l => l.Type == BorgType.UiImage).Select(l => l.Index).ToList();
        Parallel.ForEach(images, index =>
            ctx.WriteAsset(RecordId.Hex(RecordTypes.Image, index), "png", Png.Encode(Borg8Image.Parse(archive.Read(index)).Decode())));
    }

    /// <summary>The particle texture slot a trapped container's explosion draws its fires and burst with (<c>Explosion.MakeFire</c>, <c>Explosion.Burst</c>).</summary>
    internal const int ExplosionSlot = 2;

    /// <summary>
    /// How a trap hurts: its level × d4 (<c>TrapMenu.Damage</c>), and the levels its menu calls it moderately and very dangerous from
    /// (<c>TrapMenu.InitMenu</c>), literals of 1.0's code.
    /// </summary>
    private static readonly SprungTrap SprungTrap = new(Die: 4, ModerateFrom: 3, VeryFrom: 6);

    /// <summary>
    /// How a trapped container's explosion is drawn: the texture of the slot its emitters name, looked up in the engine's
    /// particle list (<c>partTextInds</c>), the slot a literal of 1.0's <c>Explosion.MakeFire</c> and <c>Explosion.Burst</c>.
    /// </summary>
    internal static ExplosionRecord Explosion(IReadOnlyList<int?> textures) => new(RecordId.Decimal(RecordTypes.Explosion, 0),
        ExplosionSlot < textures.Count && textures[ExplosionSlot] is { } borg1 ? RecordId.Hex(RecordTypes.Texture, borg1) : null, SprungTrap);

    /// <summary>
    /// An emitter as the plugin holds it, with its texture slot looked up in the engine's particle list
    /// (<c>partTextInds</c>). An empty slot leaves it without a texture, which the original would refuse to draw.
    /// </summary>
    internal static ParticleEmitter Emitter(Borg5ParticleEmitter e, IReadOnlyList<int?> textures)
    {
        static HBHT.Plugins.Records.Rgba Rgba(System.Numerics.Vector4 c) =>
            new((byte)MathF.Round(c.X * 255), (byte)MathF.Round(c.Y * 255), (byte)MathF.Round(c.Z * 255), (byte)MathF.Round(c.W * 255));
        static System.Numerics.Vector3 Xyz(System.Numerics.Vector4 v) => new(v.X, v.Y, v.Z);
        var texture = e.Texture >= 0 && e.Texture < textures.Count && textures[e.Texture] is { } borg1 ? RecordId.Hex(RecordTypes.Texture, borg1) : (RecordId?)null;
        return new ParticleEmitter(
            new ParticleLocator(e.Locator.Index, e.Locator.Scene), new ParticleLocator(e.Target.Index, e.Target.Scene),
            e.Flags.HasFlag(ParticleEmitterFlags.ActorRequest) ? Requests.Id(e.Request) : null, e.Flags & ~Borg5ParticleEmitter.UnreadFlag,
            e.Lifetime, e.ParticleLifetime, e.Delay, e.Interval, e.Burst, texture, e.Texture, e.EmitterSpeed,
            e.Position, e.SpawnJitter, e.TargetPosition, e.TargetJitter, e.VelocityJitter,
            Xyz(e.Acceleration), e.Acceleration.W, Xyz(e.AccelerationChange), e.AccelerationChange.W,
            Xyz(e.Acceleration2), e.Acceleration2.W, Xyz(e.Acceleration2Change), e.Acceleration2Change.W,
            e.Direction, e.Speed, e.MinScale, e.MaxScale, e.EndScale, Rgba(e.MinColor), Rgba(e.MaxColor), Rgba(e.FadeColor));
    }
}
