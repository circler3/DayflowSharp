using System;
using System.Diagnostics;
using System.Threading.Tasks;
using DayflowSharp.Services.UI;

namespace DayflowSharp.Services
{
    public class WpfUserDialogService : IUserDialogService
    {
        public Task ShowInfoAsync(string message, string? title = null)
        {
            System.Windows.MessageBox.Show(message, title ?? "提示", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
            return Task.CompletedTask;
        }

        public Task ShowErrorAsync(string message, string? title = null)
        {
            System.Windows.MessageBox.Show(message, title ?? "错误", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            return Task.CompletedTask;
        }

        public Task<bool> ConfirmAsync(string message, string? title = null)
        {
            var result = System.Windows.MessageBox.Show(message, title ?? "确认", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning);
            return Task.FromResult(result == System.Windows.MessageBoxResult.Yes);
        }
    }

    public class WpfFileDialogService : IFileDialogService
    {
        public Task<string?> PickSaveDatabasePathAsync(string suggestedFileName)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                FileName = suggestedFileName,
                DefaultExt = ".db",
                Filter = "Database files (.db)|*.db"
            };

            return Task.FromResult(dlg.ShowDialog() == true ? dlg.FileName : null);
        }

        public Task<string?> PickOpenDatabasePathAsync()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                DefaultExt = ".db",
                Filter = "Database files (.db)|*.db"
            };

            return Task.FromResult(dlg.ShowDialog() == true ? dlg.FileName : null);
        }
    }

    public class WpfAppLifetimeService : IAppLifetimeService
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
            System.Windows.Application.Current.Shutdown();
        }
    }
}
