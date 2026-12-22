using System.Text.Json.Nodes;
using HBHT.Plugins;
using HBHT.Plugins.Editing;
using HBHT.Plugins.Forms;
using Godot;

namespace HBHT.Editor;

/// <summary>
/// The file or the function of a “Call Lua”: what it names, which opens there, and what there is to pick another by. A function that's typed and isn't there is made, in the file that's named or one
/// named for the record, with what it's given in a comment (<see cref="LuaEdits.MakeHandler"/>).
/// </summary>
public sealed class LuaEditor : FieldEditor
{
    private static readonly Color LinkColour = new(0.55f, 0.75f, 1f), BrokenColour = new(1, 0.52f, 0.45f), Dim = new(1, 1, 1, 0.45f);

    private readonly HBoxContainer _row = new() { MouseFilter = Control.MouseFilterEnum.Pass };
    private readonly Button _name = new()
    {
        ClipText = true, Alignment = HorizontalAlignment.Left, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseDefaultCursorShape = Control.CursorShape.PointingHand,
    };
    private readonly Button _pick = new() { Icon = Icons.Down, FocusMode = Control.FocusModeEnum.None, TooltipText = "Pick another, or make one (Enter)", CustomMinimumSize = new Vector2(22, 0) };

    public LuaEditor(FormView form) : base(form)
    {
        _name.Pressed += () =>
        {
            if (Text.Length > 0 && IsThere)
                Follow();
            else
                Open("");
        };
        _name.GuiInput += OnInput;
        _pick.Pressed += () => Open("");
        _row.AddThemeConstantOverride("separation", 0);
        _row.AddChild(_name);
        _row.AddChild(_pick);
    }

    /// <summary>Whether a field is the file or the function of an op that calls Lua.</summary>
    public static bool IsFor(FormView form, FormField field) => field.Name is "file" or "handler" && field.Path.Parent is { } op && op.In(form.Form.Json) is JsonObject json && json["op"]?.ToString() == "lua";

    public override Control Control => _row;

    /// <summary>What takes the focus.</summary>
    public Button Name => _name;

    public override (float Least, float Most) Width => (110, 320);

    private bool IsFile => Field.Name == "file";

    private string Text => Field.Value?.ToString() ?? "";

    private FieldPath Op => Field.Path.Parent!;

    private string FileName => (Op.In(Form.Form.Json) as JsonObject)?["file"]?.ToString() ?? "";

    private RecordId? File => LuaFiles.IdOf(FileName) is { } id && Form.Form.Session.Catalog.Find(id) is not null ? id : null;

    // One that can't be told to be there or not isn't said to be lacking.
    private bool IsThere => File is { } file && (IsFile || Form.Form.Session.Plugins.Lua.SourceOf(file) is not { } source || LuaSource.Of(source).Has(Text) != false);

    protected override void Show()
    {
        var (text, isThere) = (Text, IsThere);
        _name.Text = text.Length == 0 ? IsFile ? "pick a file" : "pick a function, or type a new one's name" : IsFile && LuaFiles.IdOf(text) is { } id && id.Namespace == Form.Form.Session.Mod?.Id ? id.Key : text;
        var colour = text.Length == 0 ? Dim : isThere ? LinkColour : BrokenColour;
        foreach (var state in new[] { "font_color", "font_hover_color", "font_focus_color", "font_pressed_color", "font_hover_pressed_color" })
            _name.AddThemeColorOverride(state, state == "font_hover_color" ? colour.Lightened(0.35f) : colour);
        _name.TooltipText = text.Length == 0 ? IsFile ? "The Lua file it calls a function of." : "The function it calls." : isThere ? $"{text}\nClick to open it{(IsFile ? "" : " there")}, or Ctrl+click beside." : IsFile ? $"There's no {text}." : $"{(File is null ? "There's no file for it" : $"{FileName} has no {text}")}: click to make it.";
        _pick.Visible = Form.CanChange;
        _name.Flat = !Form.CanChange;
    }

    private void Follow()
    {
        if (File is { } file)
            Form.OpenAt(file, IsFile ? "" : Text);
    }

