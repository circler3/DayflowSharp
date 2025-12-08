using System;
using System.Runtime.InteropServices;

namespace DayflowSharp.Services
{
    public static class IdleService
    {
        [StructLayout(LayoutKind.Sequential)]
        struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }

        [DllImport("user32.dll")]
        static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        [DllImport("kernel32.dll")]
        static extern uint GetTickCount();

        public static int GetIdleSeconds()
        {
            LASTINPUTINFO lastInput = new LASTINPUTINFO();
            lastInput.cbSize = (uint)Marshal.SizeOf(lastInput);
            if (!GetLastInputInfo(ref lastInput))
            {
                return 0;
            }
            uint tickCount = GetTickCount();
            uint elapsed = tickCount - lastInput.dwTime;
            return (int)(elapsed / 1000);
        }

        public static bool IsIdle(int thresholdSeconds)
        {
            return GetIdleSeconds() >= Math.Max(0, thresholdSeconds);
        }
    }
}
