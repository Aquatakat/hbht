using System.Text.Json.Nodes;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;
using Godot;

namespace HBHT.Editor;

/// <summary>Which kind of page previews a record.</summary>
public static class PreviewKinds
{
    private static readonly PageKind Model = new(() => new ModelPage()), Map = new(() => new MapPage()), Script = new(() => new GraphPage()), Lua = new(() => new LuaPage()), Timeline = new(() => new TimelinePage()), Sound = new(() => new SoundPage()), Menu = new(() => new MenuPage()), Panel = new(() => new PanelPage());

    public static PageKind For(EditorState state, RecordId id) => id.Type switch
    {
        RecordTypes.MapSet when state.Plugins.TryGet<MapSetRecord>(id) is not null => Map,
        RecordTypes.Chunk when ChunkPlace.Of(state.Plugins, id) is not null => Map,
        RecordTypes.MapObject when ChunkPlace.Of(state.Plugins, ChunkRecord.ChunkOf(id)) is not null => Map,
        // One that the game can't read yet, as while a step of it is half made, is there to be written all the same.
        RecordTypes.Script when state.Plugins.GetJson(id) is not null => Script,
        // So is a cinematic, as one with no flag is yet.
        RecordTypes.Cinematic when state.Plugins.GetJson(id) is not null => Timeline,
        RecordTypes.Lua => Lua,
        RecordTypes.Sequence when state.Plugins.GetJson(id) is not null => Sound,
        RecordTypes.Menu or RecordTypes.MenuStyle or RecordTypes.MenuLook when state.Plugins.GetJson(id) is not null => Menu,
        // It has nothing to draw: it's seen on the timeline.
        RecordTypes.CameraMove => Panel,
        RecordTypes.Actor when ModelPage.SceneOf(state.Plugins, id) is not null => Model,
        _ when state.Catalog.Find(id)?.Asset("glb") is not null => Model,
        _ => Panel,
    };
}

/// <summary>A scene or an actor in 3D, or a mod's animation on the scene it was made for (<see cref="ModelView"/>).</summary>
public partial class ModelPage : RecordPage
{
    public ModelPage() => AddChild(View);

    public ModelView View { get; } = new();

    /// <summary>An actor's scene and its file, that of the one in its place where there's one, or null where either isn't there.</summary>
    internal static SceneFile? SceneOf(PluginSet plugins, RecordId actor) =>
        plugins.TryGet<ActorRecord>(actor) is { } read ? plugins.SceneFile(read.Scene) : (string?)plugins.GetJson(actor)?["scene"] is { } text && RecordId.TryParse(text, out var scene) ? plugins.SceneFile(scene) : null;

    public override async Task ShowAsync(Showing showing)
    {
        var (file, animation, note, actor, scene) = Look<(SceneFile, string?, string?, ActorRecord?, RecordId?)>(() =>
        {
            var (plugins, id) = (showing.Plugins, showing.Record);
            if (id.Type == RecordTypes.Animation && ModClip.For(plugins, id) is { } clip && plugins.SceneFile(clip.Scene, id) is { } on)
                return (on, SceneNames.Animation(id), $"On {clip.Scene}, which it was made for.", null, clip.Scene);
            if (id.Type != RecordTypes.Actor || SceneOf(plugins, id) is not { } of)
                return (id.Type == RecordTypes.Scene && plugins.SceneFile(id) is { } own ? own : new SceneFile(id, showing.Catalog.Find(id)!.Asset("glb")!.Path), null, null, null, id.Type == RecordTypes.Scene ? id : null);
            // An actor is its scene, playing its initial state's animation. Read as the engine reads it, a mod's named states given their positions.
            var actor = plugins.TryGet<ActorRecord>(id);
            var initial = actor?.InitialState ?? 0;
            return (of, actor?.StateAt(initial) is { } state ? SceneNames.Animation(state.Animation) : null,
                actor?.ReplacedBy is { } by ? $"{by} is in its place." : $"Scene {of.Scene.Key}, in its initial state ({initial}).",
                actor, actor?.Scene ?? of.Scene);
        });
        var glb = await Task.Run(file.Read);
        if (showing.IsOver)
            return;
        Look(() =>
        {
            View.Plugins = showing.Plugins;
            View.Show(glb, animation, note, actor, scene, showing.Again);
        });
    }
}

