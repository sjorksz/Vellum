using System.Globalization;
using System.Windows;
using System.Windows.Media;
using CanetaMagica.Models;

namespace CanetaMagica.Controls;

public enum ResizeHandle
{
    None,
    StartPoint,
    EndPoint,
    Right,
    Bottom,
    BottomRight
}

public interface IUndoAction
{
    void Undo(DrawingSurface surface);
    void Redo(DrawingSurface surface);
}

internal sealed class AddElementAction(DrawingElement element) : IUndoAction
{
    public void Undo(DrawingSurface surface) => surface.RemoveElementInternal(element);
    public void Redo(DrawingSurface surface) => surface.AddElementInternal(element);
}

internal sealed class RemoveElementsAction(List<DrawingElement> removed) : IUndoAction
{
    public void Undo(DrawingSurface surface)
    {
        foreach (var el in removed)
            surface.AddElementInternal(el);
    }

    public void Redo(DrawingSurface surface)
    {
        foreach (var el in removed)
            surface.RemoveElementInternal(el);
    }
}

internal sealed class MoveElementAction(DrawingElement element, Vector delta) : IUndoAction
{
    public void Undo(DrawingSurface surface) => element.MoveBy(-delta);
    public void Redo(DrawingSurface surface) => element.MoveBy(delta);
}

internal sealed class EditTextAction(TextElement element, string oldText, string newText) : IUndoAction
{
    public void Undo(DrawingSurface surface) => element.Text = oldText;
    public void Redo(DrawingSurface surface) => element.Text = newText;
}

internal sealed class ResizeShapeAction(ShapeElement shape, Point oldStart, Point oldEnd, Point newStart, Point newEnd) : IUndoAction
{
    public void Undo(DrawingSurface surface) { shape.Start = oldStart; shape.End = oldEnd; }
    public void Redo(DrawingSurface surface) { shape.Start = newStart; shape.End = newEnd; }
}

internal sealed class ResizeTextAction(TextElement text, double oldFontSize, double? oldBoxWidth, double newFontSize, double? newBoxWidth) : IUndoAction
{
    public void Undo(DrawingSurface surface) { text.FontSize = oldFontSize; text.BoxWidth = oldBoxWidth; }
    public void Redo(DrawingSurface surface) { text.FontSize = newFontSize; text.BoxWidth = newBoxWidth; }
}

internal sealed class ResizeFreehandAction(FreehandElement freehand, List<Point> oldPoints, List<Point> newPoints) : IUndoAction
{
    public void Undo(DrawingSurface surface) { freehand.Points.Clear(); freehand.Points.AddRange(oldPoints); }
    public void Redo(DrawingSurface surface) { freehand.Points.Clear(); freehand.Points.AddRange(newPoints); }
}

internal sealed class ResizeImageAction(ImageElement img, double oldWidth, double oldHeight, double newWidth, double newHeight) : IUndoAction
{
    public void Undo(DrawingSurface surface) { img.Width = oldWidth; img.Height = oldHeight; }
    public void Redo(DrawingSurface surface) { img.Width = newWidth; img.Height = newHeight; }
}

public sealed class DrawingSurface : FrameworkElement
{
    private readonly List<DrawingElement> _elements = [];
    private readonly Stack<IUndoAction> _undoStack = new();
    private readonly Stack<IUndoAction> _redoStack = new();

    private DrawingElement? _previewElement;
    private DrawingElement? _selectedElement;
    private DrawingElement? _hiddenEditingElement;
    private List<DrawingElement>? _activeEraseBatch;
    private bool _drawingsVisible = true;
    private BoardMode _boardMode = BoardMode.None;
    private bool _highlightCursor;
    private Point? _cursorPosition;
    private bool _isCapturingMouse;

    public event Action? HistoryChanged;

    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;
    public bool HasElements => _elements.Count > 0;

