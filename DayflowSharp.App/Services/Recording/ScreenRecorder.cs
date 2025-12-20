using OpenCvSharp;
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace DayflowSharp.Services.Recording
{
    public sealed class ScreenRecorder : IDisposable
    {
        private readonly string _outputDir;
        private readonly double _fps;
        private readonly int _chunkDurationSeconds;
        private readonly Func<bool> _isIdle;

        private Thread? _thread;
        private volatile bool _running;

        public Action<DateTime>? OnIdleDeleted { get; set; }
        public Action<string, DateTime, DateTime>? OnChunkSaved { get; set; }

        public ScreenRecorder(string outputDir, double fps, int chunkDurationSeconds, Func<bool> isIdle)
        {
            _outputDir = outputDir;
            Directory.CreateDirectory(_outputDir);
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
            DateTime chunkStart = DateTime.UtcNow;
            string? currentFilename = null;

            var safeFps = Math.Max(0.1, _fps);
            var intervalMs = (int)Math.Round(1000.0 / safeFps);

            try
            {
                while (_running)
                {
                    var frameStart = DateTime.UtcNow;

                    using var bmp = CapturePrimaryScreen();
                    if (bmp != null)
                    {
                        try
                        {
                            if (writer == null)
                            {
                                var size = bmp.Size;
                                currentFilename = Path.Combine(_outputDir, $"chunk_{DateTime.Now:yyyyMMdd_HHmmss}.mp4");

                                // Lowercase 'mp4v' (0x7634706d) avoids warnings with mp4 container.
                                writer = new VideoWriter(
                                    currentFilename,
                                    new FourCC(0x7634706d),
                                    safeFps,
                                    new OpenCvSharp.Size(size.Width, size.Height));

                                chunkStart = DateTime.UtcNow;
                                Logger.Info($"Started new chunk: {currentFilename}");
                            }

                            using var mat = BitmapToMat(bmp);
                            writer.Write(mat);

                            var elapsed = (DateTime.UtcNow - chunkStart).TotalSeconds;
                            if (elapsed >= _chunkDurationSeconds)
                            {
                                writer.Release();
                                writer.Dispose();
                                writer = null;

                                var endTime = DateTime.UtcNow;

                                if (_isIdle() && currentFilename != null)
                                {
                                    try
                                    {
                                        File.Delete(currentFilename);
                                        Logger.Info($"Deleted idle chunk: {currentFilename}");
                                    }
                                    catch (Exception ex)
                                    {
                                        Logger.Warn("Failed to delete idle chunk: " + ex.Message);
                                    }

                                    OnIdleDeleted?.Invoke(DateTime.UtcNow);
                                }
                                else if (currentFilename != null)
                                {
                                    Logger.Info($"Chunk saved: {currentFilename}");
                                    OnChunkSaved?.Invoke(currentFilename, chunkStart, endTime);
                                }

                                currentFilename = null;
                            }
                        }
                        catch (Exception ex)
                        {
                            Logger.Error("Error while writing frame: " + ex.Message);
                        }
                    }
                    else
                    {
                        Thread.Sleep(1000);
                    }

                    var frameElapsed = (int)(DateTime.UtcNow - frameStart).TotalMilliseconds;
                    var sleep = Math.Max(0, intervalMs - frameElapsed);
                    Thread.Sleep(sleep);
                }
            }
            finally
            {
                try
                {
                    writer?.Release();
                    writer?.Dispose();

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
                            OnChunkSaved?.Invoke(currentFilename, chunkStart, DateTime.UtcNow);
                        }
                    }
                }
                catch { }
            }
        }

        private static Bitmap? CapturePrimaryScreen()
        {
            try
            {
                if (!OperatingSystem.IsWindows())
                {
                    return null;
                }

                var width = GetSystemMetrics(0);  // SM_CXSCREEN
                var height = GetSystemMetrics(1); // SM_CYSCREEN

                if (width <= 0 || height <= 0)
                {
                    return null;
                }

                var bmp = new Bitmap(width, height, PixelFormat.Format24bppRgb);
                using var g = Graphics.FromImage(bmp);
                g.CopyFromScreen(0, 0, 0, 0, new System.Drawing.Size(width, height));
                return bmp;
            }
            catch (Exception ex)
            {
                Logger.Error("CapturePrimaryScreen failed: " + ex.Message);
                return null;
            }
        }

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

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
