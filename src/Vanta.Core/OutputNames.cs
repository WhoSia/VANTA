namespace Vanta.Core;

// Name suggestions are advisory; Encoder/OutputStaging still enforce
// non-overwriting publication independently.
public static class OutputNames
{
    private const int MaxSuffix = 10000;
    // One NTFS name holds 255 characters. Reserve the extension and the longest
    // collision suffix so a long source stem still has a legal output name.
    private const int MaxFileNameLength = 255;
    private const int ExtensionLength = 4;
    private const int LongestSuffixLength = 6;

    public static string Suggest(string input, ISet<string>? reserved = null, string? destinationDirectory = null)
    {
        var (source, stem) = Resolve(input, destinationDirectory);
        // Caller reservations arrive in whatever spelling they were recorded in
        // (case, '.' segments); normalize them before comparing candidate paths.
        var known = reserved is null ? null
            : new HashSet<string>(reserved.Select(Path.GetFullPath), StringComparer.OrdinalIgnoreCase);
        string output = Find(source, stem, known, 1, out _);
        reserved?.Add(output);
        return output;
    }

    // A single, synchronous planning pass owns its reservations and cursors.
    // A name observed occupied is not reconsidered until a new pass. Newly
    // occupied names are still checked immediately before each suggestion.
    public sealed class Allocator
    {
        private readonly HashSet<string> reserved;
        private readonly Dictionary<string, int> next = new(StringComparer.OrdinalIgnoreCase);
        private readonly string? destinationDirectory;

        public Allocator(IEnumerable<string> reservedPaths, string? destinationDirectory = null)
        {
            reserved = new(reservedPaths.Select(Path.GetFullPath), StringComparer.OrdinalIgnoreCase);
            this.destinationDirectory = destinationDirectory;
        }

        public string Suggest(string input)
        {
            var (source, stem) = Resolve(input, destinationDirectory);
            string output = Find(source, stem, reserved, next.GetValueOrDefault(stem, 1), out int after);
            next[stem] = after;
            return output;
        }
    }

    private static (string Source, string Stem) Resolve(string input, string? destinationDirectory)
    {
        string source = Path.GetFullPath(input);
        string directory = destinationDirectory is null
            ? Path.GetDirectoryName(source)! : Path.GetFullPath(destinationDirectory);
        if (!Directory.Exists(directory))
            throw new DirectoryNotFoundException(directory);
        return (source, Path.Combine(directory, Fit(Path.GetFileNameWithoutExtension(source) + "_vanta")));
    }

    // A long source name is shortened before the first filesystem call, so an
    // oversized component fails at planning instead of after a full encode.
    private static string Fit(string stem)
    {
        int limit = MaxFileNameLength - ExtensionLength - LongestSuffixLength;
        if (stem.Length <= limit)
            return stem;
        int length = limit;
        // Never cut a surrogate pair in half; an unpaired surrogate is not a
        // legal Windows file name.
        if (char.IsHighSurrogate(stem[length - 1]))
            length--;
        return stem[..length];
    }

    // A dangling link is neither a file nor a directory, yet publishing onto it
    // would replace it. Its presence means the name is taken.
    private static bool Occupied(string path) =>
        File.Exists(path) || Directory.Exists(path) || new FileInfo(path).LinkTarget is not null;

    private static string Find(string source, string stem, ISet<string>? reserved, int start, out int after)
    {
        for (int i = start; i <= MaxSuffix; i++)
        {
            string path = stem + (i == 1 ? "" : $"_{i}") + ".mp4";
            // In-memory rejection before the filesystem calls.
            if (string.Equals(path, source, StringComparison.OrdinalIgnoreCase) ||
                reserved?.Contains(path) == true || Occupied(path))
                continue;
            reserved?.Add(path);
            after = i + 1;
            return path;
        }
        after = MaxSuffix + 1;
        throw new IOException("No available output filename.");
    }
}
