using HBHT.Core.Staging;
using HBHT.Plugins;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>Asks where on the map a cut-scene happens (docs/systems/editor.md#a-scene-with-no-place-yet): the map in a window of its own, whose ground is clicked.</summary>
internal sealed partial class SpotPicker : ConfirmationDialog
{
    private readonly MapSetView _map = new(chooses: true) { SizeFlagsVertical = Control.SizeFlags.ExpandFill, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(760, 440) };
    private readonly Label _says = new() { Text = "Nothing's picked yet." };
    private readonly PluginCatalog _catalog;
    private readonly Models _models;
    private readonly EditorGame? _game;
    private StageSpot? _spot;

    /// <param name="from">The spot that it has, or null for none.</param>
    /// <param name="near">The chunk to begin at with none, or null for where a new game starts.</param>
    public SpotPicker(string scene, PluginCatalog catalog, Models models, EditorGame? game, StageSpot? from, RecordId? near, Action<StageSpot> picked)
    {
        (_catalog, _models, _game) = (catalog, models, game);
        (Title, OkButtonText, Exclusive) = ($"Where does {scene} happen?", "Put the scene here", true);
        var all = new VBoxContainer();
        all.AddChild(new Label { Text = "Click the ground where the scene happens. Drag to look round, W A S D to fly, and Go to… for another part of the map." });
        all.AddChild(_map);
        all.AddChild(_says);
        AddChild(all);
        GetOkButton().Disabled = true;
        _map.Chosen += (chunk, at) =>
        {
            _spot = new StageSpot(chunk, at);
            GetOkButton().Disabled = false;
            var marks = StageMarks.On(catalog.Plugins, chunk).Count;
            _says.Text = FormattableString.Invariant($"{ChunkPlace.Of(catalog.Plugins, chunk)}, at {at.X:0.0}, {at.Y:0.0}, {at.Z:0.0}.");
            _says.TooltipText = $"The scene can use every mark of this chunk, which has {marks} so far. Its people stay inside the chunk.";
            _says.MouseFilter = Control.MouseFilterEnum.Stop;
        };
        _map.Said += text => _says.Text = text;
        _map.Went += id => _ = BackgroundTask.Report(ShowAsync(id));
        Confirmed += () =>
        {
            if (_spot is { } spot)
                picked(spot);
            QueueFree();
        };
        Canceled += QueueFree;
        _start = (from, near);
    }

    private readonly (StageSpot? From, RecordId? Near) _start;

    /// <summary>The map that's picked on, and whether it has its chunks yet, for a script that drives the editor.</summary>
    internal MapSetView Map => _map;

    internal Task Loaded { get; private set; } = Task.CompletedTask;

    public void Ask(Window over)
    {
        over.AddChild(this);
        var room = over.Size - new Vector2I(80, 80);
        ModDialogs.PopUp(this, over, new Vector2I(Math.Clamp(room.X, 780, 1200), Math.Clamp(room.Y, 560, 860)));
        _ = BackgroundTask.Report(Loaded = BeginAsync());
    }

    private async Task BeginAsync()
    {
        if (_start.From is { } from && ChunkPlace.Of(_catalog.Plugins, from.Chunk) is not null)
        {
            await ShowAsync(from.Chunk);
            _map.LookAt(from.Chunk, from.At.ToGodot());
            _map.Choose(from.Chunk, from.At);
        }
        else if (_start.Near is { } near)
        {
            await ShowAsync(near);
        }
        else if (MapPlaces.Start(_catalog.Plugins) is { } start)
        {
            await ShowAsync(start.Chunk);
            _map.GoToStart();
        }
    }

    /// <summary>Goes to a chunk, to someone or something in one, or to another map set.</summary>
    private async Task ShowAsync(RecordId id)
    {
        var chunk = id.Type == RecordTypes.MapObject ? ChunkRecord.ChunkOf(id) : id;
        if (MapPage.FocusOn(_catalog.Plugins, chunk) is not { } focus)
            return;
        await _map.ShowAsync(_catalog, _models, _game, focus);
        if (id.Type == RecordTypes.MapObject && ChunkRecord.Find(_catalog.Plugins, id) is { } there)
            _map.LookAt(chunk, there.Position.ToGodot());
    }
}
