using Vanta.Core;

internal static class OutputNameAllocatorScreen
{
    internal static void Run(string root)
    {
        static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidDataException(message);
        }
        string dir = Path.Combine(root, "name allocator");
        Directory.CreateDirectory(dir);
        try
        {
            string input = Path.Combine(root, "clip.mp4");
            string input2 = Path.Combine(root, "other folder", "clip.mkv");
            string first = Path.Combine(dir, "clip_vanta.mp4");
            string second = Path.Combine(dir, "clip_vanta_2.mp4");
            string fourth = Path.Combine(dir, "clip_vanta_4.mp4");
            File.WriteAllText(first, "existing");
            Directory.CreateDirectory(second);
            var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { fourth };
            var allocator = new OutputNames.Allocator(reserved, dir);
            var baseline = new HashSet<string>(reserved, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < 128; i++)
            {
                string source = i % 2 == 0 ? input : input2;
                string expected = OutputNames.Suggest(source, baseline, dir);
                Check(allocator.Suggest(source) == expected, "Static filesystem allocation equals baseline");
            }
            Check(reserved.Count == 1 && File.ReadAllText(first) == "existing" && Directory.Exists(second),
                "Allocation neither mutates caller reservations nor touches occupied files");

            var changing = new OutputNames.Allocator([], dir);
            Check(changing.Suggest(input) == Path.Combine(dir, "clip_vanta_3.mp4"), "Initial hole");
            File.WriteAllText(fourth, "late collision");
            File.Delete(first);
            Check(changing.Suggest(input2) == Path.Combine(dir, "clip_vanta_5.mp4"),
                "Same pass skips newly occupied name and does not revisit earlier holes");
            Check(new OutputNames.Allocator([], dir).Suggest(input) == first,
                "Fresh planning pass can reconsider freed names");

            var full = Enumerable.Range(1, 10000).Select(i =>
                Path.Combine(dir, "full_vanta" + (i == 1 ? "" : $"_{i}") + ".mp4"));
            var exhausted = new OutputNames.Allocator(full, dir);
            bool refused = false;
            try { exhausted.Suggest(Path.Combine(root, "full.mp4")); }
            catch (IOException) { refused = true; }
            Check(refused, "Name limit fails closed");
            Check(File.ReadAllText(fourth) == "late collision", "Late collision preserved");

            // A long source stem must still fit one legal Windows file name.
            string longStem = new string('L', 250);
            string longInput = Path.Combine(root, longStem + ".mp4");
            string longSuggestion = OutputNames.Suggest(longInput, null, dir);
            Check(Path.GetFileName(longSuggestion).Length <= 255 &&
                longSuggestion.EndsWith(".mp4", StringComparison.Ordinal) &&
                Path.GetDirectoryName(longSuggestion) == dir,
                "Long source stem is shortened to a legal component");
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { longSuggestion };
            string longSecond = OutputNames.Suggest(longInput, taken, dir);
            Check(longSecond != longSuggestion && Path.GetFileName(longSecond).Length <= 255,
                "Shortened names remain distinct under collision");
            string surrogateStem = new string('L', 244) + "\uD83D\uDE00" + "tail";
            string surrogateName = Path.GetFileName(OutputNames.Suggest(Path.Combine(root, surrogateStem + ".mp4"), null, dir));
            Check(!HasLoneSurrogate(surrogateName) && surrogateName.Length <= 255,
                "Shortening never splits a surrogate pair");

            // Reservations written with '.' segments or different case still occupy the name.
            string plainDir = Path.Combine(root, "name plain");
            Directory.CreateDirectory(plainDir);
            try
            {
                var unnormalized = new HashSet<string>(StringComparer.Ordinal)
                    { Path.Combine(plainDir, ".", "CLIP_VANTA.MP4") };
                string normalized = OutputNames.Suggest(Path.Combine(root, "clip.mp4"), unnormalized, plainDir);
                Check(normalized == Path.Combine(plainDir, "clip_vanta_2.mp4"),
                    "Reserved paths are normalized before comparison");
            }
            finally { Directory.Delete(plainDir, recursive: true); }

            // A dangling link occupies the name even though it is not a file or directory.
            string linkSource = Path.Combine(root, "linked.mp4");
            string linkTarget = Path.Combine(root, "link-vanta-link.mp4");
            try
            {
                File.CreateSymbolicLink(linkTarget, Path.Combine(dir, "absent.mp4"));
                Check(OutputNames.Suggest(linkSource, null, dir) != linkTarget,
                    "Dangling link is rejected before publication");
                File.Delete(linkTarget);
            }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
        }
        finally { Directory.Delete(dir, recursive: true); }
        Console.WriteLine("Output name allocator: 128 baseline matches, collisions, fresh pass and exhaustion passed.");
    }

    private static bool HasLoneSurrogate(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]))
            {
                if (i + 1 >= text.Length || !char.IsLowSurrogate(text[i + 1])) return true;
                i++;
            }
            else if (char.IsLowSurrogate(text[i])) return true;
        }
        return false;
    }
}
