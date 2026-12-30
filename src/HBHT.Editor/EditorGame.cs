using HBHT.Core;
using HBHT.Core.Characters;
using HBHT.Core.Flags;
using HBHT.Core.Sky;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;
using HBHT.Rom.Rig;
using Godot;

namespace HBHT.Editor;

/// <summary>What became of the editor's game, for the pages that show it.</summary>
public enum GameEvent
{
    /// <summary>Something in it changed, as a flag set by hand or by a script.</summary>
    Played,
    /// <summary>It's another game: a checkpoint's, a save's or a new one.</summary>
    Replaced,
}

/// <summary>
/// The game the editor shows (the core's <see cref="GameState"/>): a new game's, a checkpoint's or a
/// save's. Flag pages show and set its flags, scripts play against it and change it, and the pages
/// that try things on its party use copies. It can be saved, for the runtime to start from.
/// </summary>
public sealed class EditorGame
{
    private PluginSet _plugins;
    /// <summary>The party as it was loaded, which resetting it goes back to.</summary>
    private SaveParty _loadedParty;
    /// <summary>The game as it started, written out, to tell whether anything has happened in it since.</summary>
    private string _started = "";

    /// <summary>A new game. Throws if the plugins are older than the records a game needs.</summary>
    public EditorGame(PluginSet plugins)
    {
        _plugins = plugins;
        Game = GameState.NewGame(plugins);
        _loadedParty = Game.SaveParty();
        Sky = SkyOver(Game);
        _started = SaveFile.Serialize(Game.Save());
    }

    /// <summary>
    /// A game going on over other plugins, those it's played over after an edit: its flags, its party and where it stands, saved and loaded.
    /// What it couldn't keep is in <see cref="Lost"/>. Throws as a new game does.
    /// </summary>
    private EditorGame(PluginSet plugins, EditorGame was, NewIds? renamed)
    {
        _plugins = plugins;
        // They're the plugins that are open, whatever it was saved with.
        var save = was.Game.Save() with { Plugins = [] };
        var party = was._loadedParty;
        // What it has goes on under the ID it has now.
        if (renamed is not null)
            (save, party) = (SaveFile.Renamed(save, renamed), SaveFile.Renamed(save with { Party = party }, renamed).Party);
        var lost = new List<string>();
        if (save.Place is { } place && (plugins.TryGet<MapSetRecord>(place.MapSet) is null || ChunkRecord.CellOf(place.Chunk) is not { } cell
            || plugins.ChunkAt(place.MapSet, cell.Row, cell.Column) is null))
        {
            lost.Add($"There's no {place.Chunk} in {place.MapSet} any more, where it stood, so it's back where a new game starts.");
            save = save with { Place = null };
        }
        Game = GameState.Load(plugins, save);
        lost.AddRange(Game.Problems);
        Lost = lost;
        Sky = SkyOver(Game);
        (Name, IsNewGame, Check, Console, _loadedParty) = (was.Name, was.IsNewGame, was.Check, was.Console, party);
    }

    /// <summary>What the game had that an edit to the plugins left it without, such as a flag whose record is gone.</summary>
    public IReadOnlyList<string> Lost { get; private set; } = [];

    /// <summary>Something in it changed, or it's another game, with the page that did it, or null. An edit to the plugins isn't told here, as the session's change is.</summary>
    public event Action<GameEvent, Godot.Node?>? Changed;

    /// <summary>
    /// Goes on as another, over the plugins as an edit left them, so that the pages that hold this one have it without being made again. What they took
    /// from its <see cref="Game"/> is the old one's.
    /// </summary>
    public void GoOnAs(EditorGame next)
    {
        (_plugins, Game, Sky, Lost, _started) = (next._plugins, next.Game, next.Sky, next.Lost, next._started);
        (Name, IsNewGame, Check, Console, _loadedParty) = (next.Name, next.IsNewGame, next.Check, next.Console, next._loadedParty);
    }

