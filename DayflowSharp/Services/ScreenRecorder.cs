using OpenCvSharp;
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Runtime.InteropServices;
using DayflowSharp.Services;

namespace DayflowSharp.Services
{
    public class ScreenRecorder : IDisposable
    {
        private readonly string _outputDir;
        private readonly double _fps;
        private readonly int _chunkDurationSeconds;
        private readonly Func<bool> _isIdle;
        private readonly IMemoryMediaStore? _memory;
        private readonly bool _storeFramesInMemory;
        private readonly int _memImgRepresentativeFrameCount;
        public Action<DateTimeOffset>? OnIdleDeleted { get; set; }
        public Action<string, DateTimeOffset, DateTimeOffset>? OnChunkSaved { get; set; }  // Deprecated
        public Action<string, DateTimeOffset, DateTimeOffset, string?, string?>? OnChunkSavedWithInfo { get; set; }
        private Thread? _thread;
        private volatile bool _running;

        public ScreenRecorder(
            string outputDir,
            double fps,
            int chunkDurationSeconds,
            Func<bool> isIdle,
            IMemoryMediaStore? memory = null,
            bool storeFramesInMemory = false,
            int memImgRepresentativeFrameCount = 3)
        {
            _outputDir = outputDir;
            _memory = memory;
            _storeFramesInMemory = storeFramesInMemory;
            _memImgRepresentativeFrameCount = Math.Clamp(memImgRepresentativeFrameCount, 1, 3);

            if (!_storeFramesInMemory)
            {
                Directory.CreateDirectory(_outputDir);
            }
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
            Logger.Info($"ScreenRecorder started. Output: {_outputDir}, fps={_fps}, chunkSeconds={_chunkDurationSeconds}");
        }

        public void Stop()
        {
            _running = false;
            _thread?.Join();
            Logger.Info("ScreenRecorder stopped.");
        }

