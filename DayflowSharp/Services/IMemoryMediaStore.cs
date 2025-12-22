using System;

namespace DayflowSharp.Services
{
    public interface IMemoryMediaStore
    {
        string AddFrames(byte[][] jpegFrames, DateTime startUtc, DateTime endUtc);
        bool TryGetJpegFrames(string id, out byte[][] jpegFrames);
        bool Contains(string id);
        bool Delete(string id);
        (int Items, long TotalBytes) GetStats();
        void Cleanup(int maxKeepMinutes, int maxMegabytes);
    }
}
