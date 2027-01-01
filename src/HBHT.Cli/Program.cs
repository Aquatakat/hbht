using System.Globalization;
using HBHT.Core;
using HBHT.Core.Playthrough;
using HBHT.Plugins;
using HBHT.Plugins.Saves;
using HBHT.Rom;
using HBHT.Rom.Import;
using HBHT.Rom.Rig;
using static Cli;
using static RomDumpCommands;

// What's in the records is in UTF-8, whatever the console's code page is.
Console.OutputEncoding = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
if (Console.IsInputRedirected)
    Console.InputEncoding = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

// In a release the program is beside it, and a portable one's data beside that.
if (ReleasedProgram.Folder is { } release)
    DataPaths.UseAppFolder(release);

try
{
    return args switch
    {
        ["identify", var rom] => Identify(rom),
        ["import", var rom, .. var rest] when OutOnly([.. rest.Where(a => a is not ("--keep-mushroom" or "--keep-seams" or "--no-fixes" or "--no-restored"))], out var dir) =>
            Import(rom, dir, new ImportOptions(FixMushroom: !rest.Contains("--keep-mushroom"), WeldSeams: !rest.Contains("--keep-seams"), BugfixMod: !rest.Contains("--no-fixes"), RestoredMod: !rest.Contains("--no-restored"))),
        ["borg", "summary", var rom] => BorgSummary(rom),
        ["borg", "dump", var rom, .. var rest] when OutOnly(rest, out var dir) => BorgDump(rom, dir),
        ["db", "dump", var rom, .. var rest] when OutOnly(rest, out var dir) => DbDump(rom, dir),
        ["textures", var rom, .. var rest] when OutOnly(rest, out var dir) => Textures(rom, dir),
        ["scenes", var rom, .. var rest] => Scenes(rom, rest),
        ["dialogue", var rom, .. var rest] => Dialogue(rom, rest),
        ["audio", var rom, .. var rest] => Audio(rom, rest),
        ["mod", .. var rest] => HBHT.Cli.Mod.ModTool.Run(rest, Console.IsInputRedirected ? Console.In : TextReader.Null, Console.Out, Console.Error),
        ["flag", .. var flags] when flags.Length > 0 => Flags(flags),
        ["conflicts"] => Conflicts(),
        ["movement", "reach", .. var rest] => ReachReport.Run(InstalledPlugins(), rest),
        ["movement", "compare", .. var rest] => CompareReport.Run(InstalledPlugins(), rest),
        ["playthrough", .. var rest] => PlaythroughReport.Run(InstalledPlugins(), rest),
        ["battle", .. var rest] => BattleReport.Run(InstalledPlugins(), rest),
        ["camera", "replay", .. var rest] => ReplayReport.Run(InstalledPlugins(), rest),
        ["schema", var dir] => Schema(dir),
        ["strings", var rom, .. var rest] when OutOnly(rest, out var dir) => AllStrings(rom, dir),
        ["strings", var rom, var table] => Strings(rom, table),
        ["save", "new"] => SaveNew(null),
        ["save", "new", var save] => SaveNew(save),
        ["save", "from", var checkpoint] => SaveFrom(checkpoint, null),
        ["save", "from", var checkpoint, var save] => SaveFrom(checkpoint, save),
        ["save", "show", var save] => SaveShow(save),
        ["save", "pak", var rom, .. var rest] when PakOptions(rest, out var slot, out var pak, out var save) && slot is null && save is null => SavePak(rom, pak),
        ["save", "to-pak", var rom, var save, .. var rest] when PakOptions(rest, out var slot, out var pak, out var other) && other is null => SaveToPak(rom, save, slot ?? 'A', pak),
        ["save", "from-pak", var rom, .. var rest] when PakOptions(rest, out var slot, out var pak, out var save) => SaveFromPak(rom, slot ?? 'A', pak, save),
        _ => Fail(Usage),
    };
}
catch (UnsupportedRomException e)
{
    return Fail(e.Message);
}
catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException)
{
    return Fail(e.Message);
}


static int Identify(string path)
{
    var rom = RomImage.Load(path);
    Console.WriteLine($"Version     {rom.VersionName}{(rom.Version.ResearchOnly ? " (research only)" : "")}");
    Console.WriteLine($"SHA-1       {rom.Sha1}");
    Console.WriteLine($"Byte order  {rom.OriginalByteOrder}");
    Console.WriteLine($"Name        {rom.Header.Name}");
    Console.WriteLine($"Game code   {rom.Header.GameCode}");
    Console.WriteLine($"Revision    {rom.Header.Revision}");
    Console.WriteLine($"CRC         {rom.Header.Crc1:X8} {rom.Header.Crc2:X8}");
    if (rom.Edits is { } edits)
    {
        Console.WriteLine($"Edits       {string.Join(" ", edits.Parts)}");
        foreach (var line in edits.Describe())
            Console.WriteLine($"            {line}");
    }
    return 0;
}