/// <summary>
/// A map set, a chunk among its neighbours, or a map object picked there (<see cref="MapSetView"/>). What it has loaded stays while its tab goes from one to another, or to
/// something else and back.
/// </summary>
public partial class MapPage : RecordPage
{
    public MapPage()
    {
        View.Picked += id => Tab.Pick(id);
        View.Went += id => Tab.Pick(id);
        View.Said += text => Tab.Say(text);
        View.PlayPressed += spot => Tab.Play(spot);
        View.Fields.Opened += id => Tab.Open(id);
        View.Fields.ModWanted += isNew => Tab.Press(isNew ? ModBar.Command.New : ModBar.Command.Open);
        View.Fields.UndoPressed += undo => Tab.PressUndo(undo);
        View.Fields.Said += text => Tab.Say(text);
        View.Fields.ElementRenamed += path => Tab.Pick(ChunkRecord.ObjectId(View.Fields.Form.Record, path.Name));
        AddChild(View);
    }

    public MapSetView View { get; } = new();

    public override void PointAt(string path) => View.Fields.PointAt(path);

    public override bool IsKeptBehind => true;

    /// <summary>The map finds what an edit changed of what it has loaded itself, and is quick where that's nothing.</summary>
    public override bool Stays => false;

    public override bool Follows(GameEvent happened) => true;

    public override async Task ShowAsync(Showing showing)
    {
        View.Session = State.Session;
        View.Fields.Typed = Tab.TypedFields;
        // One that went into another chunk is there under another ID, and back under the one it had once that's undone.
        if (showing.Record.Type == RecordTypes.MapObject && MapObjects.Json(showing.Plugins, showing.Record) is null && View.NowCalled(showing.Record) is { } now)
        {
            // Into another map, or where another tab has it already, it's gone from this one.
            var isHere = ChunkPlace.Of(showing.Plugins, ChunkRecord.ChunkOf(now))?.Set.Id == ChunkPlace.Of(showing.Plugins, ChunkRecord.ChunkOf(showing.Record))?.Set.Id && !Tab.IsOpen(now);
            Callable.From(() =>
            {
                if (!showing.IsOver)
                    View.GoOnAs(isHere ? now : ChunkRecord.ChunkOf(showing.Record));
            }).CallDeferred();
        }
        if (FocusOn(showing.Plugins, showing.Record) is { } focus)
            await View.ShowAsync(showing.Catalog, State.Models, State.Game, focus, showing.Again && !showing.IsRenamed, showing.IsRenamed);
    }

    /// <summary>
    /// A map set shows whole. A chunk shows the 3×3 chunks around it, as the game loads them, and a
    /// map object its chunk's, picked, unless more of its map set is loaded already.
    /// </summary>
    internal static MapSetView.Focus? FocusOn(PluginSet plugins, RecordId id)
    {
        if (id.Type == RecordTypes.MapSet)
            return plugins.TryGet<MapSetRecord>(id) is { } set ? new MapSetView.Focus(set, [.. plugins.ChunksIn(set.Id)]) : null;
        var chunk = id.Type == RecordTypes.Chunk ? id : ChunkRecord.ChunkOf(id);
        if (ChunkPlace.Of(plugins, chunk) is not { } place)
            return null;
        List<ChunkRecord> around = [];
        for (var r = place.Chunk.Row - 1; r <= place.Chunk.Row + 1; r++)
            for (var c = place.Chunk.Column - 1; c <= place.Chunk.Column + 1; c++)
                if (plugins.ChunkAt(place.Set.Id, r, c) is { } near)
                    around.Add(near);
        return new MapSetView.Focus(place.Set, around, place.Chunk, id.Type == RecordTypes.MapObject ? id : null);
    }
}

/// <summary>A script to read, write and play (<see cref="ScriptView"/>).</summary>
public partial class GraphPage : RecordPage
{
    public ScriptView? Script { get; private set; }

