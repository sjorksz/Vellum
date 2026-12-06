using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using CanetaMagica.Helpers;
using CanetaMagica.Models;
using Forms = System.Windows.Forms;

namespace CanetaMagica.Windows;

public partial class ToolbarWindow : Window
{
    private readonly OverlayWindow _overlay;
    private readonly AppSettings _settings;
    private readonly Action _onToggleTheme;
    private readonly Action _onToggleDiscreet;
    private readonly Action _onHideToTray;
    private readonly Action _onExitApp;

    private ActiveTool _activeTool = ActiveTool.CursorNormal;
    private readonly Color[] _quickColors = new Color[4];
    private int _selectedQuickSlot = 0;
    private Color _currentColor = QuickColors.LightBlue;
    private double _pickerHue = 200;
    private double _pickerSat = 0.8;
    private double _pickerVal = 1.0;
    private bool _draggingSv;
    private bool _draggingHue;
    private int _strokeSizeIndex = 1;
    private bool _drawingsVisible = true;
    private bool _isCollapsed;
    private BoardMode _boardMode = BoardMode.None;
    private BoardMode _savedBoardMode = BoardMode.None;
    private bool _showGrid;
    private bool _savedShowGrid;
    private ToolbarDirection _direction = ToolbarDirection.Down;
    private readonly List<UIElement> _originalToolOrder = [];

    private bool _isDraggingHandle;
    private bool _didDragMove;
    private Point _dragStartScreen;
    private Point _windowStartPos;

    // Popup com StaysOpen=False fecha no clique do próprio botão; isso evita que o Click o reabra
    private Popup? _lastClosedPopup;
    private long _lastClosedTick;

    private Popup[] AllPopups => [PopCursor, PopFadeInk, PopPen, PopShapes, PopSize, PopBoard, PopCamera, PopColorPicker, PopMenu];

    public ToolbarWindow(
        OverlayWindow overlay,
        AppSettings settings,
        Action onToggleTheme,
        Action onToggleDiscreet,
        Action onHideToTray,
        Action onExitApp,
        bool startCollapsed = false)
    {
        InitializeComponent();

        foreach (UIElement child in ToolsPanel.Children)
            _originalToolOrder.Add(child);

        _overlay = overlay;
        _settings = settings;
        _onToggleTheme = onToggleTheme;
        _onToggleDiscreet = onToggleDiscreet;
        _onHideToTray = onHideToTray;
        _onExitApp = onExitApp;

        SourceInitialized += (_, _) => NativeMethods.SetToolWindow(this);
        // Loaded + ContentRendered: garante que o tamanho da barra já foi medido antes de posicionar a bolinha
        Loaded += (_, _) =>
        {
            RestoreOrDefaultPosition();
            _overlay.Anchor = this;
            _overlay.AllMonitors = _settings.AllMonitors;
            _overlay.SyncBounds();
        };
        ContentRendered += (_, _) =>
        {
            RestoreOrDefaultPosition();
            _overlay.SyncBounds();
        };

        PopColorPicker.Closed += (_, _) =>
        {
            if (_draggingSv || _draggingHue)
                _overlay.EndSelectedColorEdit();
            _draggingSv = _draggingHue = false;
            _settings.Save();
        };

        foreach (var pop in AllPopups)
        {
            var p = pop;
            p.Closed += (_, _) => { _lastClosedPopup = p; _lastClosedTick = Environment.TickCount64; };
        }

        _overlay.DrawingSurface.HistoryChanged += UpdateHistoryButtons;
        _overlay.EscapePressed += OnEscapeToNormalCursor;
        PreviewKeyDown += OnToolbarKeyDown;

        LoadQuickColorsFromSettings();
        BuildColorPalette();
        SelectQuickSlot(_settings.SelectedQuickSlot, save: false);
        ApplySize(_strokeSizeIndex);
        SelectTool(ActiveTool.CursorNormal);
        UpdateHistoryButtons();
        RefreshMenuLabels();
        ApplyDiscreetOpacity(isMouseOver: false);
        ApplyDirectionLayout(_settings.ToolbarDirection, keepCircleFixed: false);

        if (startCollapsed)
        {
            _isCollapsed = true;
            ExpandedBar.Visibility = Visibility.Collapsed;
            _drawingsVisible = false;
            _overlay.SetDrawingsVisible(false);
            UpdateTopCircleStyle();
        }

        Closing += (_, _) => SaveCirclePosition();
    }

