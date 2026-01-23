using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Diagnostics;

namespace DayflowSharp.Services
{
    public static class WindowHelper
    {
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        public record WindowInfo(string Title, string ProcessName);

        public static WindowInfo GetForegroundWindowInfo()
        {
            try
            {
                var hWnd = GetForegroundWindow();
                if (hWnd == IntPtr.Zero) return new WindowInfo("", "");

                const int nChars = 256;
                var sb = new StringBuilder(nChars);
                if (GetWindowText(hWnd, sb, nChars) > 0)
                {
                    var title = sb.ToString();
                    uint pid;
                    GetWindowThreadProcessId(hWnd, out pid);
                    
                    string processName = "";
                    try
                    {
                        using var proc = Process.GetProcessById((int)pid);
                        processName = proc.ProcessName;
                    }
                    catch { }

                    return new WindowInfo(title, processName);
                }
            }
            catch (Exception ex)
            {
                // ignore
            }
            return new WindowInfo("", "");
        }
    }
}
