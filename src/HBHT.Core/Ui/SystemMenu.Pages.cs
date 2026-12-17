using HBHT.Core.Characters;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Ui;

/// <summary>The System tab's pages (<see cref="ISystemPage"/>): what the stick, A, B and the mouse do on each.</summary>
public sealed partial class SystemMenu
{
    /// <summary>The list: A opens a row's screen, or ends the menu for Credits or Help; and the quit box over it, which takes the presses while it's up.</summary>
    private sealed class ListPage(SystemMenu menu) : ISystemPage
    {
        public SystemPage Kind => SystemPage.List;

        public void MoveCursor(int by)
        {
            if (!menu.Overlay.MoveCursor(by))
                menu.Items.Move(by);
        }

        public void Sideways(int by)
        {
        }

        public PauseExit? Accept()
        {
            if (menu.Quitting is { } quitting)
                return menu.AnswerQuit(quitting.Choices.Cursor);
            var item = menu.Items.Current;
            switch (item)
            {
                case SystemItem.NewGame:
                    // The name entry on the new game's leader, Alaron (IntroMenu.ShowNameEntry, 0x800437f8).
                    menu.FadeFrom();
                    menu.Rename = new NameEntry(menu.Party.Leader?.Name ?? "");
                    menu._page = new RenamePage(menu);
                    return null;
                case SystemItem.LoadGame or SystemItem.SaveGame:
                    menu.FadeFrom();
                    menu.Saves = SaveMenu.From(menu._plugins, item == SystemItem.SaveGame, menu._savesFolder, menu._listSaves);
                    menu._page = new SavesPage(menu);
                    return null;
                case SystemItem.Options:
                    menu.FadeFrom();
                    menu.Options = new OptionsMenu(menu.Settings, inGame: !menu.Title, menu._screen(), menu._renderer);
                    menu._page = new OptionsPage(menu);
                    return null;
                case SystemItem.Theater:
                    menu.ShowTheatre();
                    return null;
                case SystemItem.Credits:
                    return PauseExit.Credits;
                case SystemItem.Help:
                    return PauseExit.Help;
                case SystemItem.Flee:
                    return PauseExit.Flee;
                case SystemItem.Skip:
                    return PauseExit.Skip;
                case SystemItem.Quit when menu.Title:
                    return menu.Ended = PauseExit.Quit;
                case SystemItem.Update:
                    return menu.Ended = PauseExit.Update;
                case SystemItem.Quit:
                    menu.AskQuit();
                    return null;
                default:
                    return null;
            }
        }

        /// <summary>B takes the quit box down, or on the list closes the menu.</summary>
        public bool Back()
        {
            if (menu.Quitting is null)
                return false;
            menu.Overlay.CloseChoice();
            return true;
        }

        public void Point(int row)
        {
            if (menu.Quitting is null)
                menu.Items.Point(row);
        }
    }

    /// <summary>
    /// The options, and their pages: A follows a link, Rename Character opens the name entry, and Renderer asks whether to restart on
    /// another, in a box that takes the presses while it's up, as does the box saying how the restart went.
    /// </summary>
    private sealed class OptionsPage(SystemMenu menu) : ISystemPage
    {
        public SystemPage Kind => SystemPage.Options;

        public void MoveCursor(int by)
        {
            if (!menu.Overlay.HasPopup)
                menu.Options!.MoveCursor(by);
            else
                menu.Overlay.MoveCursor(by);
        }

        public void Sideways(int by)
        {
            if (!menu.Overlay.HasPopup)
                menu.Options!.Change(by);
        }

        public PauseExit? Accept()
        {
            if (menu.Overlay.Dismiss())
                return null;
            if (menu.Overlay.Choice is { } choice)
                return menu.AnswerRenderer(choice.Choices.Cursor);
            var options = menu.Options!;
            var before = options.Copy();
            switch (options.Accept())
            {
                case OptionLink.RenameCharacter when menu.Party.Leader is { } leader:
                    menu.FadeFrom(before);
                    menu.Rename = new NameEntry(leader.Name);
                    menu._page = new RenamePage(menu);
                    break;
                case OptionLink.Renderer:
                    menu.AskRenderer();
                    break;
                default:
                    if (options.Page != before.Page)
                        menu.FadeFrom(before);
                    break;
            }
            return null;
        }

        public bool Back()
        {
            if (menu.Overlay.Dismiss())
                return true;
            if (menu.Overlay.Choice is not null)
            {
                menu.Overlay.CloseChoice();
                return true;
            }
            var options = menu.Options!;
            var before = options.Copy();
            if (!options.Back())
                menu.ToList();
            else
                menu.FadeFrom(before);
            return true;
        }

        public void Point(int row)
        {
            if (!menu.Overlay.HasPopup)
                menu.Options!.Point(row);
        }
    }

    /// <summary>The save and load screens, which go back to the list once they're done.</summary>
    private sealed class SavesPage(SystemMenu menu) : ISystemPage
    {
        public SystemPage Kind => SystemPage.Saves;

        public void MoveCursor(int by) => menu.Saves!.MoveCursor(by);

        public void Sideways(int by) => menu.Saves!.Shift(by);

        public PauseExit? Accept()
        {
            var saves = menu.Saves!;
            saves.Accept();
            if (saves.Closed)
                menu.ToList();
            return null;
        }

        public bool Back()
        {
            var saves = menu.Saves!;
            saves.Back();
            if (saves.Closed)
                menu.ToList();
            return true;
        }

        public void Point(int row) => menu.Saves!.Point(row);
    }

    /// <summary>The name entry over the options, which renames Alaron as it closes.</summary>
    private sealed class RenamePage(SystemMenu menu) : ISystemPage
    {
        public SystemPage Kind => SystemPage.Rename;

        public void MoveCursor(int by)
        {
            if (menu.Overlay.Message is null)
                menu.Rename!.Move(0, by);
        }

        public void Sideways(int by)
        {
            if (menu.Overlay.Message is null)
                menu.Rename!.Move(by, 0);
        }

        public PauseExit? Accept()
        {
            // A cheat's message takes the press first (TextPopup, the newest widget).
            if (menu.Ended is not null || menu.Overlay.Dismiss())
                return null;
            menu.Rename!.Accept();
            menu.CloseRename();
            return menu.Ended;
        }

        public bool Back()
        {
            if (menu.Ended is not null || menu.Overlay.Dismiss())
                return true;
            menu.Rename!.Back();
            menu.CloseRename();
            return true;
        }

        public void Point(int row)
        {
        }
    }

    /// <summary>The Theatre's page: A on a seen cinematic ends the menu to play it.</summary>
    private sealed class TheatrePage(SystemMenu menu) : ISystemPage
    {
        public SystemPage Kind => SystemPage.Theatre;

        public void MoveCursor(int by) => menu.Theatre!.MoveCursor(by);

        public void Sideways(int by)
        {
        }

        public PauseExit? Accept()
        {
            var theatre = menu.Theatre!;
            theatre.Accept();
            return theatre.Chosen is { } cinematic ? PauseExit.Theatre(cinematic) : null;
        }

        public bool Back()
        {
            menu.ToList();
            return true;
        }

        public void Point(int row) => menu.Theatre!.Point(row);
    }
}
