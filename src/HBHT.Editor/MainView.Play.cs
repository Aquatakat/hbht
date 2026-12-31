using System.Globalization;
using HBHT.Core;
using HBHT.Core.Playtest;
using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;
using HBHT.Plugins.Saves;
using Godot;

namespace HBHT.Editor;

// Playing the game with what's open, as it is now (docs/systems/editor.md#trying-it-in-the-game).
public partial class MainView
{
    private const double HearsEvery = 0.25;

    private PlaytestRun? _run;
    // Closing the last one, which the next waits for.
    private Task _closing = Task.CompletedTask;
    private PlaytestSpot? _playedAt;
    private string _playing = "";
    private int _plays;
    private double _sinceHeard;

    /// <summary>What a game is started from.</summary>
    private enum PlayFrom { Game, Spot, NewGame }

    private async Task PlayAsync(PlayFrom from, PlaytestSpot? spot = null, RecordId? opens = null)
    {
        if (_state is not { } state)
            return;
        // Only the last that's asked for starts.
        var play = ++_plays;
        Say("Starting the game…");
        // What's wrong is known once everything has been checked, a moment after an edit.
        while (!state.Behind.IsCompleted)
            await state.Behind;
        if (play != _plays || _state != state)
            return;
        var session = state.Session;
        if (session.Check.Report is { IsClean: false } report)
        {
            OpenPanel(ModBar.Command.Problems);
            Say($"The game won't start with {(report.Count == 1 ? "a problem in the mods: it's listed below, and a double-click goes to it." : $"{report.Count:N0} problems in the mods: they're listed below, and a double-click goes to one.")}");
            return;
        }
        if (from != PlayFrom.NewGame && state.Game?.Plugins != state.Plugins)
        {
            Say(state.GameNote ?? "There's no game to play.");
            return;
        }
        var (plugins, name, game) = (state.Plugins, session.Mod?.Manifest.Name ?? "Everything installed", from == PlayFrom.NewGame ? null : state.Game!.Game.Save());
        PlaytestStart? start = null;
        PlaytestFolder folder;
        try
        {
            (start, folder) = await Task.Run(() =>
            {
                var start = game is null ? null : PlaytestStart.Of(plugins, game, spot);
                return (start, PlaytestFolder.Make(plugins, name, start?.Save, DataPaths.Settings, opens));
            });
        }
        catch (PlaytestException e)
        {
            Say(e.Message);
            return;
        }
        StopPlaying();
        await _closing;
        if (play != _plays || _state != state)
        {
            folder.Delete();
            return;
        }
        // In development it's Godot that runs, and has to be told the project.
        _run = PlaytestRun.Start(OS.GetExecutablePath(), AppFolder.Exported ? [] : ["--path", ProjectSettings.GlobalizePath("res://")], folder);
        if (from == PlayFrom.Spot)
            _playedAt = spot;
        _playing = $"{name}{(start?.Save.Place is { } place ? string.Create(CultureInfo.InvariantCulture, $", from {place.Chunk} {place.Position.X:0.#},{place.Position.Z:0.#} in {RecordNames.Of(state.Catalog, place.MapSet)}") : ", from a new game's opening")}{(opens is { } menu ? $", with {RecordNames.Of(state.Catalog, menu)} up" : "")}";
        var passed = start?.Passed is { Count: > 0 } over ? $" Passed over as seen, as it starts there: {string.Join(", ", over.Select(p => RecordNames.Of(state.Catalog, p)))}." : "";
        var left = (Workspace.Typed.Records.Count > 0 ? $" What's typed on the JSON tab of {string.Join(", ", Workspace.Typed.Records)} isn't applied, so it isn't in it." : "")
            + (Refused() is { Count: > 0 } refused ? $" What's typed in {Listed(refused)} was refused, so it isn't in it." : "");
        _dock.Play.Clear();
        foreach (var warning in start?.Warnings ?? [])
            _dock.Play.Add(new PlaytestMessage(warning, IsError: false));
        _dock.Play.Show($"Playing {_playing}.{passed}{left}");
        _dock.CountSaid();
        if (_dock.Play.Count > 0 && _dock.Open is null)
            OpenPanel(ModBar.Command.GameSaid);
        Say($"Playing {_playing}.{passed}{left}{(from == PlayFrom.Spot ? " Ctrl+Shift+F5 plays from there again." : "")}");
        ShowBar();
    }

    /// <summary>Closes the game, if it's open.</summary>
    private void StopPlaying()
    {
        if (_run is not { } run)
            return;
        _run = null;
        var before = _closing;
        _closing = Task.Run(async () =>
        {
            await before;
            run.Dispose();
        });
        ShowBar();
    }

    /// <summary>Shows what the game has said since the last look, and whether it's been closed.</summary>
    private void LookAtGame(double delta)
    {
        if (_run is not { } run || (_sinceHeard += delta) < HearsEvery)
            return;
        _sinceHeard = 0;
        var hasEnded = run.HasEnded;
        var said = run.Read();
        foreach (var message in said)
            _dock.Play.Add(message);
        if (said.Count > 0)
        {
            _dock.CountSaid();
            Say($"The game says: {said[^1].Text}");
            if (_dock.Open is null)
                OpenPanel(ModBar.Command.GameSaid);
        }
        if (!hasEnded)
            return;
        var ended = run.Failed ? $"The game stopped by itself, with error {run.ExitCode}." : "The game was closed.";
        _dock.Play.Show($"{ended} It was playing {_playing}.");
        if (said.Count == 0)
            Say(ended);
        StopPlaying();
    }
}
