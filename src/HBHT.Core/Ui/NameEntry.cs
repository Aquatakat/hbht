using System.Text;
using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Ui;

/// <summary>
/// The name entry (<c>InputMenu</c>), which renames Alaron from the options menu: a grid of keys, 13 a row in the game's own, and
/// a name of up to 10 letters with a slot being chosen. Moving over the grid writes the key into the slot, as
/// the original's does, and A types it and moves on, but not past the last slot. Start goes to OK, and a second
/// Start confirms; B cancels.
/// </summary>
/// <remarks>
/// <para>
/// The letter the cursor writes is only shown until A types it: moving onto Rub Out, Cancel or OK puts back what
/// the slot held, an empty slot showing its underscore again, and rubbing out or confirming leaves it out, so
/// the grid's last three keys are never written into the name.
/// </para>
/// <para>
/// The first letter and any after a space are capitals, the rest small, whatever key wrote them.
/// </para>
/// <para>
/// On a PC the keyboard types too: a letter, digit or one of the keys' symbols goes into the slot and moves on,
/// Backspace rubs the last out, and Enter confirms. A name confirmed that's a cheat code isn't taken: the menu puts the entry
/// back on <see cref="Was"/> (<see cref="SystemMenu.Cheat"/>).
/// </para>
/// </remarks>
public sealed class NameEntry
{
    /// <summary>The longest a name is (<c>IMNameLength</c>).</summary>
    public const int MaxLength = Characters.Party.LongestName;

    /// <summary>The keys in a row of the game's own, where its record says nothing (<see cref="GameRecord.NameColumns"/>).</summary>
    public const int DefaultColumns = 13;

    /// <summary>What the grid's last three keys do: rub out, cancel, and confirm.</summary>
    public const char RubOutKey = '~', CancelKey = '`', OkKey = '\\';

    /// <summary>The grid's keys, in order: the characters, then rub out, cancel and OK (<c>InputMenu</c>'s key string).</summary>
    public const string Keys = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789<>|*_^\"'()!- " + "~`\\";

    private readonly StringBuilder _name;

    /// <summary>What the slot held before the cursor's key was written into it: a letter typed before, or null for an empty slot.</summary>
    private char? _kept;

    /// <param name="columns">How many keys the stick's up and down go by, which are a row of its menu's.</param>
    /// <param name="clock">What its menu goes by, which goes on once it's gone.</param>
    /// <param name="fades">Whether it fades in, rather than being there at once.</param>
    public NameEntry(string name, int columns = DefaultColumns, IMenuClock? clock = null, bool fades = true)
    {
        Clock = clock ?? new MenuClock();
        (Columns, OpenedAt, ShownFrom) = (Math.Clamp(columns, 1, Keys.Length), Clock.Ticks, fades ? Clock.Ticks : Clock.Ticks - SystemMenu.LongSince);
        Was = name;
        _name = new StringBuilder(name.Length > MaxLength ? name[..MaxLength] : name);
        Slot = Math.Min(_name.Length, MaxLength - 1);
        Key = Keys.IndexOf(OkKey);
        Keep();
    }

    /// <summary>The keys in a row.</summary>
    public int Columns { get; }

    /// <summary>What its menu goes by (<see cref="Menus.NamingModel"/>), and the ticks of it that it opened at, and came up or went at.</summary>
    public IMenuClock Clock { get; }
    public int OpenedAt { get; }
    public int ShownFrom { get; private set; }

    /// <summary>Whether it has gone, which it hasn't at once where it was cancelled or confirmed (<see cref="Closed"/>).</summary>
    public bool IsLeft { get; private set; }

    /// <summary>Goes up whenever the name or the key the cursor is on is another.</summary>
    public int Revision { get; private set; } = 1;

    internal void Close() => (IsLeft, ShownFrom) = (true, Clock.Ticks);

    /// <summary>What a key does.</summary>
    public static NameKey Does(int key) => Keys[key] switch { RubOutKey => NameKey.RubOut, CancelKey => NameKey.Cancel, OkKey => NameKey.Ok, _ => NameKey.Letter };

    /// <summary>The name it opened on.</summary>
    public string Was { get; }

    /// <summary>The name as it stands, with the slot being chosen in it.</summary>
    public string Name => _name.ToString();

