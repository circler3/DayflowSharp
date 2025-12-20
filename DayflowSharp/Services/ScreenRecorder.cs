using OpenCvSharp;
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Runtime.InteropServices;

namespace DayflowSharp.Services
{
    public class ScreenRecorder : IDisposable
    {
        private readonly string _outputDir;
        private readonly double _fps;
        private readonly int _chunkDurationSeconds;
        private readonly Func<bool> _isIdle;
        public Action<DateTime>? OnIdleDeleted { get; set; }
        private Thread? _thread;
        private volatile bool _running;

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
            var intervalMs = (int)Math.Round(1000.0 / _fps);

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
                                // Initialize writer based on first frame size
                                var size = bmp.Size;
                                currentFilename = Path.Combine(_outputDir, $"chunk_{DateTime.Now:yyyyMMdd_HHmmss}.mp4");
                                // Use lowercase 'mp4v' (0x7634706d) to avoid FFMPEG warning about 'MP4V' not being supported in mp4 container
                                writer = new VideoWriter(currentFilename, new FourCC(0x7634706d), _fps, new OpenCvSharp.Size(size.Width, size.Height));
                                chunkStart = DateTime.UtcNow;
                                Logger.Info($"Started new chunk: {currentFilename}");
                            }

                            // Convert bitmap to Mat (BGR)
                            var mat = BitmapToMat(bmp);
                            writer?.Write(mat);
                            mat.Dispose();

                            // Check chunk duration
                            var elapsed = (DateTime.UtcNow - chunkStart).TotalSeconds;
                            if (elapsed >= _chunkDurationSeconds)
                            {
                                // Close current chunk; skip if idle
                                writer?.Release();
                                writer?.Dispose();
                                writer = null;
                                var endTime = DateTime.UtcNow;
                                if (_isIdle() && currentFilename != null)
                                {
                                    try { File.Delete(currentFilename); Logger.Info($"Deleted idle chunk: {currentFilename}"); } catch (Exception ex) { Logger.Warn("Failed to delete idle chunk: " + ex.Message); }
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
                        // Capture failed (e.g. screen locked), wait a bit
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
                    
                    // Handle the last partial chunk
                    if (currentFilename != null && File.Exists(currentFilename))
                    {
                        var info = new FileInfo(currentFilename);
                        // If file is too small (e.g. < 5 seconds or < 100KB), delete it to avoid noise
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
                            // Save it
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

        public Action<string, DateTime, DateTime>? OnChunkSaved { get; set; }
    }
}
