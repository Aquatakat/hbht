using System.Globalization;
using System.Text;
using HBHT.Core;
using HBHT.Plugins;
using HBHT.Plugins.Saves;
using HBHT.Rom;
using HBHT.Rom.Borg;
using HBHT.Rom.Db;
using HBHT.Rom.Dialogue;
using HBHT.Rom.Graphics;
using HBHT.Rom.Import;
using HBHT.Rom.Rig;
using HBHT.Rom.Text;
using static Cli;

/// <summary>The commands that dump the ROM's contents for research into <c>out/</c>: <c>borg</c>, <c>db</c>, <c>textures</c>, <c>scenes</c>, <c>dialogue</c>, <c>audio</c> and <c>strings</c>.</summary>
internal static class RomDumpCommands
{
    internal static int BorgSummary(string path)
    {
        var archive = BorgArchive.Open(RomImage.Load(path));
        Console.Write(Summary(archive));
        return 0;
    }

    internal static int BorgDump(string path, string? outDir)
    {
        var rom = RomImage.Load(path);
        var archive = BorgArchive.Open(rom);
        outDir ??= OutDir(rom, "borg");

        var index = new StringBuilder("index,type,compression,stored_size,size,offset\n");
        foreach (var listing in archive.Listings)
        {
            var typeDir = Path.Combine(outDir, TypeFolder(listing.Type));
            Directory.CreateDirectory(typeDir);
            File.WriteAllBytes(Path.Combine(typeDir, $"{listing.Index:D5}.bin"), archive.Read(listing.Index));
            index.Append(CultureInfo.InvariantCulture,
                $"{listing.Index},{listing.Type},{listing.Compression},{listing.CompressedSize},{listing.UncompressedSize},0x{listing.Offset:X}\n");

            if (listing.Index % 1000 == 999)
                Console.Error.Write($"\r{listing.Index + 1}/{archive.Count}");
        }
        Console.Error.WriteLine($"\r{archive.Count}/{archive.Count}");

        var summary = Summary(archive);
        File.WriteAllText(Path.Combine(outDir, "index.csv"), index.ToString());
        File.WriteAllText(Path.Combine(outDir, "summary.txt"), summary);
        Console.Write(summary);
        Console.WriteLine($"Wrote {archive.Count} Borgs to {Path.GetFullPath(outDir)}");
        return 0;
    }

    internal static int DbDump(string path, string? outDir)
    {
        var rom = RomImage.Load(path);
        var db = GameDb.Read(rom);
        outDir ??= OutDir(rom, "db");
        Directory.CreateDirectory(outDir);

        var tables = new (string Name, object Value)[]
        {
            ("entities", db.Entities), ("weapons", db.Weapons), ("armor", db.Armor), ("spells", db.Spells),
            ("gear", db.Gear), ("loot", db.Loot), ("shops", db.Shops), ("dialog_entities", db.DialogEntities),
            ("game_state_funnel", db.GameStateFunnel), ("journal", db.Journal), ("cinematic_titles", db.CinematicTitles),
            ("captions", db.Captions), ("camp_encounters", db.CampEncounters), ("strings", db.Strings),
        };
        foreach (var (name, value) in tables)
            File.WriteAllText(Path.Combine(outDir, name + ".json"), DbJson.Serialize(value));

        Console.WriteLine($"Wrote {tables.Length} tables to {Path.GetFullPath(outDir)}");
        return 0;
    }

    internal static int Textures(string path, string? outDir)
    {
        var rom = RomImage.Load(path);
        var archive = BorgArchive.Open(rom);
        outDir ??= OutDir(rom, "textures");

        var index = new StringBuilder("index,type,format,width,height,lods,flags,move\n");
        foreach (var listing in archive.Listings)
        {
            string row;
            RgbaImage image;
            switch (listing.Type)
            {
                case BorgType.Texture:
                    var texture = Borg1Texture.Parse(archive.Read(listing.Index));
                    image = texture.Decode();
                    row = $"{texture.Format},{texture.Width},{texture.Height},{texture.Lods},0x{(int)texture.Flags:X},0x{texture.Move:X2}";
                    break;
                case BorgType.UiImage:
                    var ui = Borg8Image.Parse(archive.Read(listing.Index));
                    image = ui.Decode();
                    row = $"{ui.Format},{ui.Width},{ui.Height},,,";
                    break;
                default:
                    continue;
            }

            var typeDir = Path.Combine(outDir, TypeFolder(listing.Type));
            Directory.CreateDirectory(typeDir);
            File.WriteAllBytes(Path.Combine(typeDir, $"{listing.Index:D5}.png"), Png.Encode(image));
            index.Append(CultureInfo.InvariantCulture, $"{listing.Index},{listing.Type},{row}\n");
        }

        File.WriteAllText(Path.Combine(outDir, "index.csv"), index.ToString());
        Console.WriteLine($"Wrote textures to {Path.GetFullPath(outDir)}");
        return 0;
    }