    /// <summary>The slot being chosen: a letter's, or one past the last, where the next goes.</summary>
    public int Slot { get; private set; }

    /// <summary>The key the cursor is on.</summary>
    public int Key { get; private set; }

    /// <summary>The name chosen, once confirmed.</summary>
    public string? Chosen { get; private set; }

    /// <summary>Whether it was cancelled, or confirmed (<see cref="Chosen"/>): either way, it's closed.</summary>
    public bool Cancelled { get; private set; }

    public bool Closed => Cancelled || Chosen is not null;

    /// <summary>The stick: moves over the grid, wrapping round its rows, and writes the key into the slot.</summary>
    public void Move(int dx, int dy)
    {
        var rows = (Keys.Length + Columns - 1) / Columns;
        var (row, column) = (Key / Columns, Key % Columns);
        if (dx != 0)
        {
            Key = ((Key + dx) % Keys.Length + Keys.Length) % Keys.Length;
        }
        else
        {
            row = ((row + dy) % rows + rows) % rows;
            Key = Math.Min(row * Columns + column, Keys.Length - 1);
        }
        Write();
    }

    /// <summary>Puts the cursor on a key, as hovering does.</summary>
    public void Point(int key)
    {
        Key = Math.Clamp(key, 0, Keys.Length - 1);
        Write();
    }

    /// <summary>A: types the key and moves on, or rubs out, cancels or confirms.</summary>
    public void Accept()
    {
        switch (Keys[Key])
        {
            case RubOutKey:
                RubOut();
                break;
            case CancelKey:
                Cancelled = true;
                break;
            case OkKey:
                Confirm();
                break;
            default:
                Type(Keys[Key]);
                break;
        }
    }

    /// <summary>Start: goes to OK, or confirms if it's there.</summary>
    public void Start()
    {
        if (Keys[Key] == OkKey)
        {
            Confirm();
            return;
        }
        Key = Keys.IndexOf(OkKey);
        Restore();
        Revision++;
    }

    /// <summary>B: cancels, leaving the name as it was.</summary>
    public void Back() => Cancelled = true;

    /// <summary>A character typed on the keyboard: written into the slot, which moves on, if a key has it.</summary>
    public bool Type(char c)
    {
        var upper = char.ToUpperInvariant(c);
        var key = Keys.IndexOf(upper);
        if (key < 0 || key >= Keys.Length - 3)
            return false;
        Key = key;
        Write();
        // The last slot takes each letter in turn.
        Slot = Math.Min(Slot + 1, MaxLength - 1);
        Keep();
        Revision++;
        return true;
    }

    /// <summary>Rubs out the last letter, and the slot goes where the next goes.</summary>
    public void RubOut()
    {
        Restore();
        if (_name.Length > 0)
            _name.Remove(_name.Length - 1, 1);
        Slot = Math.Min(_name.Length, MaxLength - 1);
        Keep();
        Revision++;
    }

    /// <summary>Confirms the name as typed, without a letter the cursor only shows in the slot.</summary>
    public void Confirm()
    {
        Restore();
        Revision++;
        var name = _name.ToString().Trim();
        if (name.Length > 0)
            Chosen = name;
        else
            Cancelled = true;
    }

    /// <summary>Writes the cursor's key into the slot, if it's a character, in the name's case; on the last three keys, puts the slot back.</summary>
    private void Write()
    {
        Revision++;
        var c = Keys[Key];
        if (c is RubOutKey or CancelKey or OkKey)
        {
            Restore();
            return;
        }
        var capital = Slot == 0 || _name[Slot - 1] == ' ';
        c = capital ? char.ToUpperInvariant(c) : char.ToLowerInvariant(c);
        if (Slot < _name.Length)
            _name[Slot] = c;
        else
            _name.Append(c);
    }

    /// <summary>Notes what the slot holds now, as what it goes back to when the cursor leaves the characters.</summary>
    private void Keep() => _kept = Slot < _name.Length ? _name[Slot] : null;

    /// <summary>Puts the slot back as it was before the cursor wrote into it: the letter it held, or empty.</summary>
    private void Restore()
    {
        if (_kept is { } kept)
            _name[Slot] = kept;
        else if (Slot < _name.Length)
            _name.Length = Slot;
    }
}
