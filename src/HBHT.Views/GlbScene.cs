using HBHT.Plugins.Assets;

namespace HBHT.Views;

/// <summary>
/// A scene's glTF binary as the views read it (<see cref="SceneAsset"/>). <see cref="Models"/> holds one per asset, so
/// instancing a scene a hundred times reads its JSON once.
/// </summary>
public sealed class GlbScene : SceneAsset
{
    private GlbScene(byte[] glb) : base(glb) { }

    public static new GlbScene Parse(byte[] glb) => new(glb);
}
