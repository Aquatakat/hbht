using HBHT.Plugins.Forms;
using Godot;

namespace HBHT.Editor;

/// <summary>A Lua file's page to write in (<see cref="LuaView"/>).</summary>
public partial class LuaPage : RecordPage
{
    private readonly Label _gone = new()
    {
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart, Modulate = new Color(1, 1, 1, 0.6f), Visible = false,
    };

    public LuaPage() => AddChild(_gone);

    /// <summary>The file, once one's been shown.</summary>
    public LuaView? View { get; private set; }

    /// <summary>Never: what calls it, what the records it names are called and what's wrong may be other at any change, and what's done anywhere is what Undo takes back next.</summary>
    public override bool Stays => false;

    /// <inheritdoc/>
    public override void PointAt(string path) => View?.PointAt(path);

    public override Task ShowAsync(Showing showing)
    {
        if (View is null)
            AddChild(View = new LuaView(Tab));
        View.Visible = View.Show(showing.Record);
        _gone.Visible = !View.Visible;
        _gone.Text = $"There's no {RecordNames.Of(showing.Catalog, showing.Record)} in {showing.Record.Namespace}: it was taken out, or is called something else now.";
        return Task.CompletedTask;
    }
}
