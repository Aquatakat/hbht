namespace HBHT.Plugins.Forms;

/// <summary>
/// How a page of its own lays a record out (docs/systems/editor.md#pages-of-their-own): its fields in sections by what they're to whoever makes it, rather than as the JSON holds them, some side by
/// side. It only says where a field goes. What a row is, and everything that can be done with it, is <see cref="FormRows"/>'s, as in any form, and a field no section has is in the last one, so that
/// nothing's out of reach and a new field needs nothing here.
/// </summary>
/// <param name="Rest">What the section of every field that no other has is called.</param>
public sealed record FormLayout(IReadOnlyList<FormSection> Sections, string Rest = "Everything else")
{
    /// <summary>The section a field is in, or null for the rest.</summary>
    public FormSection? Of(FieldPath path) => Sections.SelectMany(s => s.Columns.SelectMany(c => c.Parts).Where(p => p.IsFields && PluginSet.IsIn(path.Text, p.Path)).Select(p => (Section: s, p.Path.Length)))
        .OrderByDescending(s => s.Length).Select(s => s.Section).FirstOrDefault() ?? Sections.FirstOrDefault(s => s.Of is { } of && PluginSet.IsIn(path.Text, of));
}

/// <summary>A part of a page with a title over it, which folds.</summary>
/// <param name="Columns">What's in it, side by side where there's room and one under another where there isn't.</param>
public sealed record FormSection(string Title, params FormColumn[] Columns)
{
    /// <summary>The object it's all of, so that what's done with the title is done with that; with none of it there, making it is all there is. Null for fields of several.</summary>
    public string? Of { get; init; }

    /// <summary>Whether it's folded up until it's wanted.</summary>
    public bool IsFolded { get; init; }
}

/// <summary>Some of a section's parts, one under another.</summary>
public sealed record FormColumn(params FormPart[] Parts)
{
    public string? Title { get; init; }

    /// <summary>The narrowest it's of use, which says how many go side by side.</summary>
    public int Least { get; init; } = 280;

    /// <summary>The widest it's of use.</summary>
    public int Most { get; init; } = int.MaxValue;

    /// <summary>Whether it's a name and a number to a row, with nothing between or after them.</summary>
    public bool IsTight { get; init; }
}

/// <summary>How a part of a page shows.</summary>
public enum PartShow
{
    /// <summary>The field has a row, set or not.</summary>
    Always,
    /// <summary>The field has a row once it's set, and until then is named at the end of the column.</summary>
    WhenSet,
    /// <summary>What's in an object, a list or a map has its rows here, without one for the thing itself.</summary>
    Inside,
    /// <summary>A map by the records of a type has a row for every record there is: a sheet's skills, learnt or not.</summary>
    EveryKey,
    /// <summary>A list's elements are the rows of a table (<see cref="FormPart.Table"/>).</summary>
    Table,
    /// <summary>A control of the page's own, by its name.</summary>
    Panel,
    /// <summary>Something to say.</summary>
    Hint,
}

/// <summary>A part of a page: a field by its path from the record, such as <c>sheet.level</c>, a control by its name, or what there is to say.</summary>
public sealed record FormPart(string Path, PartShow Show = PartShow.Always)
{
    /// <summary>What it's called here, where its own label would leave it unclear, or null for that.</summary>
    public string? Label { get; init; }

    /// <summary>For <see cref="PartShow.EveryKey"/>, what a key that isn't in the map reads as.</summary>
    public string? Blank { get; init; }

    /// <summary>For <see cref="PartShow.EveryKey"/>, a record that doesn't go there though it's of the type.</summary>
    public string? Without { get; init; }

    public FormTable? Table { get; init; }

    internal bool IsFields => Show is not PartShow.Panel and not PartShow.Hint;
}

/// <summary>The columns of a list that's a table, between what each row is of, its first field, and the buttons at its end.</summary>
public sealed record FormTable(params TableColumn[] Columns);

/// <summary>A column of a table: one of the element's fields to change, or something the page works out of it.</summary>
/// <param name="Title">What's over it.</param>
/// <param name="Field">The field, or null for what the page says by <paramref name="Title"/>.</param>
/// <param name="From">How wide the table has to be for it to be there.</param>
public sealed record TableColumn(string Title, int Width, string? Field = null, int From = 0, string? Tooltip = null);

/// <summary>The pages of their own there are.</summary>
public static class FormLayouts
{
    /// <summary>What an entity's page has beside its fields: how they look, and what hangs on them (<see cref="EntityTies"/>).</summary>
    public const string Looks = "looks", Ties = "ties";

    /// <summary>What a shop's page has beside its fields: who keeps it and what opens it, and whom the prices are for.</summary>
    public const string Keeper = "keeper", Prices = "prices";

