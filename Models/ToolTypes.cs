using System.Windows;
using System.Windows.Media;

namespace CanetaMagica.Models;

public enum OverlayMode
{
    MousePassThrough,
    Draw,
    EditMove
}

public enum ActiveTool
{
    CursorNormal,
    CursorHighlight,
    SelectMove,
    Pen,
    Highlighter,
    Text,
    ShapeLine,
    ShapeEllipse,
    ShapeRectangle,
    ShapeArrow,
    Eraser
}

public enum BoardMode
{
    None,
    Whiteboard,
    SoftBeige,
    SoftGray,
    Blackboard
}

public enum ToolbarDirection
{
    Down,
    Up,
    Left,
    Right
}

public enum FadeInkSpeed
{
    Off = 0,
    Fast = 1,       // ~1.5s
    MediumFast = 2, // ~3.0s
    MediumSlow = 3, // ~5.5s
    Slow = 4        // ~9.0s
}

public static class StrokeSizes
{
    // 5 tamanhos: do bem fino ao bem grosso
    public static readonly double[] Values = [2.5, 5.0, 9.0, 15.0, 24.0];

    public static readonly double[] PreviewDiameters = [5, 8, 12, 16, 21];

    public static double GetThickness(int index)
    {
        if (index < 0) return Values[0];
        if (index >= Values.Length) return Values[^1];
        return Values[index];
    }
}

public static class QuickColors
{
    // Grade 2x2 padrão: preto, branco, azul claro, amarelo
    public static readonly Color White = Color.FromRgb(0xFF, 0xFF, 0xFF);
    public static Color[] Defaults => [Black, White, LightBlue, Yellow];
    public static readonly Color LightBlue = Color.FromRgb(0x38, 0xB6, 0xFF);
    public static readonly Color Yellow = Color.FromRgb(0xFF, 0xDE, 0x3B);
    public static readonly Color HotPink = Color.FromRgb(0xFF, 0x2E, 0x88);
    public static readonly Color Black = Color.FromRgb(0x18, 0x18, 0x1B);
}
