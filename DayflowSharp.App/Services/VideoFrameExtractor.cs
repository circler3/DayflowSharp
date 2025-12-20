using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;

namespace DayflowSharp.Services.Media
{
    public static class VideoFrameExtractor
    {
        // Cross-platform-ish implementation using ffmpeg/ffprobe on PATH.
        // Returns JPEG frames as base64 strings (without data: prefix).
        public static List<string> ExtractFramesBase64(string videoPath, int numFrames = 3)
        {
            var results = new List<string>();

            try
            {
                if (string.IsNullOrWhiteSpace(videoPath) || !File.Exists(videoPath))
                {
                    Logger.Warn($"ExtractFramesBase64: video not found: {videoPath}");
                    return results;
                }

                var durationSeconds = TryGetDurationSeconds(videoPath);
                var timestamps = GetSampleTimestamps(durationSeconds, numFrames);
                if (timestamps.Count == 0)
                {
                    timestamps.Add(0);
                }

                var tempDir = Path.Combine(Path.GetTempPath(), "DayflowSharp", "frames", Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(tempDir);

                try
                {
                    foreach (var t in timestamps)
                    {
                        var outPath = Path.Combine(tempDir, $"frame_{t.ToString("0.###", CultureInfo.InvariantCulture).Replace('.', '_')}.jpg");
                        if (!TryExtractSingleFrame(videoPath, t, outPath))
                        {
                            continue;
                        }

                        if (!File.Exists(outPath))
                        {
                            continue;
                        }

                        var bytes = File.ReadAllBytes(outPath);
                        if (bytes.Length == 0)
                        {
                            continue;
                        }

                        results.Add(Convert.ToBase64String(bytes));
                    }
                }
                finally
                {
                    try { Directory.Delete(tempDir, recursive: true); } catch { }
                }

                Logger.Info($"ExtractFramesBase64: extracted {results.Count} frames from {Path.GetFileName(videoPath)}");
            }
            catch (Exception ex)
            {
                Logger.Error("ExtractFramesBase64 failed: " + ex.Message);
            }

            return results;
        }

        private static List<double> GetSampleTimestamps(double? durationSeconds, int numFrames)
        {
            var count = Math.Max(1, numFrames);

            // If we don't know duration, just take the first frame.
            if (!durationSeconds.HasValue || durationSeconds.Value <= 0.5)
            {
                return new List<double> { 0 };
            }

            var d = durationSeconds.Value;

            if (count == 1)
            {
                return new List<double> { Math.Min(1.0, d * 0.1) };
            }

            // Similar intent to WPF version (first/middle/last-ish), but in time domain.
            var points = new List<double>();
            for (int i = 0; i < count; i++)
            {
                var fraction = i / (double)(count - 1);
                var t = d * fraction;
                // Avoid exact end-of-file which can fail to decode.
                t = Math.Min(Math.Max(0, t), Math.Max(0, d - 0.25));
                points.Add(t);
            }

            // De-dup timestamps that collapse due to short videos.
            return points.Distinct().ToList();
        }

        private static double? TryGetDurationSeconds(string videoPath)
        {
            try
            {
                var output = RunProcessCaptureStdout(
                    fileName: "ffprobe",
                    arguments: $"-v error -show_entries format=duration -of default=noprint_wrappers=1:nokey=1 \"{videoPath}\"",
                    timeoutMs: 8000);

                if (string.IsNullOrWhiteSpace(output))
                {
                    return null;
                }

                var line = output
                    .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .FirstOrDefault();

                if (line == null)
                {
                    return null;
                }

                if (double.TryParse(line.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds))
                {
                    return seconds;
                }

                return null;
            }
            catch
            {
                return null;
            }
        }

        private static bool TryExtractSingleFrame(string videoPath, double timestampSeconds, string outJpegPath)
        {
            try
            {
                // -ss before -i is faster; -q:v controls JPEG quality (lower is better).
                var ts = timestampSeconds.ToString("0.###", CultureInfo.InvariantCulture);

                // Note: Use -y to overwrite if somehow exists.
                var args = $"-hide_banner -loglevel error -y -ss {ts} -i \"{videoPath}\" -frames:v 1 -q:v 4 \"{outJpegPath}\"";

                var exit = RunProcessWait(
                    fileName: "ffmpeg",
                    arguments: args,
                    timeoutMs: 20_000);

                return exit == 0;
            }
            catch
            {
                return false;
            }
        }

        private static int RunProcessWait(string fileName, string arguments, int timeoutMs)
        {
            using var p = new Process();
            p.StartInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };

            try
            {
                if (!p.Start())
                {
                    return -1;
                }
            }
            catch (Exception ex)
            {
                Logger.Warn($"VideoFrameExtractor: failed to start '{fileName}': {ex.Message}");
                return -1;
            }

            if (!p.WaitForExit(timeoutMs))
            {
                try { p.Kill(entireProcessTree: true); } catch { }
                return -1;
            }

            return p.ExitCode;
        }

        private static string? RunProcessCaptureStdout(string fileName, string arguments, int timeoutMs)
        {
            using var p = new Process();
            p.StartInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };

            try
            {
                if (!p.Start())
                {
                    return null;
                }
            }
            catch
            {
                return null;
            }

            if (!p.WaitForExit(timeoutMs))
            {
                try { p.Kill(entireProcessTree: true); } catch { }
                return null;
            }

            try
            {
                return p.StandardOutput.ReadToEnd();
            }
            catch
            {
                return null;
            }
        }
    }
}
