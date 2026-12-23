namespace BetterScan.Services;

public interface IDialogService
{
    IReadOnlyList<string> PickImages(bool allowMultiple);
    string? PickPdfSavePath(string defaultFileName);
    void ShowError(string title, string message);
    void ShowInfo(string title, string message);
    bool Confirm(string title, string message);
}
