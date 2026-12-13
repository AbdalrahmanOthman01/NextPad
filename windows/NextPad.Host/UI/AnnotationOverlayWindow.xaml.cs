using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace NextPad.Host.UI;

public partial class AnnotationOverlayWindow : Window
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_TOOLWINDOW = 0x00000080;

    private readonly DispatcherTimer _laserHideTimer;

    public AnnotationOverlayWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => MakeClickThrough();
        _laserHideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
        _laserHideTimer.Tick += (_, _) =>
        {
            LaserDot.Visibility = Visibility.Collapsed;
            _laserHideTimer.Stop();
        };
    }

    private void MakeClickThrough()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
        SetWindowLong(hwnd, GWL_EXSTYLE, exStyle | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW);
    }

    public void AddLineSegment(double x1Norm, double y1Norm, double x2Norm, double y2Norm, string colorHex, double thickness)
    {
        Dispatcher.Invoke(() =>
        {
            var brush = ParseBrush(colorHex);
            var line = new Line
            {
                X1 = x1Norm * ActualWidth,
                Y1 = y1Norm * ActualHeight,
                X2 = x2Norm * ActualWidth,
                Y2 = y2Norm * ActualHeight,
                Stroke = brush,
                StrokeThickness = Math.Clamp(thickness, 1.0, 40.0),
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            AnnotationCanvas.Children.Add(line);
        });
    }

    public void ShowLaser(double xNorm, double yNorm)
    {
        Dispatcher.Invoke(() =>
        {
            var x = Math.Clamp(xNorm, 0, 1) * ActualWidth - (LaserDot.Width / 2);
            var y = Math.Clamp(yNorm, 0, 1) * ActualHeight - (LaserDot.Height / 2);
            LaserDot.Margin = new Thickness(x, y, 0, 0);
            LaserDot.Visibility = Visibility.Visible;
            _laserHideTimer.Stop();
            _laserHideTimer.Start();
        });
    }

    public void ClearAnnotations()
    {
        Dispatcher.Invoke(() =>
        {
            AnnotationCanvas.Children.Clear();
            LaserDot.Visibility = Visibility.Collapsed;
        });
    }

    private static SolidColorBrush ParseBrush(string hex)
    {
        try
        {
            var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
            return new SolidColorBrush(color);
        }
        catch
        {
            return System.Windows.Media.Brushes.Red;
        }
    }

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);
}