    /// <summary>A character as a character sheet has one: who they are, what they're good at, what they carry, how they fight, and the rest.</summary>
    public static FormLayout Entity(RecordForm form)
    {
        var hasSheet = form.Json?["sheet"] is not null;
        // A skill that a sheet leaves out can't be learnt, which is another thing than a level of 0.
        const string never = "can't";
        FormPart[] who = [new("name"), new("portrait"), new("body.actor") { Label = "Model" }];
        if (hasSheet)
            who = [.. who, new("sheet.level"), new("sheet.category"), new("sheet.school"), new("sheet.aspect"), new("sheet.trueName", PartShow.WhenSet), new("sheet.trueNameLearned", PartShow.WhenSet), new("sheet.heavy", PartShow.WhenSet)];
        var sections = new List<FormSection>
        {
            new("Who they are", new FormColumn(who) { Least = 290, Most = 520 }, new FormColumn(new FormPart(Looks, PartShow.Panel)) { Least = 170, Most = 300 }, new FormColumn(new FormPart(Ties, PartShow.Panel)) { Least = 260, Most = 560 }),
        };
        if (hasSheet)
        {
            sections.Add(new("What they're good at",
                new FormColumn(new FormPart("sheet.attributes", PartShow.EveryKey) { Without = "aidyn:stat/6" }) { Title = "Attributes", Least = 162, Most = 210, IsTight = true },
                new FormColumn(new FormPart("sheet.skills", PartShow.EveryKey) { Blank = never }) { Title = "Skills", Least = 162, Most = 210, IsTight = true },
                new FormColumn(new FormPart("sheet.weaponSkills", PartShow.EveryKey) { Blank = never }) { Title = "Weapon skills", Least = 162, Most = 210, IsTight = true },
                new FormColumn(new FormPart("sheet.spells", PartShow.Inside)) { Title = "Spells", Least = 240, Most = 380 }) { Of = "sheet" });
            sections.Add(new("What they carry and wear",
                new FormColumn(new("sheet.weapons.joins") { Label = "Weapon" }, new("sheet.weapons.fights") { Label = "As an enemy" }, new("sheet.weapons.spare") { Label = "Spare weapon" }, new("sheet.soleWeapon", PartShow.WhenSet)) { Least = 300, Most = 520 },
                new FormColumn(new("sheet.armor"), new("sheet.shield"), new("sheet.loot") { Label = "Drops" }) { Least = 300, Most = 520 }));
            sections.Add(new("How they fight",
                new FormColumn(new("sheet.protection"), new("sheet.damage"), new("sheet.morale"), new("sheet.experience")) { Least = 220, Most = 300 },
                new FormColumn(new FormPart("sheet.resistances", PartShow.Inside)) { Title = "Takes of each element", Least = 250, Most = 340 },
                new FormColumn(new FormPart("combat", PartShow.Inside)) { Title = "In a battle", Least = 300 }));
        }
        else
        {
            sections.Add(new("What they can do",
                new FormColumn(new("They talk and walk about. To fight, join the party or train anyone, they need a character sheet.", PartShow.Hint), new("sheet") { Label = "Character sheet" })));
        }
        sections.Add(new("How they stand and sound",
            new FormColumn(new("perception"), new("body", PartShow.Inside)) { Least = 300, Most = 520 },
            new FormColumn(new FormPart("sounds", PartShow.Inside)) { Title = "Sounds", Least = 300 }) { IsFolded = true });
        sections.Add(new("Joining and training",
            new FormColumn(new FormPart[] { new("member") { Label = "As a member" }, new("trainsFree"), new("trainsAs") }.Concat(hasSheet ? [new("sheet.learns") { Label = "Learns spells of" }] : Array.Empty<FormPart>()).ToArray())) { IsFolded = true });
        return new FormLayout(sections);
    }

    /// <summary>A shop: whose it is, and what it sells as a table, with what each costs there.</summary>
    public static FormLayout Shop(RecordForm form) => new(
    [
        new("Whose it is", new FormColumn(new FormPart("shopkeeper")) { Least = 290, Most = 520 }, new FormColumn(new FormPart(Keeper, PartShow.Panel)) { Least = 260, Most = 560 }),
        new("What it sells", new FormColumn(new(Prices, PartShow.Panel), new("stock", PartShow.Table)
        {
            Table = new FormTable(new("Price", 64, From: 400, Tooltip: "What the item itself is worth, in gold."), new("×", 54, "priceMultiplier", Tooltip: "What this shop multiplies the item's price by."),
                new("Asks", 60, Tooltip: "What the party pays for one."), new("Pays", 56, Tooltip: "What the shop gives the party for one of theirs.")),
        }) { Most = 900 }),
    ]);
}
