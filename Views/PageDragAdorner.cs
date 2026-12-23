using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace BetterScan.Views;

public sealed class PageDragAdorner : Adorner
{
    private readonly Border _preview;
    private double _left;
    private double _top;

    public PageDragAdorner(UIElement adornedElement, UIElement draggedVisual, double width, double height)
        : base(adornedElement)
    {
        IsHitTestVisible = false;

        _preview = new Border
        {
            Width = width,
            Height = height,
            CornerRadius = new CornerRadius(7),
            Opacity = 0.92,
            IsHitTestVisible = false,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new ScaleTransform(1.03, 1.03),
            Background = new VisualBrush(draggedVisual)
            {
                Stretch = Stretch.Fill,
                AlignmentX = AlignmentX.Center,
                AlignmentY = AlignmentY.Center
            },
            Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 16,
                ShadowDepth = 4,
                Opacity = 0.35
            }
        };

        AddVisualChild(_preview);
        AddLogicalChild(_preview);
    }

    public void UpdatePosition(double left, double top)
    {
        if (Math.Abs(_left - left) < 0.01 && Math.Abs(_top - top) < 0.01) return;
        _left = left;
        _top = top;
        InvalidateArrange();
        InvalidateVisual();
        (Parent as AdornerLayer)?.Update(AdornedElement);
    }

    protected override int VisualChildrenCount => 1;

    protected override Visual GetVisualChild(int index)
    {
        if (index != 0) throw new ArgumentOutOfRangeException(nameof(index));
        return _preview;
    }

    protected override Size MeasureOverride(Size constraint)
    {
        _preview.Measure(constraint);
        return _preview.DesiredSize;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _preview.Arrange(new Rect(_left, _top, _preview.Width, _preview.Height));
        return finalSize;
    }
}
