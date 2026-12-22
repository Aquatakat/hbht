using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;

namespace HBHT.Plugins.Tests;

/// <summary>Where a form's rows go (docs/systems/editor.md#how-its-laid-out), in a font whose every character is 7 wide. <c>FormImportTests</c> has every type of record of the game laid out.</summary>
public sealed class FormFlowTests : IDisposable, IFormRuler
{
    private const string Records = """
        [
          { "id": "aidyn:school/0", "name": "None" }, { "id": "aidyn:element/5", "name": "Fire" },
          { "id": "aidyn:spell/0x0303", "name": "Flames", "school": "aidyn:school/0", "stamina": 10, "wizard": 2, "range": 4, "special": "None",
            "targeting": { "kind": "Enemy", "targets": "One" }, "effects": [{ "type": "damage", "diceCount": { "flat": 2 }, "elements": ["aidyn:element/5", "aidyn:element/5"] }, { "type": "charm" }] },
          { "id": "aidyn:journal/0", "text": "Short." }
        ]
        """;

    private readonly TempPlugins _temp = new();
    private readonly FormRows _rows;

    public FormFlowTests()
    {
        _temp.Add(BasePlugin.Folder, null, ("base.json", Records));
        _temp.AddRaw(BasePlugin.Folder, """{ "id": "aidyn", "name": "Base", "version": "1.0.0" }""");
        var session = ModSession.New(_temp.Root, new PluginManifest("mm", "My Mod", "1.0.0", ["aidyn"]));
        _rows = new FormRows(new RecordForm(session, RecordId.Parse("aidyn:spell/0x0303")));
        _rows.OpenSome();
    }

    public void Dispose() => _temp.Dispose();

    private readonly Dictionary<string, string> _typed = [];
    private (string Path, FormSpot Spot)? _held;

    public float WidthOf(string text, FormText kind) => text.Length * 7;

    public float HeightOf(string text, float width, FormText kind) => 18 * (1 + (int)(text.Length * 7 / width));

    public string? TypedIn(FormField field) => _typed.GetValueOrDefault(field.Path.Text);

    public FormSpot? Held(FormRow row) => _held is { } held && row.Key == held.Path ? held.Spot : null;

    public float PanelHeight(string name, float width) => 100;

    public bool HasFix(FormRow note) => false;

    private (Func<string, FormSpot> At, FormFlow Flow, IReadOnlyList<FormRow> Rows) Laid(float width, IReadOnlyList<FormRow>? of = null)
    {
        var rows = of ?? _rows.Build();
        var flow = new FormFlow(rows, width, this);
        return (key => flow.Spots[rows.ToList().FindIndex(r => r.Key == key)], flow, rows);
    }

    [Theory]
    [InlineData(150, 1, 150)]
    [InlineData(300, 1, 300)]
    [InlineData(455, 1, 320)]
    [InlineData(456, 2, 220)]
    [InlineData(700, 3, 222.67)]
    [InlineData(1328, 4, 320)]
    [InlineData(3000, 4, 320)]
    public void ThereAreAsManyColumnsAsHaveRoom(float width, int count, float wide)
    {
        var columns = FormColumns.Across(width);
        Assert.Equal((count, wide), (columns.Count, MathF.Round(columns.Width, 2)));
        Assert.Equal(columns.Width, columns.Of(2), 0.01f);
    }

    /// <summary>In one column each field's under the last, but that two numbers share it; in several they go across, and whatever has a whole column starts where one does.</summary>
    [Fact]
    public void FieldsGoAcrossAsFarAsTheresRoom()
    {
        var (at, _, _) = Laid(330);
        Assert.Equal(at("name").Place.X, at("school").Place.X);
        Assert.True(at("school").Place.Y >= at("name").Place.Bottom);
        Assert.Equal(at("stamina").Place.Y, at("wizard").Place.Y);
        Assert.True(at("wizard").Place.X > at("stamina").Place.Right);

        (at, _, _) = Laid(1600);
        Assert.Equal(at("name").Line, at("wizard").Line);
        Assert.Equal((2, 2, 1, 1), (at("name").Halves, at("school").Halves, at("stamina").Halves, at("wizard").Halves));
        Assert.Equal(at("school").Place.X - at("name").Place.X, at("stamina").Place.X - at("school").Place.X, 0.01f);
        // However wide the window is, the form's no wider.
        var (wider, _, _) = Laid(4000);
        Assert.Equal(at("wizard").Place, wider("wizard").Place);
    }

