using System;

namespace DayflowSharp.Services
{
    public interface IMemoryMediaStore
    {
        string AddMp4(byte[] mp4Bytes, byte[][] jpegFrames, DateTime startUtc, DateTime endUtc);
        string AddFrames(byte[][] jpegFrames, DateTime startUtc, DateTime endUtc);
        bool TryGetMp4(string id, out byte[] mp4Bytes);
        bool TryGetJpegFrames(string id, out byte[][] jpegFrames);
        bool Contains(string id);
        bool Delete(string id);
        (int Items, long TotalBytes) GetStats();
        void Cleanup(int maxKeepMinutes, int maxMegabytes);
    }
}
