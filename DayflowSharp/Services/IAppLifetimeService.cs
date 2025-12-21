using System;
using System.Diagnostics;
using System.IO;

namespace DayflowSharp.Services
{
    public interface IAppLifetimeService
    {
        void Shutdown();
        void RestartAndShutdown();
        void OpenFolder(string path);
    }

    public sealed class AppLifetimeService : IAppLifetimeService
    {
        public void Shutdown()
        {
            try { System.Windows.Application.Current.Shutdown(); } catch { }
        }

        public void RestartAndShutdown()
        {
            try
            {
                var exe = Environment.ProcessPath;
                if (!string.IsNullOrWhiteSpace(exe))
                {
                    Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
                }
            }
            catch { }

            Shutdown();
        }

        public void OpenFolder(string path)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(path)) return;
                Directory.CreateDirectory(path);

                Process.Start(new ProcessStartInfo(path)
                {
                    UseShellExecute = true
                });
            }
            catch
            {
                // Ignore; opening Explorer is best-effort.
            }
        }
    }
}