    public DrawingElement? SelectedElement
    {
        get => _selectedElement;
        set
        {
            if (_selectedElement == value) return;
            _selectedElement = value;
            InvalidateVisual();
        }
    }

    public DrawingElement? HiddenEditingElement
    {
        get => _hiddenEditingElement;
        set
        {
            if (_hiddenEditingElement == value) return;
            _hiddenEditingElement = value;
            InvalidateVisual();
        }
    }

    public bool DrawingsVisible
    {
        get => _drawingsVisible;
        set
        {
            if (_drawingsVisible == value) return;
            _drawingsVisible = value;
            InvalidateVisual();
        }
    }

    public BoardMode BoardMode
    {
        get => _boardMode;
        set
        {
            if (_boardMode == value) return;
            _boardMode = value;
            InvalidateVisual();
        }
    }

    public bool HighlightCursor
    {
        get => _highlightCursor;
        set
        {
            if (_highlightCursor == value) return;
            _highlightCursor = value;
            InvalidateVisual();
        }
    }

    public bool IsCapturingMouse
    {
        get => _isCapturingMouse;
        set
        {
            if (_isCapturingMouse == value) return;
            _isCapturingMouse = value;
            InvalidateVisual();
        }
    }

    public void UpdateCursorPosition(Point? position)
    {
        _cursorPosition = position;
        if (_highlightCursor)
            InvalidateVisual();
    }

    public void SetPreviewElement(DrawingElement? element)
    {
        _previewElement = element;
        InvalidateVisual();
    }

    public void CommitElement(DrawingElement element)
    {
        element.CreatedAt = DateTime.UtcNow;
        _previewElement = null;
        _elements.Add(element);
        // Tinta que some sozinha não entra no histórico: o Desfazer/Refazer traria de volta algo já expirado
        if (element.FadeSpeed == FadeInkSpeed.Off)
        {
            _undoStack.Push(new AddElementAction(element));
            _redoStack.Clear();
        }
        InvalidateVisual();
        HistoryChanged?.Invoke();
    }

    public void RecordUndoAction(IUndoAction action)
    {
        _undoStack.Push(action);
        _redoStack.Clear();
        InvalidateVisual();
        HistoryChanged?.Invoke();
    }

    public DrawingElement? HitTestTopmost(Point point)
    {
        // Procura de cima para baixo nas camadas: Texto -> Formas -> Traços livres
        for (int i = _elements.Count - 1; i >= 0; i--)
            if (_elements[i] is TextElement t && t.HitTest(point, 6))
                return t;

        for (int i = _elements.Count - 1; i >= 0; i--)
            if (_elements[i] is ShapeElement s && s.HitTest(point, 8))
                return s;

        for (int i = _elements.Count - 1; i >= 0; i--)
            if (_elements[i] is FreehandElement f && f.HitTest(point, 8))
                return f;

        for (int i = _elements.Count - 1; i >= 0; i--)
            if (_elements[i] is ImageElement img && img.HitTest(point, 4))
                return img;

        return null;
    }

    public ResizeHandle HitTestResizeHandle(Point point)
    {
        if (_selectedElement is null) return ResizeHandle.None;

        if (_selectedElement is ShapeElement shape && (shape.Kind == ShapeKind.Line || shape.Kind == ShapeKind.Arrow))
        {
            if ((point - shape.Start).Length <= 11) return ResizeHandle.StartPoint;
            if ((point - shape.End).Length <= 11) return ResizeHandle.EndPoint;
            return ResizeHandle.None;
        }

        var bounds = _selectedElement.GetBounds();
        if (bounds.IsEmpty) return ResizeHandle.None;

        var br = new Point(bounds.Right, bounds.Bottom);
        if ((point - br).Length <= 11) return ResizeHandle.BottomRight;

        var rightMid = new Point(bounds.Right, bounds.Top + bounds.Height / 2.0);
        if ((point - rightMid).Length <= 11) return ResizeHandle.Right;

        var bottomMid = new Point(bounds.Left + bounds.Width / 2.0, bounds.Bottom);
        if ((point - bottomMid).Length <= 11) return ResizeHandle.Bottom;

        return ResizeHandle.None;
    }