    internal static int Audio(string path, string[] args)
    {
        if (!IndicesAndOut(args, out var indices, out var outDir, out var plays, allowPlays: true))
            return Fail(Usage);

        var rom = RomImage.Load(path);
        var archive = BorgArchive.Open(rom);
        outDir ??= OutDir(rom, "audio");
        var all = indices.Count == 0;

        var samples = new Dictionary<int, short[]>();
        short[] Sample(int index) => samples.TryGetValue(index, out var pcm) ? pcm : samples[index] = HBHT.Rom.Audio.Borg11Sample.Parse(archive.Read(index)).Samples;

        Directory.CreateDirectory(Path.Combine(outDir, "samples"));
        foreach (var listing in archive.Listings.Where(l => l.Type == BorgType.Sample && (all || indices.Contains(l.Index))))
            File.WriteAllBytes(Path.Combine(outDir, "samples", $"0x{listing.Index:X4}.wav"), HBHT.Plugins.Assets.Wav.Encode(Sample(listing.Index), 22050));

        // One sequence at a time, at 44.1 kHz, as the game would play it at full volume in the middle.
        const int rate = 44100;
        var index = new StringBuilder("index,tracks,instruments,looping instruments,seconds,samples\n");
        Directory.CreateDirectory(Path.Combine(outDir, "sequences"));
        foreach (var listing in archive.Listings.Where(l => l.Type == BorgType.Sequence && (all || indices.Contains(l.Index))))
        {
            var borg = HBHT.Rom.Audio.Borg12Sequence.Parse(archive.Read(listing.Index));
            var sequence = new HBHT.Core.Audio.Sequence(borg.Tracks,
                [.. borg.Instruments.Select(i => new HBHT.Core.Audio.Instrument(Sample(i.Sample),
                    i is { LoopStart: { } start, LoopEnd: { } end } ? new HBHT.Plugins.Records.SampleLoop(start, end) : null))],
                borg.Stream, borg.LoopPosition);
            var ms = HBHT.Core.Audio.AudioEngine.Milliseconds(sequence);
            var engine = new HBHT.Core.Audio.AudioEngine(rate);
            var handle = engine.Play(sequence, loop: plays > 1, durationMs: plays > 1 ? ms * plays : -1);
            var pcm = new List<short>();
            var block = new short[2048];
            while (engine.IsPlaying(handle))
            {
                engine.Render(block);
                pcm.AddRange(block);
            }
            File.WriteAllBytes(Path.Combine(outDir, "sequences", $"0x{listing.Index:X4}.wav"), HBHT.Plugins.Assets.Wav.EncodeStereo([.. pcm], rate));
            index.Append(CultureInfo.InvariantCulture,
                $"0x{listing.Index:X4},{borg.Tracks},{borg.Instruments.Count},{borg.Instruments.Count(i => i.LoopStart is not null)},{ms / 1000.0:0.00},{string.Join(' ', borg.Instruments.Select(i => $"0x{i.Sample:X4}"))}\n");
        }

        File.WriteAllText(Path.Combine(outDir, "sequences.csv"), index.ToString());
        Console.WriteLine($"Wrote audio to {Path.GetFullPath(outDir)}");
        return 0;
    }

    internal static int Scenes(string path, string[] args)
    {
        if (!IndicesAndOut(args, out var only, out var outDir, out _, allowPlays: false))
            return Fail(Usage);

        var rom = RomImage.Load(path);
        var archive = BorgArchive.Open(rom);
        outDir ??= OutDir(rom, "scenes");
        Directory.CreateDirectory(outDir);

        var scenes = only.Count > 0 ? only : archive.Listings.Where(l => l.Type == BorgType.Scene).Select(l => l.Index).ToList();
        var animations = Borg6Animation.ByScene(archive);
        foreach (var index in scenes)
        {
            if (!IsType(archive, index, BorgType.Scene))
                return Fail($"Borg {index} isn't a scene.");
            var scene = Borg5Scene.Parse(archive.Read(index));
            File.WriteAllBytes(Path.Combine(outDir, $"{index:D5}.glb"),
                SceneGltf.Export(scene, archive.Read, index, animations[index].ToList()));
        }

        Console.WriteLine($"Wrote {scenes.Count} scenes to {Path.GetFullPath(outDir)}");
        return 0;
    }

    internal static int Dialogue(string path, string[] args)
    {
        if (!IndicesAndOut(args, out var only, out var outDir, out _, allowPlays: false))
            return Fail(Usage);

        var rom = RomImage.Load(path);
        var archive = BorgArchive.Open(rom);
        var db = GameDb.Read(rom);
        outDir ??= OutDir(rom, "dialogue");
        Directory.CreateDirectory(outDir);

        var names = db.Entities.Select(e => (e.Id, e.Name)).Concat(db.DialogEntities.Select(e => (e.Id, e.Name)))
            .ToDictionary(e => e.Id, e => e.Name);
        var scripts = only.Count > 0 ? only : archive.Listings.Where(l => l.Type == BorgType.Dialogue).Select(l => l.Index).ToList();
        foreach (var index in scripts)
        {
            if (!IsType(archive, index, BorgType.Dialogue))
                return Fail($"Borg {index} isn't a dialogue.");
            var script = Borg13Script.Parse(archive.Read(index));
            File.WriteAllText(Path.Combine(outDir, $"{index:D5}.txt"), Borg13Text.Format(script, index, names.GetValueOrDefault));
        }

        Console.WriteLine($"Wrote {scripts.Count} dialogues to {Path.GetFullPath(outDir)}");
        return 0;
    }

