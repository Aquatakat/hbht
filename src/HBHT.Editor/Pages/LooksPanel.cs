using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>What someone looks like: their model, turning, with their portrait in its corner. A drag turns it by hand, and a wheel over it scrolls the page it's on.</summary>
public partial class LooksPanel : Control
{
    private readonly ModelView _model = new() { IsBare = true, Turns = true };
    private readonly TextureRect _portrait = new() { TextureFilter = TextureFilterEnum.Nearest, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore };
    private readonly Label _none = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart, Modulate = new Color(1, 1, 1, 0.5f), MouseFilter = MouseFilterEnum.Ignore };
    private string _shown = "", _portraitShown = "";
    private int _asked;

    public LooksPanel()
    {
        ClipContents = true;
        AddChild(_model);
        AddChild(_none);
        AddChild(_portrait);
        _model.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _none.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _portrait.Position = new Vector2(4, 4);
        // Over the model, so that it's this that has the mouse.
        var over = new Control { TooltipText = "Drag to turn it.", MouseFilter = MouseFilterEnum.Pass, MouseDefaultCursorShape = CursorShape.Drag };
        over.GuiInput += e =>
        {
            if (e is InputEventMouseMotion { ButtonMask: MouseButtonMask.Left } drag)
                _model.Turn(drag.Relative.X);
        };
        AddChild(over);
        over.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    public FormPanel Panel => new(this, width => Mathf.Clamp(width * 1.1f, 190, 270));

    /// <summary>Shows an actor and a portrait, either of which may be none, and leaves what it shows already as it is.</summary>
    public void Show(PluginSet plugins, RecordId? actor, RecordId? portrait)
    {
        var face = portrait is { } p ? plugins.FindAsset(p, "png") : null;
        if (face != _portraitShown)
        {
            _portraitShown = face ?? "";
            _portrait.Texture = face is null ? null : Png.Texture(plugins, portrait!.Value);
            _portrait.Size = _portrait.Texture is { } picture ? picture.GetSize() * Math.Max(1, MathF.Floor(72 / picture.GetHeight())) : Vector2.Zero;
        }
        var of = actor is { } id ? ModelPage.SceneOf(plugins, id) : null;
        var record = actor is { } a ? plugins.TryGet<ActorRecord>(a) : null;
        var now = $"{actor} {of?.Path} {record?.InitialState} {record?.Head}";
        if (now == _shown)
            return;
        _shown = now;
        _none.Text = of is not null ? "" : actor is null ? "No model yet." : "The model has no scene.";
        _ = BackgroundTask.Report(LoadAsync(plugins, of?.Path, record, ++_asked));
    }

    private async Task LoadAsync(PluginSet plugins, string? path, ActorRecord? actor, int asked)
    {
        var glb = path is null ? null : await File.ReadAllBytesAsync(path);
        // The page may be filled before its panels are put on it, and a model is framed by where its nodes are, which they aren't anywhere until then.
        while (IsInstanceValid(this) && asked == _asked && !IsInsideTree())
        {
            await ToSignal(this, SignalName.TreeEntered);
            await ToSignal(Engine.GetMainLoop(), SceneTree.SignalName.ProcessFrame);
        }
        if (asked != _asked || !IsInstanceValid(this))
            return;
        _model.Plugins = plugins;
        if (glb is null)
            _model.Clear();
        else
        {
            _model.Show(glb, actor?.StateAt(actor.InitialState) is { } state ? SceneNames.Animation(state.Animation) : null, null, head: actor?.Head);
            // A little to one side, to turn past face on.
            _model.TurnTo(-0.5f);
        }
    }
}