    private void OnToolbarKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            OnEscapeToNormalCursor();
            return;
        }

        if (e.Key == Key.Delete && _activeTool == ActiveTool.SelectMove)
        {
            e.Handled = _overlay.DrawingSurface.DeleteSelected();
            return;
        }

        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            if (e.Key == Key.Z)
            {
                if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
                    _overlay.DrawingSurface.Redo();
                else
                    _overlay.DrawingSurface.Undo();
                e.Handled = true;
            }
            else if (e.Key == Key.Y)
            {
                _overlay.DrawingSurface.Redo();
                e.Handled = true;
            }
            else if (e.Key == Key.C)
            {
                if (_overlay.CopySelectedElements())
                    e.Handled = true;
            }
            else if (e.Key == Key.V)
            {
                if (_overlay.SmartPaste())
                {
                    SelectTool(ActiveTool.SelectMove);
                    e.Handled = true;
                }
            }
        }
    }

    private Point GetCircleOffsetInWindow()
    {
        UpdateLayout();
        if (TopHandleCircle.ActualWidth > 0 && TopHandleCircle.ActualHeight > 0)
            return TopHandleCircle.TranslatePoint(new Point(0, 0), this);

        // Fallback exato caso o layout ainda não tenha passado pelo Arrange
        double barW = ExpandedBar.Visibility == Visibility.Visible ? ExpandedBar.DesiredSize.Width : 0;
        double barH = ExpandedBar.Visibility == Visibility.Visible ? ExpandedBar.DesiredSize.Height : 0;
        return _direction switch
        {
            ToolbarDirection.Up => new Point(10 + Math.Max(0, (barW - 36) / 2.0), 10 + Math.Max(0, barH - 8)),
            ToolbarDirection.Left => new Point(10 + Math.Max(0, barW - 8), 10 + Math.Max(0, (barH - 36) / 2.0)),
            _ => new Point(10, 10)
        };
    }

    private void ClampCircleToMonitor()
    {
        if (!IsLoaded) return;
        var offset = GetCircleOffsetInWindow();
        double circleW = TopHandleCircle.ActualWidth > 0 ? TopHandleCircle.ActualWidth : 36;
        double circleH = TopHandleCircle.ActualHeight > 0 ? TopHandleCircle.ActualHeight : 36;

        double cx = Left + offset.X;
        double cy = Top + offset.Y;

        var source = PresentationSource.FromVisual(this);
        double scaleX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        double scaleY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;

        var physPt = new System.Drawing.Point(
            (int)Math.Round((cx + circleW / 2.0) * scaleX),
            (int)Math.Round((cy + circleH / 2.0) * scaleY));
        var bounds = Forms.Screen.FromPoint(physPt).Bounds;

        double minX = bounds.Left / scaleX + 2;
        double maxX = bounds.Right / scaleX - circleW - 2;
        double minY = bounds.Top / scaleY + 2;
        double maxY = bounds.Bottom / scaleY - circleH - 2;

        double clampedX = Math.Clamp(cx, minX, Math.Max(minX, maxX));
        double clampedY = Math.Clamp(cy, minY, Math.Max(minY, maxY));

        if (Math.Abs(clampedX - cx) > 0.5 || Math.Abs(clampedY - cy) > 0.5)
        {
            Left = clampedX - offset.X;
            Top = clampedY - offset.Y;
        }
    }

    private void SaveCirclePosition()
    {
        if (!IsLoaded) return;
        ClampCircleToMonitor();
        var offset = GetCircleOffsetInWindow();
        _settings.CircleLeft = Left + offset.X;
        _settings.CircleTop = Top + offset.Y;
        _settings.ToolbarLeft = Left;
        _settings.ToolbarTop = Top;
        _settings.Save();
    }

    private void RestoreOrDefaultPosition()
    {
        UpdateLayout();
        var virt = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);

        double? savedCircleX = _settings.CircleLeft ?? (_settings.ToolbarLeft is double tl ? tl + 10 : null);
        double? savedCircleY = _settings.CircleTop ?? (_settings.ToolbarTop is double tt ? tt + 10 : null);

        if (savedCircleX is double cx && savedCircleY is double cy
            && virt.Contains(new Point(cx + 18, cy + 18)))
        {
            var offset = GetCircleOffsetInWindow();
            Left = cx - offset.X;
            Top = cy - offset.Y;
            ClampCircleToMonitor();
            return;
        }

        var workArea = SystemParameters.WorkArea;
        Left = workArea.Right - ActualWidth - 12;
        Top = workArea.Top + Math.Max(20, (workArea.Height - ActualHeight) / 2.0);
        ClampCircleToMonitor();
    }

    public void RefreshMenuLabels()
    {
        MenuThemeLabel.Text = _settings.IsDarkTheme ? "Tema claro" : "Tema escuro";
        MenuDiscreetState.Text = _settings.DiscreetBar ? "On" : "Off";
        ApplyDiscreetOpacity(IsMouseOver);
        UpdateTopCircleStyle();
        UpdateActiveToolHighlight();
        SetButtonActive(BtnFadeInk, _overlay.FadeSpeed != FadeInkSpeed.Off);
        SetButtonActive(BtnBoard, _boardMode != BoardMode.None || _showGrid);

        if (_overlay.AllMonitors != _settings.AllMonitors)
        {
            _overlay.AllMonitors = _settings.AllMonitors;
            _overlay.SyncBounds();
        }

        if (_direction != _settings.ToolbarDirection)
            ApplyDirectionLayout(_settings.ToolbarDirection, keepCircleFixed: true);
    }

    private void ApplyDirectionLayout(ToolbarDirection dir, bool keepCircleFixed)
    {
        Point? anchorBefore = null;
        if (keepCircleFixed && IsLoaded)
        {
            var pt = TopHandleCircle.TranslatePoint(new Point(0, 0), this);
            anchorBefore = new Point(Left + pt.X, Top + pt.Y);
        }

        _direction = dir;
        bool horizontal = dir is ToolbarDirection.Left or ToolbarDirection.Right;
        bool circleFirst = dir is ToolbarDirection.Down or ToolbarDirection.Right;

        RootPanel.Orientation = horizontal ? Orientation.Horizontal : Orientation.Vertical;
        ToolsPanel.Orientation = horizontal ? Orientation.Horizontal : Orientation.Vertical;

        RootPanel.Children.Clear();
        if (circleFirst)
        {
            RootPanel.Children.Add(TopHandleCircle);
            RootPanel.Children.Add(ExpandedBar);
        }
        else
        {
            RootPanel.Children.Add(ExpandedBar);
            RootPanel.Children.Add(TopHandleCircle);
        }

        ToolsPanel.Children.Clear();
        if (circleFirst)
        {
            foreach (var item in _originalToolOrder)
                ToolsPanel.Children.Add(item);
        }
        else
        {
            for (int i = _originalToolOrder.Count - 1; i >= 0; i--)
                ToolsPanel.Children.Add(_originalToolOrder[i]);
        }

        if (horizontal)
        {
            ExpandedBar.Width = double.NaN;
            ExpandedBar.Height = 44;
            ExpandedBar.Margin = dir == ToolbarDirection.Right
                ? new Thickness(-8, 0, 0, 0)
                : new Thickness(0, 0, -8, 0);
            ExpandedBar.Padding = dir == ToolbarDirection.Right
                ? new Thickness(12, 3, 6, 3)
                : new Thickness(6, 3, 12, 3);

            foreach (var child in ToolsPanel.Children)
            {
                if (child is Button b && b != BtnCurrentColor)
                {
                    b.Width = 30;
                    b.Height = 36;
                    b.Margin = new Thickness(1, 0, 1, 0);
                }
            }

            foreach (var sep in new[] { Sep1, Sep2, Sep3, Sep4 })
            {
                sep.Width = 1;
                sep.Height = 22;
                sep.Margin = new Thickness(3, 4, 3, 4);
            }

            QuickColorsGrid.Margin = circleFirst
                ? new Thickness(1, 0, 4, 0)
                : new Thickness(4, 0, 1, 0);
            BtnCurrentColor.Width = 22;
            BtnCurrentColor.Height = 32;
        }
        else
        {
            ExpandedBar.Width = 44;
            ExpandedBar.Height = double.NaN;
            ExpandedBar.Margin = dir == ToolbarDirection.Down
                ? new Thickness(0, -8, 0, 0)
                : new Thickness(0, 0, 0, -8);
            ExpandedBar.Padding = dir == ToolbarDirection.Down
                ? new Thickness(3, 12, 3, 6)
                : new Thickness(3, 6, 3, 12);

            foreach (var child in ToolsPanel.Children)
            {
                if (child is Button b && b != BtnCurrentColor)
                {
                    b.Width = 36;
                    b.Height = 30;
                    b.Margin = new Thickness(0, 1, 0, 1);
                }
            }

            foreach (var sep in new[] { Sep1, Sep2, Sep3, Sep4 })
            {
                sep.Width = double.NaN;
                sep.Height = 1;
                sep.Margin = new Thickness(4, 3, 4, 3);
            }

            QuickColorsGrid.Margin = circleFirst
                ? new Thickness(0, 1, 0, 4)
                : new Thickness(0, 4, 0, 1);
            BtnCurrentColor.Width = 32;
            BtnCurrentColor.Height = 22;
        }

        if (anchorBefore is Point oldAnchor)
        {
            UpdateLayout();
            var ptAfter = TopHandleCircle.TranslatePoint(new Point(0, 0), this);
            Left = oldAnchor.X - ptAfter.X;
            Top = oldAnchor.Y - ptAfter.Y;
            SaveCirclePosition();
        }
    }

    private void ApplyDiscreetOpacity(bool isMouseOver)
    {
        Opacity = (_settings.DiscreetBar && !isMouseOver) ? 0.42 : 1.0;
    }

    private void Window_MouseEnter(object sender, MouseEventArgs e) => ApplyDiscreetOpacity(true);
    private void Window_MouseLeave(object sender, MouseEventArgs e) => ApplyDiscreetOpacity(false);

    // 1. Topo: arrastar ou clicar para recolher/abrir (sem mudar posição)
    private void TopHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isDraggingHandle = true;
        _didDragMove = false;
        _dragStartScreen = PointToScreen(e.GetPosition(this));
        _windowStartPos = new Point(Left, Top);
        TopHandleCircle.CaptureMouse();
    }

    private void TopHandle_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDraggingHandle) return;
        var currentScreen = PointToScreen(e.GetPosition(this));
        var delta = currentScreen - _dragStartScreen;
        if (!_didDragMove && (Math.Abs(delta.X) > 4 || Math.Abs(delta.Y) > 4))
            _didDragMove = true;

        if (_didDragMove)
        {
            Left = _windowStartPos.X + delta.X;
            Top = _windowStartPos.Y + delta.Y;
        }
    }

    private void TopHandle_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDraggingHandle) return;
        _isDraggingHandle = false;
        TopHandleCircle.ReleaseMouseCapture();

        if (!_didDragMove)
        {
            ToggleCollapsed();
            return;
        }

        SaveCirclePosition();
        _overlay.SyncBounds(); // se a barra mudou de monitor, a tela de desenho vai junto
    }

    private void ToggleCollapsed()
    {
        CloseAllPopups();
        var anchorBefore = TopHandleCircle.TranslatePoint(new Point(0, 0), this);
        double anchorScreenX = Left + anchorBefore.X;
        double anchorScreenY = Top + anchorBefore.Y;

        _isCollapsed = !_isCollapsed;
        ExpandedBar.Visibility = _isCollapsed ? Visibility.Collapsed : Visibility.Visible;

        UpdateLayout();
        var anchorAfter = TopHandleCircle.TranslatePoint(new Point(0, 0), this);
        Left = anchorScreenX - anchorAfter.X;
        Top = anchorScreenY - anchorAfter.Y;
        SaveCirclePosition();

        UpdateTopCircleStyle();

        _drawingsVisible = !_isCollapsed;
        _overlay.SetDrawingsVisible(_drawingsVisible);

        if (_isCollapsed)
        {
            _savedBoardMode = _boardMode;
            _savedShowGrid = _showGrid;
            if (_boardMode != BoardMode.None)
                _overlay.SetBoardMode(BoardMode.None);
            if (_showGrid)
                _overlay.SetGridVisible(false);
            SelectTool(ActiveTool.CursorNormal);
        }
        else
        {
            if (_savedBoardMode != BoardMode.None)
                _overlay.SetBoardMode(_savedBoardMode);
            if (_savedShowGrid)
                _overlay.SetGridVisible(true);
        }
    }

    private void UpdateTopCircleStyle()
    {
        if (_isCollapsed)
        {
            var bg = (Brush)FindResource("CollapsedEyeBgBrush");
            TopHandleCircle.Background = bg;
            TopHandleCircle.BorderBrush = Brushes.White;
        }
        else
        {
            var bg = (Brush)FindResource("TopCircleBgBrush");
            TopHandleCircle.Background = bg;
            TopHandleCircle.BorderBrush = (Brush)FindResource("TopCircleBorderBrush");
        }
    }

    // Cursor
    private void BtnCursor_Click(object sender, RoutedEventArgs e)
    {
        bool isCursorMode = _activeTool is ActiveTool.CursorNormal or ActiveTool.CursorHighlight or ActiveTool.SelectMove;
        if (!isCursorMode)
        {
            CloseAllPopups();
            SelectTool(ActiveTool.CursorNormal);
            return;
        }
        TogglePopup(PopCursor);
    }

    private void SubCursorNormal_Click(object sender, RoutedEventArgs e) { SelectTool(ActiveTool.CursorNormal); PopCursor.IsOpen = false; }
    private void SubCursorHighlight_Click(object sender, RoutedEventArgs e) { SelectTool(ActiveTool.CursorHighlight); PopCursor.IsOpen = false; }
    private void SubCursorSelectMove_Click(object sender, RoutedEventArgs e) { SelectTool(ActiveTool.SelectMove); PopCursor.IsOpen = false; }

    // Tinta que some sozinha
    private void BtnFadeInk_Click(object sender, RoutedEventArgs e) => TogglePopup(PopFadeInk);
    private void SubFade_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && int.TryParse(btn.Tag?.ToString(), out int val))
        {
            var speed = (FadeInkSpeed)val;
            _overlay.SetFadeSpeed(speed);
            SetButtonActive(BtnFadeInk, speed != FadeInkSpeed.Off);
        }
        PopFadeInk.IsOpen = false;
    }

    // Caneta
    private void BtnPen_Click(object sender, RoutedEventArgs e) => TogglePopup(PopPen);
    private void SubPenFree_Click(object sender, RoutedEventArgs e) { SelectTool(ActiveTool.Pen); PopPen.IsOpen = false; }
    private void SubHighlighter_Click(object sender, RoutedEventArgs e) { SelectTool(ActiveTool.Highlighter); PopPen.IsOpen = false; }
    private void SubTextTool_Click(object sender, RoutedEventArgs e) { SelectTool(ActiveTool.Text); PopPen.IsOpen = false; }

    // Formas
    private void BtnShapes_Click(object sender, RoutedEventArgs e) => TogglePopup(PopShapes);
    private void SubShapeLine_Click(object sender, RoutedEventArgs e) { SelectTool(ActiveTool.ShapeLine); PopShapes.IsOpen = false; }
    private void SubShapeEllipse_Click(object sender, RoutedEventArgs e) { SelectTool(ActiveTool.ShapeEllipse); PopShapes.IsOpen = false; }
    private void SubShapeRect_Click(object sender, RoutedEventArgs e) { SelectTool(ActiveTool.ShapeRectangle); PopShapes.IsOpen = false; }
    private void SubShapeArrow_Click(object sender, RoutedEventArgs e) { SelectTool(ActiveTool.ShapeArrow); PopShapes.IsOpen = false; }

    // Borracha
    private void BtnEraser_Click(object sender, RoutedEventArgs e)
    {
        CloseAllPopups();
        SelectTool(ActiveTool.Eraser);
    }

    // Tamanho do traço
    private void BtnSize_Click(object sender, RoutedEventArgs e)
    {
        double buttonWidth = 42.0; // botão de 40 + margem 1 de cada lado
        double offsetFromCenter = (2 - _strokeSizeIndex) * buttonWidth;
        PopSize.HorizontalOffset = offsetFromCenter;
        TogglePopup(PopSize);
    }

    private void SubSize_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && int.TryParse(btn.Tag?.ToString(), out int idx))
            ApplySize(idx);
        PopSize.IsOpen = false;
    }

    private void ApplySize(int idx)
    {
        _strokeSizeIndex = Math.Clamp(idx, 0, StrokeSizes.Values.Length - 1);
        _overlay.SetStrokeSizeIndex(_strokeSizeIndex);
        double d = StrokeSizes.PreviewDiameters[_strokeSizeIndex];
        CurrentSizeDot.Width = d;
        CurrentSizeDot.Height = d;
        for (int i = 0; i < SizeButtonsPanel.Children.Count; i++)
            ToolBtn.SetIsActive(SizeButtonsPanel.Children[i], i == _strokeSizeIndex);
    }

    // Desfazer, Refazer, Lixeira
    private void BtnUndo_Click(object sender, RoutedEventArgs e) => _overlay.DrawingSurface.Undo();
    private void BtnRedo_Click(object sender, RoutedEventArgs e) => _overlay.DrawingSurface.Redo();
    private void BtnClear_Click(object sender, RoutedEventArgs e) => _overlay.DrawingSurface.ClearAll();

    private void UpdateHistoryButtons()
    {
        BtnUndo.IsEnabled = _overlay.DrawingSurface.CanUndo;
        BtnRedo.IsEnabled = _overlay.DrawingSurface.CanRedo;
        BtnClear.IsEnabled = _overlay.DrawingSurface.HasElements;
    }

    // Quadro
    private void BtnBoard_Click(object sender, RoutedEventArgs e) => TogglePopup(PopBoard);
    private void SubBoardNone_Click(object sender, RoutedEventArgs e) => SetBoard(BoardMode.None);
    private void SubBoardWhite_Click(object sender, RoutedEventArgs e) => SetBoard(BoardMode.Whiteboard);
    private void SubBoardBeige_Click(object sender, RoutedEventArgs e) => SetBoard(BoardMode.SoftBeige);
    private void SubBoardGray_Click(object sender, RoutedEventArgs e) => SetBoard(BoardMode.SoftGray);
    private void SubBoardBlack_Click(object sender, RoutedEventArgs e) => SetBoard(BoardMode.Blackboard);

    private void SubBoardGrid_Click(object sender, RoutedEventArgs e)
    {
        _showGrid = !_showGrid;
        _overlay.SetGridVisible(_showGrid);
        UpdateBoardGridHighlight();
        SetButtonActive(BtnBoard, _boardMode != BoardMode.None || _showGrid);
        PopBoard.IsOpen = false;
    }

    private void UpdateBoardGridHighlight()
    {
        BtnBoardGrid.Background = _showGrid ? new SolidColorBrush(Color.FromRgb(0x3B, 0x45, 0x54)) : Brushes.Transparent;
        BtnBoardGrid.BorderBrush = _showGrid ? new SolidColorBrush(Color.FromRgb(0xFA, 0xFA, 0xFA)) : Brushes.Transparent;
    }

    private void SetBoard(BoardMode mode)
    {
        _boardMode = mode;
        _overlay.SetBoardMode(mode);
        SetButtonActive(BtnBoard, mode != BoardMode.None || _showGrid);
        PopBoard.IsOpen = false;
    }

    // Câmera (Recortar área e Tela inteira)
    private void BtnCamera_Click(object sender, RoutedEventArgs e) => TogglePopup(PopCamera);

    private async void SubCameraCrop_Click(object sender, RoutedEventArgs e)
    {
        PopCamera.IsOpen = false;
        _overlay.DrawingSurface.SelectedElement = null;

        bool wasVisible = IsVisible;
        Hide();
        await Task.Delay(120);

        var cropWin = new ScreenshotCropWindow();
        bool? ok = cropWin.ShowDialog();

        if (ok == true && cropWin.SelectedPhysicalRect is System.Drawing.Rectangle rect)
        {
            await Task.Delay(80);
            try
            {
                var bmp = ScreenshotHelper.CapturePhysicalRect(rect.X, rect.Y, rect.Width, rect.Height);
                ScreenshotHelper.CopyToClipboard(bmp);
                if (wasVisible) Show();
                var toast = new CaptureToastWindow(bmp, _settings.ScreenshotFolder, PasteScreenshotOnCanvas);
                toast.Show();
                return;
            }
            catch (Exception ex)
            {
                if (wasVisible) Show();
                MessageBox.Show($"Não foi possível capturar o recorte:\n{ex.Message}", "Vellum", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
        }

        if (wasVisible) Show();
    }

    private async void SubCameraFull_Click(object sender, RoutedEventArgs e)
    {
        PopCamera.IsOpen = false;
        _overlay.DrawingSurface.SelectedElement = null;

        bool wasVisible = IsVisible;
        Hide();
        await Task.Delay(150);

        try
        {
            var bounds = _overlay.ScreenBounds; // monitor da barra, ou todos se a opção estiver ligada
            if (bounds.IsEmpty) bounds = Forms.SystemInformation.VirtualScreen;
            var bmp = ScreenshotHelper.CapturePhysicalRect(bounds.X, bounds.Y, bounds.Width, bounds.Height);
            ScreenshotHelper.CopyToClipboard(bmp);

            string? savedPath = _settings.AutoSaveFullScreenshot
                ? ScreenshotHelper.SaveToFolder(bmp, _settings.ScreenshotFolder)
                : null;

            if (wasVisible) Show();
            var toast = new CaptureToastWindow(bmp, _settings.ScreenshotFolder, PasteScreenshotOnCanvas, savedPath);
            toast.Show();
        }
        catch (Exception ex)
        {
            if (wasVisible) Show();
            MessageBox.Show($"Não foi possível capturar a tela inteira:\n{ex.Message}", "Vellum", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void SubCameraInsertImage_Click(object sender, RoutedEventArgs e)
    {
        PopCamera.IsOpen = false;
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Escolher imagem ou GIF animado",
            Filter = "Imagens e GIFs|*.png;*.jpg;*.jpeg;*.bmp;*.gif|Todos os arquivos|*.*"
        };
        if (dlg.ShowDialog() == true)
        {
            if (_isCollapsed) ToggleCollapsed();
            if (_overlay.PasteImageFile(dlg.FileName))
                SelectTool(ActiveTool.SelectMove);
            else
                MessageBox.Show("Não foi possível carregar este arquivo de imagem/GIF.", "Vellum", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void PasteScreenshotOnCanvas(System.Windows.Media.Imaging.BitmapSource source)
    {
        if (_isCollapsed)
            ToggleCollapsed();
        _overlay.PasteBitmapSource(source);
        SelectTool(ActiveTool.SelectMove);
    }

    // Menu
    private void BtnMenu_Click(object sender, RoutedEventArgs e) => TogglePopup(PopMenu);

    private void MenuSettings_Click(object sender, RoutedEventArgs e)
    {
        PopMenu.IsOpen = false;
        OpenSettings();
    }

    public void OpenSettings()
    {
        var win = new SettingsWindow(_settings, _onToggleTheme, RefreshMenuLabels);
        win.ShowDialog();
    }

    private void MenuToggleTheme_Click(object sender, RoutedEventArgs e)
    {
        PopMenu.IsOpen = false;
        _onToggleTheme();
        RefreshMenuLabels();
    }

    private void MenuToggleDiscreet_Click(object sender, RoutedEventArgs e)
    {
        PopMenu.IsOpen = false;
        _onToggleDiscreet();
        RefreshMenuLabels();
    }

    private void MenuOpenPrintsFolder_Click(object sender, RoutedEventArgs e)
    {
        PopMenu.IsOpen = false;
        ScreenshotHelper.OpenFolder(_settings.ScreenshotFolder);
    }

    private void MenuHideBar_Click(object sender, RoutedEventArgs e)
    {
        PopMenu.IsOpen = false;
        _showGrid = false;
        _overlay.SetGridVisible(false);
        UpdateBoardGridHighlight();
        SetBoard(BoardMode.None);
        SelectTool(ActiveTool.CursorNormal);
        Hide();
        _onHideToTray();
    }

    private void MenuExitApp_Click(object sender, RoutedEventArgs e)
    {
        PopMenu.IsOpen = false;
        _onExitApp();
    }

    // Cores rápidas 2x2 + painel próprio
    private void LoadQuickColorsFromSettings()
    {
        Border[] swatches = [QuickSwatch0, QuickSwatch1, QuickSwatch2, QuickSwatch3];
        for (int i = 0; i < 4; i++)
        {
            try
            {
                _quickColors[i] = (Color)ColorConverter.ConvertFromString(_settings.QuickColorHexes[i]);
            }
            catch
            {
                _quickColors[i] = QuickColors.Defaults[i];
            }
            swatches[i].Background = new SolidColorBrush(_quickColors[i]);
        }
    }

    private void BuildColorPalette()
    {
        string[] hexColors =
        [
            "#EF4444", "#F97316", "#F59E0B", "#FFDE3B", "#84CC16", "#22C55E",
            "#10B981", "#14B8A6", "#06B6D4", "#38B6FF", "#3B82F6", "#6366F1",
            "#8B5CF6", "#A855F7", "#D946EF", "#FF2E88", "#F43F5E", "#FB7185",
            "#FFFFFF", "#CBD5E1", "#94A3B8", "#475569", "#18181B", "#000000"
        ];

        PaletteGrid.Children.Clear();
        foreach (var hex in hexColors)
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            var swatch = new Border
            {
                Width = 24,
                Height = 24,
                Margin = new Thickness(3),
                CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(color),
                BorderBrush = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            swatch.MouseLeftButtonUp += (_, _) =>
            {
                ApplyColor(color, updateSelectedSlot: true);
                _settings.Save();
                PopColorPicker.IsOpen = false;
            };
            PaletteGrid.Children.Add(swatch);
        }
    }

    private void QuickSlot_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is Border border && int.TryParse(border.Tag?.ToString(), out int slot))
            SelectQuickSlot(slot);
    }

    private void SelectQuickSlot(int slot, bool save = true)
    {
        _selectedQuickSlot = Math.Clamp(slot, 0, 3);
        Border[] slots = [QuickSlot0, QuickSlot1, QuickSlot2, QuickSlot3];
        for (int i = 0; i < slots.Length; i++)
        {
            if (i == _selectedQuickSlot)
                slots[i].SetResourceReference(Border.BorderBrushProperty, "ButtonActiveBorderBrush");
            else
                slots[i].BorderBrush = Brushes.Transparent;
        }

        ApplyColor(_quickColors[_selectedQuickSlot], updateSelectedSlot: false);
        if (save)
        {
            _settings.SelectedQuickSlot = _selectedQuickSlot;
            _settings.Save();
        }
    }

    private void BtnCurrentColor_Click(object sender, RoutedEventArgs e)
    {
        SyncSpectrumFromColor(_currentColor);
        TogglePopup(PopColorPicker);
    }

    private void SvCanvas_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _draggingSv = true;
        _overlay.BeginSelectedColorEdit();
        SvCanvas.CaptureMouse();
        UpdateSvFromPoint(e.GetPosition(SvCanvas));
    }

    private void SvCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (_draggingSv) UpdateSvFromPoint(e.GetPosition(SvCanvas));
    }

    private void SvCanvas_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_draggingSv) return;
        _draggingSv = false;
        SvCanvas.ReleaseMouseCapture();
        _overlay.EndSelectedColorEdit();
        _settings.Save();
    }

    private void HueCanvas_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _draggingHue = true;
        _overlay.BeginSelectedColorEdit();
        HueCanvas.CaptureMouse();
        UpdateHueFromPoint(e.GetPosition(HueCanvas));
    }

    private void HueCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (_draggingHue) UpdateHueFromPoint(e.GetPosition(HueCanvas));
    }

    private void HueCanvas_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_draggingHue) return;
        _draggingHue = false;
        HueCanvas.ReleaseMouseCapture();
        _overlay.EndSelectedColorEdit();
        _settings.Save();
    }

    private void UpdateSvFromPoint(Point p)
    {
        _pickerSat = Math.Clamp(p.X / SvCanvas.Width, 0.0, 1.0);
        _pickerVal = Math.Clamp(1.0 - (p.Y / SvCanvas.Height), 0.0, 1.0);
        UpdateSpectrumThumbs();
        ApplyColor(HsvToRgb(_pickerHue, _pickerSat, _pickerVal), updateSelectedSlot: true, commitUndo: false);
    }

    private void UpdateHueFromPoint(Point p)
    {
        _pickerHue = Math.Clamp(p.X / HueCanvas.Width, 0.0, 1.0) * 360.0;
        SvHueLayer.Fill = new SolidColorBrush(HsvToRgb(_pickerHue, 1.0, 1.0));
        UpdateSpectrumThumbs();
        ApplyColor(HsvToRgb(_pickerHue, _pickerSat, _pickerVal), updateSelectedSlot: true, commitUndo: false);
    }

    private void SyncSpectrumFromColor(Color color)
    {
        RgbToHsv(color, out _pickerHue, out _pickerSat, out _pickerVal);
        SvHueLayer.Fill = new SolidColorBrush(HsvToRgb(_pickerHue, 1.0, 1.0));
        UpdateSpectrumThumbs();
    }

    private void UpdateSpectrumThumbs()
    {
        Canvas.SetLeft(SvThumb, _pickerSat * SvCanvas.Width - SvThumb.Width / 2.0);
        Canvas.SetTop(SvThumb, (1.0 - _pickerVal) * SvCanvas.Height - SvThumb.Height / 2.0);
        Canvas.SetLeft(HueThumb, Math.Clamp((_pickerHue / 360.0) * HueCanvas.Width - HueThumb.Width / 2.0, 0, HueCanvas.Width - HueThumb.Width));
    }

    private static Color HsvToRgb(double h, double s, double v)
    {
        h = (h % 360 + 360) % 360;
        double c = v * s;
        double x = c * (1 - Math.Abs((h / 60.0) % 2 - 1));
        double m = v - c;

        (double r1, double g1, double b1) = h switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x)
        };

        return Color.FromRgb(
            (byte)Math.Round((r1 + m) * 255),
            (byte)Math.Round((g1 + m) * 255),
            (byte)Math.Round((b1 + m) * 255));
    }

    private static void RgbToHsv(Color color, out double h, out double s, out double v)
    {
        double r = color.R / 255.0;
        double g = color.G / 255.0;
        double b = color.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double d = max - min;

        h = 0;
        if (d > 0.0001)
        {
            if (max == r) h = 60 * (((g - b) / d) % 6);
            else if (max == g) h = 60 * (((b - r) / d) + 2);
            else h = 60 * (((r - g) / d) + 4);
            if (h < 0) h += 360;
        }
        s = max < 0.0001 ? 0 : d / max;
        v = max;
    }

    private void ApplyColor(Color color, bool updateSelectedSlot, bool commitUndo = true)
    {
        _currentColor = color;
        _overlay.SetColor(color, commitUndo);
        var brush = new SolidColorBrush(color);
        BtnCurrentColor.Background = brush;

        if (updateSelectedSlot)
        {
            _quickColors[_selectedQuickSlot] = color;
            Border[] swatches = [QuickSwatch0, QuickSwatch1, QuickSwatch2, QuickSwatch3];
            swatches[_selectedQuickSlot].Background = brush;
            _settings.QuickColorHexes[_selectedQuickSlot] = $"#{color.R:X2}{color.G:X2}{color.B:X2}"; // salvo ao soltar o mouse
        }
    }

    private void OnEscapeToNormalCursor()
    {
        CloseAllPopups();
        SelectTool(ActiveTool.CursorNormal);
    }

    private void SelectTool(ActiveTool tool)
    {
        _activeTool = tool;
        _overlay.SetTool(tool);
        UpdateDynamicButtonIcons();
        UpdateActiveToolHighlight();
    }

    private void UpdateDynamicButtonIcons()
    {
        // Atualiza ícone do botão Caneta/Texto
        if (_activeTool == ActiveTool.Text)
        {
            PenIconPath.Visibility = Visibility.Collapsed;
            PenTextBadge.Visibility = Visibility.Visible;
        }
        else
        {
            PenIconPath.Visibility = Visibility.Visible;
            PenTextBadge.Visibility = Visibility.Collapsed;
            PenIconPath.Data = _activeTool == ActiveTool.Highlighter
                ? Geometry.Parse("M 3,13 L 11,5 L 14,8 L 6,16 Z M 2,16 L 14,16")
                : Geometry.Parse("M 3,14 L 4,10.5 L 12.2,2.3 L 15.2,5.3 L 7,13.5 Z M 10.5,4 L 13.5,7");
        }

        // Atualiza ícone do botão Formas conforme a forma escolhida
        if (_activeTool == ActiveTool.ShapeLine)
            ShapesIconPath.Data = Geometry.Parse("M 3,14 L 14,3");
        else if (_activeTool == ActiveTool.ShapeEllipse)
            ShapesIconPath.Data = Geometry.Parse("M 9,2 A 7,7 0 1 1 8.99,2 Z");
        else if (_activeTool == ActiveTool.ShapeRectangle)
            ShapesIconPath.Data = Geometry.Parse("M 2,4 L 15,4 L 15,13 L 2,13 Z");
        else if (_activeTool == ActiveTool.ShapeArrow)
            ShapesIconPath.Data = Geometry.Parse("M 3,13 L 13,3 M 7,3 L 13,3 L 13,9");
    }

    private void UpdateActiveToolHighlight()
    {
        SetButtonActive(BtnCursor, _activeTool is ActiveTool.CursorNormal or ActiveTool.CursorHighlight or ActiveTool.SelectMove);
        SetButtonActive(BtnPen, _activeTool is ActiveTool.Pen or ActiveTool.Highlighter or ActiveTool.Text);
        SetButtonActive(BtnShapes, _activeTool is ActiveTool.ShapeLine or ActiveTool.ShapeEllipse or ActiveTool.ShapeRectangle or ActiveTool.ShapeArrow);
        SetButtonActive(BtnEraser, _activeTool == ActiveTool.Eraser);
    }

    private void SetButtonActive(Button btn, bool active)
    {
        // Cores ficam nos triggers do ToolBtnStyle (acompanham o tema e invertem no hover)
        ToolBtn.SetIsActive(btn, active);
    }

    private void TogglePopup(Popup target)
    {
        bool wasOpen = target.IsOpen
            || (_lastClosedPopup == target && Environment.TickCount64 - _lastClosedTick < 250);
        CloseAllPopups();
        if (!wasOpen)
        {
            if (target != PopSize)
            {
                // Pixels físicos do monitor onde a barra está (não só o principal)
                var workArea = Forms.Screen.FromHandle(new WindowInteropHelper(this).Handle).WorkingArea;
                double scale = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
                bool isHorizontal = _direction is ToolbarDirection.Left or ToolbarDirection.Right;

                if (isHorizontal)
                {
                    double bottomEdge = PointToScreen(new Point(0, ActualHeight)).Y;
                    bool openTop = bottomEdge + 230 * scale > workArea.Bottom;
                    target.Placement = openTop ? PlacementMode.Top : PlacementMode.Bottom;
                    target.HorizontalOffset = 0;
                    target.VerticalOffset = openTop ? -6 : 6;
                }
                else
                {
                    double rightEdge = PointToScreen(new Point(ActualWidth, 0)).X;
                    bool openLeft = rightEdge + 230 * scale > workArea.Right;
                    target.Placement = openLeft ? PlacementMode.Left : PlacementMode.Right;
                    target.HorizontalOffset = openLeft ? -6 : 6;
                    target.VerticalOffset = 0;
                }
            }
            target.IsOpen = true;
        }
    }

    private void CloseAllPopups()
    {
        foreach (var p in AllPopups)
            p.IsOpen = false;
    }
}
