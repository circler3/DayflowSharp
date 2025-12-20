using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace DayflowSharp.Avalonia.Views;

public enum MessageBoxButtons
{
    Ok,
    YesNo
}

public enum MessageBoxResult
{
    Ok,
    Yes,
    No
}

public partial class MessageBoxWindow : Window
{
    public MessageBoxWindow()
    {
        InitializeComponent();
    }

    public static async Task<MessageBoxResult> ShowAsync(Window? owner, string title, string message, MessageBoxButtons buttons)
    {
        var window = new MessageBoxWindow();
        var vm = new MessageBoxWindowViewModel(title, message, buttons);
        window.DataContext = vm;

        if (owner != null)
        {
            await window.ShowDialog(owner);
        }
        else
        {
            window.Show();
            await window.ClosedTask();
        }

        return vm.Result;
    }
}

public partial class MessageBoxWindowViewModel : ObservableObject
{
    public MessageBoxWindowViewModel(string title, string message, MessageBoxButtons buttons)
    {
        TitleText = title;
        Message = message;

        IsOkVisible = buttons == MessageBoxButtons.Ok;
        IsYesVisible = buttons == MessageBoxButtons.YesNo;
        IsNoVisible = buttons == MessageBoxButtons.YesNo;
    }

    public string TitleText { get; }
    public string Message { get; }

    public bool IsOkVisible { get; }
    public bool IsYesVisible { get; }
    public bool IsNoVisible { get; }

    public MessageBoxResult Result { get; private set; } = MessageBoxResult.Ok;

    [RelayCommand]
    private void Ok(Window? window)
    {
        Result = MessageBoxResult.Ok;
        window?.Close(Result);
    }

    [RelayCommand]
    private void Yes(Window? window)
    {
        Result = MessageBoxResult.Yes;
        window?.Close(Result);
    }

    [RelayCommand]
    private void No(Window? window)
    {
        Result = MessageBoxResult.No;
        window?.Close(Result);
    }
}

internal static class WindowClosedTaskExtensions
{
    public static Task ClosedTask(this Window window)
    {
        var tcs = new TaskCompletionSource<object?>();
        window.Closed += (_, _) => tcs.TrySetResult(null);
        return tcs.Task;
    }
}