    public bool DeleteSelected()
    {
        if (_selectedElement is null || !_elements.Contains(_selectedElement)) return false;
        var el = _selectedElement;
        _selectedElement = null;
        _elements.Remove(el);
        if (el.FadeSpeed == FadeInkSpeed.Off)
        {
            _undoStack.Push(new RemoveElementsAction([el]));
            _redoStack.Clear();
        }
        InvalidateVisual();
        HistoryChanged?.Invoke();
        return true;
    }

    public void BeginEraseBatch()
    {
        _activeEraseBatch = [];
    }

    public bool EraseAtInBatch(Point point, double eraserRadius)
    {
        // A borracha apaga traços, formas e textos, preservando prints/GIFs de fundo
        var hits = _elements.Where(e => e is not ImageElement && e.HitTest(point, eraserRadius)).ToList();
        if (hits.Count == 0) return false;

        foreach (var hit in hits)
        {
            if (_selectedElement == hit) _selectedElement = null;
            _elements.Remove(hit);
            if (hit.FadeSpeed == FadeInkSpeed.Off)
                _activeEraseBatch?.Add(hit);
        }

        InvalidateVisual();
        return true;
    }

    public void CommitEraseBatch()
    {
        if (_activeEraseBatch is { Count: > 0 } batch)
        {
            _undoStack.Push(new RemoveElementsAction(batch));
            _redoStack.Clear();
            HistoryChanged?.Invoke();
        }
        _activeEraseBatch = null;
    }

    public bool EraseAt(Point point, double eraserRadius)
    {
        var hits = _elements.Where(e => e is not ImageElement && e.HitTest(point, eraserRadius)).ToList();
        if (hits.Count == 0) return false;

        foreach (var hit in hits)
        {
            if (_selectedElement == hit) _selectedElement = null;
            _elements.Remove(hit);
        }

        _undoStack.Push(new RemoveElementsAction(hits));
        _redoStack.Clear();
        InvalidateVisual();
        HistoryChanged?.Invoke();
        return true;
    }

    public void ClearAll()
    {
        if (_elements.Count == 0) return;
        _selectedElement = null;
        // Tinta que some fica de fora: se voltasse no Ctrl+Z, viria já vencida e nunca mais sumiria
        var snapshot = _elements.Where(e => e.FadeSpeed == FadeInkSpeed.Off).ToList();
        _elements.Clear();
        if (snapshot.Count > 0)
        {
            _undoStack.Push(new RemoveElementsAction(snapshot));
            _redoStack.Clear();
        }
        InvalidateVisual();
        HistoryChanged?.Invoke();
    }

    public void Undo()
    {
        if (_undoStack.Count == 0) return;
        var action = _undoStack.Pop();
        action.Undo(this);
        _redoStack.Push(action);
        if (_selectedElement is not null && !_elements.Contains(_selectedElement))
            _selectedElement = null;
        InvalidateVisual();
        HistoryChanged?.Invoke();
    }

    public void Redo()
    {
        if (_redoStack.Count == 0) return;
        var action = _redoStack.Pop();
        action.Redo(this);
        _undoStack.Push(action);
        if (_selectedElement is not null && !_elements.Contains(_selectedElement))
            _selectedElement = null;
        InvalidateVisual();
        HistoryChanged?.Invoke();
    }

