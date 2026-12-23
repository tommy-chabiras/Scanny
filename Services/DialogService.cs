using System.Windows;
using Microsoft.Win32;

namespace BetterScan.Services;

public sealed class DialogService : IDialogService
{
    public IReadOnlyList<string> PickImages(bool allowMultiple)
    {
        var dialog = new OpenFileDialog
        {
            Title = allowMultiple
                ? "Select Test Images to Simulate Batch Scan"
                : "Select a Test Image to Simulate Scan",
            Filter = "Image Files (*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff)|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff|PNG Images (*.png)|*.png|JPEG Images (*.jpg;*.jpeg)|*.jpg;*.jpeg|All Files (*.*)|*.*",
            Multiselect = allowMultiple,
            CheckFileExists = true
        };

        return dialog.ShowDialog() == true ? dialog.FileNames : Array.Empty<string>();
    }

    public string? PickPdfSavePath(string defaultFileName)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export Multi-Page PDF",
            Filter = "PDF Document (*.pdf)|*.pdf",
            DefaultExt = ".pdf",
            FileName = defaultFileName,
            AddExtension = true,
            OverwritePrompt = true
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public void ShowError(string title, string message)
        => MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Error);

    public void ShowInfo(string title, string message)
        => MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Information);

    public bool Confirm(string title, string message)
        => MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
}
