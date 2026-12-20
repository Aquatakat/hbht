using System.Text;

namespace HBHT.Core.Playtest;

/// <summary>
/// Finds what the game said in its log, among what Godot itself writes there: the warnings and errors that HBHT's own code gave, by the line after each that says where it came from.
/// </summary>
public sealed class PlaytestLog
{
    private const string Warning = "WARNING: ", Error = "ERROR: ", From = "   at: ";

    // The one whose origin hasn't been read yet, which the next lines may have.
    private readonly StringBuilder _said = new();
    private bool _isSaying, _isError;

    /// <summary>What's said in some more whole lines of it.</summary>
    public IReadOnlyList<PlaytestMessage> Take(string lines)
    {
        var found = new List<PlaytestMessage>();
        foreach (var line in lines.Split('\n').Select(l => l.TrimEnd('\r')))
        {
            if (line.StartsWith(Warning, StringComparison.Ordinal) || line.StartsWith(Error, StringComparison.Ordinal))
            {
                (_isSaying, _isError) = (true, line[0] == 'E');
                _said.Clear().Append(line[(_isError ? Error : Warning).Length..]);
            }
            else if (_isSaying && line.StartsWith(From, StringComparison.Ordinal))
            {
                _isSaying = false;
                if (line.Contains("HBHT.", StringComparison.Ordinal))
                    found.Add(new PlaytestMessage(_said.ToString().TrimEnd(), _isError));
            }
            else if (_isSaying && line.Length > 0)
            {
                _said.Append('\n').Append(line);
            }
        }
        return found;
    }
}
