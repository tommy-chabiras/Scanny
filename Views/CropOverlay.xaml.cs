using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using BetterScan.Models;

namespace BetterScan.Views;

public partial class CropOverlay : UserControl
{
    public static readonly DependencyProperty CropRectProperty =
        DependencyProperty.Register(
            nameof(CropRect),
            typeof(CropRect),
            typeof(CropOverlay),
            new FrameworkPropertyMetadata(
                CropRect.Full,
                FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                OnCropRectChanged));

    public CropRect CropRect
    {
        get => (CropRect)GetValue(CropRectProperty);
        set => SetValue(CropRectProperty, value);
    }

    private string? _dragMode;
    private Point _dragStartPoint;
    private CropRect _dragStartRect;

    public CropOverlay()
    {
        InitializeComponent();
        SizeChanged += (_, _) => UpdateVisuals();
        MouseMove += OnOverlayMouseMove;
        MouseLeftButtonUp += OnOverlayMouseUp;
    }

    private static void OnCropRectChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is CropOverlay overlay)
        {
            overlay.UpdateVisuals();
        }
    }

    private void OnCropFrameMouseDown(object sender, MouseButtonEventArgs e)
    {
        StartDrag("MOVE", e);
    }

    private void OnHandleMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement el && el.Tag is string tag)
        {
            StartDrag(tag, e);
        }
    }

    private void StartDrag(string mode, MouseButtonEventArgs e)
    {
        _dragMode = mode;
        _dragStartPoint = e.GetPosition(RootCanvas);
        _dragStartRect = CropRect.Clamp();
        CaptureMouse();
        e.Handled = true;
    }

    private void OnOverlayMouseMove(object sender, MouseEventArgs e)
    {
        if (_dragMode is null || ActualWidth <= 1 || ActualHeight <= 1) return;

        var current = e.GetPosition(RootCanvas);
        var dx = (current.X - _dragStartPoint.X) / ActualWidth;
        var dy = (current.Y - _dragStartPoint.Y) / ActualHeight;

        const double minSize = 0.08;
        var left = _dragStartRect.Left;
        var top = _dragStartRect.Top;
        var right = _dragStartRect.Right;
        var bottom = _dragStartRect.Bottom;

        if (_dragMode == "MOVE")
        {
            var width = _dragStartRect.Width;
            var height = _dragStartRect.Height;
            left = Math.Clamp(left + dx, 0, 1 - width);
            top = Math.Clamp(top + dy, 0, 1 - height);
            CropRect = new CropRect(left, top, width, height);
            return;
        }

        if (_dragMode.Contains('L'))
        {
            left = Math.Clamp(left + dx, 0, right - minSize);
        }
        if (_dragMode.Contains('R'))
        {
            right = Math.Clamp(right + dx, left + minSize, 1);
        }
        if (_dragMode.Contains('T'))
        {
            top = Math.Clamp(top + dy, 0, bottom - minSize);
        }
        if (_dragMode.Contains('B'))
        {
            bottom = Math.Clamp(bottom + dy, top + minSize, 1);
        }

        CropRect = new CropRect(left, top, right - left, bottom - top).Clamp(minSize);
    }

    private void OnOverlayMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragMode is null) return;
        _dragMode = null;
        ReleaseMouseCapture();
        e.Handled = true;
    }

    private void UpdateVisuals()
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        var r = CropRect.Clamp();
        var x = r.Left * w;
        var y = r.Top * h;
        var cw = r.Width * w;
        var ch = r.Height * h;

        // Crop frame
        Canvas.SetLeft(CropFrame, x);
        Canvas.SetTop(CropFrame, y);
        CropFrame.Width = cw;
        CropFrame.Height = ch;

        // Dimmed masks
        Canvas.SetLeft(MaskTop, 0);
        Canvas.SetTop(MaskTop, 0);
        MaskTop.Width = w;
        MaskTop.Height = Math.Max(0, y);

        Canvas.SetLeft(MaskBottom, 0);
        Canvas.SetTop(MaskBottom, y + ch);
        MaskBottom.Width = w;
        MaskBottom.Height = Math.Max(0, h - (y + ch));

        Canvas.SetLeft(MaskLeft, 0);
        Canvas.SetTop(MaskLeft, y);
        MaskLeft.Width = Math.Max(0, x);
        MaskLeft.Height = ch;

        Canvas.SetLeft(MaskRight, x + cw);
        Canvas.SetTop(MaskRight, y);
        MaskRight.Width = Math.Max(0, w - (x + cw));
        MaskRight.Height = ch;

        // Corner handles
        PlaceCenter(HandleTL, x, y);
        PlaceCenter(HandleTR, x + cw, y);
        PlaceCenter(HandleBL, x, y + ch);
        PlaceCenter(HandleBR, x + cw, y + ch);

        // Edge handles
        PlaceCenter(HandleT, x + cw / 2, y);
        PlaceCenter(HandleB, x + cw / 2, y + ch);
        PlaceCenter(HandleL, x, y + ch / 2);
        PlaceCenter(HandleR, x + cw, y + ch / 2);
    }

    private static void PlaceCenter(FrameworkElement el, double cx, double cy)
    {
        Canvas.SetLeft(el, cx - el.Width / 2);
        Canvas.SetTop(el, cy - el.Height / 2);
    }
}
