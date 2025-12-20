using System;
using System.Diagnostics;

namespace DayflowSharp.Services
{
    public interface IAppLifetimeService
    {
        void Shutdown();
        void RestartAndShutdown();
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
    }
}
