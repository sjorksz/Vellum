using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using CanetaMagica.Controls;
using CanetaMagica.Helpers;
using CanetaMagica.Models;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace CanetaMagica.Windows;

public partial class OverlayWindow : Window
{
    private ActiveTool _currentTool = ActiveTool.CursorNormal;
    private Color _currentColor = QuickColors.LightBlue;
    private int _strokeSizeIndex = 1;
    private FadeInkSpeed _fadeSpeed = FadeInkSpeed.Off;

    private bool _isDrawing;
    private FreehandElement? _activeFreehand;
    private ShapeElement? _activeShape;
    private Point _drawOrigin;
    private Point _lastMousePos;

    // Estado de seleção, movimentação e redimensionamento
    private bool _isMovingElement;
    private bool _isResizingElement;
    private bool _isMarqueeSelecting;
    private bool _marqueeAdditive;
    private List<DrawingElement> _marqueeBaseSelection = [];
    private Point _marqueeOrigin;
    private ResizeHandle _activeHandle = ResizeHandle.None;
    private Point _dragLastPos;
    private Vector _totalMoveDelta;

    // Cópia interna (Ctrl+C / Ctrl+V de desenhos)
    private List<DrawingElement>? _copiedElements;
    private uint _clipboardSeqAtCopy;
    private int _pasteOffsetStep;

    // Snapshot para editar cor de itens selecionados ao arrastar no seletor
    private List<(DrawingElement El, Color OldColor)>? _colorEditSnapshot;

    // Snapshots para Desfazer/Refazer de redimensionamento
    private Point _resizeOldStart;
    private Point _resizeOldEnd;
    private double _resizeOldFontSize;
    private double? _resizeOldBoxWidth;
    private double _resizeOldImgWidth;
    private double _resizeOldImgHeight;
    private List<Point>? _resizeOldPoints;
    private Rect _resizeOldBounds;

    // Editor de texto direto na tela
    private TextBox? _activeTextBox;
    private TextElement? _editingTextElement;
    private Point _pendingTextPos;

    // Barra flutuante para imagem de referência (fixar + transparência)
    private Border? _imageControlBar;
    private Button? _pinImageButton;
    private Slider? _imageOpacitySlider;
    private TextBlock? _imageOpacityText;
    private ImageElement? _controlBarImage;
    private bool _updatingImageBar;

    private readonly DispatcherTimer _cursorTimer;
    private readonly DispatcherTimer _fadeTimer;
    private readonly DispatcherTimer _gifTimer;

    public DrawingSurface DrawingSurface => Surface;
    public event Action? EscapePressed;

    /// <summary>Janela cujo monitor a tela de desenho acompanha (a barra). Nulo = todos os monitores.</summary>
    public Window? Anchor { get; set; }
    public bool AllMonitors { get; set; }
    /// <summary>Área coberta, em pixels físicos (usada também pelo print de tela inteira).</summary>
    public System.Drawing.Rectangle ScreenBounds { get; private set; }

    public OverlayWindow()
    {
        InitializeComponent();

        SourceInitialized += (_, _) =>
        {
            SyncBounds();
            if (PresentationSource.FromVisual(this) is HwndSource src)
                src.AddHook(OverlayWndProc);
            ApplyOverlayMode();
        };

        SystemEvents.DisplaySettingsChanged += (_, _) => Dispatcher.Invoke(() =>
        {
            ScreenBounds = default;
            SyncBounds();
        });

        MouseLeftButtonDown += OnOverlayMouseDown;
        MouseMove += OnOverlayMouseMove;
        MouseLeftButtonUp += OnOverlayMouseUp;
        PreviewKeyDown += OnOverlayKeyDown;
        PreviewKeyUp += OnOverlayKeyUp;

        _cursorTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _cursorTimer.Tick += OnCursorTimerTick;

        _fadeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        _fadeTimer.Tick += OnFadeTimerTick;

        _gifTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(25) };
        _gifTimer.Tick += OnGifTimerTick;

