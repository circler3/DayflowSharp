using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;

namespace DayflowSharp.Services
{
    public class ScreenRecorder : IDisposable
    {
        private readonly IMemoryMediaStore _memoryStore;
        private readonly double _fps;
        private readonly int _chunkDurationSeconds;
        private readonly Func<bool> _isIdle;
        public Action<DateTimeOffset>? OnIdleDeleted { get; set; }
        public Action<string, DateTimeOffset, DateTimeOffset>? OnChunkSaved { get; set; }
        public Action<string, DateTimeOffset, DateTimeOffset, string?, string?>? OnChunkSavedWithInfo { get; set; }
        private Thread? _thread;
        private volatile bool _running;

        public ScreenRecorder(IMemoryMediaStore memoryStore, double fps, int chunkDurationSeconds, Func<bool> isIdle)
        {
            _memoryStore = memoryStore ?? throw new ArgumentNullException(nameof(memoryStore));
            _fps = fps;
            _chunkDurationSeconds = chunkDurationSeconds;
            _isIdle = isIdle;
        }

        public void Start()
        {
            if (_running) return;
            _running = true;
            _thread = new Thread(Loop) { IsBackground = true };
            _thread.Start();
            Logger.Info($"ScreenRecorder started. fps={_fps}, chunkSeconds={_chunkDurationSeconds}");
        }

        public void Stop()
        {
            _running = false;
            _thread?.Join();
            Logger.Info("ScreenRecorder stopped.");
        }

        private void Loop()
        {
            List<byte[]>? chunkFrames = null;
            DateTimeOffset chunkStart = DateTimeOffset.Now;
            WindowHelper.WindowInfo? chunkWindow = null;
            var intervalMs = _fps <= 0 ? 1000 : (int)Math.Round(1000.0 / _fps);

            try
            {
                while (_running)
                {
                    var frameStart = DateTime.Now;
                    using var bmp = CapturePrimaryScreen();
                    if (bmp == null)
                    {
                        Thread.Sleep(Math.Max(250, intervalMs));
                        continue;
                    }

                    if (chunkFrames == null)
                    {
                        chunkFrames = new List<byte[]>();
                        chunkStart = DateTimeOffset.Now;
                        chunkWindow = WindowHelper.GetForegroundWindowInfo();
                    }

                    var frameBytes = EncodeJpeg(bmp);
                    if (frameBytes != null && frameBytes.Length > 0)
                    {
                        chunkFrames.Add(frameBytes);
                    }

                    if (chunkFrames.Count > 0 && (DateTimeOffset.Now - chunkStart).TotalSeconds >= _chunkDurationSeconds)
                    {
                        FinalizeChunk(chunkFrames, chunkStart, chunkWindow);
                        chunkFrames = null;
                        chunkWindow = null;
                    }

                    var frameElapsedMs = (int)(DateTimeOffset.Now - frameStart).TotalMilliseconds;
                    var sleep = intervalMs - frameElapsedMs;
                    if (sleep > 0) Thread.Sleep(sleep);
                }
            }
            finally
            {
                if (chunkFrames != null && chunkFrames.Count > 0)
                {
                    FinalizeChunk(chunkFrames, chunkStart, chunkWindow);
                }
            }
        }

        private void FinalizeChunk(List<byte[]> frames, DateTimeOffset chunkStart, WindowHelper.WindowInfo? windowInfo)
        {
            if (frames.Count == 0) return;

            var endTime = DateTimeOffset.Now;

            if (_isIdle())
            {
                OnIdleDeleted?.Invoke(endTime);
                return;
            }

            var frameArray = frames.ToArray();
            frames.Clear();

            try
            {
                var id = _memoryStore.AddFrames(frameArray, chunkStart, endTime);
                if (!string.IsNullOrWhiteSpace(id))
                {
                    var path = MemoryChunkPath.Prefix + id;
                    Logger.Info($"Chunk saved: {path}");
                    OnChunkSaved?.Invoke(path, chunkStart, endTime);
                    OnChunkSavedWithInfo?.Invoke(path, chunkStart, endTime, windowInfo?.Title, windowInfo?.ProcessName);
                }
            }
            catch (Exception ex)
            {
                Logger.Error($"Failed to store chunk in memory: {ex.Message}");
            }
        }

        private static byte[]? EncodeJpeg(Bitmap bmp)
        {
            try
            {
                using var ms = new MemoryStream();
                bmp.Save(ms, ImageFormat.Jpeg);
                return ms.ToArray();
            }
            catch (Exception ex)
            {
                Logger.Warn($"Failed to encode frame: {ex.Message}");
                return null;
            }
        }

        private static Bitmap? CapturePrimaryScreen()
        {
            try
            {
                var screen = System.Windows.Forms.Screen.PrimaryScreen;
                if (screen == null || screen.Bounds.Width <= 0 || screen.Bounds.Height <= 0) return null;

                var bmp = new Bitmap(screen.Bounds.Width, screen.Bounds.Height, PixelFormat.Format24bppRgb);
                using var g = Graphics.FromImage(bmp);
                g.CopyFromScreen(screen.Bounds.Left, screen.Bounds.Top, 0, 0, screen.Bounds.Size);
                return bmp;
            }
            catch (Exception ex)
            {
                Logger.Error("CapturePrimaryScreen failed: " + ex.Message);
                return null;
            }
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
