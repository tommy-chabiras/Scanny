using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace BetterScan.Views;

/// <summary>
/// Attached behavior that allows click-and-hold dragging anywhere along a Slider track
/// while preserving normal Thumb drag behavior.
/// </summary>
public static class SliderDragBehavior
{
    public static readonly DependencyProperty EnableTrackDragProperty =
        DependencyProperty.RegisterAttached(
            "EnableTrackDrag",
            typeof(bool),
            typeof(SliderDragBehavior),
            new PropertyMetadata(false, OnEnableTrackDragChanged));

    private static readonly DependencyProperty IsTrackDraggingProperty =
        DependencyProperty.RegisterAttached(
            "IsTrackDragging",
            typeof(bool),
            typeof(SliderDragBehavior),
            new PropertyMetadata(false));

    public static bool GetEnableTrackDrag(DependencyObject obj) =>
        (bool)obj.GetValue(EnableTrackDragProperty);

    public static void SetEnableTrackDrag(DependencyObject obj, bool value) =>
        obj.SetValue(EnableTrackDragProperty, value);

    private static bool GetIsTrackDragging(DependencyObject obj) =>
        (bool)obj.GetValue(IsTrackDraggingProperty);

    private static void SetIsTrackDragging(DependencyObject obj, bool value) =>
        obj.SetValue(IsTrackDraggingProperty, value);

    private static void OnEnableTrackDragChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Slider slider)
        {
            return;
        }

        slider.PreviewMouseLeftButtonDown -= OnPreviewMouseLeftButtonDown;
        slider.PreviewMouseMove -= OnPreviewMouseMove;
        slider.PreviewMouseLeftButtonUp -= OnPreviewMouseLeftButtonUp;
        slider.LostMouseCapture -= OnLostMouseCapture;

        if (e.NewValue is true)
        {
            slider.PreviewMouseLeftButtonDown += OnPreviewMouseLeftButtonDown;
            slider.PreviewMouseMove += OnPreviewMouseMove;
            slider.PreviewMouseLeftButtonUp += OnPreviewMouseLeftButtonUp;
            slider.LostMouseCapture += OnLostMouseCapture;
        }
        else
        {
            SetIsTrackDragging(slider, false);
        }
    }

    private static void OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Slider slider)
        {
            return;
        }

        if (IsInsideThumb(e.OriginalSource as DependencyObject, slider))
        {
            return;
        }

        UpdateValueFromPoint(slider, e.GetPosition(slider));
        SetIsTrackDragging(slider, true);
        slider.Focus();
        slider.CaptureMouse();
        e.Handled = true;
    }

    private static void OnPreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (sender is not Slider slider ||
            !GetIsTrackDragging(slider) ||
            e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        UpdateValueFromPoint(slider, e.GetPosition(slider));
        e.Handled = true;
    }

    private static void OnPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Slider slider || !GetIsTrackDragging(slider))
        {
            return;
        }

        SetIsTrackDragging(slider, false);
        if (slider.IsMouseCaptured)
        {
            slider.ReleaseMouseCapture();
        }

        e.Handled = true;
    }

    private static void OnLostMouseCapture(object sender, MouseEventArgs e)
    {
        if (sender is not Slider slider || !GetIsTrackDragging(slider))
        {
            return;
        }

        SetIsTrackDragging(slider, false);
        if (slider.IsMouseCaptured)
        {
            slider.ReleaseMouseCapture();
        }
    }

    private static void UpdateValueFromPoint(Slider slider, Point position)
    {
        var thumbWidth = 0.0;
        if (slider.Template?.FindName("PART_Track", slider) is Track track && track.Thumb is not null)
        {
            thumbWidth = track.Thumb.ActualWidth;
        }

        var effectiveWidth = slider.ActualWidth - thumbWidth;
        var ratio = effectiveWidth > 0.0
            ? (position.X - (thumbWidth / 2.0)) / effectiveWidth
            : 0.0;

        ratio = Math.Clamp(ratio, 0.0, 1.0);
        if (slider.IsDirectionReversed)
        {
            ratio = 1.0 - ratio;
        }

        var rawValue = slider.Minimum + (ratio * (slider.Maximum - slider.Minimum));
        if (slider.IsSnapToTickEnabled && slider.TickFrequency > 0.0)
        {
            var snapped = slider.Minimum +
                          (Math.Round((rawValue - slider.Minimum) / slider.TickFrequency) * slider.TickFrequency);
            rawValue = Math.Clamp(snapped, slider.Minimum, slider.Maximum);
        }

        slider.Value = rawValue;
    }

    private static bool IsInsideThumb(DependencyObject? source, DependencyObject boundary)
    {
        var current = source;
        while (current is not null)
        {
            if (current is Thumb)
            {
                return true;
            }

            if (ReferenceEquals(current, boundary))
            {
                return false;
            }

            current = GetParent(current);
        }

        return false;
    }

    private static DependencyObject? GetParent(DependencyObject current)
    {
        if (current is Visual or Visual3D)
        {
            var visualParent = VisualTreeHelper.GetParent(current);
            if (visualParent is not null)
            {
                return visualParent;
            }
        }

        return current switch
        {
            FrameworkContentElement fce => fce.Parent,
            FrameworkElement fe => fe.Parent,
            ContentElement ce => ContentOperations.GetParent(ce),
            _ => null
        };
    }
}
