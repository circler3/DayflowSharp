using System;
using System.Collections.Generic;

namespace DayflowSharp.Services
{
    public interface IMemoryMediaStore
    {
        string AddFrames(byte[][] jpegFrames, DateTimeOffset start, DateTimeOffset end);
        bool TryGetJpegFrames(string id, out byte[][] jpegFrames);
        bool Contains(string id);
        bool Delete(string id);
        (int Items, long TotalBytes) GetStats();
        IEnumerable<string> Cleanup(int maxKeepMinutes, int maxMegabytes);
    }
}