    /// <summary>The default output folder of a dump: out/&lt;version&gt;/&lt;name&gt;.</summary>
    private static string OutDir(RomImage rom, string name) =>
        Path.Combine("out", rom.Version.Id.ToString().ToLowerInvariant() + (rom.Edits is null ? "" : "-" + rom.Sha1[..8]), name);

    /// <summary>Whether the arguments after the ROM are none, or <c>--out &lt;dir&gt;</c>.</summary>
    internal static bool OutOnly(string[] rest, out string? outDir)
    {
        outDir = null;
        switch (rest)
        {
            case []:
                return true;
            case ["--out", var dir]:
                outDir = dir;
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Reads the arguments after the ROM of the commands that take archive indices: the indices (decimal or
    /// 0x hex), <c>--out &lt;dir&gt;</c>, and <c>--plays &lt;n&gt;</c> (a positive count, the first one given, split
    /// off before the rest are read, and only if <paramref name="allowPlays"/>; <paramref name="plays"/> is 1 without it).
    /// </summary>
    private static bool IndicesAndOut(string[] args, out List<int> indices, out string? outDir, out int plays, bool allowPlays)
    {
        indices = [];
        outDir = null;
        plays = 1;
        if (allowPlays && Array.IndexOf(args, "--plays") is var at and >= 0)
        {
            if (at + 1 >= args.Length || !int.TryParse(args[at + 1], CultureInfo.InvariantCulture, out plays) || plays < 1)
                return false;
            args = [.. args[..at], .. args[(at + 2)..]];
        }
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--out" && i + 1 < args.Length)
                outDir = args[++i];
            else if (int.TryParse(args[i], CultureInfo.InvariantCulture, out var index)
                || args[i].StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(args[i].AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out index))
                indices.Add(index);
            else
                return false;
        }
        return true;
    }

    private static bool IsType(BorgArchive archive, int index, BorgType type) =>
        index >= 0 && index < archive.Count && archive.Listings[index].Type == type;

    internal static int Strings(string path, string tableName)
    {
        if (!Enum.TryParse<RomStringTable>(tableName, ignoreCase: true, out var table))
            return Fail($"Unknown string table \"{tableName}\". Tables: {string.Join(", ", Enum.GetNames<RomStringTable>())}.");

        var strings = RomStringBlock.Read(RomImage.Load(path), table);
        for (var i = 0; i < strings.Count; i++)
            Console.WriteLine($"{i,4}  {strings[i]}");
        return 0;
    }

    internal static int AllStrings(string path, string? outDir)
    {
        var rom = RomImage.Load(path);
        outDir ??= OutDir(rom, "strings");
        Directory.CreateDirectory(outDir);
        var lines = 0;
        foreach (var table in Enum.GetValues<RomStringTable>())
        {
            var strings = RomStringBlock.Read(rom, table);
            File.WriteAllLines(Path.Combine(outDir, $"{(int)table:D2}-{table}.txt"), strings.Select((s, i) => $"{i,4}  {s}"));
            lines += strings.Count;
        }
        Console.WriteLine($"Wrote {Enum.GetValues<RomStringTable>().Length} string tables, {lines} lines, to {Path.GetFullPath(outDir)}");
        return 0;
    }

    private static string TypeFolder(BorgType type) => $"{(int)type:D2}-{type}";

    private static string Summary(BorgArchive archive)
    {
        var s = new StringBuilder();
        s.AppendLine($"{"Type",-18} {"Count",6} {"Raw",8} {"Stored KB",10} {"Size KB",10} {"Smallest",9} {"Largest",9}");
        foreach (var group in archive.Listings.GroupBy(l => l.Type).OrderBy(g => g.Key))
            s.AppendLine(Row(TypeFolder(group.Key), group.ToList()));
        s.AppendLine(Row("Total", archive.Listings));
        return s.ToString();

        static string Row(string label, IReadOnlyList<BorgListing> ls) =>
            $"{label,-18} {ls.Count,6} {ls.Count(l => l.Compression == BorgCompression.None),8} " +
            $"{ls.Sum(l => (long)l.CompressedSize) / 1024,10:N0} {ls.Sum(l => (long)l.UncompressedSize) / 1024,10:N0} " +
            $"{ls.Min(l => l.UncompressedSize),9:N0} {ls.Max(l => l.UncompressedSize),9:N0}";
    }
}
