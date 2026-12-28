using HBHT.Core.Scenes;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using Godot;

namespace HBHT.Views;

/// <summary>
/// Scrolls textures, such as water and fire, as the original does (<see cref="TextureScroll"/>).
/// </summary>
/// <remarks>
/// The original loads every scene it places as a copy of its own (<c>BorgAnimLoadScene</c> sets
/// <c>borgFlag</c>), and a texture that scrolls leaves the Borg cache as it's loaded
/// (<c>InitBorgTexture</c>, for flag 0x100), so each copy of a scene has its own copy of each of its
/// scrolling textures. That copy moves each time its scene is drawn, and only then. So each copy
/// of a scene here gets its own materials for them, which <see cref="ScrollingScene.Draw"/> moves.
/// </remarks>
public sealed class TextureScrolls
{
    private readonly Dictionary<RecordId, ScrollingTexture[]> _scenes = [];

    /// <summary>Takes a scene's scrolling textures from its glTF.</summary>
    public void Add(RecordId scene, SceneExtras extras)
    {
        if (extras.Scrolling.Count == 0)
            return;
        // Under a lock, as scenery is built off the main thread too.
        lock (_scenes)
            _scenes[scene] = [.. extras.Scrolling];
    }

    /// <summary>
    /// Gives a copy of a scene its own scrolling textures, as the original gives each scene it
    /// loads. Null if the scene has none.
    /// </summary>
    public ScrollingScene? Attach(RecordId scene, Node instance)
    {
        ScrollingTexture[]? specs;
        lock (_scenes)
        {
            if (!_scenes.TryGetValue(scene, out specs))
                return null;
        }
        var textures = specs.Select(s => new Texture(new TextureScroll(s.Width, s.Move), s.Loads)).ToArray();
        var copies = new Dictionary<Material, ShaderMaterial>();
        foreach (var mesh in Nodes.FindAll<MeshInstance3D>(instance))
        {
            for (var surface = 0; surface < mesh.GetSurfaceOverrideMaterialCount(); surface++)
            {
                if (mesh.GetSurfaceOverrideMaterial(surface) is not ShaderMaterial material || !material.HasMeta(N64Material.Borg1Meta))
                    continue;
                var borg1 = material.GetMeta(N64Material.Borg1Meta).AsInt32();
                var i = Array.FindIndex(specs, s => s.Borg1 == borg1);
                if (i < 0)
                    continue;
                if (!copies.TryGetValue(material, out var copy))
                {
                    copies[material] = copy = N64Material.Copy(material);
                    textures[i].Materials.Add(copy);
                }
                mesh.SetSurfaceOverrideMaterial(surface, copy);
            }
        }
        return new ScrollingScene(textures);
    }


    internal sealed class Texture(TextureScroll scroll, int loads)
    {
        private readonly byte _move = scroll.Move;
        private int _shown;

        public TextureScroll Scroll { get; private set; } = scroll;
        public int Loads { get; } = loads;
        public List<ShaderMaterial> Materials { get; } = [];

        /// <summary>Back to how it was loaded.</summary>
        public void Reset() => Scroll = new TextureScroll(Scroll.Width, _move);

        public void Update()
        {
            if (Scroll.Offset == _shown)
                return;
            _shown = Scroll.Offset;
            foreach (var material in Materials)
                N64Material.SetScroll(material, (float)Scroll.Offset / Scroll.Width);
        }
    }
}

/// <summary>A copy of a scene with its own scrolling textures.</summary>
public sealed class ScrollingScene
{
    private readonly TextureScrolls.Texture[] _textures;

    internal ScrollingScene(TextureScrolls.Texture[] textures) => _textures = textures;

    private int _draws;

    /// <summary>One draw of the scene, which loads its scrolling textures and so moves them on.</summary>
    public void Draw() => DrawTo(_draws + 1);

    /// <summary>As it is once it has been drawn so many times, whichever it was at.</summary>
    public void DrawTo(int draws)
    {
        var isBack = draws < _draws;
        foreach (var texture in _textures)
        {
            if (isBack)
                texture.Reset();
            for (var i = (draws - (isBack ? 0 : _draws)) * texture.Loads; i > 0; i--)
                texture.Scroll.Load();
            texture.Update();
        }
        _draws = draws;
    }
}
