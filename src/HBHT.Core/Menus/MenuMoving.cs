using System.Numerics;
using HBHT.Plugins.Records;

namespace HBHT.Core.Menus;

/// <summary>What a moving value is: one of the model's, or of a row of one of its lists, or a track of the menu's or of a part's, by the elements that hold it.</summary>
internal readonly record struct MenuSource(string Name, bool IsTrack, string? List = null, int Row = -1);

/// <summary>What the moving values of a menu are now: its model's, and where its tracks are.</summary>
internal sealed class MenuMoving(IMenuModel model, MenuTracks tracks)
{
    public MenuTracks Tracks => tracks;

    public float Of(MenuSource source) => source.IsTrack ? tracks.Position(source.Name) : source.List is { } list ? model.Moving(list, source.Row, source.Name) : model.Moving(source.Name);

    public float At(MenuValue<float> value, MenuSource by) => MenuBinding.At(Now(value, by), Of(by));

    public Vector4 At(MenuValue<Rgba> value, MenuSource by) => MenuBinding.At(Now(value, by), Of(by));

    /// <summary>A property with the stops that it has while its track is going where it is.</summary>
    private MenuValue<T> Now<T>(MenuValue<T> value, MenuSource by) where T : struct =>
        by.IsTrack && value.Toward is { } toward && tracks.Toward(by.Name) is { } to && toward.TryGetValue(to, out var stops) ? value with { Stops = stops } : value;
}

/// <summary>A number of an element's that's the same until the next layout, or goes by a moving value.</summary>
internal readonly record struct MenuNumber(float Given, MenuValue<float>? Value = null, MenuSource By = default)
{
    public bool IsLive => Value is not null;

    public float Now(MenuMoving moving) => Value is { } value ? moving.At(value, By) : Given;
}
