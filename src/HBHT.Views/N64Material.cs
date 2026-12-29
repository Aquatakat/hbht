using System.Runtime.CompilerServices;
using System.Text.Json;
using HBHT.Plugins.Assets;
using Godot;

namespace HBHT.Views;

/// <summary>
/// Draws scene glTFs as the original's combiner and blender do (roadmap M1). Every material Godot's
/// glTF import makes is replaced with one built from the glTF itself, because the import's
/// conversions of colours and samplers aren't the N64's.
/// </summary>
/// <remarks>
/// <para>
/// The N64 has no linear light. Texels, vertex colours and tints are the values it puts on screen
/// (the game turns the VI's gamma off), and the combiner multiplies them as they are. The export
/// stores colours as linear, as glTF requires, so the shader turns them back into on-screen values,
/// multiplies and fogs there as the N64 does, and hands Godot the linear result, or with
/// <see cref="OnScreenFramebuffer"/> the on-screen values themselves, so that Godot blends them as
/// the N64 does.
/// </para>
/// <para>
/// Textured draws are texel × shade × prim, and untextured ones shade × prim (<c>setStaticMode</c>'s
/// combine modes, cycle 2 multiplying by <c>PRIMITIVE</c>). Shade is the vertex colour on unlit
/// display lists, and the RSP's lighting on lit ones (see <see cref="Lighting"/>). Prim is the
/// scene's tint (<c>SceneData.colorFloats</c>, <c>FUN_800a1184</c>): <see cref="TintParameter"/> for
/// scenery, averaged with a scene object's own tint where it has one, and white for what the sun
/// lights instead. Untextured draws also take the mesh's tint colour.
/// </para>
/// <para>
/// The shade and the fog are worked out per vertex, in on-screen values, and interpolated as the RDP does: in on-screen
/// values, straight across the screen, without perspective. Interpolating the glTF's linear vertex colours instead made
/// every blend between a bright vertex and a dark one brighter and less tinted (Oriana's hut's floor, whose vertices run
/// from white to a dim teal, came out warm where the original's is green).
/// </para>
/// <para>
/// Lit display lists are lit per vertex as the RSP lights them, never by Godot's lights: an ambient plus the sun's colour
/// times the cosine to it, clamped to 1, in on-screen values, from the sky's globals (<see cref="SetSky"/>,
/// <see cref="SetSkyLight"/>). A body's or an actor's lights reach only the vertices the RSP loaded first of a pair (the
/// export's second coordinates); the rest take the ambient alone.
/// </para>
/// <para>
/// Fog is the RSP's: a per-vertex amount from the depth buffer's <c>z / w</c>, between the fog
/// start and end on the 0–1000 scale <c>gSPFogPosition</c> takes, blended toward the fog colour
/// in on-screen values before the pixel is drawn (<c>G_RM_FOG_SHADE_A</c>).
/// </para>
/// <para>
/// Under the Draw Distance setting's Extended (<see cref="RadialParameter"/>), the fog goes by the distance from the eye
/// rather than the depth, and nothing is drawn past a sphere about the eye, so turning the camera doesn't bring scenery in
/// and out at the screen's corners as the original's flat far plane does. The fog there moves toward the sky's gradient
/// behind each pixel rather than the fog colour (<see cref="SkyLinesParameter"/>), so at the sphere, where the fog is
/// whole, the scenery is the sky behind it and the cut doesn't show.
/// </para>
/// <para>
/// Borg2 materials clamp, repeat or mirror S and T separately (faces are often half a texture,
/// mirrored), which a <see cref="BaseMaterial3D"/> can't, so the shader wraps each axis itself.
/// A scrolling texture's image then wraps round within the texture by <see cref="ScrollParameter"/>,
/// which the runtime sets; each material keeps its Borg1 in <see cref="Borg1Meta"/> for that.
/// </para>
/// </remarks>
public static class N64Material
{
    /// <summary>Global: the scenery's tint, <c>gMainColor</c>, in on-screen values.</summary>
    public const string TintParameter = "n64_tint";
    /// <summary>Global: the fog colour, <c>gFogColor</c>, in on-screen values.</summary>
    public const string FogColorParameter = "n64_fog_color";
    /// <summary>
    /// Global: the fog's start and end on <c>gSPFogPosition</c>'s 0–1000 scale, then the near and far
    /// planes it's measured against. No fog when far isn't beyond near.
    /// </summary>
    public const string FogParameter = "n64_fog";
    /// <summary>
    /// Global: under the Draw Distance setting's Extended, the radius about the eye past which nothing is drawn, which the fog
    /// is then measured along instead of the depth; 0 for the original's depth and far plane.
    /// </summary>
    public const string RadialParameter = "n64_radial";

    /// <summary>
    /// Global: the layers of the cameras that see the sky's tint and its fog, or 0, as in the game, for every camera. The editor has a cut-scene seen through its own camera beside views that have no
    /// sky, and these are the whole program's.
    /// </summary>
    public const string SkyLayersParameter = "n64_sky_layers";
    /// <summary>
    /// Global: the layers of the cameras that see another sky than the rest, or 0 for none, which is always but while a cinematic's shot dissolves into another (docs/systems/cinematics.md#two-skies-at-once). That sky's tint, fog and
    /// light have globals of their own, by the same names with <see cref="OtherPrefix"/> for theirs.
    /// </summary>
    public const string OtherSkyLayersParameter = "n64_other_sky_layers";
    private const string OtherPrefix = "n64_other_";
    private const string OtherTint = OtherPrefix + "tint", OtherFogColor = OtherPrefix + "fog_color", OtherFog = OtherPrefix + "fog", OtherSunDirection = OtherPrefix + "sun_direction", OtherSunColor = OtherPrefix + "sun_color",
        OtherBodyAmbient = OtherPrefix + "body_ambient";
    /// <summary>
    /// Global: the sky's gradient as the backdrop draws it behind the scenery this frame, a column of lines in on-screen
    /// values from the top down, laid as <see cref="SkyBehindParameter"/> says.
    /// </summary>
    public const string SkyLinesParameter = "n64_sky_lines";
    /// <summary>
    /// Global: how <see cref="SkyLinesParameter"/>'s lines lie behind the scenery, a <see cref="SkyBehind"/>. Under Draw
    /// Distance's Extended (<see cref="RadialParameter"/>), the fog's colour is the sky behind each pixel, so the scenery melts
    /// into the sky at the sphere it's cut at; otherwise, and with <see cref="SkyBehind.None"/>, it's the fog colour.
    /// </summary>
    public const string SkyBehindParameter = "n64_sky_behind";
    /// <summary>
    /// Global: under Draw Distance's Extended, how far the fog reaches each way round the player (<see cref="Core.Scenes.FogHorizon"/>),
    /// a texel each, which pulls the fog and the cut in from <see cref="RadialParameter"/>'s sphere toward the edge of the cells
    /// drawn. Set by <see cref="SetHorizon"/>, with where the player is (<see cref="HorizonCentreParameter"/>).
    /// </summary>
    public const string HorizonParameter = "n64_horizon";
    /// <summary>Global: where the player is, whom <see cref="HorizonParameter"/>'s ways are measured round.</summary>
    public const string HorizonCentreParameter = "n64_horizon_centre";
    /// <summary>Per instance: a scene object's tint, in on-screen values, with alpha 1, or 0 for none.</summary>
    public const string ObjectTintParameter = "object_tint";
    /// <summary>Per instance: the scene's own tint, in on-screen values, with alpha 1, or 0 for none (<see cref="SetSceneTint"/>).</summary>
    public const string SceneTintParameter = "scene_tint";
    /// <summary>Per instance: a body's own ambient, in on-screen values, with alpha 1, or 0 for half the sky's.</summary>
    public const string BodyAmbientInstanceParameter = "body_ambient";
    /// <summary>Per instance: 1 where the scene's fog is off.</summary>
    public const string UnfoggedParameter = "unfogged";
    /// <summary>Per instance: how its lit display lists are lit, a <see cref="Lighting"/>.</summary>
    public const string LightingParameter = "lighting";
    /// <summary>Global: the way to the sun, <c>gGlobals.SunPos</c>, in world space.</summary>
    public const string SunDirectionParameter = "n64_sun_direction";
    /// <summary>Global: the sun's light, <c>gSunColor</c>, in on-screen values; black where there's no sun.</summary>
    public const string SunColorParameter = "n64_sun_color";
    /// <summary>Global: bodies' ambient light, half <c>gSkyColor</c>, in on-screen values.</summary>
    public const string BodyAmbientParameter = "n64_body_ambient";
    /// <summary>Per material: how far a scrolling texture has moved toward +S, as a share of its width.</summary>
    public const string ScrollParameter = "scroll";
    /// <summary>A textured material's metadata: its texture's Borg1 archive index.</summary>
    public const string Borg1Meta = "borg1";