    [Fact]
    public void ANameIsOverItsBoxAndATicksBesideIt()
    {
        _rows.Open(FieldPath.Root.Field("targeting"));
        var (at, _, _) = Laid(1600);
        Assert.Equal(FormFlow.Name, at("name").Body.Y);
        var (kind, placed) = (at("targeting.kind"), at("targeting.placed"));
        Assert.Equal(0, placed.Body.Y);
        // The boxes stand level all the same.
        Assert.Equal(kind.Place.Y + kind.Body.Y, placed.Place.Y);
    }

    [Fact]
    public void ATextHasTheWidthItNeeds()
    {
        _typed["name"] = new string('a', 40);
        Assert.Equal((2, false), Wide());
        _typed["name"] = new string('a', 60);
        Assert.Equal((4, false), Wide());
        _typed["name"] = new string('a', 200);
        Assert.Equal((4, true), Wide());
        // While it's typed in, it keeps the box it has.
        _held = ("name", Laid(1600).At("name") with { Halves = 2, IsLong = false });
        Assert.Equal((2, false), Wide());

        (int, bool) Wide() => Laid(1600).At("name") is var spot ? (spot.Halves, spot.IsLong) : default;
    }

    /// <summary>What's wrong with a field is under it, and a number with something said of it has a column for that without a wider box.</summary>
    [Fact]
    public void WhatsSaidOfAFieldIsUnderIt()
    {
        var rows = _rows.Build().ToList();
        var stamina = rows.FindIndex(r => r.Key == "stamina");
        rows.Insert(stamina + 1, new FormRow(FormRowKind.Note, rows[stamina].Field, 0, [], Text: "It has to be a whole number."));
        var (at, flow, _) = Laid(1600, rows);
        var (field, note) = (at("stamina"), flow.Spots[stamina + 1].Place);
        Assert.Equal((field.Place.X, field.Place.Bottom), (note.X, note.Y));
        Assert.Equal(1, field.Halves);
        Assert.True(note.Width > field.Body.Width * 2);
        Assert.True(at("wizard").Place.X >= note.Right);
        // The next line is clear of it.
        Assert.All(flow.Spots.Where(s => s.Line == field.Line + 1), s => Assert.True(s.Place.Y >= note.Bottom));
    }

    /// <summary>A list is read down: each element has a line, its fields across under it, and what's in it a line down its left.</summary>
    [Fact]
    public void AListIsReadDown()
    {
        foreach (var path in new[] { FieldPath.Root.Field("effects"), FieldPath.Root.Field("effects").Item(0), FieldPath.Root.Field("effects").Item(0).Field("elements") })
            _rows.Open(path);
        var (at, flow, rows) = Laid(1600);
        var (first, second) = (at("effects[0].elements[0]"), at("effects[0].elements[1]"));
        Assert.Equal((first.Place.X, first.Place.Bottom, false), (second.Place.X, second.Place.Y, second.IsCell));
        Assert.True(first.Body.X > FormFlow.StartOf(rows.First(r => r.Key == "effects[0].elements[0]")));
        Assert.True(at("effects[0].diceCount").IsCell);
        Assert.True(at("effects[1]").Place.Y >= second.Place.Bottom);
        Assert.Contains(flow.Guides, g => g.Top == at("effects[0]").Place.Bottom && g.Bottom >= second.Place.Bottom && g.Bottom <= at("effects[1]").Place.Y);
    }

    /// <summary>The arrows go to what's over or under, not to what's beside.</summary>
    [Fact]
    public void UpAndDownGoToTheNextLine()
    {
        var (at, flow, rows) = Laid(800);
        int Row(string key) => rows.ToList().FindIndex(r => r.Key == key);
        // Special and range share the column under the name.
        Assert.Equal((at("name").Line + 1, at("name").Line + 1), (at("special").Line, at("range").Line));
        Assert.Equal(Row("special"), flow.Along(Row("name"), 1).First());
        Assert.Equal(Row("range"), flow.Along(Row("school"), 1).First());
        Assert.Equal(Row("name"), flow.Along(Row("range"), -1).First());
        Assert.Equal(0, flow.Along(-1, 1).First());
        Assert.Empty(flow.Along(0, -1));
        // Every row is come to, but those on the line it starts from.
        Assert.Equal(Enumerable.Range(0, rows.Count).Where(i => flow.Spots[i].Line > 0), flow.Along(0, 1).Order());
    }
}
