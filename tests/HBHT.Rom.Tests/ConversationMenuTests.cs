using HBHT.Core;
using HBHT.Core.Menus;
using HBHT.Core.Scripts;
using HBHT.Core.Ui;
using HBHT.Plugins;
using HBHT.Plugins.Assets;
using HBHT.Plugins.Records;
using HBHT.Rom.Engine;

namespace HBHT.Rom.Tests;

/// <summary>
/// The base game's conversation box, a menu (<see cref="Menus"/>), against 1.0's own arithmetic (<c>Dialogue.Layout</c>, <c>0x80046B08</c>) over every page there is.
/// </summary>
public sealed class ConversationMenuTests(Na10Import fixture)
{
    /// <summary>1.0's box in its 320 × 240 frame: the band, the portrait's border and each text with where it's cut. A line too tall for the screen is the one thing the menu does otherwise.</summary>
    private sealed record Original(ScreenRect Band, int BorderY, ScriptLine? Line, int LineY, List<(ScriptLine Line, int Y)> Choices)
    {
        public const int TextLeft = 78, ChoiceLeft = 88, TextRight = 294, BorderX = 20;

        public static Original Lay(ScriptPage page, bool isAlone, TextLayout font)
        {
            var (top, choices) = (232, new List<(ScriptLine, int)>());
            var isShowing = isAlone || page.Choices.Count > 0 && page.Choices[0].Speaker != page.Line.Speaker;
            if (isShowing)
            {
                var heights = page.Choices.Select(c => font.Height(c.Text, ChoiceLeft, TextRight)).ToList();
                var y = top = 228 - (heights.Sum() + 4 * (heights.Count - 1));
                for (var i = 0; i < heights.Count; y += heights[i++] + 4)
                    choices.Add((page.Choices[i], y));
            }
            // The line ends 2 above the choices, and the border goes with it, even once the choices are up alone.
            var lineTop = Math.Min((isShowing && !isAlone ? top : 232) - 2 - font.Height(page.Line.Text, TextLeft, TextRight) - 4, 180);
            if (!isAlone)
                top = lineTop;
            return new Original(new ScreenRect(16, Math.Min(top, 180), 304, 228), lineTop, isAlone ? null : page.Line, lineTop + 4, choices);
        }
    }

    private static readonly RecordId Player = RecordId.Hex(RecordTypes.Entity, 0x9B);

    private static IEnumerable<ScriptPage> Pages(PluginSet set)
    {
        foreach (var script in set.All<ScriptRecord>(RecordTypes.Script).Where(s => s.Mode is not (ScriptMode.Backdrop or ScriptMode.Help)))
        {
            foreach (var node in script.Nodes.Where(n => n.Text.Length > 0))
            {
                // All that could be offered, more than play ever has at once.
                var choices = node.Kind is ScriptNodeKind.Menu or ScriptNodeKind.Case ? (node.Links ?? []).Select(l => script.Nodes[l]).Where(n => n.Text.Length > 0) : [];
                yield return new ScriptPage(new ScriptLine(node.Index, node.Speaker, node.Text.TrimStart(' ')), [.. choices.Select(n => new ScriptLine(n.Index, n.Speaker, n.Text))]);
            }
        }
    }

    [Theory]
    [InlineData(320, 240)]
    [InlineData(853, 480)]
    [InlineData(640, 360)]
    public void EveryPageIsWhereTheOriginalHasIt(int width, int height)
    {
        var set = fixture.Data.Set;
        var font = TextLayout.Main(set);
        var (ox, oy) = ((width - 320) / 2, height - 240);
        var (pages, alone, both) = (0, 0, 0);
        var box = new DialogueBox(() => Player);
        var run = new MenuRun(set, new ConversationModel(box, set));
        Assert.Equal(Menus.Conversation, run.Menu!.Id);
        run.Resize(width, height);
        foreach (var page in Pages(set))
        {
            pages++;
            box.Show(page);
            Check(page, false);
            if (!box.ShowsLineBeforeChoices)
            {
                both += page.Choices.Count > 0 ? 1 : 0;
                continue;
            }
            alone++;
            box.ShowChoices();
            Check(page, true);
        }
        Assert.True(pages > 16000 && alone > 50 && both > 600, $"{pages} pages, {alone} with their choices alone and {both} with them under a line");

        void Check(ScriptPage page, bool isAlone)
        {
            var expected = Original.Lay(page, isAlone, font);
            var why = $"\"{page.Line.Text}\", {page.Choices.Count} choices{(isAlone ? " alone" : "")}";
            Assert.True(expected.BorderY >= 0 && expected.Band.Top >= 0, why);
            run.Update();
            var pieces = run.Pieces.ToLookup(p => p.Element);
            Assert.True(new ScreenRect(expected.Band.Left + ox, expected.Band.Top + oy, expected.Band.Right + ox, expected.Band.Bottom + oy) == Assert.Single(pieces["box"]).Box, why);

            var portrait = Assert.Single(run.Pieces, p => p.Image is not null);
            Assert.True((Original.BorderX + ox, expected.BorderY + oy, 52, 52) == (portrait.Box.Left, portrait.Box.Top, portrait.Box.Right - portrait.Box.Left, portrait.Box.Bottom - portrait.Box.Top), why);
            Assert.Equal(((isAlone ? Player : page.Line.Speaker) is { } who ? set.TryGet<DbRecord>(who)?.Portrait : null) ?? MenuImages.NoPortrait, portrait.Image);

            Text("line", expected.Line, Original.TextLeft, expected.LineY, null);
            Assert.Equal(expected.Choices.Count, pieces["choice"].Count());
            for (var i = 0; i < expected.Choices.Count; i++)
                Text("choice", expected.Choices[i].Line, Original.ChoiceLeft, expected.Choices[i].Y, i);

            void Text(string element, ScriptLine? line, int x, int y, int? row)
            {
                var piece = pieces[element].SingleOrDefault(p => row is null || p.Row == row);
                if (line is null)
                {
                    Assert.Null(piece);
                    return;
                }
                // In 1.0 a line under others' choices is cut 2 above them, which no letter of the font's reaches.
                var printed = font.Print(line.Text, x, y, new ScreenRect(x, y, Original.TextRight, 999), default).Glyphs.Select(g => (g.X + ox, g.Y + oy, g.Face, g.Glyph, g.SourceX, g.SourceY, g.Width, g.Height));
                Assert.True(printed.SequenceEqual((piece?.Text?.Glyphs ?? []).Select(g => (g.X + piece!.Inside.Left, g.Y + piece.Inside.Top, g.Face, g.Glyph, g.SourceX, g.SourceY, g.Width, g.Height))), why);
            }
        }
    }
}