static int Import(string path, string? outDir, ImportOptions options)
{
    var rom = RomImage.Load(path);
    outDir ??= DataPaths.Base;
    if (rom.Edits is { } edits)
    {
        Console.Error.WriteLine($"This is an edited {rom.Version.Name} ROM (a ROM hack). What it changes is imported, and the base plugin says it's edited.");
        foreach (var line in edits.Describe())
            Console.Error.WriteLine(line);
    }
    var watch = System.Diagnostics.Stopwatch.StartNew();
    var left = BaseImporter.Import(rom, outDir, new Progress<string>(step => Console.Error.WriteLine(step)), options);
    var mushroom = options.FixMushroom ? "" : ", with the Roog Cave's mushroom where the ROM has it";
    var seams = options.WeldSeams ? "" : ", with the seams between meshes unwelded";
    Console.WriteLine($"Imported {rom.VersionName} to {Path.GetFullPath(outDir)}{mushroom}{seams} in {watch.Elapsed.TotalSeconds:F0} s");
    if (options.BugfixMod)
        Console.WriteLine($"The bugfix mod is beside it, in {ImporterMods.DirectoryFor(outDir, ImporterMods.Fixes)}");
    if (options.RestoredMod)
        Console.WriteLine($"The restored content is beside it, in {ImporterMods.DirectoryFor(outDir, ImporterMods.Restored)}");
    foreach (var fix in left)
        Console.WriteLine($"Left out, as this ROM changes what it goes by: {fix}");
    return 0;
}

static int Flags(string[] flags)
{
    List<RecordId> ids;
    try
    {
        ids = [.. flags.Select(Goal.ParseFlag)];
    }
    catch (ArgumentException e)
    {
        return Fail(e.Message);
    }
    var plugins = InstalledPlugins();
    var report = new FlagReport(plugins, QuestIndex.Build(plugins));
    foreach (var id in ids)
        Console.WriteLine(report.Describe(id));
    return 0;
}

static PluginSet InstalledPlugins() => PluginSet.LoadInstalledChecked(DataPaths.Plugins);

static int Schema(string dir)
{
    Directory.CreateDirectory(dir);
    var written = 0;
    foreach (var type in RecordTypes.Names)
    {
        if (RecordTypes.ClassOf(type) is not { } cls)
            continue;
        foreach (var patch in new[] { false, true })
        {
            var schema = RecordSchema.JsonSchema(cls, patch);
            File.WriteAllText(Path.Combine(dir, $"{type}{(patch ? ".patch" : "")}.schema.json"), schema.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }) + "\n");
            written++;
        }
    }
    Console.WriteLine($"Wrote {written} schemas to {Path.GetFullPath(dir)}");
    return 0;
}

static int Conflicts()
{
    var plugins = InstalledPlugins();
    var conflicts = plugins.Conflicts.ToList();
    foreach (var c in conflicts)
        Console.WriteLine(c.Path == FieldConflict.File
            ? $"{c.Record}: {string.Join(", ", c.Plugins)} each have a file for it; {c.Winner}'s is used"
            : $"{c.Record} {c.Path}: {string.Join(", ", c.Plugins)}; {c.Winner} wins (defined by {plugins.DefinedBy(c.Record)})");
    var loaded = string.Join(", ", plugins.Plugins.Select(p => p.Manifest.Id));
    Console.WriteLine(conflicts.Count == 0 ? $"No field or asset is changed by more than one plugin ({loaded})." : $"{conflicts.Count} {(conflicts.Count == 1 ? "field or asset is" : "fields and assets are")} changed by more than one plugin ({loaded}).");
    return 0;
}

/// <summary>A pak command's options: a slot's letter, <c>--pak</c> with the pak's path and <c>--out</c> with a save's.</summary>
static bool PakOptions(string[] rest, out char? slot, out string? pak, out string? save)
{
    (slot, pak, save) = (null, null, null);
    for (var i = 0; i < rest.Length; i++)
    {
        if (rest[i] == "--pak" && i + 1 < rest.Length && pak is null)
            pak = rest[++i];
        else if (rest[i] == "--out" && i + 1 < rest.Length && save is null)
            save = rest[++i];
        else if (rest[i].Length == 1 && PakSaves.Slots.Contains(char.ToUpperInvariant(rest[i][0])) && slot is null)
            slot = char.ToUpperInvariant(rest[i][0]);
        else
            return false;
    }
    return true;
}

