namespace DayflowSharp.Services
{
    public interface IDialogService
    {
        void ShowInfo(string message, string title = "提示");
        void ShowError(string message, string title = "错误");
        bool Confirm(string message, string title = "确认");
    }

    public sealed class WpfDialogService : IDialogService
    {
        public void ShowInfo(string message, string title = "提示")
        {
            System.Windows.MessageBox.Show(message, title, System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
        }

        public void ShowError(string message, string title = "错误")
        {
            System.Windows.MessageBox.Show(message, title, System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
        }

        public bool Confirm(string message, string title = "确认")
        {
            return System.Windows.MessageBox.Show(message, title, System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning) == System.Windows.MessageBoxResult.Yes;
        }
    }
}