        private void Loop()
        {
            VideoWriter? writer = null;
            DateTimeOffset chunkStart = DateTimeOffset.UtcNow;
            string? currentFilename = null;

            bool chunkStarted = false;

            byte[]? firstFrameJpeg = null;
            byte[]? middleFrameJpeg = null;
            byte[]? lastFrameJpeg = null;
            bool middleCaptured = false;

            WindowHelper.WindowInfo? chunkStartWindowInfo = null;

            var intervalMs = (int)Math.Round(1000.0 / _fps);

            try
            {
                while (_running)
                {
                    var frameStart = DateTime.UtcNow;

                    using var bmp = CapturePrimaryScreen();
                    if (bmp == null)
                    {
                        Thread.Sleep(Math.Max(250, intervalMs));
                        continue;
                    }

                    try
                    {
                        if (_storeFramesInMemory)
                        {
                            // Start chunk at first successfully captured frame.
                            if (!chunkStarted)
                            {
                                chunkStart = DateTimeOffset.UtcNow;
                                chunkStarted = true;
                                chunkStartWindowInfo = WindowHelper.GetForegroundWindowInfo();
                                Logger.Info($"Started new memimg chunk: start={chunkStart:O}");
                            }

                            var elapsedMem = (DateTimeOffset.UtcNow - chunkStart).TotalSeconds;
                            try
                            {
                                using var ms = new MemoryStream();
                                bmp.Save(ms, ImageFormat.Jpeg);
                                var jpeg = ms.ToArray();

                                if (_memImgRepresentativeFrameCount >= 2)
                                {
                                    firstFrameJpeg ??= jpeg;
                                }

                                // Always keep a fallback 'last' frame until we have the desired mid frame.
                                // For 1-frame mode, this is only used when the chunk is flushed early.
                                lastFrameJpeg = jpeg;

                                if (_memImgRepresentativeFrameCount == 3)
                                {
                                    if (!middleCaptured && elapsedMem >= (_chunkDurationSeconds / 2.0))
                                    {
                                        middleFrameJpeg = jpeg;
                                        middleCaptured = true;
                                    }
                                }
                                else if (_memImgRepresentativeFrameCount == 1)
                                {
                                    if (!middleCaptured && elapsedMem >= (_chunkDurationSeconds / 2.0))
                                    {
                                        middleFrameJpeg = jpeg;
                                        middleCaptured = true;
                                        // Release the fallback 'last' once we got the preferred frame.
                                        lastFrameJpeg = null;
                                    }
                                }
                            }
                            catch { }

                            if (elapsedMem >= _chunkDurationSeconds)
                            {
                                var endTime = DateTimeOffset.UtcNow;
                                if (_isIdle())
                                {
                                    Logger.Info($"Skipped idle memimg chunk: start={chunkStart:O}, end={endTime:O}");
                                    firstFrameJpeg = null;
                                    middleFrameJpeg = null;
                                    lastFrameJpeg = null;
                                    middleCaptured = false;
                                    chunkStarted = false;
                                    OnIdleDeleted?.Invoke(DateTimeOffset.UtcNow);
                                }
                                else
                                {
                                    if (_memory == null)
                                    {
                                        Logger.Error("ScreenRecorder: memory store is null but StoreFramesInMemory is enabled.");
                                    }
                                    else
                                    {
                                        var frames = new System.Collections.Generic.List<byte[]>(3);
                                        if (_memImgRepresentativeFrameCount <= 1)
                                        {
                                            var single = middleFrameJpeg ?? lastFrameJpeg ?? firstFrameJpeg;
                                            if (single != null) frames.Add(single);
                                        }
                                        else if (_memImgRepresentativeFrameCount == 2)
                                        {
                                            if (firstFrameJpeg != null) frames.Add(firstFrameJpeg);
                                            if (lastFrameJpeg != null && !ReferenceEquals(lastFrameJpeg, firstFrameJpeg)) frames.Add(lastFrameJpeg);
                                        }
                                        else
                                        {
                                            if (firstFrameJpeg != null) frames.Add(firstFrameJpeg);
                                            if (middleFrameJpeg != null && !ReferenceEquals(middleFrameJpeg, firstFrameJpeg)) frames.Add(middleFrameJpeg);
                                            if (lastFrameJpeg != null && !ReferenceEquals(lastFrameJpeg, middleFrameJpeg) && !ReferenceEquals(lastFrameJpeg, firstFrameJpeg)) frames.Add(lastFrameJpeg);
                                        }

                                        if (frames.Count > 0)
                                        {
                                            var id = _memory.AddFrames(frames.ToArray(), chunkStart, endTime); // Adaptor for memory store
                                            OnChunkSaved?.Invoke($"memimg://{id}", chunkStart, endTime);
                                            OnChunkSavedWithInfo?.Invoke($"memimg://{id}", chunkStart, endTime, chunkStartWindowInfo?.Title, chunkStartWindowInfo?.ProcessName);
                                            Logger.Info($"Chunk saved (memimg): memimg://{id}, frames={frames.Count}, start={chunkStart:O}, end={endTime:O}");
                                        }
                                        else
                                        {
                                            Logger.Warn($"Memimg chunk had no frames; skipped. start={chunkStart:O}, end={endTime:O}");
                                        }
                                    }

                                    firstFrameJpeg = null;
                                    middleFrameJpeg = null;
                                    lastFrameJpeg = null;
                                    middleCaptured = false;
                                    chunkStarted = false;
                                }
                            }
                        }
                        else
                        {
                            if (writer == null)
                            {
                                var size = bmp.Size;
                                currentFilename = Path.Combine(_outputDir, $"chunk_{DateTime.Now:yyyyMMdd_HHmmss}.mp4");
                                // Use lowercase 'mp4v' (0x7634706d) to avoid FFMPEG warning about 'MP4V' not being supported in mp4 container
                                writer = new VideoWriter(currentFilename, new FourCC(0x7634706d), _fps, new OpenCvSharp.Size(size.Width, size.Height));
                                chunkStart = DateTimeOffset.UtcNow;
                                chunkStartWindowInfo = WindowHelper.GetForegroundWindowInfo();
                                Logger.Info($"Started new chunk: {currentFilename}");
                            }

                            var mat = BitmapToMat(bmp);
                            writer?.Write(mat);
                            mat.Dispose();

                            var elapsed = (DateTimeOffset.UtcNow - chunkStart).TotalSeconds;
                            if (elapsed >= _chunkDurationSeconds)
                            {
                                writer?.Release();
                                writer?.Dispose();
                                writer = null;
                                var endTime = DateTimeOffset.UtcNow;
                                if (_isIdle() && currentFilename != null)
                                {
                                    try { File.Delete(currentFilename); Logger.Info($"Deleted idle chunk: {currentFilename}"); }
                                    catch (Exception ex) { Logger.Warn("Failed to delete idle chunk: " + ex.Message); }
                                    OnIdleDeleted?.Invoke(DateTimeOffset.UtcNow);
                                }
                                else if (currentFilename != null)
                                {
                                    Logger.Info($"Chunk saved: {currentFilename}");
                                    OnChunkSaved?.Invoke(currentFilename, chunkStart, endTime);
                                    OnChunkSavedWithInfo?.Invoke(currentFilename, chunkStart, endTime, chunkStartWindowInfo?.Title, chunkStartWindowInfo?.ProcessName);
                                }
                                currentFilename = null;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Logger.Error("Error while writing frame: " + ex.Message);
                    }

                    var frameElapsedMs = (int)(DateTimeOffset.UtcNow - frameStart).TotalMilliseconds;
                    var sleep = intervalMs - frameElapsedMs;
                    if (sleep > 0) Thread.Sleep(sleep);
                }
            }
            finally
            {
                try
                {
                    writer?.Release();
                    writer?.Dispose();
                }
                catch { }

                if (_storeFramesInMemory)
                {
                    var duration = (DateTimeOffset.UtcNow - chunkStart).TotalSeconds;
                    if (chunkStarted && duration >= 5 && !_isIdle() && _memory != null)
                    {
                        var frames = new System.Collections.Generic.List<byte[]>(3);
                        if (_memImgRepresentativeFrameCount <= 1)
                        {
                            var single = middleFrameJpeg ?? lastFrameJpeg ?? firstFrameJpeg;
                            if (single != null) frames.Add(single);
                        }
                        else if (_memImgRepresentativeFrameCount == 2)
                        {
                            if (firstFrameJpeg != null) frames.Add(firstFrameJpeg);
                            if (lastFrameJpeg != null && !ReferenceEquals(lastFrameJpeg, firstFrameJpeg)) frames.Add(lastFrameJpeg);
                        }
                        else
                        {
                            if (firstFrameJpeg != null) frames.Add(firstFrameJpeg);
                            if (middleFrameJpeg != null && !ReferenceEquals(middleFrameJpeg, firstFrameJpeg)) frames.Add(middleFrameJpeg);
                            if (lastFrameJpeg != null && !ReferenceEquals(lastFrameJpeg, middleFrameJpeg) && !ReferenceEquals(lastFrameJpeg, firstFrameJpeg)) frames.Add(lastFrameJpeg);
                        }

                        if (frames.Count > 0)
                        {
                            var endTime = DateTimeOffset.UtcNow;
                            var id = _memory.AddFrames(frames.ToArray(), chunkStart.UtcDateTime, endTime.UtcDateTime);
                            OnChunkSaved?.Invoke($"memimg://{id}", chunkStart, endTime);
                            OnChunkSavedWithInfo?.Invoke($"memimg://{id}", chunkStart, endTime, chunkStartWindowInfo?.Title, chunkStartWindowInfo?.ProcessName);
                            Logger.Info($"Chunk saved on stop (memimg): memimg://{id}, frames={frames.Count}, start={chunkStart:O}, end={endTime:O}");
                        }
                    }
                    else if (chunkStarted)
                    {
                        Logger.Info($"Skipped memimg chunk on stop: duration={duration:F1}s, idle={_isIdle()}.");
                    }
                }
                else
                {
                    if (currentFilename != null && File.Exists(currentFilename))
                    {
                        var info = new FileInfo(currentFilename);
                        var duration = (DateTime.UtcNow - chunkStart).TotalSeconds;
                        if (duration < 5 || info.Length < 1024 * 10)
                        {
                            try
                            {
                                File.Delete(currentFilename);
                                Logger.Info($"Deleted short/empty chunk on stop: {currentFilename} ({duration:F1}s)");
                            }
                            catch { }
                        }
                        else
                        {
                            var endTime = DateTime.UtcNow;
                            OnChunkSaved?.Invoke(currentFilename, chunkStart, endTime);
                            OnChunkSavedWithInfo?.Invoke(currentFilename, chunkStart, endTime, chunkStartWindowInfo?.Title, chunkStartWindowInfo?.ProcessName);
                        }
                    }
                }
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

        private static Mat BitmapToMat(Bitmap bmp)
        {
            var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
            var data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            try
            {
                var mat = new Mat(bmp.Height, bmp.Width, MatType.CV_8UC3);
                int srcStride = data.Stride;
                int dstStride = (int)mat.Step();
                int widthBytes = bmp.Width * 3;
                var row = new byte[widthBytes];
                for (int y = 0; y < bmp.Height; y++)
                {
                    IntPtr srcPtr = IntPtr.Add(data.Scan0, y * srcStride);
                    IntPtr dstPtr = IntPtr.Add(mat.Data, y * dstStride);
                    Marshal.Copy(srcPtr, row, 0, widthBytes);
                    Marshal.Copy(row, 0, dstPtr, widthBytes);
                }
                return mat;
            }
            finally
            {
                bmp.UnlockBits(data);
            }
        }

        public void Dispose()
        {
            Stop();
        }

    }
}
