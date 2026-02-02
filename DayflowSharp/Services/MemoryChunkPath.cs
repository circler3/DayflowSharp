namespace DayflowSharp.Services
{
    internal static class MemoryChunkPath
    {
        public const string Prefix = "memimg://";

        public static bool IsMemoryPath(string? path)
        {
            return !string.IsNullOrWhiteSpace(path) && path!.StartsWith(Prefix, System.StringComparison.OrdinalIgnoreCase);
        }

        public static bool TryExtractId(string? path, out string id)
        {
            id = string.Empty;
            if (string.IsNullOrWhiteSpace(path)) return false;
            if (!path!.StartsWith(Prefix, System.StringComparison.OrdinalIgnoreCase)) return false;
            id = path.Substring(Prefix.Length);
            return !string.IsNullOrWhiteSpace(id);
        }
    }
}
