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
                if (MemoryChunkPath.TryExtractId(path, out var id))
                {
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


                // Only memory-backed paths are supported now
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

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
