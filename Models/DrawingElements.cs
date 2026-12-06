using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CanetaMagica.Models;

public enum DrawingLayerKind
{
    Image,
    Freehand,
    Shape,
    Text
}

public abstract class DrawingElement
{
    public Guid Id { get; } = Guid.NewGuid();
    public abstract DrawingLayerKind Layer { get; }
    public Color Color { get; set; }
    public double Thickness { get; set; }
    public double Opacity { get; set; } = 1.0;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public FadeInkSpeed FadeSpeed { get; set; } = FadeInkSpeed.Off;

    public abstract Rect GetBounds();
    public abstract bool HitTest(Point point, double tolerance);
    public abstract void MoveBy(Vector delta);
    public abstract DrawingElement Clone();
}

public sealed class FreehandElement : DrawingElement
{
    public override DrawingLayerKind Layer => DrawingLayerKind.Freehand;
    public bool IsHighlighter { get; set; }
    public List<Point> Points { get; } = [];

    public override Rect GetBounds()
    {
        if (Points.Count == 0) return Rect.Empty;
        double minX = Points[0].X, maxX = Points[0].X;
        double minY = Points[0].Y, maxY = Points[0].Y;
        foreach (var p in Points)
        {
            if (p.X < minX) minX = p.X;
            if (p.X > maxX) maxX = p.X;
            if (p.Y < minY) minY = p.Y;
            if (p.Y > maxY) maxY = p.Y;
        }
        double pad = Math.Max(Thickness, 4);
        return new Rect(minX - pad, minY - pad, (maxX - minX) + pad * 2, (maxY - minY) + pad * 2);
    }

    public override bool HitTest(Point point, double tolerance)
    {
        if (Points.Count == 0) return false;
        double threshold = Math.Max(Thickness * 0.6, 6) + tolerance;
        if (Points.Count == 1)
            return (Points[0] - point).Length <= threshold;

        for (int i = 1; i < Points.Count; i++)
        {
            if (DistanceToSegment(point, Points[i - 1], Points[i]) <= threshold)
                return true;
        }
        return false;
    }

    public override void MoveBy(Vector delta)
    {
        for (int i = 0; i < Points.Count; i++)
            Points[i] = Points[i] + delta;
    }

    public override DrawingElement Clone()
    {
        var copy = new FreehandElement
        {
            Color = Color,
            Thickness = Thickness,
            Opacity = Opacity,
            FadeSpeed = FadeSpeed,
            IsHighlighter = IsHighlighter
        };
        copy.Points.AddRange(Points);
        return copy;
    }

    internal static double DistanceToSegment(Point p, Point a, Point b)
    {
        Vector ab = b - a;
        double lenSq = ab.LengthSquared;
        if (lenSq < 0.0001) return (p - a).Length;
        double t = Math.Clamp(((p.X - a.X) * ab.X + (p.Y - a.Y) * ab.Y) / lenSq, 0.0, 1.0);
        Point proj = new(a.X + t * ab.X, a.Y + t * ab.Y);
        return (p - proj).Length;
    }
}

public enum ShapeKind
{
    Line,
    Ellipse,
    Rectangle,
    Arrow
}

public sealed class ShapeElement : DrawingElement
{
    public override DrawingLayerKind Layer => DrawingLayerKind.Shape;
    public ShapeKind Kind { get; set; }
    public Point Start { get; set; }
    public Point End { get; set; }

    public override Rect GetBounds()
    {
        double minX = Math.Min(Start.X, End.X);
        double minY = Math.Min(Start.Y, End.Y);
        double width = Math.Abs(End.X - Start.X);
        double height = Math.Abs(End.Y - Start.Y);
        double pad = Math.Max(Thickness, 6);
        return new Rect(minX - pad, minY - pad, width + pad * 2, height + pad * 2);
    }