    private void OnInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true } key || !Form.CanChange)
            return;
        if (key.Keycode is Key.Enter or Key.KpEnter || key.GetKeycodeWithModifiers() == Key.F4)
        {
            _name.AcceptEvent();
            if (key.CtrlPressed)
                Follow();
            else
                Open("");
        }
        else if (Form.StartsTyping(e) is { } typed)
        {
            _name.AcceptEvent();
            Open(typed);
        }
    }

    private void Open(string typed)
    {
        // A function that's named and isn't there is most likely to be made.
        Pick(Form, Op, _row, typed.Length > 0 ? typed : !IsFile && Text.Length > 0 && !IsThere ? Text : "", IsFile);
    }

    /// <summary>Asks which function an op is to call, of any file there is or a new one, or which file.</summary>
    internal static void Pick(FormView form, FieldPath op, Control under, string typed, bool files = false)
    {
        var session = form.Form.Session;
        if (session.Mod is not { } mod)
            return;
        var json = op.In(form.Form.Json) as JsonObject;
        var (named, now) = (json?["file"]?.ToString() ?? "", json?["handler"]?.ToString() ?? "");
        var items = new List<PickItem>();
        // The file that's named first, then the mod's, then those of what it needs.
        foreach (var entry in session.Catalog.Entries.Where(e => e.Id.Type == RecordTypes.Lua).OrderBy(e => LuaFiles.NameOf(e.Id) == named ? 0 : e.Id.Namespace == mod.Id ? 1 : 2))
        {
            var name = LuaFiles.NameOf(entry.Id);
            var shown = entry.Id.Namespace == mod.Id ? entry.Id.Key : name;
            if (files)
            {
                items.Add(new PickItem(name, shown, entry.Summary));
                continue;
            }
            var source = LuaSource.Of(session.Plugins.Lua.SourceOf(entry.Id) ?? "");
            foreach (var (handler, function) in source.Handlers ?? new Dictionary<string, LuaFunction>())
                items.Add(new PickItem($"{name} {handler}", handler, $"in {shown}{(source.CommentOver(function.Start) is { } about ? $": {about}" : "")}"));
        }
        // A new function goes in the file that's named, if it's the mod's, or else in one named for the record.
        var into = LuaFiles.IdOf(named) is { } id && id.Namespace == mod.Id ? id.Key : LuaEdits.FileNamedFor(form.Form.Record);
        form.Offer(new PickOffer(files ? "Find a file" : "Find a function, or type a new one's name", text => WordEditor.Match(items, text), key =>
        {
            var parts = key.Split(' ');
            form.Change(op, () => session.Edit(files ? $"Call Lua in {key}" : $"Call {parts[1]}", m => m.Change(form.Form.Record, record =>
            {
                var call = op.In(record) as JsonObject ?? throw new ModEditException($"There's no op at {op}.");
                call["file"] = parts[0];
                if (parts.Length > 1)
                    call["handler"] = parts[1];
            })));
        })
        {
            Current = files ? named : $"{named} {now}",
            Make = files ? new MakeOffer("Lua file", $"{LuaFiles.Folder}/", typed => LuaEdits.PathFor(session, typed, form.Form.Record), (_, path, _) =>
            {
                RecordId? made = null;
                form.Change(op, () => made = LuaEdits.MakeFor(form.Form, op, LuaEdits.PathOf(path)));
                if (made is not { } file)
                    return;
                // On to writing the function, or to saying which it's to be.
                if (now.Length > 0)
                    form.OpenAt(file, now);
                else
                    form.AskForLua(op);
            }) { Copies = false, Typed = MakeTyped.File } : new MakeOffer("function", $"in {into}: ", NameFor, (_, name, _) =>
            {
                RecordId? made = null;
                form.Change(op, () => made = LuaEdits.MakeHandler(form.Form, op, name, into));
                // On to writing it.
                if (made is { } file)
                    form.OpenAt(file, name);
            }) { Copies = false },
        }, under, typed);
    }

    /// <summary>What's typed as a function can be called: "on kill" is onKill.</summary>
    private static string NameFor(string typed)
    {
        var words = new string([.. typed.Select(c => char.IsAsciiLetterOrDigit(c) || c == '_' ? c : ' ')]).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Concat(words.Select((w, i) => i == 0 ? w : char.ToUpperInvariant(w[0]) + w[1..]));
    }
}
