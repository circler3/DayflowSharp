using System;
using System.Collections.Generic;
using System.IO;
using OpenCvSharp;

namespace DayflowSharp.Services
{
    public static class VideoFrameExtractor
    {
        // Extract a single representative frame (middle) and return as JPEG bytes.
        public static byte[]? ExtractKeyFrameJpegBytes(string videoPath)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(videoPath) || !File.Exists(videoPath))
                {
                    Logger.Warn($"ExtractKeyFrameJpegBytes: video not found: {videoPath}");
                    return null;
                }

                using var cap = new VideoCapture(videoPath);
                if (!cap.IsOpened())
                {
                    Logger.Warn($"ExtractKeyFrameJpegBytes: failed to open video: {videoPath}");
                    return null;
                }

                var totalFrames = (int)cap.FrameCount;
                if (totalFrames <= 0)
                {
                    Logger.Warn($"ExtractKeyFrameJpegBytes: video has no frames: {videoPath}");
                    return null;
                }

                var frameIdx = totalFrames / 2;
                if (frameIdx < 0) frameIdx = 0;
                if (frameIdx >= totalFrames) frameIdx = totalFrames - 1;

                cap.Set(VideoCaptureProperties.PosFrames, frameIdx);
                using var mat = new Mat();
                if (!cap.Read(mat) || mat.Empty())
                {
                    return null;
                }

                return Cv2.ImEncode(".jpg", mat, out var bytes) ? bytes : null;
            }
            catch (Exception ex)
            {
                Logger.Error("ExtractKeyFrameJpegBytes failed: " + ex.Message);
                return null;
            }
        }

        // Extract evenly spaced frames and return as JPEG base64 strings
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

                using var cap = new VideoCapture(videoPath);
                if (!cap.IsOpened())
                {
                    Logger.Warn($"ExtractFramesBase64: failed to open video: {videoPath}");
                    return results;
                }

                var totalFrames = (int)cap.FrameCount;
                if (totalFrames <= 0)
                {
                    Logger.Warn($"ExtractFramesBase64: video has no frames: {videoPath}");
                    return results;
                }

                // if fewer frames than requested, reduce numFrames
                var framesToExtract = Math.Min(numFrames, totalFrames);
                var indices = new List<int>();
                for (int i = 0; i < framesToExtract; i++)
                {
                    int idx = (int)Math.Floor(i * (double)totalFrames / Math.Max(1, framesToExtract - 1));
                    // clamp
                    if (idx < 0) idx = 0;
                    if (idx >= totalFrames) idx = totalFrames - 1;
                    indices.Add(idx);
                }

                foreach (var frameIdx in indices)
                {
                    cap.Set(VideoCaptureProperties.PosFrames, frameIdx);
                    using var mat = new Mat();
                    if (!cap.Read(mat) || mat.Empty())
                    {
                        continue;
                    }

                    // encode to jpg
                    if (Cv2.ImEncode(".jpg", mat, out var bytes))
                    {
                        var b64 = Convert.ToBase64String(bytes);
                        results.Add(b64);
                    }
                }

                Logger.Info($"ExtractFramesBase64: extracted {results.Count} frames from {Path.GetFileName(videoPath)}");
            }
            catch (Exception ex)
            {
                Logger.Error("ExtractFramesBase64 failed: " + ex.Message);
            }

            return results;
        }
    }
}
