namespace DayflowSharp.Services
{
    public interface IFileDialogService
    {
        string? PickSaveFile(string defaultFileName, string defaultExt, string filter);
        string? PickOpenFile(string defaultExt, string filter);
    }

    public sealed class WpfFileDialogService : IFileDialogService
    {
        public string? PickSaveFile(string defaultFileName, string defaultExt, string filter)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                FileName = defaultFileName,
                DefaultExt = defaultExt,
                Filter = filter
            };

            return dlg.ShowDialog() == true ? dlg.FileName : null;
        }

        public string? PickOpenFile(string defaultExt, string filter)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                DefaultExt = defaultExt,
                Filter = filter
            };

            return dlg.ShowDialog() == true ? dlg.FileName : null;
        }
    }
}
