using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace CanetaMagica.Windows;

public partial class ScreenshotCropWindow : Window
{
    private bool _isSelecting;
    private Point _startLocal;

    public System.Drawing.Rectangle? SelectedPhysicalRect { get; private set; }

    public ScreenshotCropWindow()
    {
        InitializeComponent();

        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                SelectedPhysicalRect = null;
                DialogResult = false;
                Close();
            }
        };

        MouseRightButtonDown += (_, _) =>
        {
            SelectedPhysicalRect = null;
            DialogResult = false;
            Close();
        };

        MouseLeftButtonDown += OnCropMouseDown;
        MouseMove += OnCropMouseMove;
        MouseLeftButtonUp += OnCropMouseUp;
    }

    private void OnCropMouseDown(object sender, MouseButtonEventArgs e)
    {
        _isSelecting = true;
        _startLocal = e.GetPosition(CropCanvas);
        HintBadge.Visibility = Visibility.Collapsed;
        SelectionBorder.Visibility = Visibility.Visible;
        SizeBadge.Visibility = Visibility.Visible;
        UpdateSelectionVisual(_startLocal);
        CaptureMouse();
    }

    private void OnCropMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isSelecting) return;
        UpdateSelectionVisual(e.GetPosition(CropCanvas));
    }

    private void OnCropMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isSelecting) return;
        _isSelecting = false;
        ReleaseMouseCapture();

        var endLocal = e.GetPosition(CropCanvas);
        var p1 = PointToScreen(new Point(Math.Min(_startLocal.X, endLocal.X), Math.Min(_startLocal.Y, endLocal.Y)));
        var p2 = PointToScreen(new Point(Math.Max(_startLocal.X, endLocal.X), Math.Max(_startLocal.Y, endLocal.Y)));

        int w = (int)Math.Round(p2.X - p1.X);
        int h = (int)Math.Round(p2.Y - p1.Y);

        if (w >= 6 && h >= 6)
        {
            SelectedPhysicalRect = new System.Drawing.Rectangle((int)Math.Round(p1.X), (int)Math.Round(p1.Y), w, h);
            DialogResult = true;
        }
        else
        {
            SelectedPhysicalRect = null;
            DialogResult = false;
        }
        Close();
    }

    private void UpdateSelectionVisual(Point current)
    {
        double x = Math.Min(_startLocal.X, current.X);
        double y = Math.Min(_startLocal.Y, current.Y);
        double w = Math.Abs(current.X - _startLocal.X);
        double h = Math.Abs(current.Y - _startLocal.Y);

        Canvas.SetLeft(SelectionBorder, x);
        Canvas.SetTop(SelectionBorder, y);
        SelectionBorder.Width = w;
        SelectionBorder.Height = h;

        SizeBadgeText.Text = $"{Math.Round(w)} × {Math.Round(h)}";
        Canvas.SetLeft(SizeBadge, x);
        Canvas.SetTop(SizeBadge, Math.Max(8, y - 26));
    }
}
