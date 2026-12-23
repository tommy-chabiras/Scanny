using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using BetterScan.ViewModels;

namespace BetterScan.Views;

public partial class MainWindow : Window
{
    private const string PageDragFormat = "BetterScan.PageItem";

    private readonly MainViewModel _viewModel;
    private Point? _pageDragStartPoint;
    private PageItemViewModel? _dragSourcePage;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = _viewModel;
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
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

        // Escape cancels crop mode
        if (e.Key == Key.Escape && _viewModel.IsCropMode)
        {
            _viewModel.CancelCropCommand.Execute(null);
            e.Handled = true;
            return;
        }

        // Skip single-key shortcuts if user is typing in an input control or navigating a dropdown/slider
        var focused = Keyboard.FocusedElement;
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
            _pageDragStartPoint = e.GetPosition(PagesListBox);
            _dragSourcePage = page;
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

        var currentPos = e.GetPosition(PagesListBox);
        var diff = currentPos - _pageDragStartPoint.Value;

        if (Math.Abs(diff.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(diff.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        var pageToDrag = _dragSourcePage;
        ResetPageDragState();

        var data = new DataObject(PageDragFormat, pageToDrag);
        DragDrop.DoDragDrop(PagesListBox, data, DragDropEffects.Move);
    }

    private void OnPagesListPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        ResetPageDragState();
    }

    private void OnPagesListPreviewDragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(PageDragFormat))
        {
            e.Effects = DragDropEffects.Move;
            e.Handled = true;
        }
        else if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
        }
    }

    private void OnPagesListDrop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(PageDragFormat))
        {
            // Allow external DataFormats.FileDrop to bubble to OnWindowDrop
            return;
        }

        if (e.Data.GetData(PageDragFormat) is PageItemViewModel sourcePage &&
            e.OriginalSource is DependencyObject targetObj)
        {
            var targetItem = FindAncestor<ListBoxItem>(targetObj);
            if (targetItem?.DataContext is PageItemViewModel targetPage)
            {
                _viewModel.MovePage(sourcePage, targetPage);
            }
        }

        e.Handled = true;
    }

    private void ResetPageDragState()
    {
        _pageDragStartPoint = null;
        _dragSourcePage = null;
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
