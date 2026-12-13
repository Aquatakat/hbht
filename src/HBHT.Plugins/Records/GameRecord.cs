namespace HBHT.Plugins.Records;

/// <summary>What the engine asks for that's no one system's (<c>aidyn:game/0</c>, the only one).</summary>
/// <param name="Help">The script the System tab's Help starts, on the book's page: 1355, which only code starts (docs/systems/ui.md#books-and-the-help-menu).</param>
public sealed record GameRecord(RecordId Id, RecordId Help);
