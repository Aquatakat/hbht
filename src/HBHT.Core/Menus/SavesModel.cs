using System.Security.Cryptography;
using System.Text;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>The save and load screens' model, from their state (<see cref="SaveMenu"/>). One that has been left is there still for its menu to fade out on.</summary>
/// <param name="saves">The screen, or null for none, which shows nothing.</param>
/// <param name="where">Where it's up.</param>
public sealed class SavesModel(SaveMenu? saves, SystemPlace where = SystemPlace.Trek) : IMenuModel
{
    /// <summary>No screen.</summary>
    public static SavesModel None { get; } = new(null);

    // Its files are looked for once each.
    private readonly Dictionary<SaveSlot, (RecordId Id, string File)?> _pictures = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<RecordId, string> _files = [];

    /// <summary>The screen it's of.</summary>
    public SaveMenu? Saves { get; } = saves;

    public MenuKind Kind => MenuKind.Saves;

    public int Ticks => Saves?.Clock.Ticks ?? 0;

    public bool Shown => Saves is { IsLeft: false };

    public int ShownFrom => Saves?.ShownFrom ?? 0;

    public int StartedFrom => Saves?.ActionsFrom ?? 0;

    public int Version => Saves?.Revision ?? 0;

    public object? Value(string name) => name switch
    {
        MenuModels.Where => where.ToString(),
        MenuModels.Saving => Saves!.Saving,
        MenuModels.SaveCount => Saves!.Slots.Count,
        MenuModels.SavesTurned => Saves!.Turned,
        MenuModels.SaveSlotShown => Math.Min(Saves!.Slot + 1, Saves.Slots.Count),
        MenuModels.SaveBefore => Saves!.Slot > 0,
        MenuModels.SaveAfter => Saves!.Slot < Saves.Slots.Count - 1,
        MenuModels.Asking => Saves!.Choice is not null,
        _ when name.StartsWith(MenuModels.ShownSave + ".", StringComparison.Ordinal) => Of(Saves!.Slot, name[(MenuModels.ShownSave.Length + 1)..]),
        _ => throw new ArgumentException($"The saves have nothing called {name}.", nameof(name)),
    };

    public string? FileOf(RecordId image) => _files.GetValueOrDefault(image);

    public int Rows(string list) => list switch
    {
        MenuModels.Saves => Saves?.Slots.Count ?? 0,
        MenuModels.Actions => Saves?.Actions.Rows.Count ?? 0,
        _ => throw new ArgumentException($"The saves have no list called {list}.", nameof(list)),
    };

    /// <summary>Under a question no action is the one chosen, as the cursor that moves is the question's.</summary>
    public bool IsUsed(string list) => list != MenuModels.Actions || Saves?.Choice is null;

    public int Cursor(string list) => (list == MenuModels.Saves ? Saves?.Slot : Saves?.Actions.Cursor) ?? 0;

    public object? Value(string list, int row, string name) => (list, name) switch
    {
        (MenuModels.Saves, MenuModels.SaveNumber) => row + 1,
        (MenuModels.Saves, _) => Of(row, name),
        (_, MenuModels.ActionIs) => Saves!.Actions.Rows[row].ToString(),
        (_, MenuModels.ActionText) => Saves!.Label(Saves.Actions.Rows[row]),
        (_, MenuModels.ActionNumber) => row + 1,
        _ => throw new ArgumentException($"The saves have no {name} in {list}.", nameof(name)),
    };

    private object? Of(int slot, string name)
    {
        var its = Saves!.Slots.ElementAtOrDefault(slot);
        return name switch
        {
            MenuModels.SaveThere => its is not null,
            MenuModels.SaveName => its is not null ? Saves.Name(its) : Saves.BlankOf(slot),
            MenuModels.SaveHours => its is not null ? Saves.Hours(its) : "",
            MenuModels.SavePicture => its is not null ? PictureOf(its) : null,
            _ when name.StartsWith(MenuModels.SavePortrait + ".", StringComparison.Ordinal) && int.TryParse(name.AsSpan(MenuModels.SavePortrait.Length + 1), out var place) =>
                its is not null && Saves.Portraits(its) is var all && place <= all.Count ? all[place - 1] : null,
            _ => throw new ArgumentException($"The saves have nothing called {name}.", nameof(name)),
        };
    }

    /// <summary>A save's picture, whose ID is another one's as soon as the file is, as saving over a game writes it anew.</summary>
    private RecordId? PictureOf(SaveSlot slot)
    {
        if (!_pictures.TryGetValue(slot, out var picture))
        {
            if (slot.Screenshot is { } file)
            {
                var key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{file} {slot.Written.Ticks} {File.GetLastWriteTimeUtc(file).Ticks}")))[..32];
                picture = (RecordId.OfEngine(RecordTypes.Image, "save_" + key), file);
                _files[picture.Value.Id] = file;
            }
            _pictures[slot] = picture;
        }
        return picture?.Id;
    }
}
