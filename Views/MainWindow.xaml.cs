using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using BetterScan.ViewModels;

namespace BetterScan.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;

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