    public bool TickFade(DateTime utcNow)
    {
        bool anyFading = false;
        bool changed = false;

        for (int i = _elements.Count - 1; i >= 0; i--)
        {
            var el = _elements[i];
            if (el.FadeSpeed == FadeInkSpeed.Off) continue;

            double totalSeconds = el.FadeSpeed switch
            {
                FadeInkSpeed.Fast => 1.5,
                FadeInkSpeed.MediumFast => 3.0,
                FadeInkSpeed.MediumSlow => 5.5,
                FadeInkSpeed.Slow => 9.0,
                _ => 0
            };
            if (totalSeconds <= 0) continue;

            anyFading = true;
            double elapsed = (utcNow - el.CreatedAt).TotalSeconds;
            double holdSeconds = totalSeconds * 0.35;

            if (elapsed >= totalSeconds)
            {
                if (_selectedElement == el) _selectedElement = null;
                _elements.RemoveAt(i);
                changed = true;
            }
            else if (elapsed > holdSeconds)
            {
                double fadeProgress = (elapsed - holdSeconds) / (totalSeconds - holdSeconds);
                double newOpacity = Math.Clamp(1.0 - fadeProgress, 0.0, 1.0);
                if (Math.Abs(el.Opacity - newOpacity) > 0.01)
                {
                    el.Opacity = newOpacity;
                    changed = true;
                }
            }
        }

        if (changed)
        {
            InvalidateVisual();
            HistoryChanged?.Invoke();
        }

        return anyFading;
    }

    public bool TickAnimations(DateTime utcNow)
    {
        bool anyAnimated = false;
        bool changed = false;

        foreach (var img in _elements.OfType<ImageElement>())
        {
            if (!img.IsAnimated || img.AnimatedFrames is null || img.FrameDelaysMs is null) continue;
            anyAnimated = true;

            int delay = img.FrameDelaysMs[img.CurrentFrameIndex % img.FrameDelaysMs.Count];
            if ((utcNow - img.LastFrameSwitchUtc).TotalMilliseconds >= delay)
            {
                img.CurrentFrameIndex = (img.CurrentFrameIndex + 1) % img.AnimatedFrames.Count;
                img.LastFrameSwitchUtc = utcNow;
                changed = true;
            }
        }

        if (changed)
            InvalidateVisual();

        return anyAnimated;
    }

    internal void AddElementInternal(DrawingElement element)
    {
        if (!_elements.Contains(element))
            _elements.Add(element);
    }

    internal void RemoveElementInternal(DrawingElement element)
    {
        _elements.Remove(element);
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);

        var fullRect = new Rect(0, 0, ActualWidth, ActualHeight);

