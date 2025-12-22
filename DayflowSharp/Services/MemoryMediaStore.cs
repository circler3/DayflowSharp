using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace DayflowSharp.Services
{
    public sealed class MemoryMediaStore : IMemoryMediaStore
    {
        private sealed class Entry
        {
            public required string Id { get; init; }
            public required byte[] Mp4 { get; init; }
            public required byte[][] JpegFrames { get; init; }
            public required DateTime CreatedUtc { get; init; }
            public required DateTime StartUtc { get; init; }
            public required DateTime EndUtc { get; init; }
            public long TotalBytes => (Mp4?.LongLength ?? 0) + (JpegFrames?.Sum(f => (long)(f?.Length ?? 0)) ?? 0);
        }

        private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.OrdinalIgnoreCase);

        public string AddMp4(byte[] mp4Bytes, byte[][] jpegFrames, DateTime startUtc, DateTime endUtc)
        {
            if (mp4Bytes == null) throw new ArgumentNullException(nameof(mp4Bytes));
            jpegFrames ??= Array.Empty<byte[]>();

            var id = Guid.NewGuid().ToString("N");
            var entry = new Entry
            {
                Id = id,
                Mp4 = mp4Bytes,
                JpegFrames = jpegFrames,
                CreatedUtc = DateTime.UtcNow,
                StartUtc = startUtc,
                EndUtc = endUtc
            };

            _entries[id] = entry;
            return id;
        }

        public string AddFrames(byte[][] jpegFrames, DateTime startUtc, DateTime endUtc)
        {
            jpegFrames ??= Array.Empty<byte[]>();
            return AddMp4(Array.Empty<byte>(), jpegFrames, startUtc, endUtc);
        }

        public bool TryGetMp4(string id, out byte[] mp4Bytes)
        {
            mp4Bytes = Array.Empty<byte>();
            if (string.IsNullOrWhiteSpace(id)) return false;
            if (!_entries.TryGetValue(id, out var entry)) return false;
            mp4Bytes = entry.Mp4;
            return true;
        }

        public bool TryGetJpegFrames(string id, out byte[][] jpegFrames)
        {
            jpegFrames = Array.Empty<byte[]>();
            if (string.IsNullOrWhiteSpace(id)) return false;
            if (!_entries.TryGetValue(id, out var entry)) return false;
            jpegFrames = entry.JpegFrames;
            return true;
        }

        public bool Contains(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return false;
            return _entries.ContainsKey(id);
        }

        public bool Delete(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return false;
            return _entries.TryRemove(id, out _);
        }

        public (int Items, long TotalBytes) GetStats()
        {
            var entries = _entries.Values;
            long total = 0;
            foreach (var e in entries) total += e.TotalBytes;
            return (_entries.Count, total);
        }

        public void Cleanup(int maxKeepMinutes, int maxMegabytes)
        {
            try
            {
                var nowUtc = DateTime.UtcNow;

                var before = GetStats();

                // 1) Time-based cleanup
                if (maxKeepMinutes > 0)
                {
                    var cutoff = nowUtc.AddMinutes(-maxKeepMinutes);
                    foreach (var kv in _entries)
                    {
                        if (kv.Value.CreatedUtc < cutoff)
                        {
                            _entries.TryRemove(kv.Key, out _);
                        }
                    }
                }
                else if (maxKeepMinutes == 0)
                {
                    // 0 means keep nothing
                    _entries.Clear();
                    var cleared = before.Items;
                    if (cleared > 0)
                    {
                        Logger.Info($"MemoryMediaStore.Cleanup cleared all: removedItems={cleared}, removedMB={(before.TotalBytes / 1024.0 / 1024.0):F1}");
                    }
                    return;
                }

                // 2) Size-based cleanup
                var maxBytes = maxMegabytes <= 0 ? 0 : (long)maxMegabytes * 1024L * 1024L;
                if (maxBytes == 0)
                {
                    if (maxMegabytes == 0)
                    {
                        _entries.Clear();
                        var cleared = before.Items;
                        if (cleared > 0)
                        {
                            Logger.Info($"MemoryMediaStore.Cleanup cleared all (maxMB=0): removedItems={cleared}, removedMB={(before.TotalBytes / 1024.0 / 1024.0):F1}");
                        }
                    }
                    return;
                }

                var ordered = _entries.Values.OrderBy(e => e.CreatedUtc).ToList();
                long totalBytes = 0;
                foreach (var e in ordered) totalBytes += e.TotalBytes;

                if (totalBytes <= maxBytes) return;

                foreach (var e in ordered)
                {
                    if (totalBytes <= maxBytes) break;
                    if (_entries.TryRemove(e.Id, out var removed))
                    {
                        totalBytes -= removed.TotalBytes;
                    }
                }

                var after = GetStats();
                var removedItems = before.Items - after.Items;
                var removedBytes = before.TotalBytes - after.TotalBytes;
                if (removedItems > 0)
                {
                    Logger.Info($"MemoryMediaStore.Cleanup removedItems={removedItems}, removedMB={(removedBytes / 1024.0 / 1024.0):F1}, remainingItems={after.Items}, remainingMB={(after.TotalBytes / 1024.0 / 1024.0):F1}");
                }
            }
            catch (Exception ex)
            {
                Logger.Warn($"MemoryMediaStore.Cleanup failed: {ex.Message}");
            }
        }
    }
}