    /// <summary>How a model's lit display lists are lit, and whether the scenery's tint colours it.</summary>
    public enum Lighting
    {
        /// <summary>Tinted, and lit by a white ambient alone (<c>Scene::SetLightData</c>'s): scenery and fullbright scene objects.</summary>
        Scenery,
        /// <summary>Untinted, lit by half the sky colour, the sun and their point lights (<c>some_player_render_sub</c>, <see cref="SetLights"/>): the player and other bodies.</summary>
        Body,
        /// <summary>Untinted, lit by the tint, the sun and their point lights (<c>set_sun_light</c>, <see cref="SetLights"/>): scene objects' actors, unless fullbright.</summary>
        SceneObject,
        /// <summary>
        /// Untinted and unfogged, lit by an ambient and two lights of its own (<see cref="SetOwnLights"/>), apart from the
        /// world's: the pause menu's scroll, which its scene's lights light.
        /// </summary>
        Own,
    }

    /// <summary>
    /// Whether draws write on-screen values rather than linear light, so that Godot blends them as
    /// the N64 does. Godot's output then needs to show them as they are, as the runtime's
    /// <c>OnScreenOutput</c> has it.
    /// </summary>
    public static bool OnScreenFramebuffer { get; set; }

    private enum Wrap { Repeat, Clamp, Mirror }
    /// <summary>
    /// How a material blends: as its glTF says, opaque, cut out or blended; or <see cref="Fade"/>, an opaque material's copy while its
    /// model is faded, which blends by the fade alone (<see cref="Faded"/>). The last two draw nothing and leave how near an opaque or a
    /// cut-out surface is, for a body that's faded as one thing (<see cref="Layered"/>).
    /// </summary>
    private enum Blend { Opaque, Mask, Blend, Fade, Near, NearMask }

    /// <summary>What a material's shader was made from, so its faded and mirrored copies are made from the same.</summary>
    /// <param name="Ordinary">Whether it's of a mod's model (<see cref="OrdinaryModel"/>), rather than one the importer wrote.</param>
    /// <param name="Shifts">Whether its texture moves by the <c>texel_shift</c> it's given, as it isn't the one the importer had, rather than by half a texel of its own.</param>
    private sealed record Spec(bool Unlit, bool Cull, bool Nearest, Blend Blend, bool Textured, bool TexGen, bool Mirrored, bool Ordinary, bool Shifts)
    {
        public Shader Shader() => ShaderFor(this);
    }

    /// <summary>Per instance: how faded its model is, 1 whole (<see cref="SetFade"/>).</summary>
    public const string FadeParameter = "fade";

    private const int Nearest = 9728, ClampToEdge = 33071, MirroredRepeat = 33648;
    private static readonly Dictionary<string, Shader> Shaders = [];
    /// <summary>What each material's shader was made from, for its faded and mirrored copies.</summary>
    private static readonly ConditionalWeakTable<Material, Spec> Specs = [];
    /// <summary>Cut-out materials' blended copies, made as they're first faded.</summary>
    private static readonly ConditionalWeakTable<Material, ShaderMaterial> FadedCopies = [];
    /// <summary>Materials' copies for a body that's faded as one thing, by its layer, made as they're first wanted (<see cref="Layered"/>).</summary>
    private static readonly ConditionalWeakTable<Material, Dictionary<int, ShaderMaterial>> LayeredCopies = [];
    /// <summary>One-sided materials' copies that cull the other side, made as they're first mirrored.</summary>
    private static readonly ConditionalWeakTable<Material, ShaderMaterial> MirroredCopies = [];
    private static bool _declared;

    /// <summary>
    /// Declares the global parameters, untinted and unfogged, if nothing has yet. Shaders that use
    /// them won't compile without them.
    /// </summary>
    public static void DeclareGlobals()
    {
        // Listing what's declared is editor-only in Godot, so this remembers.
        if (_declared)
            return;
        _declared = true;
        RenderingServer.GlobalShaderParameterAdd(TintParameter, RenderingServer.GlobalShaderParameterType.Vec3, new Vector3(1, 1, 1));
        RenderingServer.GlobalShaderParameterAdd(FogColorParameter, RenderingServer.GlobalShaderParameterType.Vec3, new Vector3(1, 1, 1));
        RenderingServer.GlobalShaderParameterAdd(FogParameter, RenderingServer.GlobalShaderParameterType.Vec4, new Vector4(0, 1000, 0, 0));
        RenderingServer.GlobalShaderParameterAdd(RadialParameter, RenderingServer.GlobalShaderParameterType.Float, 0f);
        RenderingServer.GlobalShaderParameterAdd(SkyLayersParameter, RenderingServer.GlobalShaderParameterType.Uint, 0u);
        RenderingServer.GlobalShaderParameterAdd(SkyLinesParameter, RenderingServer.GlobalShaderParameterType.Sampler2D,
            ImageTexture.CreateFromImage(Image.CreateEmpty(1, 1, false, Image.Format.Rgb8)));
        RenderingServer.GlobalShaderParameterAdd(SkyBehindParameter, RenderingServer.GlobalShaderParameterType.Int, (int)SkyBehind.None);
        RenderingServer.GlobalShaderParameterAdd(HorizonParameter, RenderingServer.GlobalShaderParameterType.Sampler2D, Horizon(null));
        RenderingServer.GlobalShaderParameterAdd(HorizonCentreParameter, RenderingServer.GlobalShaderParameterType.Vec3, new Vector3(0, 0, 0));
        RenderingServer.GlobalShaderParameterAdd(SunDirectionParameter, RenderingServer.GlobalShaderParameterType.Vec3, new Vector3(0, 1, 0));
        RenderingServer.GlobalShaderParameterAdd(SunColorParameter, RenderingServer.GlobalShaderParameterType.Vec3, new Vector3(0, 0, 0));
        RenderingServer.GlobalShaderParameterAdd(BodyAmbientParameter, RenderingServer.GlobalShaderParameterType.Vec3, new Vector3(1, 1, 1));
        RenderingServer.GlobalShaderParameterAdd(OtherSkyLayersParameter, RenderingServer.GlobalShaderParameterType.Uint, 0u);
        RenderingServer.GlobalShaderParameterAdd(OtherTint, RenderingServer.GlobalShaderParameterType.Vec3, new Vector3(1, 1, 1));
        RenderingServer.GlobalShaderParameterAdd(OtherFogColor, RenderingServer.GlobalShaderParameterType.Vec3, new Vector3(1, 1, 1));
        RenderingServer.GlobalShaderParameterAdd(OtherFog, RenderingServer.GlobalShaderParameterType.Vec4, new Vector4(0, 1000, 0, 0));
        RenderingServer.GlobalShaderParameterAdd(OtherSunDirection, RenderingServer.GlobalShaderParameterType.Vec3, new Vector3(0, 1, 0));
        RenderingServer.GlobalShaderParameterAdd(OtherSunColor, RenderingServer.GlobalShaderParameterType.Vec3, new Vector3(0, 0, 0));
        RenderingServer.GlobalShaderParameterAdd(OtherBodyAmbient, RenderingServer.GlobalShaderParameterType.Vec3, new Vector3(1, 1, 1));
    }

    /// <summary>
    /// Sets every global from the core's sky as it last worked its colours out (<see cref="Core.Sky.SkyDirector.Apply"/>): the
    /// scenery's tint, its fog for a camera with these clip planes, and the light (<see cref="SetSkyLight"/>). The runtime's
    /// sky does, each frame. Nothing until a sky has been chosen.
    /// </summary>
    /// <param name="radial">
    /// Past what distance from the eye nothing is drawn, with the fog measured along that distance (<see cref="RadialParameter"/>),
    /// or 0 for the original's depth and far plane.
    /// </param>
    public static void SetSky(Core.Sky.SkyDirector sky, float near, float far, float radial = 0)
    {
        if (!sky.Applied)
            return;
        DeclareGlobals();
        RenderingServer.GlobalShaderParameterSet(Names.TintParameter, sky.Colors.Tint.ToGodot());
        RenderingServer.GlobalShaderParameterSet(Names.FogColorParameter, sky.Colors.Fog.ToGodot());
        RenderingServer.GlobalShaderParameterSet(Names.FogParameter, new Vector4(sky.SceneryFogStart, 1000, near, far));
        RenderingServer.GlobalShaderParameterSet(Names.RadialParameter, radial);
        SetSkyLight(sky);
    }

