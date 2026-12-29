using System.Xml.Linq;
using HBHT.Plugins;
using HBHT.Plugins.Forms;
using HBHT.Plugins.Records;

namespace HBHT.Editor.Tests;

/// <summary>The icons of kinds of things (docs/systems/editor.md#icons): each is one that can be drawn, and nothing goes without.</summary>
public sealed class IconsTests
{
    [Fact]
    public void EachIsAPictureInItsOwnColour()
    {
        foreach (var (of, icon) in Icons.Kinds)
        {
            var svg = XElement.Parse(icon.Svg());
            Assert.True(svg.HasElements, of);
            Assert.DoesNotContain("$", icon.Svg(), StringComparison.Ordinal);
            Assert.Contains(icon.Hex, icon.Svg(), StringComparison.Ordinal);
            Assert.Matches("^#[0-9a-f]{6}$", icon.Hex);
        }
    }

    [Fact]
    public void EveryOpHasOneAndANewOneItsGroups()
    {
        var plain = Icons.OfOp("nothing.known");
        foreach (var op in FieldType.Of(typeof(ScriptOp)).Kinds.Select(k => k.Discriminator))
            Assert.True(Icons.OfOp(op) != plain, op);
        Assert.Same(Icons.OfOp("actor"), Icons.OfOp("actor.somersault"));
        Assert.NotEqual(Icons.OfOp("flag.set").Svg(), Icons.OfOp("flag.clear").Svg());
    }

    /// <summary>In the type list no two types look alike.</summary>
    [Fact]
    public void EveryTypeHasOneOfItsOwn()
    {
        var plain = Icons.OfType("nothing");
        var all = RecordTypes.Registry.Select(t => (t.Name, Svg: Icons.OfType(t.Name).Svg())).ToList();
        Assert.All(all, t => Assert.True(t.Svg != plain.Svg(), t.Name));
        Assert.Empty(all.GroupBy(t => t.Svg).Where(g => g.Count() > 1).Select(g => string.Join(", ", g.Select(t => t.Name))));
        Assert.Equal(ScriptLimits.Modes.Count, ScriptLimits.Modes.Select(m => Icons.OfMode(m).Svg()).Distinct().Count());
    }
}