/// <summary>The pak ares keeps beside a ROM, <c>&lt;rom basename&gt;.pak</c>, unless another is given.</summary>
static string PakPath(string rom, string? pak) => pak ?? Path.ChangeExtension(Path.GetFullPath(rom), ".pak");

static int SavePak(string rom, string? pak)
{
    pak = PakPath(rom, pak);
    var plugins = InstalledPlugins();
    var saves = new PakSaves(plugins, RomImage.Load(rom));
    var read = saves.Read(ControllerPak.Read(pak));
    Console.WriteLine($"{Path.GetFullPath(pak)}: {read.Count} {(read.Count == 1 ? "save" : "saves")}");
    foreach (var (slot, save) in read)
    {
        var played = TimeSpan.FromSeconds(save.PlayTime / 60.0);
        var set = plugins.TryGet<HBHT.Plugins.Records.MapSetRecord>(RecordId.Decimal(RecordTypes.MapSet, save.Place.MapSet));
        var chunk = HBHT.Plugins.Records.ChunkRecord.NameOf(save.Place.Row, save.Place.Column);
        var party = save.Party.OfType<PakSheet>().Select(m =>
            plugins.TryGet<HBHT.Plugins.Records.EntityRecord>(RecordId.Hex(RecordTypes.Entity, m.Entity))?.Name ?? $"0x{m.Entity:X4}");
        Console.WriteLine($"  {slot}  {save.Name,-10} {(int)played.TotalHours}:{played.Minutes:D2}:{played.Seconds:D2}  " +
            $"{set?.Label ?? $"map set {save.Place.MapSet}"} {chunk}  {string.Join(", ", party)}");
    }
    return 0;
}

static int SaveToPak(string rom, string path, char slot, string? pak)
{
    pak = PakPath(rom, pak);
    var plugins = InstalledPlugins();
    var saves = new PakSaves(plugins, RomImage.Load(rom));
    var problems = new List<string>();
    var save = saves.FromSave(SaveFile.Read(path, plugins), problems);
    var target = File.Exists(pak) ? ControllerPak.Read(pak) : ControllerPak.Blank();
    try
    {
        saves.Write(target, slot, save);
    }
    catch (InvalidOperationException e)
    {
        // A full pak: say so, and name the slots that could be replaced instead.
        Console.Error.WriteLine($"Couldn't write slot {slot}: {e.Message} Replace one of the saves in it ('hbht-cli save pak {rom}' lists them).");
        return 1;
    }
    if (File.Exists(pak))
    {
        var backup = $"{pak}.{DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}.bak";
        File.Copy(pak, backup);
        Console.WriteLine($"Kept the pak as it was in {backup}");
    }
    target.Write(pak);
    foreach (var problem in problems)
        Console.Error.WriteLine(problem);
    Console.WriteLine($"Wrote {Path.GetFileName(path)} to slot {slot} of {Path.GetFullPath(pak)}");
    return 0;
}

static int SaveFromPak(string rom, char slot, string? pak, string? path)
{
    pak = PakPath(rom, pak);
    var saves = new PakSaves(InstalledPlugins(), RomImage.Load(rom));
    var (_, found) = saves.Read(ControllerPak.Read(pak)).FirstOrDefault(s => s.Slot == slot);
    if (found is null)
        return Fail($"{pak} has no save in slot {slot}.");
    var problems = new List<string>();
    path = SavePath(path, $"pak-{slot}");
    SaveFile.Write(path, saves.ToSave(found, $"{found.Name}, slot {slot}", problems));
    foreach (var problem in problems)
        Console.Error.WriteLine(problem);
    Console.WriteLine($"Saved slot {slot} to {Path.GetFullPath(path)}");
    return 0;
}

static string SavePath(string? path, string label) => path ?? Path.Combine(DataPaths.Saves, label + SaveFile.Extension);

static int SaveNew(string? path)
{
    path = SavePath(path, "new-game");
    SaveFile.Write(path, GameState.NewGame(InstalledPlugins()).Save());
    Console.WriteLine($"Saved a new game to {Path.GetFullPath(path)}");
    return 0;
}

