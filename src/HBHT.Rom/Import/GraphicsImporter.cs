using System.Collections.Concurrent;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;
using HBHT.Rom.Borg;
using HBHT.Rom.Engine;
using HBHT.Rom.Graphics;
using HBHT.Rom.Maps;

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
                [.. actor.States.Select((s, n) => new ActorState(n, RecordId.Hex(RecordTypes.Animation, s.Animation),
                    [.. s.Branches.Select(b => new ActorBranch(b.Request == Requests.Any ? null : Requests.Id(b.Request), b.Chance, b.Interrupts, b.State))]))],
                index == AlaronActor ? new ActorHead(RecordId.Hex(RecordTypes.Scene, AlaronHead), 3) : null,
                Parts: index == Engine.PauseMenus.ScrollActor ? Engine.PauseMenus.ScrollParts : null));
        }
        ctx.WriteRecordFiles(RecordTypes.Actor, actorRecords, a => a.Id);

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

        ctx.WriteRecordFiles(RecordTypes.Emitters, emitters, e => e.Id);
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
        WritePlain(MenuImages.PartyTab, MenuImages.PartyTabPlain, PartyMenus.PlainPage);
        WritePlain(MenuImages.WorldTab, MenuImages.WorldTabPlain, WorldMenus.PlainPage);

        void WritePlain(RecordId painted, RecordId plain, PlainImage.Patch[] patches)
        {
            var page = Borg8Image.Parse(archive.Read(painted.HexValue)).Decode();
            // An edited ROM's may be of another size, and is what it is.
            if ((page.Width, page.Height) == (320, 240))
                PlainImage.Apply(page.Pixels, page.Width, page.Height, patches);
            ctx.WriteAsset(plain, "png", Png.Encode(page));
        }
    }

    /// <summary>The particle texture slot a trapped container's explosion draws its fires and burst with (<c>Explosion.MakeFire</c>, <c>Explosion.Burst</c>).</summary>
    internal const int ExplosionSlot = 2;

    /// <summary>
    /// How a trap hurts: its level × d4 (<c>TrapMenu.Damage</c>), and the levels its menu calls it moderately and very dangerous from
    /// (<c>TrapMenu.InitMenu</c>), literals of 1.0's code.
    /// </summary>
    private static readonly SprungTrap SprungTrap = new(Die: 4, ModerateFrom: 3, VeryFrom: 6);

    /// <summary>
    /// The fire that stays, 600 ticks (<c>Containers.Explode</c>'s immediate at <c>0x8000fff0</c>) growing its flames by 1.0
    /// (<c>0x8001000c</c>); and every fire's light, its radius 5.0 (<c>Explosion.Fire</c>'s immediate at <c>0x8001767c</c>), kind 3 (random,
    /// <c>0x8001769c</c>), speed 0.75 s (<c>0x800cdd58</c>), 45 ticks, and colours (0x60, 0, 0, 0) and (0xFF, 0xFF, 0, 0) (<c>0x80017688</c>–<c>0x800176b0</c>).
    /// </summary>
    private static readonly ExplosionFire ExplosionFire = new(Ticks: 600, Growth: 1,
        new ExplosionLight(Radius: 5, LightKind.Random, Period: 45, new Rgba(0x60, 0, 0, 0), new Rgba(0xFF, 0xFF, 0, 0)));

    /// <summary>
    /// The thrown fires: three (<c>Containers.Explode</c>'s loop, <c>0x80010074</c>), 60 ticks (<c>0x80010060</c>), growing their flames by
    /// 0x3EB33333 (0.35, <c>0x80010058</c>), leaving at 0x3D1374BC (0.036, <c>Explosion.Fire</c>, <c>0x80017648</c>) across and 0x3DF5C28F
    /// (0.12, <c>0x8001765c</c>) up.
    /// </summary>
    private static readonly ThrownFires ThrownFires = new(Count: 3, Ticks: 60, Growth: 0.35f, Out: 0.036f, Up: 0.12f);

    /// <summary>
    /// A fire's flames, <c>Explosion.Fire</c>'s arguments to <c>Explosion.MakeFire</c>: 120 ticks (<c>0x800175f0</c>), an interval of −2
    /// (<c>0x800175ec</c>), born within 0.05, rising 0.4 and drifting 0.0025 (<c>0x800175a0</c>–<c>0x800175b4</c>), yellow (1.0 at
    /// <c>0x800cdd50</c>), fading to (0.5, 0, 0, 0) (<c>0x80017560</c>) with up to (0.2, 0.1, 0, 0) of their own (<c>0x8001757c</c>); MakeFire's
    /// lift, 0x387BA882 (<c>0x80017400</c>); and <c>Explosion.SpawnFlame</c>'s scale, 0.1 at <c>0x800cdd3c</c>.
    /// </summary>
    private static readonly ExplosionFlames ExplosionFlames = new(Ticks: 120, PerFrame: 2, Scale: 0.1f, Spread: 0.05f, Rise: 0.4f,
        Drift: 0.0025f, Lift: BitConverter.Int32BitsToSingle(0x387BA882), Color: new FloatColor(1, 1, 0, 1), Fade: new FloatColor(0.5f, 0, 0, 0),
        Warmth: new FloatColor(0.2f, 0.1f, 0, 0));

    /// <summary>
    /// The burst, <c>Containers.Explode</c>'s arguments to <c>Explosion.Burst</c>: 75 (<c>0x800100cc</c>) of 420 ticks (<c>0x80010088</c>) at
    /// 0.04 to 0.06 a tick (<c>0x800cda10</c>, <c>0x800cda14</c>), pulled down by 6/7000 (−, <c>0x800cda18</c>), grey (<c>0x800cda00</c>); Burst's
    /// scale, 0.25 at <c>0x800cdd24</c>; and its light, 120 ticks (<c>0x80016e14</c>) within 10.0 (<c>0x80016e18</c>), kind 1 (alternate), speed
    /// 4.0 s (<c>0x800cdd28</c>), 240 ticks,, from (0xFF, 0x80, 0, 0) to nothing (<c>0x80016ddc</c>–<c>0x80016e08</c>).
    /// </summary>
    private static readonly ExplosionBurst ExplosionBurst = new(Count: 75, Ticks: 420, Scale: 0.25f, Slowest: 0.04f, Fastest: 0.06f,
        Gravity: -BitConverter.Int32BitsToSingle(unchecked((int)0xBA60B1E2)), Color: new FloatColor(0.35f, 0.3f, 0.25f, 1),
        new ExplosionLight(Radius: 10, LightKind.Alternate, Period: 240, new Rgba(0xFF, 0x80, 0, 0), default), LightTicks: 120);

    /// <summary>
    /// How a trapped container's explosion is drawn: the texture of the slot its emitters name, looked up in the engine's
    /// particle list (<c>partTextInds</c>), the slot a literal of 1.0's <c>Explosion.MakeFire</c> and <c>Explosion.Burst</c>; and its fires,
    /// burst and lights, literals of <c>Containers.Explode</c> (<c>0x8000ffe4</c>) and what it calls (docs/systems/map-objects.md#containers).
    /// </summary>
    internal static ExplosionRecord Explosion(IReadOnlyList<int?> textures) => new(RecordId.Decimal(RecordTypes.Explosion, 0),
        ExplosionSlot < textures.Count && textures[ExplosionSlot] is { } borg1 ? RecordId.Hex(RecordTypes.Texture, borg1) : null, SprungTrap,
        ExplosionFire, ThrownFires, ExplosionFlames, ExplosionBurst);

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
            e.Lifetime, e.ParticleLifetime, e.Delay, e.Interval, e.Burst, texture, e.EmitterSpeed,
            e.Position, e.SpawnJitter, e.TargetPosition, e.TargetJitter, e.VelocityJitter,
            Xyz(e.Acceleration), e.Acceleration.W, Xyz(e.AccelerationChange), e.AccelerationChange.W,
            Xyz(e.Acceleration2), e.Acceleration2.W, Xyz(e.Acceleration2Change), e.Acceleration2Change.W,
            e.Direction, e.Speed, e.MinScale, e.MaxScale, e.EndScale, Rgba(e.MinColor), Rgba(e.MaxColor), Rgba(e.FadeColor));
    }
}