    /// <summary>
    /// A new game over the plugins, or where a mod's mistake keeps one from starting, over those without problems, else the base game alone. The
    /// note says when mods are left out and why, and when there's no game at all, which leaves it null.
    /// </summary>
    /// <param name="was">
    /// The game before an edit to the plugins, which goes on over them. A new game nothing has happened in starts again, so that what a new
    /// game is made of can be edited.
    /// </param>
    /// <param name="renamed">What the edit gave other IDs, which that game has it by.</param>
    public static (EditorGame? Game, string? Note) Over(PluginSet plugins, ValidationReport report, EditorGame? was = null, NewIds? renamed = null)
    {
        if (was is { IsNewGame: true } && SaveFile.Serialize(was.Game.Save()) == was._started)
            was = null;
        var mods = plugins.Plugins.Select(p => p.Manifest.Id).Where(id => id != RecordId.BaseNamespace).ToList();
        var broken = report.All.Select(p => p.Plugin).Distinct().Intersect(mods).ToList();
        Exception? first = null;
        foreach (var without in new[] { [], broken, mods })
        {
            // Nothing more is left out than the try before.
            if (first is not null && without.Count == 0)
                continue;
            try
            {
                var over = first is null ? plugins : plugins.Without(without);
                var game = was is null ? new EditorGame(over) : new EditorGame(over, was, renamed);
                var left = mods.Except(game.Plugins.Plugins.Select(p => p.Manifest.Id));
                List<string> notes = [];
                if (first is not null)
                    notes.Add($"A new game can't start with these mods ({first.Message}), so the editor's game plays without {string.Join(", ", left)}.");
                if (game.Lost.Count > 0)
                    notes.Add($"The editor's game couldn't keep everything: {string.Join(" ", game.Lost.Take(3))}{(game.Lost.Count > 3 ? $" And {game.Lost.Count - 3} more." : "")}");
                return (game, notes.Count == 0 ? null : string.Join('\n', notes));
            }
            catch (Exception e)
            {
                // Whatever a record a mod changed makes the rules throw; what's wrong with it is in the report.
                GD.PrintErr($"No game{(first is null ? "" : $" without {string.Join(", ", without)}")}: {e}");
                first ??= e;
            }
        }
        return (null, $"There's no game to play: {first!.Message}");
    }

    /// <summary>The plugins it plays over: the editor's, but for any mods it can't start with (<see cref="Over"/>).</summary>
    public PluginSet Plugins => _plugins;

    public GameState Game { get; private set; }

    /// <summary>
    /// Where the editor's windows fire their events on the game's triggers (2.10), as the pause menu's do: the first spell's
    /// and first potion's help show there too. What can't be done goes to Godot's warnings.
    /// </summary>
    public Core.Events.FireEvent Events => Game.Triggers.InPlace(Game, GD.PushWarning);

    /// <summary>
    /// The sky over where the game stands, at its time of day, which lights the previews' lit display lists as the RSP does
    /// (<see cref="Views.N64Material.SetSkyLight"/>), as trek's sky lights the runtime's.
    /// </summary>
    public SkyDirector Sky { get; private set; }

    public FlagNetwork Network => Game.Flags;

    /// <summary>What the game is, such as "a new game" or a checkpoint's label.</summary>
    public string Name { get; private set; } = "a new game";

    /// <summary>Whether it's a new game's, so pages call its party "New game Alaron".</summary>
    public bool IsNewGame { get; private set; } = true;

    /// <summary>
    /// After loading a checkpoint, how the port's derived flags compare with the console's; after
    /// loading a save, what it couldn't use.
    /// </summary>
    public string? Check { get; private set; }

    /// <summary>The console's values, from the loaded checkpoint.</summary>
    public IReadOnlyList<bool>? Console { get; private set; }

    public void NewGame()
    {
        Start(GameState.NewGame(_plugins), "a new game", isNew: true);
        Check = null;
        Changed?.Invoke(GameEvent.Replaced, null);
    }