static int SaveFrom(string checkpoint, string? path)
{
    var label = CheckpointSave.Label(checkpoint);
    path = SavePath(path, label);
    var problems = new List<string>();
    var save = CheckpointSave.Convert(AresCheckpoint.Read(checkpoint), InstalledPlugins(), label, problems);
    SaveFile.Write(path, save);
    foreach (var problem in problems)
        Console.Error.WriteLine(problem);
    Console.WriteLine($"Saved {label} to {Path.GetFullPath(path)}");
    return 0;
}

static int SaveShow(string path)
{
    var plugins = InstalledPlugins();
    var save = SaveFile.Read(path, plugins);
    var game = GameState.Load(plugins, save);
    var played = TimeSpan.FromSeconds(game.PlayTime / 60.0);
    var date = game.Clock.Date;
    Console.WriteLine(game.Label ?? Path.GetFileNameWithoutExtension(path));
    // A save of an older format is brought up as it's read (ADR 0037); what that left out is among the problems below.
    Console.WriteLine(save.Upconverted is { } upconverted
        ? $"Format      {upconverted.From}, read as {SaveGame.CurrentFormat}" +
            (upconverted.Dropped.Count == 0 ? ", nothing left out" : $", {upconverted.Dropped.Count} left out")
        : $"Format      {save.Format}");
    Console.WriteLine($"Played      {(int)played.TotalHours}:{played.Minutes:D2}:{played.Seconds:D2}");
    Console.WriteLine($"Date        season {date.Season}, week {date.Week}, day {date.DayOfWeek}, {date.Hour:D2}:00 ({date.PartOfDay})");
    Console.WriteLine(game.Place is { } place
        ? $"Place       {game.Plugins.TryGet<HBHT.Plugins.Records.MapSetRecord>(place.MapSet)?.Label ?? place.MapSet.ToString()} {place.Chunk} " +
            $"at ({place.Position.X:F2}, {place.Position.Y:F2}, {place.Position.Z:F2})"
        : "Place       where a new game starts");
    var plain = Enumerable.Range(0, game.Flags.Count).Count(h => !game.Flags.IsDerived(h) && game.Flags.Peek(h));
    var derived = Enumerable.Range(0, game.Flags.Count).Count(h => game.Flags.IsDerived(h) && game.Flags.Get(h));
    Console.WriteLine($"Flags       {plain:N0} plain and {derived:N0} derived set");
    Console.WriteLine($"Gold        {game.Party.Gold:N0}");
    foreach (var member in game.Party.Members)
    {
        var stats = string.Join(" ", member.Rules.StatIds.Where(s => s != HBHT.Core.Characters.Stat.Level).Select(s => $"{member.Rules[s].Name[..Math.Min(3, member.Rules[s].Name.Length)]} {member.Stats.Modified(s)}"));
        Console.WriteLine($"  {member.Name,-10} level {member.Level,2}, {member.Hp}/{member.MaxHp} HP, {member.TotalExp:N0} XP; {stats}");
        var worn = member.Equipment.All.Select(i => i.Item.Name).ToList();
        if (worn.Count > 0)
            Console.WriteLine($"  {"",-10} wears {string.Join(", ", worn)}");
        if (member.Spells.Count > 0)
            Console.WriteLine($"  {"",-10} knows {string.Join(", ", member.Spells.Select(s => $"{s.Spell.Name} {s.Level}"))}");
    }
    var stacks = game.Party.Inventory.Stacks;
    Console.WriteLine($"Inventory   {stacks.Count} {(stacks.Count == 1 ? "stack" : "stacks")}: " +
        string.Join(", ", stacks.Select(s => s.Quantity == 1 ? s.Item.Name : $"{s.Item.Name} × {s.Quantity}")));
    foreach (var memory in game.Memory.Entries)
    {
        var (kind, skill) = (memory.Key.Kind, memory.Key.Skill);
        var what = kind switch
        {
            HBHT.Core.MapObjects.MemoryKind.RandomLine => $"a random line's roll of {memory.Value}",
            HBHT.Core.MapObjects.MemoryKind.SkillCheck =>
                $"a {(skill is { } s ? game.Plugins.TryGet<HBHT.Plugins.Records.SkillRecord>(s)?.Name ?? s.ToString() : "skill")} check's step of {memory.Value}",
            HBHT.Core.MapObjects.MemoryKind.Opened => "being emptied",
            HBHT.Core.MapObjects.MemoryKind.PutOut => "being put out",
            _ => "being beaten",
        };
        Console.WriteLine($"Remembers   {memory.Key.MapObject}: {what}, for {memory.Lifetime} more map loads");
    }
    foreach (var problem in game.Problems)
        Console.Error.WriteLine(problem);
    return game.Problems.Count == 0 ? 0 : 1;
}
