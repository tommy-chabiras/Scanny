using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using BetterScan.ViewModels;

namespace BetterScan.Views;

public partial class MainWindow : Window
{
    private const int WmDeviceChange = 0x0219;
    private const int DbtDevNodesChanged = 0x0007;
    private const int DbtDeviceArrival = 0x8000;
    private const int DbtDeviceRemoveComplete = 0x8004;

    private readonly MainViewModel _viewModel;
    private readonly DispatcherTimer _deviceChangeDebounceTimer;
    private HwndSource? _hwndSource;
    private Point? _pageDragStartPoint;
    private PageItemViewModel? _dragSourcePage;
    private int _dragOriginalIndex = -1;
    private int _dragCurrentIndex = -1;
    private Point _dragPointerOffset;
    private bool _isDraggingPage;
    private PageDragAdorner? _dragAdorner;
    private ListBoxItem? _draggedContainer;
    private ScrollViewer? _pagesScrollViewer;
    private double _dragAdornerHeight;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = _viewModel;

        _deviceChangeDebounceTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(1200)
        };
        _deviceChangeDebounceTimer.Tick += (_, _) =>
        {
            _deviceChangeDebounceTimer.Stop();
            _ = _viewModel.RefreshScannersSilentlyAsync();
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var handle = new WindowInteropHelper(this).Handle;
        _hwndSource = HwndSource.FromHwnd(handle);
        _hwndSource?.AddHook(WndProc);
    }

    protected override void OnClosed(EventArgs e)
    {
        _deviceChangeDebounceTimer.Stop();
        _hwndSource?.RemoveHook(WndProc);
        _hwndSource = null;
        base.OnClosed(e);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmDeviceChange)
        {
            var eventType = wParam.ToInt32();
            if (eventType is DbtDevNodesChanged or DbtDeviceArrival or DbtDeviceRemoveComplete)
            {
                _deviceChangeDebounceTimer.Stop();
                _deviceChangeDebounceTimer.Start();
            }
        }
        return IntPtr.Zero;
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Escape cancels live page drag first
        if (e.Key == Key.Escape && _isDraggingPage)
        {
            CancelLivePageDrag();
            e.Handled = true;
            return;
        }

        // Ctrl+S -> Export Multi-Page PDF
        if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (_viewModel.ExportPdfCommand.CanExecute(null))
            {
                _viewModel.ExportPdfCommand.Execute(null);
            }
            e.Handled = true;
            return;
        }

        // Skip Undo/Redo shortcuts when focused inside a text input
        var focused = Keyboard.FocusedElement;
        if (focused is not (TextBoxBase or PasswordBox))
        {
            if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (_viewModel.UndoCommand.CanExecute(null))
                {
                    _viewModel.UndoCommand.Execute(null);
                }
                e.Handled = true;
                return;
            }

            if ((e.Key == Key.Y && Keyboard.Modifiers == ModifierKeys.Control) ||
                (e.Key == Key.Z && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)))
            {
                if (_viewModel.RedoCommand.CanExecute(null))
                {
                    _viewModel.RedoCommand.Execute(null);
                }
                e.Handled = true;
                return;
            }
        }

        // Escape cancels crop mode
        if (e.Key == Key.Escape && _viewModel.IsCropMode)
        {
            _viewModel.CancelCropCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // Skip single-key shortcuts if user is typing in an input control or navigating a dropdown/slider
        if (focused is TextBoxBase or PasswordBox or ComboBox or ComboBoxItem)
        {
            return;
        }

        if (e.Key == Key.R && Keyboard.Modifiers == ModifierKeys.None)
        {
            if (_viewModel.RotateRightCommand.CanExecute(null))
            {
                _viewModel.RotateRightCommand.Execute(null);
            }
            e.Handled = true;
            return;
        }

        if (e.Key == Key.R && Keyboard.Modifiers == ModifierKeys.Shift)
        {
            if (_viewModel.RotateLeftCommand.CanExecute(null))
            {
                _viewModel.RotateLeftCommand.Execute(null);
            }
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Delete && Keyboard.Modifiers == ModifierKeys.None)
        {
            if (_viewModel.RemovePageCommand.CanExecute(null))
            {
                _viewModel.RemovePageCommand.Execute(null);
            }
            e.Handled = true;
            return;
        }

        if (focused is Slider)
        {
            return;
        }

        if (e.Key == Key.Left && Keyboard.Modifiers == ModifierKeys.None)
        {
            _viewModel.SelectPreviousPage();
            e.Handled = true;
        }
        else if (e.Key == Key.Right && Keyboard.Modifiers == ModifierKeys.None)
        {
            _viewModel.SelectNextPage();
            e.Handled = true;
        }
    }

    private void OnPageItemPreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListBoxItem { DataContext: PageItemViewModel page })
        {
            PagesListBox.SelectedItem = page;
        }
    }

    private void OnPageMenuButtonClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { ContextMenu: { } menu } button)
        {
            menu.PlacementTarget = button;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
            e.Handled = true;
        }
    }

    private void OnExportMenuButtonClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { ContextMenu: { } menu } button)
        {
            menu.PlacementTarget = button;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
            e.Handled = true;
        }
    }

    private void OnPagesListPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject source)
        {
            ResetPageDragState();
            return;
        }

        // Do not start drag-and-drop when interacting with overlay buttons (3-dot menu / trash)
        if (FindAncestor<ButtonBase>(source) is not null)
        {
            ResetPageDragState();
            return;
        }

        var item = FindAncestor<ListBoxItem>(source);
        if (item?.DataContext is PageItemViewModel page)
        {
            PagesListBox.SelectedItem = page;
            _pageDragStartPoint = e.GetPosition(PagesListBox);
            _dragSourcePage = page;
            _dragOriginalIndex = _viewModel.Pages.IndexOf(page);
            _dragCurrentIndex = _dragOriginalIndex;
            _dragPointerOffset = e.GetPosition(item);
            _draggedContainer = item;
            e.Handled = true;
        }
        else
        {
            ResetPageDragState();
        }
    }

    private void OnPagesListPreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_dragSourcePage is null || _pageDragStartPoint is null || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        e.Handled = true;

        var currentPos = e.GetPosition(PagesListBox);

        if (!_isDraggingPage)
        {
            var diff = currentPos - _pageDragStartPoint.Value;
            if (Math.Abs(diff.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(diff.Y) < SystemParameters.MinimumVerticalDragDistance)
            {
                return;
            }

            StartLivePageDrag();
        }

        if (!_isDraggingPage)
        {
            return;
        }

        UpdateLivePageDrag(currentPos);
    }

    private void StartLivePageDrag()
    {
        if (_dragSourcePage is null || _draggedContainer is null || _dragOriginalIndex < 0)
        {
            ResetPageDragState();
            return;
        }

        var adornerLayer = AdornerLayer.GetAdornerLayer(PagesListBox);
        if (adornerLayer is null)
        {
            ResetPageDragState();
            return;
        }

        _isDraggingPage = true;
        _pagesScrollViewer ??= FindVisualChild<ScrollViewer>(PagesListBox);

        var width = Math.Max(40, _draggedContainer.ActualWidth);
        _dragAdornerHeight = Math.Max(40, _draggedContainer.ActualHeight);

        _dragAdorner = new PageDragAdorner(PagesListBox, _draggedContainer, width, _dragAdornerHeight);
        adornerLayer.Add(_dragAdorner);

        _draggedContainer.Opacity = 0.25;
        PagesListBox.CaptureMouse();
    }

    private void UpdateLivePageDrag(Point posInListBox)
    {
        if (_dragSourcePage is null || _dragAdorner is null)
        {
            return;
        }

        var left = posInListBox.X - _dragPointerOffset.X;
        var maxTop = Math.Max(0, PagesListBox.ActualHeight - _dragAdornerHeight + 6);
        var top = Math.Clamp(posInListBox.Y - _dragPointerOffset.Y, -6, maxTop);
        _dragAdorner.UpdatePosition(left, top);

        // Auto-scroll near the left/right edges
        if (_pagesScrollViewer is not null)
        {
            const double edgeThreshold = 36;
            const double scrollStep = 14;
            if (posInListBox.X < edgeThreshold)
            {
                _pagesScrollViewer.ScrollToHorizontalOffset(Math.Max(0, _pagesScrollViewer.HorizontalOffset - scrollStep));
            }
            else if (posInListBox.X > PagesListBox.ActualWidth - edgeThreshold)
            {
                _pagesScrollViewer.ScrollToHorizontalOffset(
                    Math.Min(_pagesScrollViewer.ScrollableWidth, _pagesScrollViewer.HorizontalOffset + scrollStep));
            }
        }

        // Compute target index from sibling ListBoxItem horizontal midpoints
        var targetIndex = ComputeDropTargetIndex(posInListBox.X);
        if (targetIndex != _dragCurrentIndex)
        {
            if (_draggedContainer is not null)
            {
                _draggedContainer.Opacity = 1.0;
            }

            _viewModel.MovePageLive(_dragSourcePage, targetIndex);
            _dragCurrentIndex = _viewModel.Pages.IndexOf(_dragSourcePage);

            PagesListBox.UpdateLayout();
            if (!ReferenceEquals(PagesListBox.SelectedItem, _dragSourcePage))
            {
                PagesListBox.SelectedItem = _dragSourcePage;
            }
            _draggedContainer = PagesListBox.ItemContainerGenerator.ContainerFromIndex(_dragCurrentIndex) as ListBoxItem;
            if (_draggedContainer is not null)
            {
                _draggedContainer.Opacity = 0.25;
            }
        }
    }

    private int ComputeDropTargetIndex(double cursorX)
    {
        var count = _viewModel.Pages.Count;
        if (count <= 1) return 0;

        var target = 0;
        for (var i = 0; i < count; i++)
        {
            var page = _viewModel.Pages[i];
            if (ReferenceEquals(page, _dragSourcePage))
            {
                continue;
            }

            if (PagesListBox.ItemContainerGenerator.ContainerFromIndex(i) is not ListBoxItem item)
            {
                continue;
            }

            var itemTopLeft = item.TranslatePoint(new Point(0, 0), PagesListBox);
            var midX = itemTopLeft.X + (item.ActualWidth / 2.0);
            if (cursorX > midX)
            {
                target++;
            }
        }

        return Math.Clamp(target, 0, count - 1);
    }

    private void OnPagesListPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_isDraggingPage)
        {
            CompleteLivePageDrag();
            e.Handled = true;
        }
        else
        {
            ResetPageDragState();
        }
    }

    private void OnPagesListLostMouseCapture(object sender, MouseEventArgs e)
    {
        if (_isDraggingPage)
        {
            CompleteLivePageDrag();
        }
    }

    private void CompleteLivePageDrag()
    {
        var origIndex = _dragOriginalIndex;
        var finalIndex = _dragCurrentIndex;
        TeardownDragAdorner();
        ResetPageDragState();

        if (origIndex != finalIndex && origIndex >= 0 && finalIndex >= 0)
        {
            _viewModel.CommitPageMove(origIndex, finalIndex);
        }
    }

    private void CancelLivePageDrag()
    {
        var page = _dragSourcePage;
        var origIndex = _dragOriginalIndex;
        TeardownDragAdorner();
        ResetPageDragState();

        if (page is not null && origIndex >= 0)
        {
            _viewModel.MovePageLive(page, origIndex);
        }
    }

    private void TeardownDragAdorner()
    {
        _isDraggingPage = false;

        if (PagesListBox.IsMouseCaptured)
        {
            PagesListBox.ReleaseMouseCapture();
        }

        if (_dragAdorner is not null)
        {
            AdornerLayer.GetAdornerLayer(PagesListBox)?.Remove(_dragAdorner);
            _dragAdorner = null;
        }

        if (_draggedContainer is not null)
        {
            _draggedContainer.Opacity = 1.0;
            _draggedContainer = null;
        }
    }

    private void ResetPageDragState()
    {
        _pageDragStartPoint = null;
        _dragSourcePage = null;
        _dragOriginalIndex = -1;
        _dragCurrentIndex = -1;
        _draggedContainer = null;
        _isDraggingPage = false;
    }

    private static T? FindVisualChild<T>(DependencyObject? parent) where T : DependencyObject
    {
        if (parent is null) return null;
        var count = VisualTreeHelper.GetChildrenCount(parent);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match)
            {
                return match;
            }
            var result = FindVisualChild<T>(child);
            if (result is not null)
            {
                return result;
            }
        }
        return null;
    }

    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match)
            {
                return match;
            }
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }

    private void OnWindowDragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
        e.Handled = true;
    }

    private async void OnWindowDrop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            await _viewModel.ImportDroppedFilesAsync(files);
        }
    }
}