        Surface.SelectionChanged += UpdateImageControlBar;
    }

    private IntPtr OverlayWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // Não rouba o foco da janela/jogo de baixo ao desenhar (exceto quando o editor de texto está aberto)
        if (msg == NativeMethods.WM_MOUSEACTIVATE && _activeTextBox is null && _currentTool != ActiveTool.Text)
        {
            handled = true;
            return new IntPtr(NativeMethods.MA_NOACTIVATE);
        }
        return IntPtr.Zero;
    }

    /// <summary>Cobre só o monitor da barra ou todos os monitores, conforme <see cref="AllMonitors"/>.</summary>
    public void SyncBounds()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        var anchorHwnd = Anchor is null ? IntPtr.Zero : new WindowInteropHelper(Anchor).Handle;
        var r = AllMonitors || anchorHwnd == IntPtr.Zero
            ? Forms.SystemInformation.VirtualScreen
            : Forms.Screen.FromHandle(anchorHwnd).Bounds;
        if (r == ScreenBounds) return;
        ScreenBounds = r;

        // Duas vezes: a 1ª pode trocar o DPI da janela (o WPF redimensiona sozinho); a 2ª fixa o tamanho exato
        NativeMethods.SetWindowBounds(hwnd, r);
        NativeMethods.SetWindowBounds(hwnd, r);
    }

    /// <summary>Área de trabalho do monitor da barra, em coordenadas locais da tela de desenho.</summary>
    private Rect GetAnchorWorkAreaLocal()
    {
        var anchorHwnd = Anchor is null ? IntPtr.Zero : new WindowInteropHelper(Anchor).Handle;
        var wa = anchorHwnd == IntPtr.Zero ? Forms.Screen.PrimaryScreen!.WorkingArea : Forms.Screen.FromHandle(anchorHwnd).WorkingArea;
        return new Rect(PointFromScreen(new Point(wa.Left, wa.Top)), PointFromScreen(new Point(wa.Right, wa.Bottom)));
    }

    public void SetTool(ActiveTool tool)
    {
        CommitActiveTextEditor();
        if (tool != ActiveTool.SelectMove)
            Surface.ClearSelection();

        _currentTool = tool;
        ApplyOverlayMode();
    }

    public void BeginSelectedColorEdit()
    {
        if (_currentTool != ActiveTool.SelectMove) return;
        var targets = Surface.SelectedElements
            .Where(el => el is not ImageElement)
            .Select(el => (el, el.Color))
            .ToList();
        _colorEditSnapshot = targets.Count > 0 ? targets : null;
    }

    public void EndSelectedColorEdit()
    {
        if (_colorEditSnapshot is null) return;
        var changed = _colorEditSnapshot
            .Where(t => t.El.Color != t.OldColor && t.El.FadeSpeed == FadeInkSpeed.Off)
            .ToList();
        if (changed.Count > 0)
            Surface.RecordUndoAction(new ChangeColorAction(changed, changed[0].El.Color));
        _colorEditSnapshot = null;
    }

    public void SetColor(Color color, bool commitUndo = true)
    {
        _currentColor = color;
        if (_activeTextBox is not null)
            _activeTextBox.Foreground = new SolidColorBrush(color);

        if (_currentTool == ActiveTool.SelectMove && Surface.SelectedElements.Count > 0)
        {
            var targets = Surface.SelectedElements.Where(el => el is not ImageElement).ToList();
            if (targets.Count > 0)
            {
                List<(DrawingElement El, Color OldColor)>? undoList = commitUndo ? [] : null;
                bool anyChanged = false;
                foreach (var el in targets)
                {
                    if (el.Color == color) continue;
                    if (undoList is not null && el.FadeSpeed == FadeInkSpeed.Off)
                        undoList.Add((el, el.Color));
                    el.Color = color;
                    anyChanged = true;
                }
                if (anyChanged)
                {
                    if (undoList is { Count: > 0 })
                        Surface.RecordUndoAction(new ChangeColorAction(undoList, color));
                    else
                        Surface.InvalidateVisual();
                }
            }
        }
    }

    public void SetStrokeSizeIndex(int index)
    {
        _strokeSizeIndex = Math.Clamp(index, 0, StrokeSizes.Values.Length - 1);
        double newThickness = StrokeSizes.GetThickness(_strokeSizeIndex);
        double newFontSize = GetFontSizeForStroke(_strokeSizeIndex);

        if (_activeTextBox is not null)
            _activeTextBox.FontSize = newFontSize;

        if (_currentTool == ActiveTool.SelectMove && Surface.SelectedElements.Count > 0)
        {
            var targets = Surface.SelectedElements.Where(el => el is not ImageElement).ToList();
            if (targets.Count > 0)
            {
                var undoList = new List<(DrawingElement El, double OldThickness, double OldFontSize)>();
                bool anyChanged = false;
                foreach (var el in targets)
                {
                    if (el is TextElement t)
                    {
                        if (Math.Abs(t.FontSize - newFontSize) < 0.1) continue;
                        if (el.FadeSpeed == FadeInkSpeed.Off)
                            undoList.Add((el, el.Thickness, t.FontSize));
                        t.FontSize = newFontSize;
                        anyChanged = true;
                    }
                    else
                    {
                        if (Math.Abs(el.Thickness - newThickness) < 0.1) continue;
                        if (el.FadeSpeed == FadeInkSpeed.Off)
                            undoList.Add((el, el.Thickness, 0));
                        el.Thickness = newThickness;
                        anyChanged = true;
                    }
                }
                if (anyChanged)
                {
                    if (undoList.Count > 0)
                        Surface.RecordUndoAction(new ChangeSizeAction(undoList, newThickness, newFontSize));
                    else
                        Surface.InvalidateVisual();
                }
            }
        }
    }

    public bool CopySelectedElements()
    {
        if (_currentTool != ActiveTool.SelectMove || Surface.SelectedElements.Count == 0)
            return false;

        _copiedElements = Surface.SelectedElements.Select(el => el.Clone()).ToList();
        _clipboardSeqAtCopy = NativeMethods.GetClipboardSequenceNumber();
        _pasteOffsetStep = 0;
        return true;
    }

    public bool SmartPaste()
    {
        if (_copiedElements is { Count: > 0 }
            && NativeMethods.GetClipboardSequenceNumber() == _clipboardSeqAtCopy)
        {
            _pasteOffsetStep++;
            var offset = new Vector(18 * _pasteOffsetStep, 18 * _pasteOffsetStep);
            var clones = _copiedElements.Select(el =>
            {
                var c = el.Clone();
                c.MoveBy(offset);
                return c;
            }).ToList();

            Surface.DrawingsVisible = true;
            Surface.CommitElements(clones);
            Surface.SetSelection(clones);

            if (clones.OfType<ImageElement>().Any(img => img.IsAnimated) && !_gifTimer.IsEnabled)
                _gifTimer.Start();
            return true;
        }

        return PasteImageFromClipboard();
    }

    public void SetFadeSpeed(FadeInkSpeed speed) => _fadeSpeed = speed;
    public FadeInkSpeed FadeSpeed => _fadeSpeed;

    public void SetBoardMode(BoardMode mode)
    {
        Surface.BoardMode = mode;
        ApplyOverlayMode();
    }

    public void SetGridVisible(bool visible)
    {
        Surface.ShowGrid = visible;
    }

    public void SetDrawingsVisible(bool visible)
    {
        if (!visible) CommitActiveTextEditor();
        Surface.DrawingsVisible = visible;
        UpdateImageControlBar();
    }

    private static double GetFontSizeForStroke(int idx)
    {
        double[] sizes = [16, 22, 30, 42, 56];
        return sizes[Math.Clamp(idx, 0, sizes.Length - 1)];
    }

    private void ApplyOverlayMode()
    {
        bool isPassThrough =
            (_currentTool == ActiveTool.CursorNormal || _currentTool == ActiveTool.CursorHighlight)
            && Surface.BoardMode == BoardMode.None;

        Surface.IsCapturingMouse = !isPassThrough;
        Surface.HighlightCursor = _currentTool == ActiveTool.CursorHighlight;
        Surface.ShowPinnedBadges = _currentTool == ActiveTool.SelectMove;
        UpdateImageControlBar();

        if (Surface.HighlightCursor)
            _cursorTimer.Start();
        else
        {
            _cursorTimer.Stop();
            Surface.UpdateCursorPosition(null);
        }

        bool allowFocus = _currentTool == ActiveTool.Text || _activeTextBox is not null;
        NativeMethods.SetOverlayStyles(this, isPassThrough, noActivate: !allowFocus);

        Cursor = _currentTool switch
        {
            ActiveTool.Pen or ActiveTool.Highlighter => Cursors.Pen,
            ActiveTool.ShapeLine or ActiveTool.ShapeEllipse or ActiveTool.ShapeRectangle or ActiveTool.ShapeArrow => Cursors.Cross,
            ActiveTool.Text => Cursors.IBeam,
            ActiveTool.Eraser => Cursors.Hand,
            ActiveTool.SelectMove => Cursors.Arrow,
            _ => Cursors.Arrow
        };
    }

    private void OnCursorTimerTick(object? sender, EventArgs e)
    {
        if (!NativeMethods.GetCursorPos(out var pt)) return;
        var source = PresentationSource.FromVisual(this);
        if (source?.CompositionTarget is null) return;

        var transform = source.CompositionTarget.TransformFromDevice;
        var dipPoint = transform.Transform(new Point(pt.X, pt.Y));
        var localPoint = new Point(dipPoint.X - Left, dipPoint.Y - Top);
        Surface.UpdateCursorPosition(localPoint);
    }

    private void OnFadeTimerTick(object? sender, EventArgs e)
    {
        if (!Surface.TickFade(DateTime.UtcNow))
            _fadeTimer.Stop();
    }

    private void OnGifTimerTick(object? sender, EventArgs e)
    {
        if (!Surface.TickAnimations(DateTime.UtcNow))
            _gifTimer.Stop();
    }

    private void EnsureFadeTimerRunning(DrawingElement el)
    {
        if (el.FadeSpeed != FadeInkSpeed.Off && !_fadeTimer.IsEnabled)
            _fadeTimer.Start();
    }

    private void OnOverlayKeyDown(object sender, KeyEventArgs e)
    {
        // Se estiver digitando texto, deixa o TextBox tratar as teclas (exceto Esc que cancela edição)
        if (_activeTextBox is not null)
        {
            if (e.Key == Key.Escape)
            {
                CancelActiveTextEditor();
                e.Handled = true;
            }
            return;
        }

        if (e.Key == Key.Escape)
        {
            if (_isDrawing)
            {
                _isDrawing = false;
                ReleaseMouseCapture();
                _activeFreehand = null;
                _activeShape = null;
                Surface.SetPreviewElement(null);
            }

            Surface.SelectedElement = null;
            e.Handled = true;
            EscapePressed?.Invoke();
            return;
        }

        // Ctrl+Z (Desfazer) e Ctrl+Y / Ctrl+Shift+Z (Refazer)
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            if (e.Key == Key.Z)
            {
                if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
                    Surface.Redo();
                else
                    Surface.Undo();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Y)
            {
                Surface.Redo();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.C)
            {
                if (CopySelectedElements())
                    e.Handled = true;
                return;
            }
            if (e.Key == Key.V)
            {
                if (SmartPaste())
                    e.Handled = true;
                return;
            }
        }

        if (_currentTool == ActiveTool.SelectMove && (e.Key == Key.Delete || e.Key == Key.Back))
        {
            if (Surface.DeleteSelected())
                e.Handled = true;
            return;
        }

        if (_isDrawing && IsModifierKey(e.Key))
            UpdateActiveDrawing(_lastMousePos);
    }

    private void OnOverlayKeyUp(object sender, KeyEventArgs e)
    {
        if (_isDrawing && IsModifierKey(e.Key))
            UpdateActiveDrawing(_lastMousePos);
    }

    private static bool IsModifierKey(Key key) =>
        key is Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl;

    private void OnOverlayMouseDown(object sender, MouseButtonEventArgs e)
    {
        // Se clicou na barra de controle da imagem de referência (Fixar / Transparência), não intercepta
        if (_imageControlBar is not null && e.OriginalSource is DependencyObject barDep && IsDescendantOf(barDep, _imageControlBar))
            return;

        // Se clicou dentro da caixa de texto ativa, não intercepta
        if (_activeTextBox is not null)
        {
            if (e.OriginalSource is DependencyObject dep && IsDescendantOf(dep, _activeTextBox))
                return;
            CommitActiveTextEditor();
        }

        var pos = e.GetPosition(Surface);
        _drawOrigin = pos;
        _lastMousePos = pos;

        // Modo Texto: abre editor no ponto clicado
        if (_currentTool == ActiveTool.Text)
        {
            OpenTextEditor(pos, existingElement: null);
            return;
        }

        // Modo Selecionar e Mover/Redimensionar/Editar
        if (_currentTool == ActiveTool.SelectMove)
        {
            bool shiftDown = NativeMethods.IsKeyDown(NativeMethods.VK_SHIFT);

            // 1. Verifica se clicou em uma alça de redimensionamento do item único já selecionado
            if (!shiftDown)
            {
                var handle = Surface.HitTestResizeHandle(pos);
                if (handle != ResizeHandle.None && Surface.SelectedElement is not null)
                {
                    BeginResize(Surface.SelectedElement, handle, pos);
                    return;
                }
            }

            // 2. Verifica se clicou em algum elemento
            var hit = Surface.HitTestTopmost(pos);

            if (shiftDown)
            {
                if (hit is not null && hit is not ImageElement { IsPinned: true })
                {
                    Surface.ToggleSelection(hit);
                    return;
                }

                // Shift + arrastar no vazio (ou sobre imagem fixada): caixa de seleção somando à seleção atual
                _isMarqueeSelecting = true;
                _marqueeAdditive = true;
                _marqueeOrigin = pos;
                _marqueeBaseSelection = [.. Surface.SelectedElements];
                Surface.SelectionMarquee = new Rect(pos, pos);
                CaptureMouse();
                return;
            }

            if (hit is null)
            {
                // Arrastar no vazio: caixa de seleção múltipla
                Surface.ClearSelection();
                _isMarqueeSelecting = true;
                _marqueeAdditive = false;
                _marqueeOrigin = pos;
                _marqueeBaseSelection = [];
                Surface.SelectionMarquee = new Rect(pos, pos);
                CaptureMouse();
                return;
            }

            if (hit is TextElement textEl && e.ClickCount == 2)
            {
                Surface.SelectedElement = textEl;
                OpenTextEditor(textEl.Position, existingElement: textEl);
                return;
            }

            if (hit is ImageElement { IsPinned: true })
            {
                // Imagem fixada pode ser selecionada para destravar ou mudar opacidade, mas não arrastada
                Surface.SelectedElement = hit;
                return;
            }

            // Se clicou em item que já faz parte de uma seleção múltipla, mantém o grupo para arrastar junto
            if (!Surface.IsSelected(hit))
                Surface.SelectedElement = hit;

            _isMovingElement = true;
            _dragLastPos = pos;
            _totalMoveDelta = new Vector(0, 0);
            CaptureMouse();
            return;
        }

        if (_currentTool == ActiveTool.Eraser)
        {
            _isDrawing = true;
            CaptureMouse();
            Surface.BeginEraseBatch();
            Surface.EraseAtInBatch(pos, StrokeSizes.GetThickness(_strokeSizeIndex));
            return;
        }

        if (_currentTool is ActiveTool.Pen or ActiveTool.Highlighter)
        {
            _isDrawing = true;
            CaptureMouse();
            _activeFreehand = new FreehandElement
            {
                Color = _currentColor,
                Thickness = StrokeSizes.GetThickness(_strokeSizeIndex),
                IsHighlighter = _currentTool == ActiveTool.Highlighter,
                FadeSpeed = _fadeSpeed
            };
            _activeFreehand.Points.Add(pos);
            Surface.SetPreviewElement(_activeFreehand);
            return;
        }

        if (_currentTool is ActiveTool.ShapeLine or ActiveTool.ShapeEllipse or ActiveTool.ShapeRectangle or ActiveTool.ShapeArrow)
        {
            _isDrawing = true;
            CaptureMouse();
            _activeShape = new ShapeElement
            {
                Kind = _currentTool switch
                {
                    ActiveTool.ShapeLine => ShapeKind.Line,
                    ActiveTool.ShapeEllipse => ShapeKind.Ellipse,
                    ActiveTool.ShapeRectangle => ShapeKind.Rectangle,
                    _ => ShapeKind.Arrow
                },
                Color = _currentColor,
                Thickness = StrokeSizes.GetThickness(_strokeSizeIndex),
                Start = pos,
                End = pos,
                FadeSpeed = _fadeSpeed
            };
            Surface.SetPreviewElement(_activeShape);
            UpdateActiveDrawing(pos);
        }
    }

    private void OnOverlayMouseMove(object sender, MouseEventArgs e)
    {
        var pos = e.GetPosition(Surface);
        _lastMousePos = pos;

        if (_isMarqueeSelecting)
        {
            var rect = new Rect(_marqueeOrigin, pos);
            Surface.SelectionMarquee = rect;
            var inside = Surface.HitTestRect(rect);
            if (_marqueeAdditive)
            {
                var combined = new List<DrawingElement>(_marqueeBaseSelection);
                foreach (var el in inside)
                    if (!combined.Contains(el)) combined.Add(el);
                Surface.SetSelection(combined);
            }
            else
            {
                Surface.SetSelection(inside);
            }
            return;
        }

        if (_isMovingElement && Surface.SelectedElements.Count > 0)
        {
            Vector delta = pos - _dragLastPos;
            _dragLastPos = pos;
            _totalMoveDelta += delta;
            foreach (var el in Surface.SelectedElements)
            {
                if (el is ImageElement { IsPinned: true }) continue;
                el.MoveBy(delta);
            }
            Surface.InvalidateVisual();
            RepositionImageControlBar();
            return;
        }

        if (_isResizingElement && Surface.SelectedElement is not null)
        {
            ApplyResize(Surface.SelectedElement, pos);
            Surface.InvalidateVisual();
            RepositionImageControlBar();
            return;
        }

        if (_currentTool == ActiveTool.SelectMove && !_isDrawing)
        {
            var handle = Surface.HitTestResizeHandle(pos);
            if (handle == ResizeHandle.Right)
                Cursor = Cursors.SizeWE;
            else if (handle == ResizeHandle.Bottom)
                Cursor = Cursors.SizeNS;
            else if (handle != ResizeHandle.None)
                Cursor = Cursors.SizeNWSE;
            else if (Surface.HitTestTopmost(pos) is not null)
                Cursor = Cursors.SizeAll;
            else
                Cursor = Cursors.Arrow;
            return;
        }

        if (!_isDrawing) return;
        UpdateActiveDrawing(pos);
    }

    private void OnOverlayMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_isMarqueeSelecting)
        {
            _isMarqueeSelecting = false;
            Surface.SelectionMarquee = null;
            _marqueeBaseSelection.Clear();
            ReleaseMouseCapture();
            return;
        }

        if (_isMovingElement)
        {
            _isMovingElement = false;
            ReleaseMouseCapture();
            if (_totalMoveDelta.Length > 0.5)
            {
                var moved = Surface.SelectedElements
                    .Where(el => el.FadeSpeed == FadeInkSpeed.Off && el is not ImageElement { IsPinned: true })
                    .ToList();
                if (moved.Count > 0)
                    Surface.RecordUndoAction(new MoveElementsAction(moved, _totalMoveDelta));
            }
            return;
        }

        if (_isResizingElement)
        {
            _isResizingElement = false;
            ReleaseMouseCapture();
            CommitResizeUndo();
            return;
        }

        if (!_isDrawing) return;
        _isDrawing = false;
        ReleaseMouseCapture();

        if (_currentTool == ActiveTool.Eraser)
        {
            Surface.CommitEraseBatch();
            return;
        }

        if (_activeFreehand is not null)
        {
            var el = _activeFreehand;
            _activeFreehand = null;
            Surface.CommitElement(el);
            EnsureFadeTimerRunning(el);
        }
        else if (_activeShape is not null)
        {
            var el = _activeShape;
            _activeShape = null;
            Surface.CommitElement(el);
            EnsureFadeTimerRunning(el);
        }
    }

    // --- Redimensionamento ---
    private void BeginResize(DrawingElement el, ResizeHandle handle, Point pos)
    {
        _isResizingElement = true;
        _activeHandle = handle;
        _dragLastPos = pos;
        _resizeOldBounds = el.GetBounds();

        if (el is ShapeElement s)
        {
            _resizeOldStart = s.Start;
            _resizeOldEnd = s.End;
        }
        else if (el is TextElement t)
        {
            _resizeOldFontSize = t.FontSize;
            _resizeOldBoxWidth = t.BoxWidth;
        }
        else if (el is FreehandElement f)
        {
            _resizeOldPoints = [.. f.Points];
        }
        else if (el is ImageElement img)
        {
            _resizeOldImgWidth = img.Width;
            _resizeOldImgHeight = img.Height;
        }

        CaptureMouse();
    }

    private void ApplyResize(DrawingElement el, Point pos)
    {
        if (el is ShapeElement s)
        {
            if (_activeHandle == ResizeHandle.StartPoint)
            {
                s.Start = pos;
            }
            else if (_activeHandle == ResizeHandle.EndPoint)
            {
                s.End = pos;
            }
            else
            {
                double minX = Math.Min(_resizeOldStart.X, _resizeOldEnd.X);
                double minY = Math.Min(_resizeOldStart.Y, _resizeOldEnd.Y);
                double maxX = Math.Max(_resizeOldStart.X, _resizeOldEnd.X);
                double maxY = Math.Max(_resizeOldStart.Y, _resizeOldEnd.Y);

                s.Start = new Point(minX, minY);
                if (_activeHandle == ResizeHandle.Right)
                    s.End = new Point(Math.Max(minX + 10, pos.X), maxY);
                else if (_activeHandle == ResizeHandle.Bottom)
                    s.End = new Point(maxX, Math.Max(minY + 10, pos.Y));
                else
                    s.End = new Point(Math.Max(minX + 10, pos.X), Math.Max(minY + 10, pos.Y));
            }
        }
        else if (el is TextElement t)
        {
            if (_activeHandle == ResizeHandle.Right)
            {
                t.BoxWidth = Math.Max(40, pos.X - _resizeOldBounds.Left);
            }
            else if (_activeHandle == ResizeHandle.Bottom)
            {
                double dy = pos.Y - _resizeOldBounds.Top;
                double ratio = Math.Max(0.35, dy / Math.Max(_resizeOldBounds.Height, 16));
                t.FontSize = Math.Clamp(_resizeOldFontSize * ratio, 10, 140);
            }
            else
            {
                double dy = pos.Y - _resizeOldBounds.Top;
                double ratio = Math.Max(0.35, dy / Math.Max(_resizeOldBounds.Height, 16));
                t.FontSize = Math.Clamp(_resizeOldFontSize * ratio, 10, 140);
                t.BoxWidth = Math.Max(40, pos.X - _resizeOldBounds.Left);
            }
        }
        else if (el is FreehandElement f && _resizeOldPoints is not null && _resizeOldBounds.Width > 2 && _resizeOldBounds.Height > 2)
        {
            double scaleX = _activeHandle == ResizeHandle.Bottom
                ? 1.0
                : Math.Max(0.15, (pos.X - _resizeOldBounds.Left) / _resizeOldBounds.Width);
            double scaleY = _activeHandle == ResizeHandle.Right
                ? 1.0
                : Math.Max(0.15, (pos.Y - _resizeOldBounds.Top) / _resizeOldBounds.Height);
            f.Points.Clear();
            foreach (var p in _resizeOldPoints)
            {
                f.Points.Add(new Point(
                    _resizeOldBounds.Left + (p.X - _resizeOldBounds.Left) * scaleX,
                    _resizeOldBounds.Top + (p.Y - _resizeOldBounds.Top) * scaleY));
            }
        }
        else if (el is ImageElement img)
        {
            double newW = Math.Max(40, pos.X - _resizeOldBounds.Left);
            double newH = Math.Max(40, pos.Y - _resizeOldBounds.Top);

            if (_activeHandle == ResizeHandle.Right)
            {
                img.Width = newW;
            }
            else if (_activeHandle == ResizeHandle.Bottom)
            {
                img.Height = newH;
            }
            else
            {
                // Pelo canto mantém a proporção original do print
                double aspect = _resizeOldImgWidth / Math.Max(_resizeOldImgHeight, 1.0);
                img.Width = newW;
                img.Height = Math.Max(40, newW / aspect);
            }
        }
    }

    private void CommitResizeUndo()
    {
        var el = Surface.SelectedElement;
        if (el is not null && el.FadeSpeed != FadeInkSpeed.Off)
            el = null; // tinta que some não entra no Desfazer (vai sumir de qualquer jeito)
        if (el is ShapeElement s && (s.Start != _resizeOldStart || s.End != _resizeOldEnd))
            Surface.RecordUndoAction(new ResizeShapeAction(s, _resizeOldStart, _resizeOldEnd, s.Start, s.End));
        else if (el is TextElement t && (Math.Abs(t.FontSize - _resizeOldFontSize) > 0.2 || t.BoxWidth != _resizeOldBoxWidth))
            Surface.RecordUndoAction(new ResizeTextAction(t, _resizeOldFontSize, _resizeOldBoxWidth, t.FontSize, t.BoxWidth));
        else if (el is FreehandElement f && _resizeOldPoints is not null)
            Surface.RecordUndoAction(new ResizeFreehandAction(f, _resizeOldPoints, [.. f.Points]));
        else if (el is ImageElement img && (Math.Abs(img.Width - _resizeOldImgWidth) > 0.5 || Math.Abs(img.Height - _resizeOldImgHeight) > 0.5))
            Surface.RecordUndoAction(new ResizeImageAction(img, _resizeOldImgWidth, _resizeOldImgHeight, img.Width, img.Height));

        _resizeOldPoints = null;
        _activeHandle = ResizeHandle.None;
    }

    public bool PasteImageFromClipboard()
    {
        try
        {
            if (Clipboard.ContainsFileDropList())
            {
                var files = Clipboard.GetFileDropList();
                if (files is not null)
                {
                    foreach (string? file in files)
                    {
                        if (!string.IsNullOrEmpty(file) && IsSupportedImageFile(file))
                            return PasteImageFile(file);
                    }
                }
            }

            if (!Clipboard.ContainsImage()) return false;
            var img = Clipboard.GetImage();
            if (img is null) return false;
            PasteBitmapSource(img);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsSupportedImageFile(string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        return ext is ".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif";
    }

    public bool PasteImageFile(string path)
    {
        try
        {
            var (primary, frames, delays) = GifLoader.LoadImageOrGif(path);
            PasteBitmapSource(primary, frames, delays);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void PasteBitmapSource(
        System.Windows.Media.Imaging.BitmapSource source,
        List<System.Windows.Media.Imaging.BitmapSource>? animatedFrames = null,
        List<int>? frameDelaysMs = null)
    {
        if (!source.IsFrozen && source.CanFreeze)
            source.Freeze();

        var workArea = GetAnchorWorkAreaLocal();
        double maxW = workArea.Width * 0.78;
        double maxH = workArea.Height * 0.78;

        double w = source.PixelWidth;
        double h = source.PixelHeight;
        double scale = Math.Min(1.0, Math.Min(maxW / Math.Max(w, 1), maxH / Math.Max(h, 1)));
        w *= scale;
        h *= scale;

        double localX = workArea.Left + (workArea.Width - w) / 2.0;
        double localY = workArea.Top + (workArea.Height - h) / 2.0;

        var imgEl = new ImageElement
        {
            Image = source,
            AnimatedFrames = animatedFrames,
            FrameDelaysMs = frameDelaysMs,
            Position = new Point(localX, localY),
            Width = w,
            Height = h
        };

        Surface.DrawingsVisible = true;
        Surface.CommitElement(imgEl);
        Surface.SelectedElement = imgEl;

        if (imgEl.IsAnimated && !_gifTimer.IsEnabled)
            _gifTimer.Start();
    }

    // --- Barra flutuante de imagem de referência (fixar + transparência) ---
    private void UpdateImageControlBar()
    {
        if (_currentTool != ActiveTool.SelectMove
            || !Surface.DrawingsVisible
            || Surface.SelectedElement is not ImageElement img)
        {
            if (_imageControlBar is not null)
            {
                EditorCanvas.Children.Remove(_imageControlBar);
                _imageControlBar = null;
                _controlBarImage = null;
            }
            return;
        }

        _controlBarImage = img;

        if (_imageControlBar is null)
        {
            _pinImageButton = new Button
            {
                Padding = new Thickness(8, 3, 8, 3),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand,
                BorderThickness = new Thickness(1),
                ToolTip = "Trava a imagem no lugar para não mover nem apagar sem querer"
            };
            _pinImageButton.Click += (_, _) =>
            {
                if (_controlBarImage is null) return;
                _controlBarImage.IsPinned = !_controlBarImage.IsPinned;
                SyncImageControlBarValues();
                Surface.InvalidateVisual();
                Surface.NotifyHistoryChanged();
            };

            var sep = new Border
            {
                Width = 1,
                Height = 16,
                Margin = new Thickness(8, 0, 8, 0),
                Background = new SolidColorBrush(Color.FromRgb(0x3F, 0x3F, 0x46))
            };

            var opLabel = new TextBlock
            {
                Text = "Opacidade",
                Foreground = new SolidColorBrush(Color.FromRgb(0xD4, 0xD4, 0xD8)),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            };

            _imageOpacitySlider = new Slider
            {
                Minimum = 0.15,
                Maximum = 1.0,
                Width = 82,
                VerticalAlignment = VerticalAlignment.Center,
                IsMoveToPointEnabled = true,
                Cursor = Cursors.Hand
            };
            _imageOpacitySlider.ValueChanged += (_, args) =>
            {
                if (_updatingImageBar || _controlBarImage is null) return;
                _controlBarImage.Opacity = args.NewValue;
                if (_imageOpacityText is not null)
                    _imageOpacityText.Text = $"{(int)Math.Round(args.NewValue * 100)}%";
                Surface.InvalidateVisual();
            };

            _imageOpacityText = new TextBlock
            {
                Foreground = Brushes.White,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Width = 34,
                TextAlignment = TextAlignment.Right,
                Margin = new Thickness(4, 0, 0, 0)
            };

            var panel = new StackPanel { Orientation = Orientation.Horizontal };
            panel.Children.Add(_pinImageButton);
            panel.Children.Add(sep);
            panel.Children.Add(opLabel);
            panel.Children.Add(_imageOpacitySlider);
            panel.Children.Add(_imageOpacityText);

            _imageControlBar = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(235, 0x18, 0x18, 0x1B)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0x52, 0x52, 0x5B)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 5, 8, 5),
                Child = panel
            };

            EditorCanvas.Children.Add(_imageControlBar);
        }

        SyncImageControlBarValues();
        RepositionImageControlBar();
    }

    private void SyncImageControlBarValues()
    {
        if (_controlBarImage is null) return;
        _updatingImageBar = true;

        if (_pinImageButton is not null)
        {
            if (_controlBarImage.IsPinned)
            {
                _pinImageButton.Content = "Fixada";
                _pinImageButton.Background = Brushes.White;
                _pinImageButton.Foreground = new SolidColorBrush(Color.FromRgb(0x18, 0x18, 0x1B));
                _pinImageButton.BorderBrush = Brushes.White;
            }
            else
            {
                _pinImageButton.Content = "Fixar";
                _pinImageButton.Background = new SolidColorBrush(Color.FromRgb(0x27, 0x27, 0x2A));
                _pinImageButton.Foreground = Brushes.White;
                _pinImageButton.BorderBrush = new SolidColorBrush(Color.FromRgb(0x52, 0x52, 0x5B));
            }
        }

        if (_imageOpacitySlider is not null)
            _imageOpacitySlider.Value = Math.Clamp(_controlBarImage.Opacity, 0.15, 1.0);
        if (_imageOpacityText is not null)
            _imageOpacityText.Text = $"{(int)Math.Round(_controlBarImage.Opacity * 100)}%";

        _updatingImageBar = false;
    }

    private void RepositionImageControlBar()
    {
        if (_imageControlBar is null || _controlBarImage is null) return;
        var b = _controlBarImage.GetBounds();
        double barW = 275;
        double barH = 34;

        double left = Math.Clamp(b.Left, 8, Math.Max(8, Surface.ActualWidth - barW - 8));
        double top = b.Top - barH - 8;
        if (top < 8)
            top = Math.Min(Surface.ActualHeight - barH - 8, b.Bottom + 8);

        Canvas.SetLeft(_imageControlBar, left);
        Canvas.SetTop(_imageControlBar, top);
    }

    // --- Editor de texto direto na tela ---
    private void OpenTextEditor(Point position, TextElement? existingElement)
    {
        CommitActiveTextEditor();

        _editingTextElement = existingElement;
        _pendingTextPos = position;

        var color = existingElement?.Color ?? _currentColor;
        var fontSize = existingElement?.FontSize ?? GetFontSizeForStroke(_strokeSizeIndex);

        if (existingElement is not null)
            Surface.HiddenEditingElement = existingElement;

        var tb = new TextBox
        {
            Text = existingElement?.Text ?? string.Empty,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = fontSize,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(color),
            CaretBrush = new SolidColorBrush(color),
            Background = new SolidColorBrush(Color.FromArgb(40, 20, 20, 22)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xA1, 0xA1, 0xAA)),
            BorderThickness = new Thickness(1.5),
            Padding = new Thickness(4, 2, 4, 2),
            MinWidth = 110,
            MaxWidth = Math.Max(220, Surface.ActualWidth - position.X - 30),
            TextWrapping = TextWrapping.Wrap,
            AcceptsReturn = true
        };

        if (existingElement?.BoxWidth is double existingW)
            tb.Width = Math.Max(existingW + 12, 80);

        tb.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
            {
                e.Handled = true;
                CommitActiveTextEditor();
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                CancelActiveTextEditor();
            }
        };

        Canvas.SetLeft(tb, position.X - 4);
        Canvas.SetTop(tb, position.Y - 2);
        EditorCanvas.Children.Add(tb);
        _activeTextBox = tb;

        ApplyOverlayMode();
        Activate();
        tb.Focus();
        tb.CaretIndex = tb.Text.Length;
    }

    private void CommitActiveTextEditor()
    {
        if (_activeTextBox is null) return;

        string text = _activeTextBox.Text.TrimEnd();
        EditorCanvas.Children.Remove(_activeTextBox);
        _activeTextBox = null;
        ApplyOverlayMode();

        if (_editingTextElement is not null)
        {
            var edited = _editingTextElement;
            _editingTextElement = null;
            Surface.HiddenEditingElement = null;

            if (!string.IsNullOrWhiteSpace(text) && text != edited.Text)
            {
                string oldText = edited.Text;
                edited.Text = text;
                Surface.RecordUndoAction(new EditTextAction(edited, oldText, text));
            }
            else
            {
                Surface.InvalidateVisual();
            }
            return;
        }

        if (!string.IsNullOrWhiteSpace(text))
        {
            var newEl = new TextElement
            {
                Position = _pendingTextPos,
                Text = text,
                Color = _currentColor,
                FontSize = GetFontSizeForStroke(_strokeSizeIndex),
                FadeSpeed = _fadeSpeed
            };
            Surface.CommitElement(newEl);
            EnsureFadeTimerRunning(newEl);
        }
    }

    private void CancelActiveTextEditor()
    {
        if (_activeTextBox is null) return;
        EditorCanvas.Children.Remove(_activeTextBox);
        _activeTextBox = null;
        ApplyOverlayMode();
        _editingTextElement = null;
        Surface.HiddenEditingElement = null;
    }

    private static bool IsDescendantOf(DependencyObject child, DependencyObject parent)
    {
        DependencyObject? curr = child;
        while (curr is not null)
        {
            if (curr == parent) return true;
            curr = VisualTreeHelper.GetParent(curr);
        }
        return false;
    }

    // --- Desenho com Shift e Shift+Ctrl ---
    private void UpdateActiveDrawing(Point pos)
    {
        if (_currentTool == ActiveTool.Eraser)
        {
            Surface.EraseAtInBatch(pos, StrokeSizes.GetThickness(_strokeSizeIndex));
            return;
        }

        bool shift = NativeMethods.IsKeyDown(NativeMethods.VK_SHIFT) || (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        bool ctrl = NativeMethods.IsKeyDown(NativeMethods.VK_CONTROL) || (Keyboard.Modifiers & ModifierKeys.Control) != 0;

        if (_activeFreehand is not null)
        {
            if (shift && ctrl)
            {
                var (start, end) = ComputeFullSpanLine(_drawOrigin, pos, directed: false);
                _activeFreehand.Points.Clear();
                _activeFreehand.Points.Add(start);
                _activeFreehand.Points.Add(end);
                Surface.InvalidateVisual();
            }
            else if (shift)
            {
                double dx = pos.X - _drawOrigin.X;
                double dy = pos.Y - _drawOrigin.Y;
                Point end = Math.Abs(dx) >= Math.Abs(dy)
                    ? new Point(pos.X, _drawOrigin.Y)
                    : new Point(_drawOrigin.X, pos.Y);
                _activeFreehand.Points.Clear();
                _activeFreehand.Points.Add(_drawOrigin);
                _activeFreehand.Points.Add(end);
                Surface.InvalidateVisual();
            }
            else if (_activeFreehand.Points.Count == 0 || (pos - _activeFreehand.Points[^1]).Length >= 1.5)
            {
                _activeFreehand.Points.Add(pos);
                Surface.InvalidateVisual();
            }
            return;
        }

        if (_activeShape is not null)
        {
            ApplyShapeGeometry(_activeShape, _drawOrigin, pos, shift, ctrl);
            Surface.InvalidateVisual();
        }
    }

    private void ApplyShapeGeometry(ShapeElement shape, Point origin, Point pos, bool shift, bool ctrl)
    {
        if (shift && ctrl)
        {
            switch (shape.Kind)
            {
                case ShapeKind.Line:
                    (shape.Start, shape.End) = ComputeFullSpanLine(origin, pos, directed: false);
                    return;

                case ShapeKind.Arrow:
                    (shape.Start, shape.End) = ComputeFullSpanLine(origin, pos, directed: true);
                    return;

                case ShapeKind.Rectangle:
                    {
                        double dx = pos.X - origin.X;
                        double dy = pos.Y - origin.Y;
                        if (Math.Abs(dx) >= Math.Abs(dy))
                        {
                            shape.Start = new Point(0, origin.Y);
                            shape.End = new Point(Surface.ActualWidth, pos.Y);
                        }
                        else
                        {
                            shape.Start = new Point(origin.X, 0);
                            shape.End = new Point(pos.X, Surface.ActualHeight);
                        }
                        return;
                    }

                case ShapeKind.Ellipse:
                    {
                        double r = (pos - origin).Length;
                        shape.Start = new Point(origin.X - r, origin.Y - r);
                        shape.End = new Point(origin.X + r, origin.Y + r);
                        return;
                    }
            }
        }

        if (shift)
        {
            shape.Start = origin;
            switch (shape.Kind)
            {
                case ShapeKind.Line:
                case ShapeKind.Arrow:
                    shape.End = SnapAngle45(origin, pos);
                    return;

                case ShapeKind.Rectangle:
                case ShapeKind.Ellipse:
                    shape.End = SnapSquare(origin, pos);
                    return;
            }
        }

        shape.Start = origin;
        shape.End = pos;
    }

    private (Point Start, Point End) ComputeFullSpanLine(Point origin, Point pos, bool directed)
    {
        double dx = pos.X - origin.X;
        double dy = pos.Y - origin.Y;
        bool horizontal = Math.Abs(dx) >= Math.Abs(dy);

        if (horizontal)
        {
            if (directed && dx < 0)
                return (new Point(Surface.ActualWidth, origin.Y), new Point(0, origin.Y));
            return (new Point(0, origin.Y), new Point(Surface.ActualWidth, origin.Y));
        }
        else
        {
            if (directed && dy < 0)
                return (new Point(origin.X, Surface.ActualHeight), new Point(origin.X, 0));
            return (new Point(origin.X, 0), new Point(origin.X, Surface.ActualHeight));
        }
    }

    private static Point SnapAngle45(Point origin, Point pos)
    {
        Vector v = pos - origin;
        double len = v.Length;
        if (len < 0.001) return origin;
        double angle = Math.Atan2(v.Y, v.X);
        double snapped = Math.Round(angle / (Math.PI / 4.0)) * (Math.PI / 4.0);
        return new Point(origin.X + Math.Cos(snapped) * len, origin.Y + Math.Sin(snapped) * len);
    }

    private static Point SnapSquare(Point origin, Point pos)
    {
        double dx = pos.X - origin.X;
        double dy = pos.Y - origin.Y;
        double size = Math.Max(Math.Abs(dx), Math.Abs(dy));
        return new Point(
            origin.X + (dx >= 0 ? size : -size),
            origin.Y + (dy >= 0 ? size : -size));
    }
}
