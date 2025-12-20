using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using DayflowSharp.Services.UI;
using DayflowSharp.Avalonia.Views;

namespace DayflowSharp.Avalonia.Services;

public class AvaloniaFileDialogService : IFileDialogService
{
    private readonly Func<Window?> _getWindow;

    public AvaloniaFileDialogService(Func<Window?> getWindow)
    {
        _getWindow = getWindow;
    }

    public async Task<string?> PickSaveDatabasePathAsync(string suggestedFileName)
    {
        var window = _getWindow();
        if (window == null) return null;

        var file = await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = suggestedFileName,
            DefaultExtension = "db",
            FileTypeChoices = new[]
            {
                new FilePickerFileType("Database") { Patterns = new[] { "*.db" } }
            }
        });

        return file?.TryGetLocalPath();
    }

    public async Task<string?> PickOpenDatabasePathAsync()
    {
        var window = _getWindow();
        if (window == null) return null;

        var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Database") { Patterns = new[] { "*.db" } }
            }
        });

        return files?.FirstOrDefault()?.TryGetLocalPath();
    }
}

public class AvaloniaUserDialogService : IUserDialogService
{
    private readonly Func<Window?> _getWindow;

    public AvaloniaUserDialogService(Func<Window?> getWindow)
    {
        _getWindow = getWindow;
    }

    public async Task ShowInfoAsync(string message, string? title = null)
    {
        await MessageBoxWindow.ShowAsync(_getWindow(), title ?? "提示", message, MessageBoxButtons.Ok);
    }

    public async Task ShowErrorAsync(string message, string? title = null)
    {
        await MessageBoxWindow.ShowAsync(_getWindow(), title ?? "错误", message, MessageBoxButtons.Ok);
    }

    public async Task<bool> ConfirmAsync(string message, string? title = null)
    {
        var result = await MessageBoxWindow.ShowAsync(_getWindow(), title ?? "确认", message, MessageBoxButtons.YesNo);
        return result == MessageBoxResult.Yes;
    }
}

public class AvaloniaAppLifetimeService : IAppLifetimeService
{
    public Task RestartAsync()
    {
        var path = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(path))
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        return Task.CompletedTask;
    }

    public void Shutdown()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Shutdown();
        }
    }
}