    /// <summary>Never, as it's quick, and shows what other records say: who speaks, what flags are called, and what's wrong.</summary>
    public override bool Stays => false;

    /// <summary>What's wrong with a record may be found only as the rest is checked, behind the edit.</summary>
    public override bool IsOfTheAtlas => true;

    /// <summary>Another game has another party and other flags, so what was being played stops. One that's changed has only what the script checks shown again.</summary>
    public override bool Follows(GameEvent happened)
    {
        if (happened == GameEvent.Replaced)
            Script?.OtherGame();
        else
            Script?.Player.ShowGame();
        return happened == GameEvent.Replaced;
    }

    /// <inheritdoc/>
    public override void PointAt(string path) => Script?.PointAt(path);

    public override Task ShowAsync(Showing showing)
    {
        if (Script is null)
            AddChild(Script = new ScriptView(Tab));
        Script.Show(showing.Record);
        return Task.CompletedTask;
    }
}

/// <summary>A cinematic to put together and play (<see cref="TimelineView"/>).</summary>
public partial class TimelinePage : RecordPage
{
    public TimelineView? View { get; private set; }

    /// <summary>Never, as it's quick, and shows what other records say: what's wrong, and the shots there are.</summary>
    public override bool Stays => false;

    /// <summary>What's wrong with a record may be found only as the rest is checked, behind the edit.</summary>
    public override bool IsOfTheAtlas => true;

    /// <summary>The captions say the name of whoever leads the party.</summary>
    public override bool Follows(GameEvent happened) => happened == GameEvent.Replaced;

    /// <inheritdoc/>
    public override void PointAt(string path) => View?.PointAt(path);

