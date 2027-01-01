using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using HBHT.Plugins;

namespace HBHT.Rom.Import;

/// <summary>
/// Writes the bugfix mod (docs/systems/bugfix-mod.md) and the restored content (docs/systems/restored-mod.md) beside the base plugin: changes to the game's content, as patches a player can
/// leave out (ADR 0029). The importer makes them rather than the repository holding them, as they move the game's own lines about, and those come from the player's ROM.
/// </summary>
/// <remarks>
/// Each fix checks that the records it changes are as it knows them. In the versions' own ROMs they are, and a fix that doesn't fit is the importer's error. A ROM hack may have changed
/// them, and is left without that fix.
/// </remarks>
internal static class BugfixMod
{
    private const string MakeRoom = Id + ":script/make_room", ForDougal = Id + ":flag/asked_for_dougal", ForNiesen = Id + ":flag/asked_for_niesen";
    private const string Id = ImporterMods.Fixes;

    private static readonly JsonSerializerOptions Written = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private const string Mushroom = "mushroom.json";

    /// <summary>
    /// Writes one of the two, <paramref name="id"/>, for <paramref name="game"/>, the base plugin just imported, into <paramref name="directory"/>, with what the player chose, and returns what
    /// was left out of it, as a ROM hack changed what it goes by.
    /// </summary>
    public static IReadOnlyList<string> Write(PluginSet game, string id, string directory, ImportInfo import)
    {
        var options = import.Options ?? ImportOptions.Default;
        List<string> left = [];
        HashSet<string> made = [];
        var files = new List<(string File, JsonArray Records)>();
        var shapes = new Dictionary<RecordId, byte[]>();

        void Add(string file, string name, IReadOnlyList<string> needs, Func<JsonArray> fix)
        {
            try
            {
                if (needs.FirstOrDefault(n => !made.Contains(n)) is { } missing)
                    throw new DoesntFitException($"it needs \"{missing}\"");
                var records = fix();
                made.Add(name);
                if (files.FirstOrDefault(f => f.File == file).Records is not { } there)
                    files.Add((file, there = []));
                foreach (var record in records)
                    there.Add(record!.DeepClone());
            }
            catch (DoesntFitException e) when (import.Edits is not null)
            {
                left.Add($"{name} ({e.Message})");
            }
        }

        var isFixes = id == ImporterMods.Fixes;
        if (isFixes && options.BugfixMod)
        {
            Add("recruiting.json", "The recruiting scenes share one script", [], () => Recruiting(game));
            Add("becan.json", "Becan at the inn", ["The recruiting scenes share one script"], () => Becan(game));
            Add("words.json", "Sense Aura's words", [], () => Words(game));
        }
        foreach (var file in FixFile.Names(id).Where(f => !isFixes || (f == Mushroom ? options.FixMushroom : options.BugfixMod)))
        {
            foreach (var fix in FixFile.Of(id, file))
                Add(file, fix.Name, fix.Needs, () =>
                {
                    var records = FixFile.Make(game, fix);
                    foreach (var (of, shape) in fix.Shapes)
                        shapes.Add(of, shape);
                    return records;
                });
        }

        Directory.CreateDirectory(Path.Combine(directory, "records"));
        File.WriteAllBytes(Path.Combine(directory, PluginManifest.FileName), JsonSerializer.SerializeToUtf8Bytes(
            new PluginManifest(id, isFixes ? "Bug fixes" : "Restored content", "1.0.0", Dependencies: [RecordId.BaseNamespace], LoadAfter: isFixes ? null : [ImporterMods.Fixes], Import: import), PluginJson.Options));
        foreach (var (file, records) in files)
            File.WriteAllText(Path.Combine(directory, "records", file), records.ToJsonString(Written).ReplaceLineEndings("\n") + "\n");
        foreach (var (of, shape) in shapes)
        {
            var path = Path.Combine(directory, "assets", of.Namespace, of.Type, of.Key + ".glb");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, shape);
        }
        return left;
    }

    // ---- The recruiting scenes ----------------------------------------------------------------------------------------------

    /// <summary>A scene that has someone join, by where it meets the chain that asks each member of a full party to leave.</summary>
    /// <param name="Joins">Who would join.</param>
    /// <param name="Stage">The first of the nodes that bring in each member who's there.</param>
    /// <param name="Staged">The node after the last of them.</param>
    /// <param name="Marks">Where the three companions stand.</param>
    /// <param name="Facing">What they face as they come in, or null for nothing.</param>
    /// <param name="From">The line before the first member is asked.</param>
    /// <param name="First">The test of whether the first is there.</param>
    /// <param name="Left">Where it goes once someone has left.</param>
    /// <param name="Nobody">Where it goes if no one would.</param>
    /// <param name="Tells">How those asked know who it's for, where they've words of their own for them.</param>
    private sealed record Scene(int Script, int Joins, int Stage, int Staged, int[] Marks, int? Facing, int From, int First, int Left, int Nobody, Tells? Tells = null);

    /// <summary>A scene whose companions have words of their own.</summary>
    /// <param name="Flag">What tells those asked who they're asked for.</param>
    /// <param name="Before">The line before <see cref="Scene.From"/>, after which it goes up.</param>
    /// <param name="Again">Whether the scene asks again until someone goes, with the flag still up. Put up and down each time round, it would have the bot plan every time round apart.</param>
    /// <param name="Once">The flag that has to be set as well, where those words speak of something the party learns of with it.</param>
    private sealed record Tells(string Flag, int Before, bool Again, int? Once = null);

    private static readonly int[] Around = [9, 5, 11];

    private static readonly Scene[] Scenes =
    [
        new(0x0382, 0x0249, 3, 25, Around, 15, 46, 47, 63, 134),
        new(0x0383, 0x0240, 3, 25, Around, 15, 50, 51, 67, 138),
        new(0x039F, 0x0242, 3, 25, Around, 15, 109, 110, 126, 203),
        new(0x0404, 0x0240, 3, 25, Around, 15, 146, 147, 163, 234),
        // Script 1040, whose node 24 brought in Dougal and lost its link, which ended the scene there. It's one of those that go.
        new(0x0410, 0x0249, 5, 27, [9, 5, 29], 8, 98, 99, 115, 186),
        new(0x045E, 0x0241, 3, 25, Around, 15, 71, 72, 88, 160),
        new(0x045F, 0x0246, 3, 25, Around, 15, 68, 69, 85, 157),
        new(0x0472, 0x024A, 9, 33, [7, 3, 11], null, 53, 54, 63, 139, new(ForNiesen, 52, Again: true)),
        new(0x04EA, 0x0247, 3, 23, Around, 15, 47, 48, 43, 115, new(ForDougal, 46, Again: false, Once: MetZaratas)),
        new(0x0518, 0x024C, 3, 25, Around, 15, 40, 41, 57, 128),
        new(0x0527, 0x023E, 3, 25, Around, 15, 34, 35, 51, 128),
        new(0x0529, 0x0248, 3, 25, Around, 15, 34, 35, 51, 128),
    ];

    /// <summary>What a member says when asked, as a part of a scene: the nodes from where its test of them leads to where it goes on to the next.</summary>
    /// <param name="Test">The test of whether they're there.</param>
    /// <param name="Until">A node of the scene's own that it runs on into, where it's not the next test.</param>
    private sealed record Part(int Script, int Test, int? Until = null);

    /// <summary>What a member is asked with by the shared script.</summary>
    /// <param name="Usual">What they say to most.</param>
    /// <param name="Dougal">What they say for Dougal.</param>
    /// <param name="Niesen">What they say for Niesen. Without it, nothing, where <paramref name="Silent"/>.</param>
    /// <param name="Silent">They say nothing for Niesen.</param>
    /// <param name="Before">What they say instead until Shamsuk is beaten.</param>
    private sealed record Member(string Name, int Entity, Part Usual, Part? Dougal = null, Part? Niesen = null, bool Silent = false, Part? Before = null);

    // In the order the scenes ask. Ten have the same words, which are taken from Keelin's. Arturo's are Godric's scene's, the one that has him wait by Port Saiid's bridge, where he is until
    // Terminor is reached, and not at the inn there.
    private static readonly Member[] Members =
    [
        new("brenna", 0x0243, new(0x0382, 47), new(0x04EA, 48), Silent: true),
        new("niesen", 0x024A, new(0x0382, 55)),
        new("donovan", 0x0246, new(0x0382, 58), new(0x04EA, 73)),
        new("baird", 0x0241, new(0x0382, 66), new(0x04EA, 51)),
        new("sholeh", 0x024D, new(0x0382, 74), new(0x04EA, 66)),
        new("rheda", 0x024C, new(0x0382, 84), new(0x04EA, 58), Silent: true, Before: new(0x0382, 52)),
        new("arturo", 0x0240, new(0x0529, 80), new(0x04EA, 87), new(0x0472, 125)),
        new("abrecan", 0x023E, new(0x0382, 100), new(0x04EA, 108), new(0x0472, 102)),
        new("becan", 0x0242, new(0x0382, 108), new(0x04EA, 80), new(0x0472, 68)),
        new("godric", 0x0248, new(0x0382, 116), new(0x04EA, 101), new(0x0472, 83)),
        new("keelin", 0x0249, new(0x0382, 124, Until: 132), new(0x04EA, 94), new(0x0472, 54)),
    ];

    private const int ShamsukBeaten = 458, MetZaratas = 518;

    // Becan says he'll be at his shop, where he never is again. He waits at the inn (Becan below). Godric is told to stay in Terminor, and waits in Talewok.
    private static readonly (int Script, int Node, string Says, string Instead)[] Goodbyes =
    [
        (0x0382, 110, "back in my shop in Erromon", "at the Ogre in Terminor"),
        (0x04EA, 82, "back in my shop", "at the Ogre in Terminor"),
        (0x0472, 73, "in Erromon", "at the Ogre"),
        (0x0472, 90, "stay in Terminor?", "wait in Talewok."),
    ];

    private static JsonArray Recruiting(PluginSet game)
    {
        JsonArray records =
        [
            new JsonObject { ["id"] = ForDougal, ["label"] = "The party is being asked to make room for Dougal" },
            new JsonObject { ["id"] = ForNiesen, ["label"] = "The party is being asked to make room for Niesen" },
            new JsonObject
            {
                ["id"] = MakeRoom, ["number"] = 0, ["mode"] = "Conversation", ["label"] = "Make room in the party",
                ["note"] = "Asks each companion in turn to leave, until there's room for whoever it's about. Every recruiting scene runs it in a full party. A mod with a companion adds the script that asks them to the list with $append.",
                ["nodes"] = new JsonArray(new JsonObject
                {
                    ["index"] = 0, ["kind"] = "Line",
                    ["effect"] = new JsonObject
                    {
                        ["op"] = "script.call", ["scripts"] = new JsonArray([.. Members.Select(m => (JsonNode)AskOf(m.Name))]), ["stopWhen"] = Room(),
                    },
                }),
            },
        ];
        foreach (var member in Members)
            records.Add(Ask(game, member));
        foreach (var scene in Scenes)
            records.Add(Shares(game, scene));
        return records;
    }

    private static string AskOf(string member) => $"{Id}:script/ask_{member}";

    /// <summary>Whether there's room in the party, which holds four.</summary>
    private static JsonObject Room() => new() { ["op"] = "check.partySize", ["between"] = new JsonObject { ["min"] = 0, ["max"] = 3 } };

    /// <summary>The script that asks one member, made of the game's own lines: if they aren't there it's done, and by whom they're asked for, one way of saying it or another.</summary>
    private static JsonObject Ask(PluginSet game, Member member)
    {
        var mine = EntityId(member.Entity);
        // Whom they're asked for, and what they say then, or null for nothing.
        List<(string Flag, Part? Says)> by = [];
        if (member.Dougal is not null)
            by.Add((ForDougal, member.Dougal));
        if (member.Niesen is not null || member.Silent)
            by.Add((ForNiesen, member.Niesen));
        if (member.Before is not null)
            by.Add((Flag(ShamsukBeaten), member.Usual));

        // The tests come first, each on to the next, and then what's said where none holds.
        JsonArray nodes = [Test(0, new JsonObject { ["op"] = "check.member", ["entity"] = mine })];
        foreach (var (flag, _) in by)
            nodes.Add(Test(nodes.Count, new JsonObject { ["op"] = "check.flag", ["flag"] = flag }));
        var otherwise = Copy(game, member.Before ?? member.Usual, mine, nodes);
        nodes[0]!["links"] = new JsonArray(by.Count > 0 ? 1 : otherwise);
        for (var i = 0; i < by.Count; i++)
        {
            var says = nodes.Count;
            if (by[i].Says is { } part)
                Copy(game, part, mine, nodes);
            else
                nodes.Add(End(says));
            nodes[i + 1]!["links"] = new JsonArray(says, i + 1 < by.Count ? i + 2 : otherwise);
        }
        return new JsonObject { ["id"] = AskOf(member.Name), ["number"] = 0, ["mode"] = "Conversation", ["label"] = $"Ask {game.GetJson(RecordId.Parse(mine))!["name"]} to leave", ["nodes"] = nodes };
    }

    private static JsonObject Test(int index, JsonObject condition) => new() { ["index"] = index, ["kind"] = "If", ["condition"] = condition };

    private static JsonObject End(JsonNode index) => new() { ["index"] = index, ["kind"] = "Line", ["effect"] = new JsonObject { ["op"] = "script.end" } };

    /// <summary>
    /// Copies what a member says in a scene to the end of <paramref name="nodes"/>, and returns where it starts. Where the scene would go on to the next member, or on once they've left, the
    /// copy ends.
    /// </summary>
    private static int Copy(PluginSet game, Part part, string member, JsonArray nodes)
    {
        var from = NodesOf(game, part.Script);
        var where = $"script 0x{part.Script:X4} node {part.Test}";
        if (from.GetValueOrDefault(part.Test) is not { } test || (string?)test["condition"]?["op"] != "check.member" || (string?)test["condition"]!["entity"] != member || Links(test) is not [var start, var on])
            throw new DoesntFitException($"{where} isn't the test of whether {member} is in the party");
        HashSet<int> beyond = [on, part.Until ?? on];
        // In the order they're met, so that what's said first is first.
        List<int> taken = [];
        var waiting = new Queue<int>([start]);
        while (waiting.TryDequeue(out var at))
        {
            if (beyond.Contains(at) || taken.Contains(at))
                continue;
            taken.Add(at);
            if (taken.Count > 40 || !from.TryGetValue(at, out var node))
                throw new DoesntFitException($"what {where} leads to doesn't come back to the next member");
            if (!Leaves(node))
                Links(node).ForEach(waiting.Enqueue);
        }
        var first = nodes.Count;
        var end = first + taken.Count;
        foreach (var at in taken)
        {
            var copy = (JsonObject)from[at].DeepClone();
            copy["index"] = nodes.Count;
            if (Goodbyes.FirstOrDefault(g => g.Script == part.Script && g.Node == at) is { Says: { } says } goodbye)
            {
                var text = (string?)copy["text"] ?? "";
                if (!text.Contains(says, StringComparison.Ordinal))
                    throw new DoesntFitException($"script 0x{part.Script:X4} node {at} doesn't say {says}");
                copy["text"] = text.Replace(says, goodbye.Instead, StringComparison.Ordinal);
            }
            if (Leaves(copy))
                copy["links"] = new JsonArray(end);
            else if (Links(copy) is { Count: > 0 } links)
                copy["links"] = new JsonArray([.. links.Select(l => (JsonNode)(taken.IndexOf(l) is >= 0 and var i ? first + i : end))]);
            nodes.Add(copy);
        }
        nodes.Add(End(end));
        return first;
    }

    private static bool Leaves(JsonObject node) => (string?)node["effect"]?["op"] == "party.removeMember";

    /// <summary>
    /// A scene that runs the shared script in place of its own chain, and brings in whoever's with Alaron by their places in the party, which has room in it for anyone's companions. The nodes
    /// that nothing leads to any longer are taken out.
    /// </summary>
    private static JsonObject Shares(PluginSet game, Scene scene)
    {
        var nodes = NodesOf(game, scene.Script);
        var where = $"script 0x{scene.Script:X4}";
        JsonObject At(int index) => nodes.GetValueOrDefault(index) ?? throw new DoesntFitException($"{where} has no node {index}");
        bool Asks(int index) => (string?)At(index)["condition"]?["op"] == "check.member";
        if (!Asks(scene.Stage) || !Asks(scene.First) || Links(At(scene.From)) is not [var first] || first != scene.First
            || !nodes.Values.Any(n => Leaves(n) && Links(n) is [var left] && left == scene.Left))
            throw new DoesntFitException($"{where} doesn't ask the party to make room as it did");
        At(scene.Staged);
        At(scene.Nobody);

        string New(string name) => $"{Id}:{name}";
        var joins = EntityId(scene.Joins);
        var setup = new JsonArray();
        for (var i = 0; i < scene.Marks.Length; i++)
        {
            var who = $"{RecordId.EngineNamespace}:who/companion/{i + 1}";
            setup.Add(new JsonObject { ["op"] = "actor.spawn", ["entity"] = who, ["mark"] = scene.Marks[i] });
            if (scene.Facing is { } mark)
                setup.Add(new JsonObject { ["op"] = "actor.face", ["entity"] = who, ["mark"] = mark });
        }
        var patch = new JsonArray
        {
            new JsonObject { ["index"] = scene.Stage, ["kind"] = "Line", ["condition"] = null, ["setup"] = setup, ["links"] = new JsonArray(scene.Staged) },
            new JsonObject { ["index"] = scene.From, ["links"] = new JsonArray(New("ask")) },
        };
        if (scene.Tells is not { } tells)
        {
            foreach (var node in Asking(joins, scene.Left, scene.Nobody))
                patch.Add(node);
        }
        else
        {
            if (Links(At(tells.Before)) is not [var from] || from != scene.From)
                throw new DoesntFitException($"{where} node {tells.Before} isn't the line before node {scene.From}");
            JsonObject Flags(string name, string op, JsonNode to) =>
                new() { ["index"] = New(name), ["kind"] = "Line", ["effect"] = new JsonObject { ["op"] = op, ["flag"] = tells.Flag }, ["links"] = new JsonArray(to) };
            patch.Add(new JsonObject { ["index"] = tells.Before, ["links"] = new JsonArray(New(tells.Once is null ? "tell" : "knows")) });
            if (tells.Once is { } once)
                patch.Add(new JsonObject { ["index"] = New("knows"), ["kind"] = "If", ["condition"] = new JsonObject { ["op"] = "check.flag", ["flag"] = Flag(once) }, ["links"] = new JsonArray(New("tell"), scene.From) });
            patch.Add(Flags("tell", "flag.set", scene.From));
            foreach (var node in Asking(joins, New("went"), tells.Again ? scene.Nobody : New("stayed")))
                patch.Add(node);
            patch.Add(Flags("went", "flag.clear", scene.Left));
            if (!tells.Again)
                patch.Add(Flags("stayed", "flag.clear", scene.Nobody));
        }
        TakeOut(nodes, patch);
        return new JsonObject { ["patch"] = ScriptId(scene.Script), ["nodes"] = patch };
    }

    /// <summary>The line that runs the shared script, and the test after it of whether there's room.</summary>
    private static IEnumerable<JsonObject> Asking(string joins, JsonNode left, JsonNode nobody)
    {
        yield return new JsonObject
        {
            ["index"] = $"{Id}:ask", ["kind"] = "Line", ["effect"] = new JsonObject { ["op"] = "script.call", ["scripts"] = new JsonArray(MakeRoom), ["about"] = joins }, ["links"] = new JsonArray($"{Id}:room"),
        };
        yield return new JsonObject { ["index"] = $"{Id}:room", ["kind"] = "If", ["condition"] = Room(), ["links"] = new JsonArray(left, nobody) };
    }

    /// <summary>Adds to a script's patch the removal of the nodes that were come to before it and aren't after.</summary>
    private static void TakeOut(Dictionary<int, JsonObject> nodes, JsonArray patch)
    {
        HashSet<string> Reached(bool patched)
        {
            var links = nodes.ToDictionary(n => n.Key.ToString(CultureInfo.InvariantCulture), n => Names(n.Value));
            if (patched)
            {
                foreach (var node in patch.OfType<JsonObject>().Where(n => n["links"] is not null))
                    links[node["index"]!.ToString()] = Names(node);
            }
            HashSet<string> seen = [];
            var waiting = new Stack<string>(["0"]);
            while (waiting.TryPop(out var at))
            {
                if (seen.Add(at))
                    links.GetValueOrDefault(at, []).ForEach(waiting.Push);
            }
            return seen;
        }
        var after = Reached(patched: true);
        foreach (var gone in Reached(patched: false).Except(after).Select(n => int.Parse(n, CultureInfo.InvariantCulture)).Order().ToList())
            patch.Add(new JsonObject { ["index"] = gone, ["$remove"] = true });

        static List<string> Names(JsonObject node) => [.. (node["links"] as JsonArray ?? []).Select(l => l!.ToString())];
    }

    // ---- Becan --------------------------------------------------------------------------------------------------------------

    private const int BecanId = 0x0242, BecanRejoins = 0x045B;

    /// <summary>
    /// Becan waits at Terminor's inn with the rest once he has been let go and Shamsuk is beaten, which the game has a whole talk for that nothing starts. As it's the inn he's at, it's the inn he says he'll be at.
    /// </summary>
    private static JsonArray Becan(PluginSet game)
    {
        var talk = NodesOf(game, BecanRejoins);
        string Said(int node) => (string?)talk.GetValueOrDefault(node)?["text"] ?? "";
        if (Links(talk.GetValueOrDefault(0) ?? []) is not [1, 2] || Links(talk.GetValueOrDefault(9) ?? []) is not [10] || Links(talk.GetValueOrDefault(34) ?? []) is not [35]
            || Links(talk.GetValueOrDefault(6) ?? []) is not [7] || Said(29).Length == 0)
            throw new DoesntFitException("script 0x045B isn't Becan's talk at the inn");

        JsonArray patch =
        [
            // He has been with them since and left again, so he's glad to see them back, rather than saying nothing.
            new JsonObject { ["index"] = 0, ["links"] = new JsonArray(3, 2) },
            // With the party full, both ways on ask it to make room, and if no one goes he says he'll wait.
            new JsonObject { ["index"] = 9, ["links"] = new JsonArray($"{Id}:ask") },
            new JsonObject { ["index"] = 34, ["links"] = new JsonArray($"{Id}:ask") },
            new JsonObject { ["index"] = 29, ["text"] = Said(29).Replace("is fill", "is full", StringComparison.Ordinal) },
            .. Asking(EntityId(BecanId), 6, 35),
        ];
        TakeOut(talk, patch);
        return
        [
            new JsonObject { ["patch"] = ScriptId(BecanRejoins), ["nodes"] = patch },
            new JsonObject
            {
                ["id"] = $"{Id}:flag/becan_waits", ["label"] = "Becan waits at Terminor's inn: he left the party, Shamsuk is beaten, and he's alive",
                // Left, and Shamsuk beaten, and neither in the party nor dead.
                ["formula"] = new JsonObject { ["kind"] = "Logic", ["operation"] = "Mask", ["operand"] = 0b0011, ["inputs"] = new JsonArray(Flag(697), Flag(ShamsukBeaten), Flag(375), Flag(618)) },
            },
            new JsonObject
            {
                ["patch"] = $"{RecordId.BaseNamespace}:chunk/8/C05",
                ["objects"] = new JsonArray(
                    new JsonObject
                    {
                        ["type"] = "npc", ["index"] = $"{Id}:becan", ["position"] = new JsonArray(4, 0, 5.5), ["radius"] = 1, ["entity"] = EntityId(BecanId),
                        ["home"] = $"{RecordId.BaseNamespace}:mapobject/8/C05/{Id}:becan_stands", ["flags"] = "Walks", ["enabled"] = new JsonObject { ["flag"] = $"{Id}:flag/becan_waits" }, ["script"] = ScriptId(BecanRejoins),
                    },
                    new JsonObject
                    {
                        ["type"] = "wanderNode", ["index"] = $"{Id}:becan_stands", ["position"] = new JsonArray(4, 0, 5.5), ["wanderRadius"] = 1, ["wait"] = 120, ["flags"] = "Move",
                        ["next"] = new JsonArray($"{RecordId.BaseNamespace}:mapobject/8/C05/{Id}:becan_stands", $"{RecordId.BaseNamespace}:mapobject/8/C05/{Id}:becan_stands"),
                    }),
            },
        ];
    }

    // ---- Words --------------------------------------------------------------------------------------------------------------

    private static JsonArray Words(PluginSet game)
    {
        var combat = RecordId.Parse($"{RecordId.BaseNamespace}:combat/0");
        var says = (string?)game.GetJson(combat)?["text"]?["aura"]?["hitPoints"] ?? "";
        if (!says.Contains("Hitpoints", StringComparison.Ordinal))
            throw new DoesntFitException("Sense Aura doesn't say Hitpoints");
        return [new JsonObject { ["patch"] = combat.ToString(), ["text"] = new JsonObject { ["aura"] = new JsonObject { ["hitPoints"] = says.Replace("Hitpoints", "Hit Points", StringComparison.Ordinal) } } }];
    }

    // ---- The game's records ---------------------------------------------------------------------------------------------------

    private static string EntityId(int id) => RecordId.Hex(RecordTypes.Entity, id).ToString();

    private static string ScriptId(int id) => RecordId.Hex(RecordTypes.Script, id).ToString();

    private static string Flag(int number) => RecordId.Decimal(RecordTypes.Flag, number).ToString();

    private static Dictionary<int, JsonObject> NodesOf(PluginSet game, int script) =>
        (game.GetJson(RecordId.Hex(RecordTypes.Script, script))?["nodes"] as JsonArray ?? throw new DoesntFitException($"there's no script 0x{script:X4}")).OfType<JsonObject>().ToDictionary(n => (int)n["index"]!);

    private static List<int> Links(JsonObject node) => [.. (node["links"] as JsonArray ?? []).Select(l => (int)l!)];
}
