using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace HBHT.Plugins;

/// <summary>
/// The records' doc comments as plain text, read from <c>HBHT.Plugins.xml</c>, which the build writes beside the assembly and the
/// packages carry (docs/systems/plugins.md#the-json-schema): a property's is its <c>&lt;summary&gt;</c>, or for a record's positional
/// property its constructor's <c>&lt;param&gt;</c>, which the compiler copies to the property. Without the file there are none.
/// </summary>
internal static class RecordDocs
{
    private static readonly Lazy<IReadOnlyDictionary<string, string>> Members = new(Load);

    /// <summary>The file it reads, or null where there's none beside the assembly or the program.</summary>
    public static string? File
    {
        get
        {
            const string name = "HBHT.Plugins.xml";
            var location = typeof(RecordDocs).Assembly.Location;
            foreach (var dir in new[] { location.Length > 0 ? Path.GetDirectoryName(location) : null, AppContext.BaseDirectory })
            {
                if (dir is not null && System.IO.File.Exists(Path.Combine(dir, name)))
                    return Path.Combine(dir, name);
            }
            return null;
        }
    }

    /// <summary>A property's description, or null for none.</summary>
    public static string? Of(PropertyInfo property) =>
        property.DeclaringType is { } type ? Members.Value.GetValueOrDefault($"P:{type.FullName!.Replace('+', '.')}.{property.Name}") : null;

    /// <summary>An enum member's description, or null for none.</summary>
    public static string? OfMember(Type type, string member) => Members.Value.GetValueOrDefault($"F:{type.FullName!.Replace('+', '.')}.{member}");

    /// <summary>A type's description, or null for none.</summary>
    public static string? Of(Type type) => Members.Value.GetValueOrDefault($"T:{type.FullName!.Replace('+', '.')}");

    private static IReadOnlyDictionary<string, string> Load()
    {
        var members = new Dictionary<string, string>(StringComparer.Ordinal);
        if (File is not { } file)
            return members;
        var doc = XDocument.Load(file, LoadOptions.PreserveWhitespace);
        foreach (var member in doc.Descendants("member"))
        {
            if (member.Attribute("name")?.Value is { } name && member.Element("summary") is { } summary && Text(summary) is { Length: > 0 } text)
                members[name] = text;
        }
        // A property a record declares again over its positional parameter, to default it, has no summary of its own: its parameter's.
        foreach (var member in doc.Descendants("member"))
        {
            if (member.Attribute("name")?.Value is not { } name || !name.StartsWith("M:", StringComparison.Ordinal) || name.IndexOf(".#ctor", StringComparison.Ordinal) is not (var ctor and > 0))
                continue;
            foreach (var param in member.Elements("param"))
            {
                if (param.Attribute("name")?.Value is { } p && Text(param) is { Length: > 0 } text)
                    members.TryAdd($"P:{name[2..ctor]}.{p}", text);
            }
        }
        return members;
    }

    /// <summary>A doc comment's text with its tags turned to plain text and its lines joined.</summary>
    internal static string Text(XElement element)
    {
        var text = new StringBuilder();
        Append(element, text);
        return string.Join(' ', text.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private static void Append(XElement element, StringBuilder text)
    {
        foreach (var node in element.Nodes())
        {
            switch (node)
            {
                case XText t:
                    text.Append(t.Value);
                    break;
                case XElement { Name.LocalName: "see" or "seealso" } see:
                    text.Append(see.Attribute("langword")?.Value ?? (see.Attribute("cref")?.Value is { } cref ? Cref(cref) : see.Value));
                    break;
                case XElement { Name.LocalName: "paramref" or "typeparamref" } reference:
                    text.Append(JsonNamingPolicy.CamelCase.ConvertName(reference.Attribute("name")?.Value ?? ""));
                    break;
                case XElement { Name.LocalName: "item" or "para" } block:
                    text.Append(' ');
                    Append(block, text);
                    text.Append(' ');
                    break;
                case XElement other:
                    Append(other, text);
                    break;
            }
        }
    }

    /// <summary>
    /// A cross-reference as a reader of the JSON knows it: a property by its field's name (<c>P:…ChunkRecord.Shows</c> is <c>shows</c>), a
    /// type or anything else by its own last name.
    /// </summary>
    private static string Cref(string cref)
    {
        var name = cref.Length > 2 && cref[1] == ':' ? cref[2..] : cref;
        var paren = name.IndexOf('(', StringComparison.Ordinal);
        if (paren >= 0)
            name = name[..paren];
        var last = name[(name.LastIndexOf('.') + 1)..];
        return cref.StartsWith("P:", StringComparison.Ordinal) ? JsonNamingPolicy.CamelCase.ConvertName(last) : last;
    }
}
