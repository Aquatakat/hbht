namespace HBHT.Core.Ui;

/// <summary>Text a box shows: where it starts, and the bounds it wraps at and is drawn inside.</summary>
public sealed record TextBlock(string Text, int X, int Y, ScreenRect Bounds);