    public override Task ShowAsync(Showing showing)
    {
        if (View is null)
            AddChild(View = new TimelineView(Tab));
        View.Show(showing.Record);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Every other preview: a flag, a character, an item, a shop and the rest, each a panel made again as it's shown, the images a record is or names, or a line
/// saying there's none.
/// </summary>
public partial class PanelPage : RecordPage
{
    /// <summary>What's shown.</summary>
    public Control? Content { get; private set; }

    /// <summary>
    /// Pictures and lines stay. A panel over the editor's game, its items and its characters doesn't, as an edit makes those again and what it read of them isn't noted.
    /// </summary>
    public override bool Stays => Content is (Label or ScrollContainer) and not PagePanel && base.Stays;

    public override bool Follows(GameEvent happened) => Content is FlagPanel || happened == GameEvent.Replaced && Content is PagePanel or MenuWindowPanel;

    public override async Task ShowAsync(Showing showing)
    {
        var content = Look(() => Panel(showing));
        if (content is null)
        {
            var images = Look(() => ImagesOf(showing));
            var read = await Task.Run(() => images.Select(i => (i.Label, i.Opens, Image: Png.Load(i.Path))).ToList());
            if (showing.IsOver)
                return;
            List<ImageGallery.Item> items = [.. read.Where(i => i.Image is not null).Select(i =>
                new ImageGallery.Item(i.Label ?? $"{i.Image!.GetWidth()}×{i.Image.GetHeight()}", i.Image!, i.Opens is { } id ? () => Tab.Open(id) : null,
                    i.Opens is { } named ? $"{named}. Click to open." : null))];
            content = items.Count > 0 ? ImageGallery.Create(items)
                : Message(images.Count > 0 ? "Godot couldn't read the PNG." : showing.Plugins.Contains(showing.Record) ? "No preview for this type. See the fields." : "");
        }
        var scroll = showing.Again && Content is ScrollContainer was ? was.ScrollVertical : 0;
        if (Content is { } old)
        {
            RemoveChild(old);
            old.QueueFree();
        }
        AddChild(Content = content);
        if (scroll > 0 && content is ScrollContainer page)
            await ScrollTo(page, scroll);
    }

    private static async Task ScrollTo(ScrollContainer page, int scroll)
    {
        // A page is as long as what's in it only once that's laid out, and shows where it was once it's there.
        page.Modulate = Colors.Transparent;
        await page.ToSignal(page.GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!IsInstanceValid(page) || !page.IsInsideTree())
            return;
        page.ScrollVertical = scroll;
        page.Modulate = Colors.White;
    }

    private static Label Message(string text) => new() { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart };

    /// <summary>The panel for a record of a type that has one, or null.</summary>
    private Control? Panel(Showing showing)
    {
        var (catalog, plugins, id) = (showing.Catalog, showing.Plugins, showing.Record);
        var (game, characters, itemRules) = (State.Game, State.Rules, State.Items);
        void Open(RecordId to) => Tab.Open(to);
        switch (id.Type)
        {
            case RecordTypes.Flag or RecordTypes.Journal when game is null:
                return Message("These plugins are too old for a game: import the ROM again.");
            case RecordTypes.Flag or RecordTypes.Journal when plugins.Contains(id) && !game.Plugins.Contains(id):
                return Message($"The editor's game plays without {plugins.DefinedBy(id)}, so it doesn't have this.");
            case RecordTypes.Flag or RecordTypes.Journal:
                return new FlagPanel(catalog, game, id, Open);
            case RecordTypes.Entity when plugins.TryGet<EntityRecord>(id) is { } entity:
                return entity.Sheet is null ? new SpeakerPanel(catalog, entity, Open)
                    : characters is { } rules ? new CharacterPanel(catalog, game, entity, rules, itemRules, Open) : null;
            case RecordTypes.Actor when plugins.Contains(id):
                return Message("The actor's scene has no asset.");
        }
        if (itemRules is not { } items)
            return null;
        return id.Type switch
        {
            RecordTypes.Item when items.TryGet(id) is { } item => new ItemPanel(catalog, game, characters, items, item, Open),
            RecordTypes.Shop when plugins.TryGet<ShopRecord>(id) is { } shop => new ShopPanel(catalog, game, characters, items, shop, Open),
            RecordTypes.Loot when plugins.TryGet<LootRecord>(id) is { } loot => new LootPanel(catalog, game, items, loot, Open),
            RecordTypes.Recipe when plugins.TryGet<RecipeRecord>(id) is { } recipe => new RecipePanel(catalog, game, characters, items, recipe, Open),
            RecordTypes.Inventory when characters is { } party && UiPainter.HasFonts(plugins) => new PartyTabPanel(catalog, game, party, items),
            _ => null,
        };
    }

    /// <summary>An image's or a texture's own picture, or those a record names, such as a terrain's sky gradient, once each, in the order first named.</summary>
    private static List<(string? Label, RecordId? Opens, string Path)> ImagesOf(Showing showing)
    {
        if (showing.Catalog.Find(showing.Record)?.Asset("png") is { } own)
            return [(null, null, own.Path)];
        var named = new List<(RecordId Id, string Path, int Count)>();
        foreach (var (path, target) in Links(showing.Plugins.GetJson(showing.Record), ""))
        {
            if (target.Type is not (RecordTypes.Image or RecordTypes.Texture) || showing.Catalog.Find(target)?.Asset("png") is null)
                continue;
            var i = named.FindIndex(n => n.Id == target);
            if (i < 0)
                named.Add((target, path, 1));
            else
                named[i] = named[i] with { Count = named[i].Count + 1 };
        }
        return [.. named.Select(n => ((string?)(n.Count > 1 ? $"{n.Path} and {n.Count - 1} more" : n.Path), (RecordId?)n.Id, showing.Catalog.Find(n.Id)!.Asset("png")!.Path))];
    }

    /// <summary>Every field naming a record, with its path.</summary>
    private static IEnumerable<(string Path, RecordId Id)> Links(JsonNode? node, string path)
    {
        switch (node)
        {
            case JsonObject o:
                foreach (var (key, value) in o)
                {
                    if (key == "id" && path.Length == 0)
                        continue;
                    foreach (var link in Links(value, path.Length == 0 ? key : $"{path}.{key}"))
                        yield return link;
                }
                break;
            case JsonArray a:
                for (var i = 0; i < a.Count; i++)
                {
                    foreach (var link in Links(a[i], $"{path}[{i}]"))
                        yield return link;
                }
                break;
            case JsonValue v when v.TryGetValue(out string? text) && RecordId.TryParse(text, out var id):
                yield return (path, id);
                break;
        }
    }
}
