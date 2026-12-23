using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace BetterScan.Views;

/// <summary>
/// Attached behavior that forwards MouseWheel events from controls such as ListBox
/// to their parent element when the control has no scrollable vertical content
/// (or is already at its top/bottom scroll boundary).
/// </summary>
public static class ScrollBubbling
{
    public static readonly DependencyProperty BubbleMouseWheelProperty =
        DependencyProperty.RegisterAttached(
            "BubbleMouseWheel",
            typeof(bool),
            typeof(ScrollBubbling),
            new PropertyMetadata(false, OnBubbleMouseWheelChanged));

    public static bool GetBubbleMouseWheel(DependencyObject obj) =>
        (bool)obj.GetValue(BubbleMouseWheelProperty);

    public static void SetBubbleMouseWheel(DependencyObject obj, bool value) =>
        obj.SetValue(BubbleMouseWheelProperty, value);

    public static void RegisterGlobalHandlers()
    {
        EventManager.RegisterClassHandler(
            typeof(ComboBox),
            UIElement.PreviewMouseWheelEvent,
            new MouseWheelEventHandler(OnComboBoxPreviewMouseWheel));
    }

    private static void OnComboBoxPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || e.Delta == 0 || sender is not ComboBox comboBox || comboBox.IsDropDownOpen)
        {
            return;
        }

        e.Handled = true;

        var parent = FindParentUIElement(comboBox);
        if (parent is null)
        {
            return;
        }

        var args = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
        {
            RoutedEvent = UIElement.MouseWheelEvent,
            Source = sender
        };

        parent.RaiseEvent(args);
    }

    private static void OnBubbleMouseWheelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement element)
        {
            return;
        }

        element.PreviewMouseWheel -= OnPreviewMouseWheel;

        if (e.NewValue is true)
        {
            element.PreviewMouseWheel += OnPreviewMouseWheel;
        }
    }

    private static void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || e.Delta == 0 || sender is not UIElement element)
        {
            return;
        }

        var innerScrollViewer = FindInnerScrollViewer(e.OriginalSource as DependencyObject, element);
        if (innerScrollViewer is not null && CanScrollVertically(innerScrollViewer, e.Delta))
        {
            return;
        }

        var parent = FindParentUIElement(element);
        if (parent is null)
        {
            return;
        }

        e.Handled = true;

        var args = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
        {
            RoutedEvent = UIElement.MouseWheelEvent,
            Source = sender
        };

        parent.RaiseEvent(args);
    }

    private static bool CanScrollVertically(ScrollViewer scrollViewer, int delta)
    {
        if (scrollViewer.VerticalScrollBarVisibility == ScrollBarVisibility.Disabled)
        {
            return false;
        }

        const double epsilon = 0.5;
        if (scrollViewer.ScrollableHeight <= epsilon)
        {
            return false;
        }

        return delta > 0
            ? scrollViewer.VerticalOffset > epsilon
            : scrollViewer.VerticalOffset < scrollViewer.ScrollableHeight - epsilon;
    }

    private static ScrollViewer? FindInnerScrollViewer(DependencyObject? source, UIElement boundary)
    {
        var current = source;
        while (current is not null)
        {
            if (current is ScrollViewer scrollViewer)
            {
                return scrollViewer;
            }

            if (ReferenceEquals(current, boundary))
            {
                break;
            }

            current = GetParent(current);
        }

        return boundary as ScrollViewer ?? FindDescendantScrollViewer(boundary);
    }

    private static ScrollViewer? FindDescendantScrollViewer(DependencyObject root)
    {
        if (root is not (Visual or Visual3D))
        {
            return null;
        }

        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is ScrollViewer scrollViewer)
            {
                return scrollViewer;
            }

            var match = FindDescendantScrollViewer(child);
            if (match is not null)
            {
                return match;
            }
        }

        return null;
    }

    private static UIElement? FindParentUIElement(DependencyObject start)
    {
        var current = GetParent(start);
        while (current is not null)
        {
            if (current is UIElement uiElement)
            {
                return uiElement;
            }

            current = GetParent(current);
        }

        return null;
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
