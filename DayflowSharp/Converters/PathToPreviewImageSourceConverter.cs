using System;
using System.Globalization;
using System.IO;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DayflowSharp.Services;

namespace DayflowSharp.Converters
{
    public sealed class PathToPreviewImageSourceConverter : IValueConverter
    {
        public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var path = value as string;
            if (string.IsNullOrWhiteSpace(path)) return null;

            try
            {
                if (path.StartsWith("memimg://", StringComparison.OrdinalIgnoreCase))
                {
                    var id = path.Substring("memimg://".Length);

                    if (System.Windows.Application.Current is not App app) return null;
                    var store = app.Services.GetService(typeof(IMemoryMediaStore)) as IMemoryMediaStore;
                    if (store == null) return null;

                    if (!store.TryGetJpegFrames(id, out var frames) || frames.Length == 0)
                        return null;

                    var idx = frames.Length / 2;
                    if (idx < 0) idx = 0;
                    if (idx >= frames.Length) idx = frames.Length - 1;

                    var bytes = frames[idx];
                    if (bytes == null || bytes.Length == 0) return null;

                    return LoadBitmapFromBytes(bytes);
                }

                // Disk mode: show a keyframe from the file.
                if (!File.Exists(path)) return null;

                var ext = Path.GetExtension(path) ?? string.Empty;
                if (ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".bmp", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".gif", StringComparison.OrdinalIgnoreCase))
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.UriSource = new Uri(path, UriKind.Absolute);
                    bmp.EndInit();
                    bmp.Freeze();
                    return bmp as ImageSource;
                }

                // Treat common video files as video and extract a single JPEG frame.
                if (ext.Equals(".mp4", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".avi", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".mkv", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".mov", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".wmv", StringComparison.OrdinalIgnoreCase))
                {
                    var previewPath = GetPreviewPath(path);

                    // Prefer cached preview image if present.
                    if (!string.IsNullOrWhiteSpace(previewPath) && File.Exists(previewPath))
                    {
                        var bmp = new BitmapImage();
                        bmp.BeginInit();
                        bmp.CacheOption = BitmapCacheOption.OnLoad;
                        bmp.UriSource = new Uri(previewPath, UriKind.Absolute);
                        bmp.EndInit();
                        bmp.Freeze();
                        return bmp as ImageSource;
                    }

                    // Fallback: extract once and best-effort write cache.
                    var bytes = VideoFrameExtractor.ExtractKeyFrameJpegBytes(path);
                    if (bytes == null || bytes.Length == 0) return null;

                    if (!string.IsNullOrWhiteSpace(previewPath))
                    {
                        try
                        {
                            var dir = Path.GetDirectoryName(previewPath);
                            if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);

                            // Avoid rewriting if another thread already created it.
                            if (!File.Exists(previewPath)) File.WriteAllBytes(previewPath, bytes);
                        }
                        catch
                        {
                            // ignore cache write failures
                        }
                    }

                    return LoadBitmapFromBytes(bytes);
                }

                return null;
            }
            catch
            {
                return null;
            }
        }

        private static ImageSource? LoadBitmapFromBytes(byte[] bytes)
        {
            try
            {
                using var ms = new MemoryStream(bytes);
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.StreamSource = ms;
                bmp.EndInit();
                bmp.Freeze();
                return bmp as ImageSource;
            }
            catch
            {
                return null;
            }
        }

        private static string? GetPreviewPath(string videoPath)
        {
            try
            {
                var dir = Path.GetDirectoryName(videoPath);
                var name = Path.GetFileNameWithoutExtension(videoPath);
                if (string.IsNullOrWhiteSpace(dir) || string.IsNullOrWhiteSpace(name)) return null;
                return Path.Combine(dir, name + ".preview.jpg");
            }
            catch
            {
                return null;
            }
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
