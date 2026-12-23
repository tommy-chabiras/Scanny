using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using BetterScan.Models;

namespace BetterScan.Views;

public partial class PreviewViewport : UserControl
{
    public const double MinZoom = 0.2;
    public const double MaxZoom = 5.0;
    private const double FitPadding = 24.0;
    private const double ZoomStepFactor = 1.15;
    private const double DragThreshold = 2.0;

    public static readonly DependencyProperty ImageSourceProperty =
        DependencyProperty.Register(
            nameof(ImageSource),
            typeof(BitmapSource),
            typeof(PreviewViewport),
            new PropertyMetadata(null, OnImageSourceChanged));

    public static readonly DependencyProperty CropRectProperty =
        DependencyProperty.Register(
            nameof(CropRect),
            typeof(CropRect),
            typeof(PreviewViewport),
            new FrameworkPropertyMetadata(
                CropRect.Full,
                FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly DependencyProperty IsCropModeProperty =
        DependencyProperty.Register(
            nameof(IsCropMode),
            typeof(bool),
            typeof(PreviewViewport),
            new PropertyMetadata(false, OnIsCropModeChanged));

    public static readonly DependencyProperty ZoomLevelProperty =
        DependencyProperty.Register(
            nameof(ZoomLevel),
            typeof(double),
            typeof(PreviewViewport),
            new FrameworkPropertyMetadata(
                1.0,
                FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                OnZoomLevelChanged));

    public static readonly DependencyProperty IsFitToViewProperty =
        DependencyProperty.Register(
            nameof(IsFitToView),
            typeof(bool),
            typeof(PreviewViewport),
            new FrameworkPropertyMetadata(
                true,
                FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                OnIsFitToViewChanged));

    public BitmapSource? ImageSource
    {
        get => (BitmapSource?)GetValue(ImageSourceProperty);
        set => SetValue(ImageSourceProperty, value);
    }

    public CropRect CropRect
    {
        get => (CropRect)GetValue(CropRectProperty);
        set => SetValue(CropRectProperty, value);
    }

    public bool IsCropMode
    {
        get => (bool)GetValue(IsCropModeProperty);
        set => SetValue(IsCropModeProperty, value);
    }

    public double ZoomLevel
    {
        get => (double)GetValue(ZoomLevelProperty);
        set => SetValue(ZoomLevelProperty, value);
    }

    public bool IsFitToView
    {
        get => (bool)GetValue(IsFitToViewProperty);
        set => SetValue(IsFitToViewProperty, value);
    }

    private double _currentScale = 1.0;
    private double _translateX;
    private double _translateY;
    private double _lastImageWidth;
    private double _lastImageHeight;

    private bool _isUpdatingDependencyProperties;
    private bool _isPanning;
    private bool _isMiddleButtonPan;
    private bool _hasDraggedPastThreshold;
    private Point _panStartMouse;
    private double _panStartTranslateX;
    private double _panStartTranslateY;

    public PreviewViewport()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            UpdateCursor();
            if (IsFitToView)
            {
                ApplyFitToView();
            }
        };
    }

