namespace BetterScan.Services;

public interface IDialogService
{
    IReadOnlyList<string> PickImages(bool allowMultiple);
    string? PickPdfSavePath(string defaultFileName);
    string? PickSaveFilePath(string title, string filter, string defaultExt, string defaultFileName);
    string? PickFolder(string title);
    void ShowError(string title, string message);
    void ShowInfo(string title, string message);
    bool Confirm(string title, string message);
}
