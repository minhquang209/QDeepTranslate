using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using QDeepTranslate.Native;

namespace QDeepTranslate.UI;

public partial class FloatingIconWindow : Window
{
    private readonly DispatcherTimer _autoHideTimer;
    private PhysicalPoint _anchorPoint;
    private bool _isMouseOver;

    public event EventHandler<PhysicalPoint>? IconClicked;

    public FloatingIconWindow()
    {
        InitializeComponent();
        _autoHideTimer = new DispatcherTimer();
        _autoHideTimer.Tick += (_, _) =>
        {
            if (!_isMouseOver) HideIcon();
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        Win32Api.ApplyNoActivateToolWindowStyle(hwnd);
    }

    public void ShowNearPoint(PhysicalPoint point, int autoHideMs, bool darkTheme)
    {
        _anchorPoint = point;
        ApplyTheme(darkTheme);

        if (!IsVisible)
        {
            Left = -32000;
            Top = -32000;
            Show();
        }

        MonitorDpiHelper.PositionWindowAtPhysicalPoint(
            this,
            point.X,
            point.Y,
            estimatedWidthDip: 34,
            estimatedHeightDip: 34,
            offsetX: 10,
            offsetY: 14,
            noActivate: true);

        _autoHideTimer.Stop();
        _autoHideTimer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(autoHideMs, 1000, 10000));
        _autoHideTimer.Start();
    }

    public void HideIcon()
    {
        _autoHideTimer.Stop();
        if (IsVisible) Hide();
    }

    public bool ContainsPhysicalPoint(PhysicalPoint pt)
    {
        if (!IsVisible) return false;
        try
        {
            var topLeft = PointToScreen(new System.Windows.Point(0, 0));
            var dpi = VisualTreeHelper.GetDpi(this);
            double w = ActualWidth * dpi.DpiScaleX;
            double h = ActualHeight * dpi.DpiScaleY;
            return pt.X >= topLeft.X - 6 && pt.X <= topLeft.X + w + 6 &&
                   pt.Y >= topLeft.Y - 6 && pt.Y <= topLeft.Y + h + 6;
        }
        catch
        {
            return false;
        }
    }

    public void PrepareQcDemo(bool dark) => ApplyTheme(dark);

    private void ApplyTheme(bool dark)
    {
        if (dark)
        {
            BadgeBorder.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(30, 41, 59));
            BadgeBorder.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(71, 85, 105));
        }
        else
        {
            BadgeBorder.Background = System.Windows.Media.Brushes.White;
            BadgeBorder.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(203, 213, 225));
        }
    }

    private void BadgeBorder_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _isMouseOver = true;
    }

    private void BadgeBorder_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _isMouseOver = false;
        _autoHideTimer.Stop();
        _autoHideTimer.Start();
    }

    private void BadgeBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        HideIcon();
        IconClicked?.Invoke(this, _anchorPoint);
    }
}