    private static void OnImageSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PreviewViewport viewport)
        {
            viewport.HandleImageSourceChanged();
        }
    }

    private static void OnIsCropModeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PreviewViewport viewport)
        {
            viewport.HandleCropModeChanged();
        }
    }

    private static void OnZoomLevelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not PreviewViewport viewport) return;
        if (viewport._isUpdatingDependencyProperties) return;
        if (viewport.IsFitToView) return;

        if (e.NewValue is double targetScale && IsFinitePositive(targetScale))
        {
            var center = new Point(viewport.ViewportRoot.ActualWidth / 2.0, viewport.ViewportRoot.ActualHeight / 2.0);
            viewport.ZoomAtPoint(targetScale, center);
        }
    }

    private static void OnIsFitToViewChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not PreviewViewport viewport) return;
        if (viewport._isUpdatingDependencyProperties) return;

        if (e.NewValue is true)
        {
            viewport.ApplyFitToView();
        }
    }

    private void HandleImageSourceChanged()
    {
        var (imgW, imgH) = GetImageDipSize();
        if (imgW <= 0 || imgH <= 0)
        {
            PaperSurface.Visibility = Visibility.Collapsed;
            _lastImageWidth = 0;
            _lastImageHeight = 0;
            EndPan();
            UpdateCursor();
            return;
        }

        PaperSurface.Visibility = Visibility.Visible;
        var dimensionsChanged =
            Math.Abs(imgW - _lastImageWidth) > 0.5 ||
            Math.Abs(imgH - _lastImageHeight) > 0.5;
        _lastImageWidth = imgW;
        _lastImageHeight = imgH;

        if (IsFitToView)
        {
            ApplyFitToView();
        }
        else if (dimensionsChanged)
        {
            CenterAtScale(_currentScale);
        }

        UpdateCursor();
    }

    private void HandleCropModeChanged()
    {
        if (IsCropMode && _isPanning && !_isMiddleButtonPan)
        {
            EndPan();
        }
        UpdateCursor();
    }

    private void OnViewportSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (ImageSource is null) return;
        if (IsFitToView)
        {
            ApplyFitToView();
        }
    }

    private void OnViewportPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        var (imgW, imgH) = GetImageDipSize();
        if (imgW <= 0 || imgH <= 0) return;

        var viewW = ViewportRoot.ActualWidth;
        var viewH = ViewportRoot.ActualHeight;
        if (!IsFinitePositive(viewW) || !IsFinitePositive(viewH)) return;

        var oldScale = IsFitToView ? ComputeFitScale() : _currentScale;
        if (!IsFinitePositive(oldScale))
        {
            oldScale = 1.0;
        }

        if (IsFitToView)
        {
            // Ensure current transform matches exact fitted scale & position before zooming
            SetTransform(oldScale, (viewW - imgW * oldScale) / 2.0, (viewH - imgH * oldScale) / 2.0);
        }

        var factor = Math.Pow(ZoomStepFactor, e.Delta / 120.0);
        var newScale = Math.Clamp(oldScale * factor, MinZoom, MaxZoom);
        if (!IsFinitePositive(newScale))
        {
            e.Handled = true;
            return;
        }

        var cursorPos = e.GetPosition(ViewportRoot);
        ZoomAtPoint(newScale, cursorPos);

        SetDependencyState(isFitToView: false, zoomLevel: Math.Round(newScale, 2));
        e.Handled = true;
    }

    private void OnViewportMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (IsCropMode) return;
        if (ImageSource is null) return;

        BeginPan(e.GetPosition(ViewportRoot), isMiddleButton: false);
        e.Handled = true;
    }

    private void OnViewportMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Middle) return;
        if (ImageSource is null) return;

        BeginPan(e.GetPosition(ViewportRoot), isMiddleButton: true);
        e.Handled = true;
    }

    private void BeginPan(Point startPos, bool isMiddleButton)
    {
        _isPanning = true;
        _isMiddleButtonPan = isMiddleButton;
        _hasDraggedPastThreshold = false;
        _panStartMouse = startPos;
        _panStartTranslateX = _translateX;
        _panStartTranslateY = _translateY;
        ViewportRoot.CaptureMouse();
        ViewportRoot.Cursor = Cursors.SizeAll;
    }

    private void OnViewportMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isPanning) return;

        var current = e.GetPosition(ViewportRoot);
        var dx = current.X - _panStartMouse.X;
        var dy = current.Y - _panStartMouse.Y;

        if (!_hasDraggedPastThreshold && (Math.Abs(dx) > DragThreshold || Math.Abs(dy) > DragThreshold))
        {
            _hasDraggedPastThreshold = true;
            if (IsFitToView)
            {
                SetDependencyState(isFitToView: false, zoomLevel: Math.Round(Math.Clamp(_currentScale, MinZoom, MaxZoom), 2));
            }
        }

        if (_hasDraggedPastThreshold)
        {
            SetTransform(_currentScale, _panStartTranslateX + dx, _panStartTranslateY + dy);
        }
    }

    private void OnViewportMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isPanning || _isMiddleButtonPan) return;
        EndPan();
        e.Handled = true;
    }

    private void OnViewportMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Middle) return;
        if (!_isPanning || !_isMiddleButtonPan) return;
        EndPan();
        e.Handled = true;
    }

    private void OnViewportLostMouseCapture(object sender, MouseEventArgs e)
    {
        if (_isPanning)
        {
            EndPan();
        }
    }

    private void EndPan()
    {
        _isPanning = false;
        _isMiddleButtonPan = false;
        _hasDraggedPastThreshold = false;
        if (ViewportRoot.IsMouseCaptured)
        {
            ViewportRoot.ReleaseMouseCapture();
        }
        UpdateCursor();
    }

    private void UpdateCursor()
    {
        if (_isPanning)
        {
            ViewportRoot.Cursor = Cursors.SizeAll;
            return;
        }

        if (IsCropMode || ImageSource is null)
        {
            ViewportRoot.Cursor = null;
            return;
        }

        ViewportRoot.Cursor = Cursors.Hand;
    }

    private void ApplyFitToView()
    {
        var (imgW, imgH) = GetImageDipSize();
        var viewW = ViewportRoot.ActualWidth;
        var viewH = ViewportRoot.ActualHeight;
        if (imgW <= 0 || imgH <= 0 || !IsFinitePositive(viewW) || !IsFinitePositive(viewH))
        {
            return;
        }

        var fitScale = ComputeFitScale();
        SetTransform(fitScale, (viewW - imgW * fitScale) / 2.0, (viewH - imgH * fitScale) / 2.0);
        ScheduleSyncZoomLevelToFitScale(fitScale);
    }

    private void CenterAtScale(double scale)
    {
        var (imgW, imgH) = GetImageDipSize();
        var viewW = ViewportRoot.ActualWidth;
        var viewH = ViewportRoot.ActualHeight;
        if (imgW <= 0 || imgH <= 0 || !IsFinitePositive(viewW) || !IsFinitePositive(viewH))
        {
            return;
        }

        var clamped = Math.Clamp(IsFinitePositive(scale) ? scale : 1.0, MinZoom, MaxZoom);
        SetTransform(clamped, (viewW - imgW * clamped) / 2.0, (viewH - imgH * clamped) / 2.0);
    }

    private void ZoomAtPoint(double newScale, Point anchorInViewport)
    {
        var (imgW, imgH) = GetImageDipSize();
        if (imgW <= 0 || imgH <= 0) return;

        var oldScale = IsFinitePositive(_currentScale) ? _currentScale : ComputeFitScale();
        if (!IsFinitePositive(oldScale)) oldScale = 1.0;

        var clampedScale = Math.Clamp(newScale, MinZoom, MaxZoom);
        if (!IsFinitePositive(clampedScale)) return;

        var localX = (anchorInViewport.X - _translateX) / oldScale;
        var localY = (anchorInViewport.Y - _translateY) / oldScale;

        var newTranslateX = anchorInViewport.X - localX * clampedScale;
        var newTranslateY = anchorInViewport.Y - localY * clampedScale;

        SetTransform(clampedScale, newTranslateX, newTranslateY);
    }

    private double ComputeFitScale()
    {
        var (imgW, imgH) = GetImageDipSize();
        var viewW = ViewportRoot.ActualWidth;
        var viewH = ViewportRoot.ActualHeight;
        if (imgW <= 0 || imgH <= 0 || !IsFinitePositive(viewW) || !IsFinitePositive(viewH))
        {
            return 1.0;
        }

        var availW = Math.Max(1.0, viewW - FitPadding * 2.0);
        var availH = Math.Max(1.0, viewH - FitPadding * 2.0);
        var scale = Math.Min(availW / imgW, availH / imgH);
        if (!IsFinitePositive(scale))
        {
            return 1.0;
        }

        // Allow fit mode to shrink below MinZoom for oversized images in small panes while capping extreme zoom
        return Math.Clamp(scale, 0.05, MaxZoom);
    }

    private void SetTransform(double scale, double translateX, double translateY)
    {
        if (!IsFinitePositive(scale) ||
            double.IsNaN(translateX) || double.IsInfinity(translateX) ||
            double.IsNaN(translateY) || double.IsInfinity(translateY))
        {
            return;
        }

        _currentScale = scale;
        _translateX = translateX;
        _translateY = translateY;

        ZoomScaleTransform.ScaleX = scale;
        ZoomScaleTransform.ScaleY = scale;
        PanTranslateTransform.X = translateX;
        PanTranslateTransform.Y = translateY;
        CropOverlayElement.DisplayScale = scale;
    }

    private void SetDependencyState(bool isFitToView, double zoomLevel)
    {
        _isUpdatingDependencyProperties = true;
        try
        {
            if (IsFitToView != isFitToView)
            {
                IsFitToView = isFitToView;
            }

            if (IsFinitePositive(zoomLevel) && Math.Abs(ZoomLevel - zoomLevel) > 0.0001)
            {
                ZoomLevel = zoomLevel;
            }
        }
        finally
        {
            _isUpdatingDependencyProperties = false;
        }
    }

    private void ScheduleSyncZoomLevelToFitScale(double fitScale)
    {
        var rounded = Math.Round(Math.Clamp(fitScale, MinZoom, MaxZoom), 2);
        Dispatcher.BeginInvoke(DispatcherPriority.DataBind, () =>
        {
            if (!IsLoaded || !IsFitToView || ImageSource is null) return;
            SetDependencyState(isFitToView: true, zoomLevel: rounded);
        });
    }

    private (double Width, double Height) GetImageDipSize()
    {
        if (ImageSource is null) return (0, 0);
        var w = ImageSource.Width;
        var h = ImageSource.Height;
        if (!IsFinitePositive(w) || !IsFinitePositive(h))
        {
            return (0, 0);
        }
        return (w, h);
    }

    private static bool IsFinitePositive(double value)
        => !double.IsNaN(value) && !double.IsInfinity(value) && value > 0;
}