    public override bool HitTest(Point point, double tolerance)
    {
        double threshold = Math.Max(Thickness * 0.6, 6) + tolerance;
        switch (Kind)
        {
            case ShapeKind.Line:
            case ShapeKind.Arrow:
                return FreehandElement.DistanceToSegment(point, Start, End) <= threshold;

            case ShapeKind.Rectangle:
                {
                    var rect = new Rect(Start, End);
                    bool nearLeft = Math.Abs(point.X - rect.Left) <= threshold && point.Y >= rect.Top - threshold && point.Y <= rect.Bottom + threshold;
                    bool nearRight = Math.Abs(point.X - rect.Right) <= threshold && point.Y >= rect.Top - threshold && point.Y <= rect.Bottom + threshold;
                    bool nearTop = Math.Abs(point.Y - rect.Top) <= threshold && point.X >= rect.Left - threshold && point.X <= rect.Right + threshold;
                    bool nearBottom = Math.Abs(point.Y - rect.Bottom) <= threshold && point.X >= rect.Left - threshold && point.X <= rect.Right + threshold;
                    return nearLeft || nearRight || nearTop || nearBottom;
                }

            case ShapeKind.Ellipse:
                {
                    var rect = new Rect(Start, End);
                    double rx = rect.Width / 2.0;
                    double ry = rect.Height / 2.0;
                    if (rx < 1 || ry < 1) return (point - Start).Length <= threshold;
                    double cx = rect.Left + rx;
                    double cy = rect.Top + ry;
                    double nx = (point.X - cx) / rx;
                    double ny = (point.Y - cy) / ry;
                    double dist = Math.Sqrt(nx * nx + ny * ny);
                    double avgR = (rx + ry) / 2.0;
                    double band = threshold / Math.Max(avgR, 1.0);
                    return Math.Abs(dist - 1.0) <= band;
                }

            default:
                return false;
        }
    }

    public override void MoveBy(Vector delta)
    {
        Start += delta;
        End += delta;
    }

    public override DrawingElement Clone() => new ShapeElement
    {
        Color = Color,
        Thickness = Thickness,
        Opacity = Opacity,
        FadeSpeed = FadeSpeed,
        Kind = Kind,
        Start = Start,
        End = End
    };
}

public sealed class TextElement : DrawingElement
{
    public override DrawingLayerKind Layer => DrawingLayerKind.Text;
    public Point Position { get; set; }
    public string Text { get; set; } = string.Empty;
    public double FontSize { get; set; } = 24;
    public double? BoxWidth { get; set; }
    public Size MeasuredSize { get; set; } = new(120, 32);

    public override Rect GetBounds()
    {
        double w = BoxWidth is double bw ? Math.Max(bw, 40) : MeasuredSize.Width;
        return new Rect(Position, new Size(w, MeasuredSize.Height));
    }

    public override bool HitTest(Point point, double tolerance)
    {
        var rect = GetBounds();
        rect.Inflate(tolerance + 4, tolerance + 4);
        return rect.Contains(point);
    }

    public override void MoveBy(Vector delta)
    {
        Position += delta;
    }

    public override DrawingElement Clone() => new TextElement
    {
        Color = Color,
        Thickness = Thickness,
        Opacity = Opacity,
        FadeSpeed = FadeSpeed,
        Position = Position,
        Text = Text,
        FontSize = FontSize,
        BoxWidth = BoxWidth,
        MeasuredSize = MeasuredSize
    };
}

public sealed class ImageElement : DrawingElement
{
    public override DrawingLayerKind Layer => DrawingLayerKind.Image;
    public required BitmapSource Image { get; set; }
    public List<BitmapSource>? AnimatedFrames { get; set; }
    public List<int>? FrameDelaysMs { get; set; }
    public int CurrentFrameIndex { get; set; }
    public DateTime LastFrameSwitchUtc { get; set; } = DateTime.UtcNow;

    public bool IsAnimated => AnimatedFrames is { Count: > 1 };

    public BitmapSource CurrentImage =>
        IsAnimated && AnimatedFrames is not null
            ? AnimatedFrames[CurrentFrameIndex % AnimatedFrames.Count]
            : Image;

    public Point Position { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public bool IsPinned { get; set; }

    public override Rect GetBounds() => new(Position, new Size(Math.Max(Width, 20), Math.Max(Height, 20)));

    public override bool HitTest(Point point, double tolerance)
    {
        var rect = GetBounds();
        rect.Inflate(tolerance, tolerance);
        return rect.Contains(point);
    }

    public override void MoveBy(Vector delta)
    {
        Position += delta;
    }

    public override DrawingElement Clone() => new ImageElement
    {
        Image = Image,
        AnimatedFrames = AnimatedFrames,
        FrameDelaysMs = FrameDelaysMs,
        CurrentFrameIndex = CurrentFrameIndex,
        Opacity = Opacity,
        Position = Position,
        Width = Width,
        Height = Height,
        IsPinned = false
    };
}