    /// <summary>Has only the cameras that draw one of these layers see the sky (<see cref="SkyLayersParameter"/>).</summary>
    public static void SetSkyLayers(uint layers)
    {
        DeclareGlobals();
        RenderingServer.GlobalShaderParameterSet(SkyLayersParameter, layers);
    }

    /// <summary>Has the cameras that draw one of these layers see the other sky (<see cref="SetOtherSky"/>), or with 0, none.</summary>
    public static void SetOtherSkyLayers(uint layers)
    {
        DeclareGlobals();
        RenderingServer.GlobalShaderParameterSet(OtherSkyLayersParameter, layers);
    }

    /// <summary>Sets the other sky's tint, fog and light, as <see cref="SetSky"/> does the usual one's.</summary>
    public static void SetOtherSky(Core.Sky.SkyDirector sky, float near, float far)
    {
        if (!sky.Applied)
            return;
        DeclareGlobals();
        RenderingServer.GlobalShaderParameterSet(Names.OtherTint, sky.Colors.Tint.ToGodot());
        RenderingServer.GlobalShaderParameterSet(Names.OtherFogColor, sky.Colors.Fog.ToGodot());
        RenderingServer.GlobalShaderParameterSet(Names.OtherFog, new Vector4(sky.SceneryFogStart, 1000, near, far));
        RenderingServer.GlobalShaderParameterSet(Names.OtherBodyAmbient, sky.BodyAmbient.ToGodot());
        RenderingServer.GlobalShaderParameterSet(Names.OtherSunColor, sky.SunColor.ToGodot());
        RenderingServer.GlobalShaderParameterSet(Names.OtherSunDirection, sky.SunDirection.ToGodot());
    }

    /// <summary>Has bodies be lit as where there's no sky at all: whole, and by no sun.</summary>
    /// <param name="isOther">Whether it's for the cameras that see the other sky, whose tint and fog are none then either.</param>
    public static void SetNoSky(bool isOther)
    {
        DeclareGlobals();
        RenderingServer.GlobalShaderParameterSet(isOther ? Names.OtherBodyAmbient : Names.BodyAmbientParameter, new Vector3(1, 1, 1));
        RenderingServer.GlobalShaderParameterSet(isOther ? Names.OtherSunColor : Names.SunColorParameter, new Vector3(0, 0, 0));
        if (!isOther)
            return;
        RenderingServer.GlobalShaderParameterSet(Names.OtherTint, new Vector3(1, 1, 1));
        RenderingServer.GlobalShaderParameterSet(Names.OtherFog, new Vector4(0, 1000, 0, 0));
    }

    /// <summary>
    /// Sets the sky's gradient as drawn behind the scenery this frame (<see cref="SkyLinesParameter"/>), which under Draw
    /// Distance's Extended is the fog's colour. The runtime's backdrop does, each frame; <paramref name="lines"/> is kept
    /// when null.
    /// </summary>
    public static void SetSkyBehind(Texture2D? lines, SkyBehind behind)
    {
        DeclareGlobals();
        // Only on a change: Godot rebuilds every material that reads a global texture each time it's set, the same texture or
        // not, which every frame was most of a frame's time. The texture's own Update reaches the materials without it.
        if (lines is not null && lines != _skyLines)
        {
            _skyLines = lines;
            RenderingServer.GlobalShaderParameterSet(Names.SkyLinesParameter, lines);
        }
        if (behind != _skyBehind)
        {
            _skyBehind = behind;
            RenderingServer.GlobalShaderParameterSet(Names.SkyBehindParameter, (int)behind);
        }
    }

    /// <summary>
    /// Sets how far the fog reaches each way round the player under Draw Distance's Extended (<see cref="HorizonParameter"/>), a
    /// value for each of <see cref="Core.Scenes.FogHorizon.Sectors"/>, and where he is; null for the sphere every way. The
    /// runtime does, each frame.
    /// </summary>
    public static void SetHorizon(float[]? edges, Vector3 centre)
    {
        DeclareGlobals();
        Horizon(edges);
        RenderingServer.GlobalShaderParameterSet(Names.HorizonCentreParameter, centre);
    }

    private static Image? _horizonImage;
    private static ImageTexture? _horizon;
    private static readonly byte[] HorizonBytes = new byte[Core.Scenes.FogHorizon.Sectors * sizeof(float)];

    /// <summary>
    /// The horizon's texture with these edges, or none nearer than far off. Made once and updated in place: setting a global
    /// texture rebuilds every material that reads it (<see cref="SetSkyBehind"/>).
    /// </summary>
    private static ImageTexture Horizon(float[]? edges)
    {
        var values = HorizonBytes.AsSpan();
        if (edges is null)
        {
            for (var i = 0; i < Core.Scenes.FogHorizon.Sectors; i++)
                System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(values[(i * 4)..], 1.0e6f);
        }
        else
        {
            System.Runtime.InteropServices.MemoryMarshal.AsBytes(edges.AsSpan()).CopyTo(values);
        }
        if (_horizonImage is null || _horizon is null)
        {
            _horizonImage = Image.CreateFromData(Core.Scenes.FogHorizon.Sectors, 1, false, Image.Format.Rf, HorizonBytes);
            _horizon = ImageTexture.CreateFromImage(_horizonImage);
        }
        else
        {
            _horizonImage.SetData(Core.Scenes.FogHorizon.Sectors, 1, false, Image.Format.Rf, HorizonBytes);
            _horizon.Update(_horizonImage);
        }
        return _horizon;
    }

    /// <summary>The texture and the way last set by <see cref="SetSkyBehind"/>.</summary>
    private static Texture2D? _skyLines;
    private static SkyBehind _skyBehind = SkyBehind.None;

    /// <summary>
    /// Sets the globals that light lit display lists as the RSP does from the core's sky: bodies'
    /// ambient, half the sky colour, and the sun's light and its way. The editor sets these alone, from its game's sky, and
    /// leaves the scenery untinted and unfogged. Nothing until a sky has been chosen.
    /// </summary>
    public static void SetSkyLight(Core.Sky.SkyDirector sky)
    {
        if (!sky.Applied)
            return;
        DeclareGlobals();
        RenderingServer.GlobalShaderParameterSet(Names.BodyAmbientParameter, sky.BodyAmbient.ToGodot());
        RenderingServer.GlobalShaderParameterSet(Names.SunColorParameter, sky.SunColor.ToGodot());
        RenderingServer.GlobalShaderParameterSet(Names.SunDirectionParameter, sky.SunDirection.ToGodot());
    }

    /// <summary>
    /// Replaces the imported materials of <paramref name="scene"/>, loaded from the glTF <paramref name="file"/>. Its images are read here, from the file, with their mipmaps, which Godot's import at run
    /// time leaves out. Taking them back from the textures the import made, to add those, had the renderer stop for each one until the graphics card had done all it was given.
    /// </summary>
    /// <param name="replaced">What mods have in place of the base game's textures.</param>
    public static void Apply(GlbReader file, ReplacedTextures replaced, GltfState state, Node scene)
    {
        DeclareGlobals();
        var root = file.Root;
        if (!root.TryGetProperty("materials", out var materials))
            return;

        var ordinary = OrdinaryModel.IsOrdinary(root);
        var textures = new Dictionary<int, (Texture2D Texture, Vector2? Shift)>();
        var imported = state.GetMaterials();
        var replacements = new Dictionary<Material, Material>();
        var i = 0;
        foreach (var material in materials.EnumerateArray())
        {
            if (i < imported.Count && imported[i] is { } godot)
                replacements[godot] = Create(root, material, Texture, ordinary);
            i++;
        }

        var stack = new Stack<Node>([scene]);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            foreach (var child in node.GetChildren())
                stack.Push(child);
            if (node is not MeshInstance3D { Mesh: { } mesh } instance)
                continue;
            for (var surface = 0; surface < mesh.GetSurfaceCount(); surface++)
            {
                if (instance.GetActiveMaterial(surface) is { } active && replacements.TryGetValue(active, out var replacement))
                    instance.SetSurfaceOverrideMaterial(surface, replacement);
            }
        }

