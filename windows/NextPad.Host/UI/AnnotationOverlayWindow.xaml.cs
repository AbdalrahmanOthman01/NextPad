using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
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
    private readonly List<List<UIElement>> _strokeGroups = [];
    private readonly Stack<List<UIElement>> _redoGroups = new();
    private List<UIElement>? _activeStrokeGroup;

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

    public void SetTargetMonitorBounds(int leftPx, int topPx, int widthPx, int heightPx)
    {
        Dispatcher.Invoke(() =>
        {
            var source = PresentationSource.FromVisual(this);
            var dpiX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
            var dpiY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

            WindowState = WindowState.Normal;
            Left = leftPx * dpiX;
            Top = topPx * dpiY;
            Width = Math.Max(320, widthPx * dpiX);
            Height = Math.Max(240, heightPx * dpiY);
        });
    }

    public void BeginStrokeGroup()
    {
        Dispatcher.Invoke(() =>
        {
            _activeStrokeGroup = [];
            _strokeGroups.Add(_activeStrokeGroup);
            _redoGroups.Clear();
        });
    }

    public void EndStrokeGroup()
    {
        Dispatcher.Invoke(() => _activeStrokeGroup = null);
    }

    public void AddLineSegment(
        double x1Norm, double y1Norm,
        double x2Norm, double y2Norm,
        string colorHex, double thickness,
        double opacity = 1.0,
        bool standaloneGroup = false)
    {
        Dispatcher.Invoke(() =>
        {
            var brush = ParseBrush(colorHex, opacity);
            var line = new Line
            {
                X1 = x1Norm * ActualWidth,
                Y1 = y1Norm * ActualHeight,
                X2 = x2Norm * ActualWidth,
                Y2 = y2Norm * ActualHeight,
                Stroke = brush,
                StrokeThickness = Math.Clamp(thickness, 1.0, 64.0),
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            AddElement(line, standaloneGroup);
        });
    }

    public void AddShape(
        string shapeType,
        double x1Norm, double y1Norm,
        double x2Norm, double y2Norm,
        string colorHex, double thickness,
        double opacity = 1.0)
    {
        Dispatcher.Invoke(() =>
        {
            var x1 = x1Norm * ActualWidth;
            var y1 = y1Norm * ActualHeight;
            var x2 = x2Norm * ActualWidth;
            var y2 = y2Norm * ActualHeight;
            var brush = ParseBrush(colorHex, opacity);
            var strokeW = Math.Clamp(thickness, 1.0, 48.0);
            var elements = new List<UIElement>();

            switch (shapeType.ToLowerInvariant())
            {
                case "line":
                    elements.Add(new Line
                    {
                        X1 = x1, Y1 = y1, X2 = x2, Y2 = y2,
                        Stroke = brush,
                        StrokeThickness = strokeW,
                        StrokeStartLineCap = PenLineCap.Round,
                        StrokeEndLineCap = PenLineCap.Round
                    });
                    break;

                case "arrow":
                    elements.Add(new Line
                    {
                        X1 = x1, Y1 = y1, X2 = x2, Y2 = y2,
                        Stroke = brush,
                        StrokeThickness = strokeW,
                        StrokeStartLineCap = PenLineCap.Round,
                        StrokeEndLineCap = PenLineCap.Round
                    });
                    var angle = Math.Atan2(y2 - y1, x2 - x1);
                    var headLen = Math.Max(18.0, strokeW * 3.5);
                    elements.Add(new Line
                    {
                        X1 = x2, Y1 = y2,
                        X2 = x2 - headLen * Math.Cos(angle - Math.PI / 6.0),
                        Y2 = y2 - headLen * Math.Sin(angle - Math.PI / 6.0),
                        Stroke = brush,
                        StrokeThickness = strokeW,
                        StrokeStartLineCap = PenLineCap.Round,
                        StrokeEndLineCap = PenLineCap.Round
                    });
                    elements.Add(new Line
                    {
                        X1 = x2, Y1 = y2,
                        X2 = x2 - headLen * Math.Cos(angle + Math.PI / 6.0),
                        Y2 = y2 - headLen * Math.Sin(angle + Math.PI / 6.0),
                        Stroke = brush,
                        StrokeThickness = strokeW,
                        StrokeStartLineCap = PenLineCap.Round,
                        StrokeEndLineCap = PenLineCap.Round
                    });
                    break;

                case "rectangle":
                {
                    var rect = new System.Windows.Shapes.Rectangle
                    {
                        Width = Math.Max(2, Math.Abs(x2 - x1)),
                        Height = Math.Max(2, Math.Abs(y2 - y1)),
                        Stroke = brush,
                        StrokeThickness = strokeW,
                        RadiusX = 4,
                        RadiusY = 4
                    };
                    Canvas.SetLeft(rect, Math.Min(x1, x2));
                    Canvas.SetTop(rect, Math.Min(y1, y2));
                    elements.Add(rect);
                    break;
                }

                case "ellipse":
                {
                    var ell = new Ellipse
                    {
                        Width = Math.Max(2, Math.Abs(x2 - x1)),
                        Height = Math.Max(2, Math.Abs(y2 - y1)),
                        Stroke = brush,
                        StrokeThickness = strokeW
                    };
                    Canvas.SetLeft(ell, Math.Min(x1, x2));
                    Canvas.SetTop(ell, Math.Min(y1, y2));
                    elements.Add(ell);
                    break;
                }
            }

            if (elements.Count > 0)
            {
                _redoGroups.Clear();
                foreach (var el in elements) AnnotationCanvas.Children.Add(el);
                _strokeGroups.Add(elements);
            }
        });
    }

    public void UndoLastAnnotation()
    {
        Dispatcher.Invoke(() =>
        {
            if (_strokeGroups.Count == 0) return;
            var group = _strokeGroups[^1];
            _strokeGroups.RemoveAt(_strokeGroups.Count - 1);
            foreach (var el in group) AnnotationCanvas.Children.Remove(el);
            _redoGroups.Push(group);
            _activeStrokeGroup = null;
        });
    }

    public void RemoveStrokeAt(int index)
    {
        Dispatcher.Invoke(() =>
        {
            if (index < 0 || index >= _strokeGroups.Count) return;
            var group = _strokeGroups[index];
            _strokeGroups.RemoveAt(index);
            foreach (var el in group) AnnotationCanvas.Children.Remove(el);
            _redoGroups.Push(group);
            _activeStrokeGroup = null;
        });
    }

    public void RedoLastAnnotation()
    {
        Dispatcher.Invoke(() =>
        {
            if (_redoGroups.Count == 0) return;
            var group = _redoGroups.Pop();
            foreach (var el in group) AnnotationCanvas.Children.Add(el);
            _strokeGroups.Add(group);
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
            _strokeGroups.Clear();
            _redoGroups.Clear();
            _activeStrokeGroup = null;
            LaserDot.Visibility = Visibility.Collapsed;
        });
    }

    private void AddElement(UIElement el, bool standaloneGroup)
    {
        AnnotationCanvas.Children.Add(el);
        if (standaloneGroup || _activeStrokeGroup is null)
        {
            var g = new List<UIElement> { el };
            _strokeGroups.Add(g);
            _redoGroups.Clear();
            if (!standaloneGroup) _activeStrokeGroup = g;
        }
        else
        {
            _activeStrokeGroup.Add(el);
        }
    }

    public static double ParseInvariant(string? raw, double fallback = 0.0) =>
        double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;

    private static SolidColorBrush ParseBrush(string hex, double opacity)
    {
        try
        {
            var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
            var brush = new SolidColorBrush(color) { Opacity = Math.Clamp(opacity, 0.1, 1.0) };
            brush.Freeze();
            return brush;
        }
        catch
        {
            return new SolidColorBrush(Colors.Red) { Opacity = Math.Clamp(opacity, 0.1, 1.0) };
        }
    }

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);
}
