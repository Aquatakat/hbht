using HBHT.Core.Characters;
using HBHT.Core.Items;
using HBHT.Core.Lua;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;

namespace HBHT.Editor;

/// <summary>
/// What every page of the editor shows and changes: the session (<see cref="ModSession"/>) with what the previews play over its plugins, the editor's
/// game, its characters' and items' rules, and the parsed models. It follows each change of the session, then tells the pages (<see cref="Changed"/>), so
/// they find it all up to date together. Opening another mod is a new one.
/// </summary>
public sealed class EditorState : IDisposable
{
    private EditorState(ModSession session, EditorGame? game, string? gameNote)
    {
        Session = session;
        (Game, GameNote) = (game, gameNote);
        Models = new Models(session.Plugins);
        ReadRules();
        session.Changed += Follow;
    }

    /// <summary>Opens a session off the main thread, with a new game over it, and shows it at once: the atlas and the whole check come as <see cref="CatchUp"/> does them.</summary>
    public static async Task<EditorState> OpenAsync(Func<ModSession> open)
    {
        var (session, game, note) = await Task.Run(() =>
        {
            var session = open();
            var (game, note) = EditorGame.Over(session.Plugins, session.Check.Report);
            return (session, game, note);
        });
        var state = new EditorState(session, game, note);
        state.CatchUp();
        return state;
    }

    public ModSession Session { get; }

    public PluginSet Plugins => Session.Plugins;

    public PluginCatalog Catalog => Session.Catalog;

    /// <summary>The editor's game, the same one over each edit (<see cref="EditorGame.GoOnAs"/>), or null where none can be played.</summary>
    public EditorGame? Game { get; private set; }

    /// <summary>What the game had to leave out, as it started or at the last edit, in words; null for nothing.</summary>
    public string? GameNote { get; private set; }

    /// <summary>The characters' rules and the items of the game's own plugins, or null where there are none.</summary>
    public CharacterRules? Rules { get; private set; }
    public ItemCatalog? Items { get; private set; }

    /// <summary>The parsed models, the same ones after an edit unless it can have changed one.</summary>
    public Models Models { get; private set; }

    /// <summary>What's wrong in the mod's own Lua (<see cref="LuaCheck.OfMod"/>), found again after each change as it's first asked for.</summary>
    public IReadOnlyList<(RecordId File, int Line, string Message)> WrongInLua
    {
        get
        {
            if (_luaOf != Catalog)
                (_luaOf, _lua) = (Catalog, LuaCheck.OfMod(Session));
            return _lua;
        }
    }

    /// <summary>What in the mod is worth a look and isn't wrong (<see cref="ModNotes"/>), found again after each change as it's first asked for.</summary>
    public IReadOnlyList<ModNote> Notes
    {
        get
        {
            if (_notesOf != Catalog)
                (_notesOf, _notes) = (Catalog, ModNotes.Of(Session));
            return _notes;
        }
    }

    private PluginCatalog? _notesOf;
    private IReadOnlyList<ModNote> _notes = [];
    private PluginCatalog? _luaOf;
    private IReadOnlyList<(RecordId File, int Line, string Message)> _lua = [];

    /// <summary>The spots that the mod's cut-scenes were given to be tried at.</summary>
    public StageSpots Spots { get; set; } = new(null);

    /// <summary>What's being worked out behind the last change, which scripts wait for.</summary>
    public Task Behind { get; private set; } = Task.CompletedTask;

    /// <summary>The session changed, and everything here with it.</summary>
    public event Action<SessionChange>? Changed;

    public void Dispose()
    {
        Session.Changed -= Follow;
        Models.Dispose();
    }

    private void Follow(SessionChange change)
    {
        if (change.Event is not (SessionEvent.CaughtUp or SessionEvent.Saved))
        {
            (var game, GameNote) = EditorGame.Over(Plugins, Session.Check.Report, Game, change.Renamed);
            if (Game is not null && game is not null)
                Game.GoOnAs(game);
            else
                Game = game;
            ReadRules();
            // A camera's move draws nothing, so the models are what they were.
            if (change.Everything || change.Assets && change.Records.All(r => r.Type != RecordTypes.CameraMove) || change.Records.Any(r => r.Type is RecordTypes.Actor or RecordTypes.Scene or RecordTypes.Animation or RecordTypes.Image or RecordTypes.Texture))
            {
                Models.Dispose();
                Models = new Models(Plugins);
            }
            else
            {
                Models.Follow(Plugins);
            }
        }
        Changed?.Invoke(change);
        if (change.Event is not (SessionEvent.CaughtUp or SessionEvent.Saved))
            CatchUp();
    }

    private void ReadRules()
    {
        var played = Game?.Plugins ?? Plugins;
        (Rules, Items) = (EditorCharacters.Rules(played), EditorCharacters.Items(played));
    }

    private void CatchUp() => Behind = BackgroundTask.Report(Session.CatchUpAsync());
}
