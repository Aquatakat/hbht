using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

// A scene with no place on the map yet, which is given one (docs/systems/editor.md#a-scene-with-no-place-yet), and one with no camera.
public partial class StagePane
{
    /// <summary>Why a conversation has no stage.</summary>
    public const string NoStage = "This is a conversation, so it has no stage: people talk where they are. A cut-scene moves them and the camera. To make it one, pick Cut-scene at the top left of this page.";

    /// <summary>Why there's no stage to do anything on, in words, or null where there is one, or for a script that never has any, such as a sign.</summary>
    public string? WhyNoStage => IsStaged || _script is null ? null : _script.Mode switch
    {
        ScriptMode.Cutscene => "This scene has no place yet. Pick a spot on the map for it first.",
        ScriptMode.Conversation => NoStage,
        _ => null,
    };

    private static readonly Color Plain = new(0.22f, 0.25f, 0.3f);

    private readonly Button _startHere = new()
    {
        Text = "Have it start here", FocusMode = FocusModeEnum.None,
        TooltipText = "Puts the start of the scene on the map, at the spot you picked: it plays once, as the player walks up to it. You can drag it elsewhere on the map later",
    };
    private readonly VBoxContainer _empty = new() { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore, Visible = false };
    private readonly Label _emptySays = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
    private readonly Button _pickSpot = new() { Text = "Pick a spot on the map…", SizeFlagsHorizontal = SizeFlags.ShrinkCenter, FocusMode = FocusModeEnum.None };

    private void MakeEmpty()
    {
        _empty.AddChild(_emptySays);
        _empty.AddChild(_pickSpot);
        _empty.AddThemeConstantOverride("separation", 10);
        _through.AddChild(_empty);
        // Over the box, which has the lower part.
        _empty.SetAnchorsPreset(LayoutPreset.FullRect);
        (_empty.AnchorBottom, _empty.OffsetLeft, _empty.OffsetRight) = (0.66f, 12, -12);
        _pickSpot.Pressed += PickSpot;
    }

    /// <summary>Says over the player's picture that there's nothing to see in it yet, and why.</summary>
    private void ShowEmpty()
    {
        var hasNoCamera = IsStaged && !IsPlaying && Frame is { HasCamera: false };
        _empty.Visible = hasNoCamera || !IsStaged && _script is { Mode: ScriptMode.Cutscene } && _game is not null;
        _pickSpot.Visible = !IsStaged;
        // Clear of the view from outside, which is in the corner then.
        _empty.AnchorRight = IsStaged && !_isOutside ? 0.62f : 1;
        // What the game shows then is whatever's at the corner of the chunk, often from under the ground.
        if (_screen is not null)
            _screen.Visible = !hasNoCamera;
        if (IsStaged)
            _ui.Backdrop = hasNoCamera ? Plain : Colors.Transparent;
        _emptySays.Text = !IsStaged ? "This scene has no place yet. Pick one to see it there, and to place its people and its camera."
            : _isOutside ? "No camera yet" : "No camera yet. Press From outside, fly to where it should look from, and press Use this view.";
        _startHere.Visible = IsStaged && _director.Start is { By: null } on && _script is { } script && on.Script == script.Id && _spots[script.Id]?.Chunk == on.Stage && _session?.Mod is not null;
    }

    /// <summary>The spot that was picked for the script in the chunk it's on, in the map set.</summary>
    private Vector3? SpotOn(RecordId chunk) => _script is { } script && _director.Start is { By: null } && _spots[script.Id] is { } spot && spot.Chunk == chunk && ChunkPlace.Of(_catalog!.Plugins, chunk) is { } place
        ? (place.Set.Origin(place.Chunk) + spot.At).ToGodot() : null;

    /// <summary>Asks where on the map the scene happens, to see it there.</summary>
    public void PickSpot()
    {
        if (_catalog is not { } catalog || _models is not { } models || _script is not { } script)
            return;
        // Where it is now, or where the mod was last at work.
        var near = On ?? _session?.Touched.Where(t => t.Type == RecordTypes.Chunk).Select(t => (RecordId?)t).LastOrDefault();
        new SpotPicker(RecordNames.Of(catalog, script.Id), catalog, models, _game, _spots[script.Id], near, spot => GoTo(script.Id, spot)).Ask(GetWindow());
    }

    /// <summary>Has a script tried at a spot, seen from outside, looking at that.</summary>
    private void GoTo(RecordId script, StageSpot spot)
    {
        _spots[script] = spot;
        if (_script?.Id != script)
            return;
        FindStarts();
        FillStages();
        // Where something starts it in that chunk already, that's its stage.
        _stages.Select(Math.Max(0, _starts.ToList().FindIndex(s => s.Stage == spot.Chunk)));
        SetOutside(true);
        _outside.Forget();
        FollowGame();
    }

    /// <summary>Puts what starts the scene on the map, at the spot that was picked.</summary>
    private void StartHere()
    {
        if (_session is not { } session || _script is not { } script || _spots[script.Id] is not { } spot)
            return;
        if (Do(() => MapEdits.CutScene(session, new MapSpot(spot.Chunk, spot.At), script.Id)))
            Said?.Invoke("The scene starts there now, once, as the player walks up to the spot. Drag the spot on the map to move it. Ctrl+Z takes it out again.");
    }
}