    /// <summary>
    /// A checkpoint (an ares state, see docs/reference-rig.md), as a save made from it loads
    /// (<see cref="CheckpointSave"/>), and how the port's derived flags compare with the console's. A
    /// state with no party gives a new game's party with the checkpoint's plain flags.
    /// </summary>
    public void LoadCheckpoint(string path)
    {
        var checkpoint = AresCheckpoint.Read(path);
        var console = checkpoint.Flags;
        var label = CheckpointSave.Label(path);
        GameState game;
        try
        {
            game = GameState.Load(_plugins, CheckpointSave.Convert(checkpoint, _plugins, label));
        }
        catch (InvalidDataException)
        {
            game = GameState.NewGame(_plugins);
            game.Flags.Restore(h => h < console.Count && console[h]);
        }
        Start(game, label, isNew: false);
        Console = console;
        var derived = Enumerable.Range(0, Math.Min(console.Count, Network.Count)).Where(Network.IsDerived).ToList();
        var wrong = derived.Where(h => Network.Peek(h) != console[h]).ToList();
        Check = wrong.Count == 0
            ? $"The network reproduces all {derived.Count:N0} of the checkpoint's derived flags. {console.Count(v => v):N0} flags are set."
            : $"{wrong.Count:N0} of {derived.Count:N0} derived flags differ from the console's: {string.Join(", ", wrong.Take(20))}{(wrong.Count > 20 ? "…" : "")}";
        Changed?.Invoke(GameEvent.Replaced, null);
    }

    /// <summary>A save in the port's format.</summary>
    public void LoadSave(string path)
    {
        var game = GameState.Load(_plugins, SaveFile.Read(path, _plugins));
        Start(game, game.Label ?? Path.GetFileNameWithoutExtension(path), isNew: false);
        Check = game.Problems.Count == 0 ? null : $"Loading it couldn't use: {string.Join(" ", game.Problems)}";
        Changed?.Invoke(GameEvent.Replaced, null);
    }

    /// <summary>Saves the game as it stands, flags, party and all, where the save it came from stood.</summary>
    public void Save(string path)
    {
        Game.Label = Name;
        SaveFile.Write(path, Game.Save());
    }

    /// <summary>Goes on from what became of a copy of it that something was tried on, on <paramref name="page"/>. The copy is done with: it's loaded again, as it was made ready for the trial.</summary>
    public void GoOnFrom(GameState tried, Node page)
    {
        Game = GameState.Load(_plugins, tried.Save() with { Plugins = [] });
        Sky = SkyOver(Game);
        Edited(page);
    }

    /// <summary>Puts the party back as it was loaded.</summary>
    public void ResetParty() => Game.LoadParty(_loadedParty);

    /// <summary>A copy of the party to try things on, which doesn't write the flags.</summary>
    public Party CopyParty() => Game.CopyParty();

    /// <summary>After a flag is set or cleared, by hand or by a script, on <paramref name="page"/>.</summary>
    public void Edited(Node page)
    {
        if (!Name.EndsWith(", edited", StringComparison.Ordinal))
            Name += ", edited";
        Changed?.Invoke(GameEvent.Played, page);
    }

    private void Start(GameState game, string name, bool isNew)
    {
        Game = game;
        Sky = SkyOver(game);
        _loadedParty = game.SaveParty();
        (Name, IsNewGame, Console) = (name, isNew, null);
        _started = SaveFile.Serialize(game.Save());
    }

    /// <summary>The sky of the chunk the game stands in, chosen at once, as a save's or a new game's start chooses it.</summary>
    private static SkyDirector SkyOver(GameState game)
    {
        var sky = new SkyDirector(game.Plugins, game.Clock, game.Weather, game.Random.Twinkle);
        var start = GameStart.For(game);
        sky.Enter(ChunkRecord.CellOf(start.Chunk) is { } cell ? game.Plugins.ChunkAt(start.Set.Id, cell.Row, cell.Column) : null);
        sky.Apply();
        return sky;
    }
}
