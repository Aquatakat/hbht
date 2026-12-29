using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Editor;

/// <summary>
/// What a scene's or an actor's picture is drawn from: its files, and how it's to stand. Two that are equal draw the same picture from the same files, so it's how the editor tells that a change left one
/// as it was.
/// </summary>
/// <param name="Scene">The scene.</param>
/// <param name="File">Its file, with the mods' animations that play on it.</param>
/// <param name="Animation">The animation it stands in, by its name in the file, or null for the file's first.</param>
/// <param name="Actor">The actor it stands as: itself, or for a scene, the first that has it. Null for a scene of no actor's.</param>
/// <param name="Head">The file of the head to put on it, and <paramref name="Locator"/> where.</param>
/// <param name="IsSomeone">Whether it's an entity's body, to look in the face.</param>
/// <param name="HasCamera">Whether it's a cinematic's or the title's, which is seen through its own camera.</param>
/// <param name="Emitters">What it gives off, or null for nothing.</param>
/// <param name="Textures">What mods have in place of the game's textures, some of which it may have.</param>
public sealed record ModelPicture(RecordId Scene, SceneFile File, string? Animation, ActorRecord? Actor, string? Head, int Locator, bool IsSomeone, bool HasCamera, EmittersRecord? Emitters, ReplacedTextures Textures)
{
    /// <summary>The way pictures are drawn, counted up as that's changed, so that the ones that were kept are drawn again.</summary>
    public const int Way = 1;

    /// <summary>What a scene's or an actor's picture is drawn from, or null for one with no file, or something that's neither.</summary>
    public static ModelPicture? Of(PluginCatalog catalog, RecordId id)
    {
        var plugins = catalog.Plugins;
        var uses = catalog.ReferencesTo(id);
        ActorRecord? actor = null;
        if (id.Type == RecordTypes.Actor)
            actor = plugins.TryGet<ActorRecord>(id);
        else if (id.Type == RecordTypes.Scene && uses.FirstOrDefault(r => r.From.Type == RecordTypes.Actor && r.Path == "scene") is { } of)
            // One with another in its place stands as that, and not by the scene it had.
            actor = plugins.TryGet<ActorRecord>(of.From) is { } its && its.Scene == id ? its : plugins.ActorAsWritten(of.From);
        var scene = id.Type == RecordTypes.Scene ? id : actor?.Scene;
        if (scene is not { } s || plugins.SceneFile(s) is not { } file)
            return null;
        var state = actor?.StateAt(actor.InitialState);
        var head = id.Type == RecordTypes.Actor && actor?.Head is { } h && plugins.FindAsset(h.Scene, "glb") is { } headFile ? (File: headFile, h.Locator) : (null, 0);
        var shot = uses.FirstOrDefault(r => r.From.Type is RecordTypes.Cinematic or RecordTypes.Title);
        var animation = state is not null ? SceneNames.Animation(state.Animation)
            : shot is { From.Type: RecordTypes.Cinematic } ? plugins.TryGet<CinematicRecord>(shot.From)?.Shots.FirstOrDefault(c => c.Scene == s)?.Animation is { } c ? SceneNames.Animation(c) : null : null;
        return new ModelPicture(s, file, animation, actor, head.Item1, head.Item2, actor is not null && catalog.ReferencesTo(actor.Id).Any(r => r.From.Type == RecordTypes.Entity), shot is not null,
            plugins.TryGet<EmittersRecord>(EmittersRecord.IdOf(s)), plugins.ReplacedTextures);
    }

    /// <summary>
    /// What the picture is kept by: what's in the files, not where they are or when they came, so that the same model imported again has the one it had. A larger one is kept beside it.
    /// </summary>
    /// <param name="size">How large it's drawn (<see cref="PictureSizes.Had"/>).</param>
    public string Key(byte[] scene, byte[]? head, int size = PictureSizes.Small)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes($"{Way} {Animation} {Actor?.RootTransform} {Locator} {IsSomeone} {HasCamera} {scene.Length} {head?.Length}\n{(Emitters is null ? "" : JsonSerializer.Serialize(Emitters, PluginJson.Options))}\n"));
        hash.AppendData(scene);
        hash.AppendData(head ?? []);
        foreach (var texture in Textures.In(scene).Concat(Textures.In(head ?? [])))
            hash.AppendData(System.IO.File.ReadAllBytes(texture));
        return Convert.ToHexStringLower(hash.GetHashAndReset())[..32] + (size == PictureSizes.Small ? "" : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"_{size}"));
    }
}
