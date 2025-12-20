using System;
using System.Runtime.InteropServices;

namespace DayflowSharp.Services.Platform
{
    public static class WindowsIdleService
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }

        [DllImport("user32.dll")]
        private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        [DllImport("kernel32.dll")]
        private static extern uint GetTickCount();

        public static int GetIdleSeconds()
        {
            if (!OperatingSystem.IsWindows())
            {
                return 0;
            }

            var lastInput = new LASTINPUTINFO
            {
                cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>(),
            };

            if (!GetLastInputInfo(ref lastInput))
            {
                return 0;
            }

            var tickCount = GetTickCount();
            var elapsed = tickCount - lastInput.dwTime;
            return (int)(elapsed / 1000);
        }

        public static bool IsIdle(int thresholdSeconds)
        {
            return GetIdleSeconds() >= Math.Max(0, thresholdSeconds);
        }
    }
}