        if (_boardMode == BoardMode.Whiteboard)
        {
            dc.DrawRectangle(Brushes.White, null, fullRect);
        }
        else if (_boardMode == BoardMode.SoftBeige)
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xF5, 0xEF, 0xE6)), null, fullRect);
        }
        else if (_boardMode == BoardMode.SoftGray)
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x2B, 0x2D, 0x31)), null, fullRect);
        }
        else if (_boardMode == BoardMode.Blackboard)
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x14, 0x15, 0x18)), null, fullRect);
        }
        else if (_isCapturingMouse)
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), null, fullRect);
        }

        if (_drawingsVisible)
        {
            // Camada 0: Imagens / Prints colados (ficam atrás dos desenhos para poder rabiscar por cima)
            foreach (var el in _elements.OfType<ImageElement>().Where(im => im != _hiddenEditingElement))
                RenderImage(dc, el);

            // Camada 1: Traços livres
            foreach (var el in _elements.OfType<FreehandElement>().Where(f => f.IsHighlighter && f != _hiddenEditingElement))
                RenderFreehand(dc, el);
            foreach (var el in _elements.OfType<FreehandElement>().Where(f => !f.IsHighlighter && f != _hiddenEditingElement))
                RenderFreehand(dc, el);

            // Camada 2: Formas
            foreach (var el in _elements.OfType<ShapeElement>().Where(s => s != _hiddenEditingElement))
                RenderShape(dc, el);

            // Camada 3: Textos
            foreach (var el in _elements.OfType<TextElement>().Where(t => t != _hiddenEditingElement))
                RenderText(dc, el);

            // Pré-visualização
            if (_previewElement is FreehandElement pf) RenderFreehand(dc, pf);
            else if (_previewElement is ShapeElement ps) RenderShape(dc, ps);
            else if (_previewElement is TextElement pt) RenderText(dc, pt);

            // Caixa de seleção e alças de redimensionamento
            if (_selectedElement is not null && _selectedElement != _hiddenEditingElement && _elements.Contains(_selectedElement))
                RenderSelectionOverlay(dc, _selectedElement);
        }

        if (_highlightCursor && _cursorPosition is Point cp)
        {
            var haloBrush = new SolidColorBrush(Color.FromArgb(90, 0xFF, 0xDE, 0x3B));
            var ringPen = new Pen(new SolidColorBrush(Color.FromArgb(190, 0xF5, 0x9E, 0x0B)), 2.0);
            dc.DrawEllipse(haloBrush, ringPen, cp, 22, 22);
        }
    }

    private static void RenderSelectionOverlay(DrawingContext dc, DrawingElement el)
    {
        var accentBrush = new SolidColorBrush(Color.FromRgb(0x18, 0x18, 0x1B));
        var handlePen = new Pen(accentBrush, 1.8);

        if (el is ShapeElement shape && (shape.Kind == ShapeKind.Line || shape.Kind == ShapeKind.Arrow))
        {
            var dashPen = new Pen(accentBrush, 1.3) { DashStyle = DashStyles.Dash };
            dc.DrawLine(dashPen, shape.Start, shape.End);
            dc.DrawEllipse(Brushes.White, handlePen, shape.Start, 5.5, 5.5);
            dc.DrawEllipse(Brushes.White, handlePen, shape.End, 5.5, 5.5);
            return;
        }

        var bounds = el.GetBounds();
        if (bounds.IsEmpty) return;

        var boxPen = new Pen(accentBrush, 1.5) { DashStyle = DashStyles.Dash };
        dc.DrawRectangle(null, boxPen, bounds);

        // Alça da direita (puxar só largura)
        var rightMid = new Point(bounds.Right, bounds.Top + bounds.Height / 2.0);
        dc.DrawRectangle(Brushes.White, handlePen, new Rect(rightMid.X - 4.5, rightMid.Y - 4.5, 9, 9));

        // Alça de baixo (puxar só altura / tamanho da fonte)
        var bottomMid = new Point(bounds.Left + bounds.Width / 2.0, bounds.Bottom);
        dc.DrawRectangle(Brushes.White, handlePen, new Rect(bottomMid.X - 4.5, bottomMid.Y - 4.5, 9, 9));

        // Alça do canto inferior direito (puxar na diagonal)
        dc.DrawRectangle(Brushes.White, handlePen, new Rect(bounds.Right - 5, bounds.Bottom - 5, 10, 10));
    }

    private static void RenderImage(DrawingContext dc, ImageElement el)
    {
        var rect = el.GetBounds();
        if (el.Opacity < 0.99)
            dc.PushOpacity(el.Opacity);

        dc.DrawImage(el.CurrentImage, rect);
        if (!el.IsAnimated)
        {
            var borderPen = new Pen(new SolidColorBrush(Color.FromArgb(110, 100, 116, 139)), 1.0);
            dc.DrawRectangle(null, borderPen, rect);
        }

        if (el.Opacity < 0.99)
            dc.Pop();
    }

    private static void RenderFreehand(DrawingContext dc, FreehandElement el)
    {
        if (el.Points.Count == 0) return;

        byte alpha = el.IsHighlighter
            ? (byte)Math.Clamp((int)(105 * el.Opacity), 0, 255)
            : (byte)Math.Clamp((int)(255 * el.Opacity), 0, 255);

        var brush = new SolidColorBrush(Color.FromArgb(alpha, el.Color.R, el.Color.G, el.Color.B));
        brush.Freeze();

        double width = el.IsHighlighter ? Math.Max(el.Thickness * 2.4, 14) : el.Thickness;

        if (el.Points.Count == 1)
        {
            dc.DrawEllipse(brush, null, el.Points[0], width / 2.0, width / 2.0);
            return;
        }

        var pen = new Pen(brush, width)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        pen.Freeze();

        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(el.Points[0], false, false);
            if (el.Points.Count == 2)
            {
                ctx.LineTo(el.Points[1], true, true);
            }
            else
            {
                for (int i = 1; i < el.Points.Count - 1; i++)
                {
                    var mid = new Point(
                        (el.Points[i].X + el.Points[i + 1].X) / 2.0,
                        (el.Points[i].Y + el.Points[i + 1].Y) / 2.0);
                    ctx.QuadraticBezierTo(el.Points[i], mid, true, true);
                }
                ctx.LineTo(el.Points[^1], true, true);
            }
        }
        geo.Freeze();
        dc.DrawGeometry(null, pen, geo);
    }

    private static void RenderShape(DrawingContext dc, ShapeElement el)
    {
        byte alpha = (byte)Math.Clamp((int)(255 * el.Opacity), 0, 255);
        var brush = new SolidColorBrush(Color.FromArgb(alpha, el.Color.R, el.Color.G, el.Color.B));
        brush.Freeze();

        var pen = new Pen(brush, el.Thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        pen.Freeze();

        switch (el.Kind)
        {
            case ShapeKind.Line:
                dc.DrawLine(pen, el.Start, el.End);
                break;

            case ShapeKind.Rectangle:
                dc.DrawRectangle(null, pen, new Rect(el.Start, el.End));
                break;

            case ShapeKind.Ellipse:
                {
                    var rect = new Rect(el.Start, el.End);
                    var center = new Point(rect.Left + rect.Width / 2.0, rect.Top + rect.Height / 2.0);
                    dc.DrawEllipse(null, pen, center, rect.Width / 2.0, rect.Height / 2.0);
                    break;
                }

            case ShapeKind.Arrow:
                {
                    dc.DrawLine(pen, el.Start, el.End);
                    Vector dir = el.End - el.Start;
                    if (dir.Length < 4) break;
                    dir.Normalize();

                    double headLen = Math.Max(14, el.Thickness * 3.2);
                    double headWidth = Math.Max(9, el.Thickness * 2.0);
                    Vector perp = new(-dir.Y, dir.X);

                    Point p1 = el.End - dir * headLen + perp * headWidth;
                    Point p2 = el.End - dir * headLen - perp * headWidth;

                    var arrowGeo = new StreamGeometry();
                    using (var ctx = arrowGeo.Open())
                    {
                        ctx.BeginFigure(el.End, true, true);
                        ctx.LineTo(p1, true, true);
                        ctx.LineTo(p2, true, true);
                    }
                    arrowGeo.Freeze();
                    dc.DrawGeometry(brush, null, arrowGeo);
                    break;
                }
        }
    }

    private void RenderText(DrawingContext dc, TextElement el)
    {
        if (string.IsNullOrEmpty(el.Text)) return;

        byte alpha = (byte)Math.Clamp((int)(255 * el.Opacity), 0, 255);
        var brush = new SolidColorBrush(Color.FromArgb(alpha, el.Color.R, el.Color.G, el.Color.B));
        brush.Freeze();

        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var ft = new FormattedText(
            el.Text,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
            el.FontSize,
            brush,
            dpi);

        if (el.BoxWidth is double bw && bw > 20)
            ft.MaxTextWidth = bw;

        double measuredW = el.BoxWidth is double forcedW ? Math.Max(forcedW, 40) : Math.Max(ft.Width, 24);
        el.MeasuredSize = new Size(measuredW, Math.Max(ft.Height, 26));
        dc.DrawText(ft, el.Position);
    }
}