        (Texture2D, Vector2?) Texture(int image)
        {
            if (textures.TryGetValue(image, out var texture))
                return texture;
            var own = file.Image(image);
            Vector2? shift = ordinary ? Vector2.Zero : null;
            Image? data = null;
            if (!ordinary && replaced.For(root.GetProperty("images")[image].TryGetProperty("name", out var name) ? name.GetString() : null) is { } other)
            {
                data = Png.TryLoad(other);
                // The model's coordinates are for the original's texels, whatever the size of what's in its place.
                if (data is not null && PngHeader.Size(own) is var (width, height))
                    shift = new Vector2(0.5f / width, 0.5f / height);
            }
            if (data is null)
            {
                data = new Image();
                if ((ImageHeader.IsJpeg(own) ? data.LoadJpgFromBuffer(own) : data.LoadPngFromBuffer(own)) != Error.Ok)
                    throw new InvalidDataException($"The glTF's image {image} isn't a PNG{(ordinary ? " or a JPEG" : "")}.");
            }
            data.GenerateMipmaps();
            return textures[image] = (ImageTexture.CreateFromImage(data), shift);
        }
    }

    /// <summary>
    /// The material to draw a surface with while its model is faded, or null if it's the same one.
    /// </summary>
    /// <remarks>
    /// The original draws a faded scene blended, texel alpha times the fade, with no alpha test
    /// (<c>FUN_800a1184</c>'s <c>0x1049D8</c>), so its cut-outs blend too. A cut-out gets a copy that blends
    /// instead of cutting, and an opaque material one that blends by the fade alone, as the port always has drawn
    /// them; a blended material fades as it is. The fade is the shader's own (<see cref="SetFade"/>), not Godot's
    /// instance transparency, which only Forward+ draws: under Mobile and Compatibility, a faded opaque model drew whole.
    /// </remarks>
    public static ShaderMaterial? Faded(Material material)
    {
        if (!Specs.TryGetValue(material, out var spec) || spec.Blend is not (Blend.Opaque or Blend.Mask))
            return null;
        // Atomically, as scenery is built off the main thread too.
        return FadedCopies.GetValue(material, m =>
        {
            var copy = Duplicate((ShaderMaterial)m);
            copy.Shader = (spec with { Blend = spec.Blend == Blend.Mask ? Blend.Blend : Blend.Fade }).Shader();
            return copy;
        });
    }

    /// <summary>How many layers there are, under the particles' render priorities, and how deep each is.</summary>
    private const int Layers = 48;
    private const float LayerDepth = 0.75f;

    /// <summary>
    /// The layer that a body this far from the camera is faded in as one thing: the nearer the later it's drawn, so that one who's half gone is seen through another. The layers come after all that's
    /// translucent about them, so that shows through them too, even where it's in front.
    /// </summary>
    public static int LayerAt(float distance) => Math.Clamp(Layers - (int)(distance / LayerDepth), 1, Layers);

    /// <summary>
    /// The material to draw a surface with while its model is faded as one thing, which the original has no such way for: blended as it falls, a body shows its far side, its teeth and whatever's under its
    /// clothes. So all its surfaces are first drawn unseen, for how near they are, and then blended where nothing of it is nearer. A translucent surface of its own is blended with them.
    /// </summary>
    private static ShaderMaterial Layered(ShaderMaterial material, int layer)
    {
        var copies = LayeredCopies.GetValue(material, _ => []);
        if (copies.TryGetValue(layer, out var made))
            return made;
        var faded = Copy(Faded(material) ?? material);
        faded.RenderPriority = 2 * layer;
        if (Specs.TryGetValue(material, out var spec) && spec.Blend is Blend.Opaque or Blend.Mask)
        {
            var near = Duplicate(material);
            near.Shader = (spec with { Blend = spec.Blend == Blend.Mask ? Blend.NearMask : Blend.Near }).Shader();
            near.RenderPriority = 2 * layer - 1;
            near.NextPass = faded;
            faded = near;
        }
        return copies[layer] = faded;
    }

    /// <summary>A mesh's own materials, a surface each, and whether its model is mirrored and faded now.</summary>
    private sealed class SurfaceState(Material?[] own)
    {
        public readonly Material?[] Own = own;
        public bool Mirrored;
        public bool Faded;
        public int Layer;
    }

    private static readonly ConditionalWeakTable<MeshInstance3D, SurfaceState> States = [];

    /// <summary>Draws a mesh with its materials' mirrored copies or its own (<see cref="Mirrored"/>), faded or not as it is.</summary>
    public static void SetMirrored(MeshInstance3D mesh, bool mirrored) => SetState(mesh, mirrored, null, null);

    /// <summary>Draws a mesh with its materials' faded copies or its own (<see cref="Faded"/>), mirrored or not as it is.</summary>
    /// <param name="layer">Where its model is faded as one thing (<see cref="LayerAt"/>), or 0 for each surface blended as it falls.</param>
    public static void SetFaded(MeshInstance3D mesh, bool faded, int layer = 0) => SetState(mesh, null, faded, layer);

    /// <summary>
    /// Gives each surface the material for whether its model is mirrored and faded: its own, its mirrored copy, and that one's faded
    /// copy. One place for both, so mirroring and fading don't each put back what the other took away.
    /// </summary>
    private static void SetState(MeshInstance3D mesh, bool? mirrored, bool? faded, int? layer)
    {
        var state = States.GetValue(mesh, m => new SurfaceState([.. Enumerable.Range(0, m.GetSurfaceOverrideMaterialCount()).Select(m.GetSurfaceOverrideMaterial)]));
        var was = (state.Mirrored, state.Faded, state.Layer);
        state.Mirrored = mirrored ?? state.Mirrored;
        state.Faded = faded ?? state.Faded;
        state.Layer = layer ?? state.Layer;
        if ((state.Mirrored, state.Faded, state.Layer) == was)
            return;
        for (var surface = 0; surface < state.Own.Length; surface++)
        {
            if (state.Own[surface] is not { } material)
                continue;
            if (state.Mirrored)
                material = Mirrored(material) ?? material;
            if (state.Faded)
                material = state.Layer > 0 && material is ShaderMaterial solid ? Layered(solid, state.Layer) : Faded(material) ?? material;
            if (mesh.GetSurfaceOverrideMaterial(surface) != material)
                mesh.SetSurfaceOverrideMaterial(surface, material);
        }
    }

    /// <summary>
    /// Fades the given meshes to <paramref name="alpha"/>, 0 to 1, drawn through their faded copies (<see cref="Faded"/>) and their
    /// blended materials; 1 draws them whole.
    /// </summary>
    public static void SetFade(IEnumerable<GeometryInstance3D> meshes, float alpha)
    {
        foreach (var mesh in meshes)
            mesh.SetInstanceShaderParameter(Names.FadeParameter, alpha);
    }

    /// <summary>Whether a surface is seen from its front alone.</summary>
    public static bool IsOneSided(Material? material) => material is not null && Specs.TryGetValue(material, out var spec) && spec.Cull;

    /// <summary>
    /// The material to draw a surface with while its world matrix mirrors it, or null if it's the same one: a
    /// one-sided material's copy that culls its front instead of its back (see <see cref="MirroredMeshes"/>).
    /// </summary>
    public static ShaderMaterial? Mirrored(Material material)
    {
        if (!Specs.TryGetValue(material, out var spec) || !spec.Cull || spec.Mirrored)
            return null;
        // Atomically, as scenery is built off the main thread too.
        return MirroredCopies.GetValue(material, m =>
        {
            var copy = Duplicate((ShaderMaterial)m);
            var mirrored = spec with { Mirrored = true };
            copy.Shader = mirrored.Shader();
            // It fades as the material does.
            Specs.AddOrUpdate(copy, mirrored);
            return copy;
        });
    }

    /// <summary>Moves a scrolling texture's image, in its material and the material's faded and mirrored copies.</summary>
    public static void SetScroll(ShaderMaterial material, float scroll)
    {
        material.SetShaderParameter(Names.ScrollParameter, scroll);
        if (FadedCopies.TryGetValue(material, out var copy))
            copy.SetShaderParameter(Names.ScrollParameter, scroll);
        if (LayeredCopies.TryGetValue(material, out var layered))
        {
            foreach (var one in layered.Values)
            {
                one.SetShaderParameter(Names.ScrollParameter, scroll);
                (one.NextPass as ShaderMaterial)?.SetShaderParameter(Names.ScrollParameter, scroll);
            }
        }
        if (MirroredCopies.TryGetValue(material, out var mirrored))
            SetScroll(mirrored, scroll);
    }

    /// <summary>A copy of a material for a copy of a scene, which fades and mirrors as the original does.</summary>
    public static ShaderMaterial Copy(ShaderMaterial material)
    {
        var copy = Duplicate(material);
        if (Specs.TryGetValue(material, out var spec))
            Specs.AddOrUpdate(copy, spec);
        return copy;
    }

    /// <summary>
    /// A copy of a material: its shader, its uniforms' values and its metadata. Not <c>Resource.Duplicate</c>, which reads the
    /// material's property list, which asks the renderer for its shader's uniforms, a call that waits on the main thread from
    /// another: one each time a chunk's scenery built off the main thread copied a scrolling texture's material, a frame each
    /// (runtime.md#loading-chunks). Here they're asked once a shader (<see cref="UniformsOf"/>), and a uniform's value is the
    /// material's own, which waits on nothing.
    /// </summary>
    private static ShaderMaterial Duplicate(ShaderMaterial material)
    {
        var copy = new ShaderMaterial { Shader = material.Shader, RenderPriority = material.RenderPriority, NextPass = material.NextPass };
        if (material.Shader is { } shader)
        {
            foreach (var name in UniformsOf(shader))
            {
                var value = material.GetShaderParameter(name);
                if (value.VariantType != Variant.Type.Nil)
                    copy.SetShaderParameter(name, value);
            }
        }
        foreach (var meta in material.GetMetaList())
            copy.SetMeta(meta, material.GetMeta(meta));
        return copy;
    }

    /// <summary>A shader's uniforms' names, asked of the renderer the first time on any thread.</summary>
    private static StringName[] UniformsOf(Shader shader) =>
        // The table calls this outside its lock, which matters as another thread asking the renderer waits on the main thread.
        Uniforms.GetValue(shader, s => [.. s.GetShaderUniformList().Select(u => (StringName)u.AsGodotDictionary()["name"].AsString())]);

    private static readonly ConditionalWeakTable<Shader, StringName[]> Uniforms = [];

    /// <summary>Sets how every mesh under <paramref name="root"/> is lit.</summary>
    public static void SetLighting(Node root, Lighting lighting) => SetOnMeshes(root, LightingParameter, (int)lighting);

    /// <summary>
    /// Lights every mesh under <paramref name="root"/> by an ambient and two lights, each a colour and the way to it in
    /// world space, in on-screen values, for <see cref="Lighting.Own"/>.
    /// </summary>
    public static void SetOwnLights(Node root, Color ambient, (Color Color, Vector3 Toward) first, (Color Color, Vector3 Toward) second) =>
        SetOwnLights(root, ambient, [first, second]);

    /// <summary>
    /// Lights every mesh under <paramref name="root"/> by an ambient and up to <see cref="MaxLights"/> lights, each a
    /// colour and the way to it in world space, in on-screen values, for <see cref="Lighting.Own"/>; the rest are black.
    /// </summary>
    public static void SetOwnLights(Node root, Color ambient, IReadOnlyList<(Color Color, Vector3 Toward)> lights)
    {
        var meshes = MeshesUnder(root);
        foreach (var mesh in meshes)
            mesh.SetInstanceShaderParameter(Names.OwnAmbientParameter, new Vector3(ambient.R, ambient.G, ambient.B));
        for (var i = 0; i < MaxLights; i++)
        {
            var (color, toward) = i < lights.Count ? lights[i] : (Colors.Black, Vector3.Up);
            foreach (var mesh in meshes)
            {
                mesh.SetInstanceShaderParameter(LightColor[i], new Vector3(color.R, color.G, color.B));
                mesh.SetInstanceShaderParameter(LightDirection[i], toward.Normalized());
            }
        }
    }

    /// <summary>Per instance: the ambient of <see cref="Lighting.Own"/> (<see cref="SetOwnLights"/>), in on-screen values.</summary>
    public const string OwnAmbientParameter = "own_ambient";

    /// <summary>The most directional lights a mesh takes besides the sun.</summary>
    public const int MaxLights = 4;

    /// <summary>
    /// Lights the given meshes by up to <see cref="MaxLights"/> directional lights besides the sun and ambient: a body's or
    /// actor's point lights this tick (<c>HBHT.Core.Lights.WorldLights</c>), in on-screen values, the rest black.
    /// </summary>
    /// <remarks>
    /// The lights each list of meshes was last given are remembered, by the list, and a list whose lights haven't changed isn't
    /// set again: setting an instance's parameters is a call into Godot each. A light's colour is in whole bytes, and counts as
    /// changed by any of them. A black light's direction doesn't count, and a lit one's counts once it's moved a byte's step,
    /// 1/255, from what was last set, as the moon's creeps across the sky each tick: less moves no lit colour by more than a
    /// byte, finer than the RSP's own lights (a signed byte to the unit). Pass the same list each time, one its owner keeps,
    /// and a new one when its meshes change.
    /// </remarks>
    public static void SetLights(IEnumerable<GeometryInstance3D> meshes, IReadOnlyList<Core.Lights.DirectionalLight> lights)
    {
        var applied = AppliedLights.GetOrCreateValue(meshes);
        var same = applied.Set;
        for (var i = 0; same && i < MaxLights; i++)
        {
            var light = i < lights.Count ? lights[i] : Unlit;
            var last = applied.Lights[i];
            // A black light lights nothing from any way, as the moon's does outside combat.
            same = light.Colour == last.Colour
                && (light.Colour == System.Numerics.Vector3.Zero
                    || System.Numerics.Vector3.Abs(light.Toward - last.Toward) is var moved
                    && MathF.Max(moved.X, MathF.Max(moved.Y, moved.Z)) < LightStep);
        }
        if (same)
            return;
        applied.Set = true;
        for (var i = 0; i < MaxLights; i++)
            applied.Lights[i] = i < lights.Count ? lights[i] : Unlit;
        foreach (var mesh in meshes)
        {
            for (var i = 0; i < MaxLights; i++)
            {
                mesh.SetInstanceShaderParameter(LightColor[i], applied.Lights[i].Colour.ToGodot());
                mesh.SetInstanceShaderParameter(LightDirection[i], applied.Lights[i].Toward.ToGodot());
            }
        }
    }

    /// <summary>How far a light's direction moves before it's set again: a byte's step.</summary>
    private const float LightStep = 1f / 255;

    /// <summary>A light slot no light fills: black, from above.</summary>
    private static readonly Core.Lights.DirectionalLight Unlit = new(System.Numerics.Vector3.Zero, System.Numerics.Vector3.UnitY);

    private sealed class Applied
    {
        public readonly Core.Lights.DirectionalLight[] Lights = new Core.Lights.DirectionalLight[MaxLights];
        public bool Set;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, Applied> AppliedLights = new();

    private static readonly StringName[] LightColor = [.. Enumerable.Range(0, MaxLights).Select(i => new StringName($"light{i}_color"))];
    private static readonly StringName[] LightDirection = [.. Enumerable.Range(0, MaxLights).Select(i => new StringName($"light{i}_direction"))];

    /// <summary>
    /// Gives every mesh under <paramref name="root"/> a scene object's tint, which the original averages with the
    /// scenery's. It's set as a <see cref="Vector4"/>: Godot turns a <see cref="Color"/> given to an instance
    /// uniform linear.
    /// </summary>
    public static void SetObjectTint(Node root, Color onScreen) =>
        SetOnMeshes(root, ObjectTintParameter, new Vector4(onScreen.R, onScreen.G, onScreen.B, 1));

    /// <summary>
    /// Gives every mesh under <paramref name="root"/> its scene's own tint (<c>Scene.SetTint</c>, <c>SceneData.colorFloats</c>), in
    /// on-screen values: the prim colour of every draw, in place of the scenery's tint and a lit draw's white. The aim's cylinder is
    /// red or green so, and the spells' visuals are tinted by the screen's fade.
    /// </summary>
    public static void SetSceneTint(Node root, Color onScreen) =>
        SetOnMeshes(root, SceneTintParameter, new Vector4(onScreen.R, onScreen.G, onScreen.B, 1));

    /// <summary>A body's own ambient light, in on-screen values, in place of half the sky's, or null for the sky's.</summary>
    public static void SetBodyAmbient(IEnumerable<GeometryInstance3D> meshes, Vector3? onScreen)
    {
        var value = onScreen is { } c ? new Vector4(c.X, c.Y, c.Z, 1) : Vector4.Zero;
        foreach (var mesh in meshes)
            mesh.SetInstanceShaderParameter(Names.BodyAmbientInstanceParameter, value);
    }

    /// <summary>Turns a body's fog off or back on (its scene's flag <c>0x100</c>), as a cast's glow does.</summary>
    public static void SetUnfogged(IEnumerable<GeometryInstance3D> meshes, bool unfogged)
    {
        foreach (var mesh in meshes)
            mesh.SetInstanceShaderParameter(Names.UnfoggedParameter, unfogged ? 1f : 0f);
    }

    private static void SetOnMeshes(Node root, StringName parameter, Variant value)
    {
        foreach (var geometry in MeshesUnder(root))
            geometry.SetInstanceShaderParameter(parameter, value);
    }

    private static List<GeometryInstance3D> MeshesUnder(Node root)
    {
        var meshes = new List<GeometryInstance3D>();
        var stack = new Stack<Node>([root]);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            foreach (var child in node.GetChildren())
                stack.Push(child);
            if (node is GeometryInstance3D geometry)
                meshes.Add(geometry);
        }
        return meshes;
    }

    private static ShaderMaterial Create(JsonElement root, JsonElement m, Func<int, (Texture2D Texture, Vector2? Shift)> texture, bool ordinary)
    {
        var unlit = m.TryGetProperty("extensions", out var extensions) && extensions.TryGetProperty("KHR_materials_unlit", out _);
        var cull = !(m.TryGetProperty("doubleSided", out var doubleSided) && doubleSided.GetBoolean());
        var blend = m.TryGetProperty("alphaMode", out var mode) ? mode.GetString() switch
        {
            "MASK" => Blend.Mask,
            "BLEND" => Blend.Blend,
            _ => Blend.Opaque,
        } : Blend.Opaque;

        var factor = new Color(1, 1, 1);
        Texture2D? albedo = null;
        Vector2? shift = null;
        (Wrap S, Wrap T) wrap = (Wrap.Repeat, Wrap.Repeat);
        var nearest = false;
        if (m.TryGetProperty("pbrMetallicRoughness", out var pbr))
        {
            if (pbr.TryGetProperty("baseColorFactor", out var f))
                factor = new Color(f[0].GetSingle(), f[1].GetSingle(), f[2].GetSingle(), f[3].GetSingle());
            if (pbr.TryGetProperty("baseColorTexture", out var info))
            {
                var t = root.GetProperty("textures")[info.GetProperty("index").GetInt32()];
                (albedo, shift) = texture(t.GetProperty("source").GetInt32());
                if (t.TryGetProperty("sampler", out var samplerIndex))
                {
                    var sampler = root.GetProperty("samplers")[samplerIndex.GetInt32()];
                    wrap = (ToWrap(sampler, "wrapS"), ToWrap(sampler, "wrapT"));
                    nearest = sampler.TryGetProperty("magFilter", out var mag) && mag.GetInt32() == Nearest;
                }
            }
        }

        // A lit display list with G_TEXTURE_GEN (Borg2 flag 0x1) takes its texture coordinates from its normals.
        var texgen = albedo is not null && !unlit && m.TryGetProperty("extras", out var flagExtras) &&
            flagExtras.TryGetProperty(ExtrasKeys.Borg2Flags, out var borg2Flags) && (borg2Flags.GetUInt32() & EnvironmentMapFlag) != 0;
        var spec = new Spec(unlit, cull, nearest, blend, albedo is not null, texgen, Mirrored: false, ordinary, shift is not null);
        var material = new ShaderMaterial { Shader = spec.Shader() };
        // Back to on-screen values; alpha was never gamma-encoded.
        var onScreen = factor.LinearToSrgb();
        // A Vector4, not a Color: Duplicate() resets a Color set on a vec4 uniform to the default,
        // which turned scrolling textures' copies opaque.
        // The game truncates the alpha to a byte (Scene.SetRenderMode, 0x80097618): 0.1 is 25.
        var alpha = HBHT.Core.ColorBytes.Single(factor.A * 255f) / 255f;
        material.SetShaderParameter("prim", new Vector4(onScreen.R, onScreen.G, onScreen.B, alpha));
        if (albedo is not null)
        {
            material.SetShaderParameter("albedo_texture", albedo);
            if (shift is { } moves)
                material.SetShaderParameter("texel_shift", moves);
            material.SetShaderParameter("wrap", new Vector2I((int)wrap.S, (int)wrap.T));
        }
        if (m.TryGetProperty("alphaCutoff", out var cutoff))
            material.SetShaderParameter("alpha_scissor", cutoff.GetSingle());
        if (m.TryGetProperty("extras", out var extras) && extras.TryGetProperty(ExtrasKeys.Borg1, out var borg1))
            material.SetMeta(Borg1Meta, borg1.GetInt32());
        Specs.AddOrUpdate(material, spec);
        return material;

        static Wrap ToWrap(JsonElement sampler, string name) =>
            !sampler.TryGetProperty(name, out var v) ? Wrap.Repeat : v.GetInt32() switch
            {
                ClampToEdge => Wrap.Clamp,
                MirroredRepeat => Wrap.Mirror,
                _ => Wrap.Repeat,
            };
    }

    /// <summary>Borg2's <c>EnvironmentMap</c> flag: the display list's texture coordinates come from its normals.</summary>
    private const uint EnvironmentMapFlag = 0x1;

    /// <summary>
    /// <c>G_TEXTURE_GEN</c>'s texture coordinates (<c>BorgAnimDrawSceneRaw</c>, <c>0x80097a90</c>, and F3DEX2's texgen):
    /// before each such list the game looks from the scene's eye at the node's world position, world up being up
    /// (<c>guLookAtReflect</c>), and each vertex's normal after the model matrix takes (1 + n · right) / 2 across the
    /// texture and (1 + n · up) / 2 down it, so a normal facing up samples the bottom. The eye is the rendering camera's
    /// position everywhere, the user's choice: the original's is its scene's camera for a cinematic, the title screen and
    /// trek's centre chunk, and the world's origin for the rest.
    /// </summary>
    private const string TexGen = """

        	// G_TEXTURE_GEN: the texture is looked up by the way the normal faces, seen from the camera's eye.
        	vec3 world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
        	vec3 look = normalize(CAMERA_POSITION_WORLD - MODEL_MATRIX[3].xyz);
        	vec3 look_right = normalize(cross(vec3(0.0, 1.0, 0.0), look));
        	vec3 look_up = cross(look, look_right);
        	UV = (1.0 + vec2(dot(world_normal, look_right), dot(world_normal, look_up))) * 0.5;
        """;

    /// <summary>A shader for a material's fixed state. Each combination is compiled once.</summary>
    private static Shader ShaderFor(Spec spec)
    {
        var onScreen = OnScreenFramebuffer;
        var key = $"{spec} {onScreen}";
        // Scenery is built off the main thread too (docs/adr/0025-chunks-load-off-the-main-thread.md). The lock is held for the
        // cache alone, never while the renderer compiles, which another thread may have to wait on the main thread for: two
        // threads wanting a new shader at once each compile one, and the first kept is used from then on.
        lock (Shaders)
        {
            if (Shaders.TryGetValue(key, out var cached))
                return cached;
        }
        var shader = CompileShader(spec, onScreen);
        lock (Shaders)
            return Shaders.TryAdd(key, shader) ? shader : Shaders[key];
    }

    private static Shader CompileShader(Spec spec, bool onScreen)
    {
        var (unlit, cull, nearest, blend, textured, texgen, mirrored, ordinary, shifts) = spec;
        Shader shader;

        // Godot turns the culling round for a mirrored instance; a mirrored copy turns it back (see MirroredMeshes).
        var modes = new List<string> { !cull ? "cull_disabled" : mirrored ? "cull_front" : "cull_back", "unshaded" };
        if (blend is Blend.Blend or Blend.Fade)
            modes.Add("depth_draw_opaque");
        else if (blend is Blend.Near or Blend.NearMask)
            modes.Add("depth_draw_always");

        // Half a texel of the texture's own, but for one that isn't the importer's.
        var move = shifts ? "texel_shift" : "half_texel";
        var texel = textured
            ? $$"""
                vec2 half_texel = 0.5 / vec2(textureSize(albedo_texture, 0));
                	// The RDP centres texel k on coordinate k, where the GPU centres it on k + 0.5, so the coordinates move
                	// half a texel: at a shape's edge the filter blends the texel beside it, not the far side's wrapped round.
                	vec2 at = UV + {{move}};
                	// A scrolling texture's image wraps round within the texture, after the tile's own wrapping.
                	vec2 uv = vec2(wrap_axis(at.x, wrap.x, half_texel.x) - scroll, wrap_axis(at.y, wrap.y, half_texel.y));
                	// The unwrapped coordinates' gradients, so the mip level doesn't jump at a seam.
                	vec4 texel = textureGrad(albedo_texture, uv, dFdx(UV), dFdy(UV));
                """
            : "vec4 texel = vec4(1.0);";
        // The shade at each vertex, in on-screen values: the vertex colour on unlit lists, the RSP's lighting on lit ones.
        // An ordinary model's may have both.
        var vertexShade = unlit ? "vec4(to_screen(COLOR.rgb), COLOR.a)" : ordinary ? "vec4(lit_shade * to_screen(COLOR.rgb), COLOR.a)" : "vec4(lit_shade, 1.0)";
        // The importer's lit scenery is white, as its shading was painted. An ordinary model's isn't, so it has a light of its own: brighter above than below, a little different on
        // each side, so that its shape shows indoors and in the shade too, and brightest where the sun is.
        var scenery = ordinary ? "lit_shade = min(vec3(0.68 + dot(normal, vec3(0.12, 0.13, -0.07))) + sun_color * 0.25 * max(dot(normal, sun_direction), 0.0), vec3(1.0));" : "";
        // One without normals faces every way.
        var facing = ordinary ? "length(NORMAL) > 0.0 ? normalize(MODEL_NORMAL_MATRIX * NORMAL) : vec3(0.0, 1.0, 0.0)" : "normalize(MODEL_NORMAL_MATRIX * NORMAL)";
        var light = !unlit
            ? $$"""

                	// The RSP's lighting, per vertex, in on-screen values.
                	vec3 normal = {{facing}};
                	vec3 sun_color = other_sky ? n64_other_sun_color : n64_sun_color;
                	vec3 sun_direction = other_sky ? n64_other_sun_direction : n64_sun_direction;
                	vec3 ambient = lighting == 1 ? (body_ambient.a > 0.0 ? body_ambient.rgb : other_sky ? n64_other_body_ambient : n64_body_ambient) : lighting == 2 ? sky_tint
                		: lighting == 3 ? own_ambient : vec3(1.0);
                	vec3 lights = lighting == 0 ? vec3(0.0)
                		: (lighting == 3 ? vec3(0.0) : sun_color * max(dot(normal, sun_direction), 0.0))
                		+ light0_color * max(dot(normal, light0_direction), 0.0) + light1_color * max(dot(normal, light1_direction), 0.0)
                		+ light2_color * max(dot(normal, light2_direction), 0.0) + light3_color * max(dot(normal, light3_direction), 0.0);
                	// The engine's lights (a body's, an actor's) reach only the first vertex of each pair the RSP loads; UV2's x is 1 on
                	// the second, which takes the ambient alone. A scene's own lights fill both copies and reach every vertex.
                	float reach = lighting == 3 ? 1.0 : 1.0 - UV2.x;
                	vec3 lit_shade = min(ambient + lights * reach, vec3(1.0));{{(scenery.Length == 0 ? "" : $"\n\tif (lighting == 0) {{\n\t\t{scenery}\n\t}}")}}
                """
            : "";
        var fog = onScreen ? "ALBEDO = mix(color, behind, fog);" : "ALBEDO = to_linear(mix(color, behind, fog));";
        // A blended draw fades by its model's fade (SetFade), an opaque one's faded copy by that alone.
        var alpha = blend switch
        {
            Blend.Blend => "ALPHA = alpha * fade;",
            Blend.Fade => "ALPHA = fade;",
            Blend.Near => "ALPHA = 0.0;",
            Blend.NearMask => "if (alpha < alpha_scissor) {\n\t\tdiscard;\n\t}\n\tALPHA = 0.0;",
            Blend.Mask => "ALPHA_SCISSOR_THRESHOLD = alpha_scissor;\n\tALPHA = alpha;",
            _ => "",
        };
        var fadeUniform = blend is Blend.Blend or Blend.Fade
            ? "\n// How faded its model is, 1 whole (N64Material.SetFade).\ninstance uniform float fade = 1.0;"
            : "";

        shader = new Shader
        {
            Code = $$"""
                shader_type spatial;
                render_mode {{string.Join(", ", modes)}};

                global uniform vec3 n64_tint;
                global uniform vec3 n64_fog_color;
                // Start and end on the 0–1000 scale, then the near and far planes.
                global uniform vec4 n64_fog;
                // Draw Distance's Extended: nothing past this distance from the eye, which the fog goes by; or 0.
                global uniform float n64_radial;
                // The cameras that see the sky's tint and its fog, by the layers they draw, or 0 for every camera.
                global uniform uint n64_sky_layers;
                // The sky's gradient behind the scenery, and how it lies: 0 not drawn, 1 by the screen's lines, 2 as a dome.
                global uniform sampler2D n64_sky_lines;
                global uniform int n64_sky_behind;
                // Draw Distance's Extended: how far the fog reaches each way round the player, a texel each from +X toward +Z,
                // and where he is.
                global uniform sampler2D n64_horizon;
                global uniform vec3 n64_horizon_centre;
                global uniform vec3 n64_sun_direction;
                global uniform vec3 n64_sun_color;
                global uniform vec3 n64_body_ambient;
                // The same of another sky, for the cameras that draw one of these layers, or 0 for none.
                global uniform uint n64_other_sky_layers;
                global uniform vec3 n64_other_tint;
                global uniform vec3 n64_other_fog_color;
                global uniform vec4 n64_other_fog;
                global uniform vec3 n64_other_sun_direction;
                global uniform vec3 n64_other_sun_color;
                global uniform vec3 n64_other_body_ambient;
                instance uniform vec4 object_tint = vec4(0.0);
                // A scene's own tint (Scene.SetTint), with alpha 1, which replaces the scenery's and a lit draw's white; or 0 for none.
                instance uniform vec4 scene_tint = vec4(0.0);
                // A body's own ambient, with alpha 1, in place of half the sky's (its tint, in combat); or 0 for none.
                instance uniform vec4 body_ambient = vec4(0.0);
                // 1 where the scene's fog is off (a body a cast glows).
                instance uniform float unfogged = 0.0;
                // 0 scenery, 1 a body, 2 a scene object's actor, 3 its own lights.
                instance uniform int lighting = 0;
                instance uniform vec3 own_ambient = vec3(1.0);
                // Up to four directional lights besides the sun: a body's or actor's point lights, or a scene's own.
                instance uniform vec3 light0_color = vec3(0.0);
                instance uniform vec3 light0_direction = vec3(0.0, 1.0, 0.0);
                instance uniform vec3 light1_color = vec3(0.0);
                instance uniform vec3 light1_direction = vec3(0.0, 1.0, 0.0);
                instance uniform vec3 light2_color = vec3(0.0);
                instance uniform vec3 light2_direction = vec3(0.0, 1.0, 0.0);
                instance uniform vec3 light3_color = vec3(0.0);
                instance uniform vec3 light3_direction = vec3(0.0, 1.0, 0.0);{{fadeUniform}}

                // On-screen colour and alpha: the mesh's tint when untextured, and its alpha.
                uniform vec4 prim = vec4(1.0);
                // Raw texels, which are on-screen values: no source_color.
                uniform sampler2D albedo_texture : {{(nearest ? "filter_nearest_mipmap" : "filter_linear_mipmap")}}, repeat_enable;
                // Per axis: 0 repeat, 1 clamp, 2 mirror.
                uniform ivec2 wrap;
                // How far a scrolling texture's image has moved toward +S, as a share of its width.
                uniform float scroll = 0.0;{{(shifts ? "\n// How far the coordinates move, as a share of the texture.\nuniform vec2 texel_shift = vec2(0.0);" : "")}}
                uniform float alpha_scissor = 0.5;

                // The shade and the fog times the vertex's clip-space w, and that w. Dividing them again undoes Godot's
                // perspective-correct interpolation, so they're interpolated straight across the screen as the RDP's are.
                varying vec4 shade_w;
                varying float fog_w;
                varying float clip_w;
                // 1 where the fog is drawn at all.
                varying float fog_on;
                // The scenery's tint, or white for a camera that doesn't see the sky's.
                varying flat vec3 sky_tint;

                {{ShaderGlsl.ToScreen}}

                {{ShaderGlsl.ToLinear}}

                float wrap_axis(float x, int mode, float half_texel) {
                	if (mode == 1) {
                		return clamp(x, half_texel, 1.0 - half_texel);
                	}
                	if (mode == 2) {
                		float m = mod(x, 2.0);
                		return clamp(m > 1.0 ? 2.0 - m : m, half_texel, 1.0 - half_texel);
                	}
                	return x;
                }

                {{ShaderGlsl.DomeV}}

                // What the fog moves toward: the fog colour, or under Draw Distance's Extended the sky's gradient behind the
                // pixel, as the backdrop lays it (SkyBackdropView), so the scenery melts into the sky at the sphere it's cut at.
                vec3 fog_toward(vec3 seen, vec2 screen, mat4 inv_view, bool other_sky) {
                	if (other_sky) {
                		return n64_other_fog_color;
                	}
                	if (n64_radial <= 0.0 || n64_sky_behind == 0) {
                		return n64_fog_color;
                	}
                	if (n64_sky_behind == 1) {
                		return texture(n64_sky_lines, vec2(0.5, screen.y)).rgb;
                	}
                	return texture(n64_sky_lines, vec2(0.5, dome_v(normalize((inv_view * vec4(seen, 0.0)).xyz)))).rgb;
                }

                // The fog this far out, by the depth buffer's z / w for the original's planes on the 0–1000 scale.
                float fog_at(float depth, vec4 planes) {
                	float near = planes.z;
                	float far = planes.w;
                	float z = (far + near) / (far - near) - 2.0 * far * near / ((far - near) * max(depth, 0.0001));
                	return clamp((z * 500.0 + 500.0 - planes.x) / (planes.y - planes.x), 0.0, 1.0);
                }

                // Draw Distance's Extended: how many times nearer than the sphere the fog's edge is the way from the player to a
                // point, toward the edge of the cells drawn (FogHorizon), between the two texels either side of that way.
                float horizon_scale(vec3 seen, mat4 inv_view) {
                	vec2 way = (inv_view * vec4(seen, 1.0)).xz - n64_horizon_centre.xz;
                	if (dot(way, way) < 1.0e-8) {
                		return 1.0;
                	}
                	float u = mod(atan(way.y, way.x) / 6.28318530718 * {{Core.Scenes.FogHorizon.Sectors}}.0, {{Core.Scenes.FogHorizon.Sectors}}.0);
                	int a = int(floor(u));
                	float edge = mix(texelFetch(n64_horizon, ivec2(a % {{Core.Scenes.FogHorizon.Sectors}}, 0), 0).r,
                		texelFetch(n64_horizon, ivec2((a + 1) % {{Core.Scenes.FogHorizon.Sectors}}, 0), 0).r, fract(u));
                	return max(n64_radial / max(edge, 1.0), 1.0);
                }

                void vertex() {
                	// By the depth, or under Draw Distance's Extended by the distance from the eye, so the fog doesn't shift as the
                	// camera turns; Extended's is worked out again for each pixel (fragment).
                	vec3 seen = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
                	bool other_sky = (CAMERA_VISIBLE_LAYERS & n64_other_sky_layers) != 0u;
                	bool sees_sky = other_sky || n64_sky_layers == 0u || (CAMERA_VISIBLE_LAYERS & n64_sky_layers) != 0u;
                	vec4 planes = other_sky ? n64_other_fog : n64_fog;
                	sky_tint = !sees_sky ? vec3(1.0) : other_sky ? n64_other_tint : n64_tint;
                	fog_on = sees_sky && planes.w > planes.z && lighting != 3 && unfogged == 0.0 ? 1.0 : 0.0;
                	float fog = fog_on > 0.0 ? fog_at(n64_radial > 0.0 && !other_sky ? length(seen) : -seen.z, planes) : 0.0;{{light}}{{(texgen ? TexGen : "")}}
                	clip_w = max((PROJECTION_MATRIX * (MODELVIEW_MATRIX * vec4(VERTEX, 1.0))).w, 0.0001);
                	shade_w = {{vertexShade}} * clip_w;
                	fog_w = fog * clip_w;
                }

                void fragment() {
                	// Draw Distance's Extended cuts at a sphere about the eye, where the fog has ended, not at a far plane, and the
                	// fog ends nearer the way the cells drawn end nearer: the distance is stretched by how much nearer, for each pixel.
                	bool other_sky = (CAMERA_VISIBLE_LAYERS & n64_other_sky_layers) != 0u;
                	float fog = fog_w / clip_w;
                	if (n64_radial > 0.0 && !other_sky) {
                		float stretched = length(VERTEX) * horizon_scale(VERTEX, INV_VIEW_MATRIX);
                		if (stretched > n64_radial) {
                			discard;
                		}
                		fog = fog_on > 0.0 ? fog_at(stretched, n64_fog) : 0.0;
                	}
                	{{texel}}
                	vec4 shade = shade_w / clip_w;
                	vec3 tint = scene_tint.a > 0.0 ? scene_tint.rgb
                		: lighting != 0 ? vec3(1.0) : (object_tint.a > 0.0 ? (sky_tint + object_tint.rgb) * 0.5 : sky_tint);
                	vec3 color = texel.rgb * shade.rgb * prim.rgb * tint;
                	float alpha = {{(!textured ? "shade.a" : ordinary ? "texel.a * shade.a" : "texel.a")}} * prim.a;
                	vec3 behind = fog > 0.0 ? fog_toward(VERTEX, SCREEN_UV, INV_VIEW_MATRIX, other_sky) : n64_fog_color;
                	{{fog}}
                	{{alpha}}
                }
                """,
        };
        return shader;
    }

    /// <summary>
    /// The parameters set every frame or tick, as Godot's names: a string handed to Godot is made into one each call, which
    /// cost more than setting the parameter.
    /// </summary>
    private static class Names
    {
        public static readonly StringName BodyAmbientInstanceParameter = N64Material.BodyAmbientInstanceParameter;
        public static readonly StringName BodyAmbientParameter = N64Material.BodyAmbientParameter;
        public static readonly StringName FogColorParameter = N64Material.FogColorParameter;
        public static readonly StringName FogParameter = N64Material.FogParameter;
        public static readonly StringName HorizonCentreParameter = N64Material.HorizonCentreParameter;
        public static readonly StringName RadialParameter = N64Material.RadialParameter;
        public static readonly StringName ScrollParameter = N64Material.ScrollParameter;
        public static readonly StringName SkyBehindParameter = N64Material.SkyBehindParameter;
        public static readonly StringName SkyLinesParameter = N64Material.SkyLinesParameter;
        public static readonly StringName SunColorParameter = N64Material.SunColorParameter;
        public static readonly StringName SunDirectionParameter = N64Material.SunDirectionParameter;
        public static readonly StringName TintParameter = N64Material.TintParameter;
        public static readonly StringName UnfoggedParameter = N64Material.UnfoggedParameter;
        public static readonly StringName FadeParameter = N64Material.FadeParameter;
        public static readonly StringName OwnAmbientParameter = N64Material.OwnAmbientParameter;
        public static readonly StringName OtherTint = N64Material.OtherTint, OtherFogColor = N64Material.OtherFogColor, OtherFog = N64Material.OtherFog, OtherSunDirection = N64Material.OtherSunDirection,
            OtherSunColor = N64Material.OtherSunColor, OtherBodyAmbient = N64Material.OtherBodyAmbient;
    }
}

/// <summary>How the sky's gradient lies behind the scenery (<see cref="N64Material.SkyBehindParameter"/>).</summary>
public enum SkyBehind
{
    /// <summary>No gradient is drawn behind (no sky, or the lightning's white): the fog keeps its colour.</summary>
    None,
    /// <summary>The original's: a line of the gradient for each of the screen's lines, top to bottom.</summary>
    Screen,
    /// <summary>The projected sky's dome: a line for each elevation (<see cref="Core.Sky.SkyBackdrop.DomeFraction"/>).</summary>
    Dome,
}
