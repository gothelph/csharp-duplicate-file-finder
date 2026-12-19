using System.Globalization;
using System.Security.Cryptography;
using System.Text;

Console.OutputEncoding = Encoding.UTF8;
if (args.Length == 0 || args[0] is "--help" or "-h")
{
    Console.WriteLine("dotnet run -- <папка> [--min-bytes N]");
    return args.Length == 0 ? 2 : 0;
}

try
{
    var minimum = ReadMinimum(args);
    var folder = Path.GetFullPath(args[0]);
    var groups = FindDuplicates(folder, minimum);
    if (groups.Count == 0)
        Console.WriteLine("Дубликатов нет.");

    foreach (var group in groups)
    {
        Console.WriteLine($"{group.Size} байт, копий: {group.Paths.Count}, SHA-256: {group.Digest}");
        foreach (var path in group.Paths)
            Console.WriteLine($"  {path}");
    }
    return 0;
}
catch (Exception error) when (error is ArgumentException or FormatException or IOException
                              or UnauthorizedAccessException or CryptographicException)
{
    Console.Error.WriteLine($"Ошибка проверки папки: {error.Message}");
    return 1;
}

static long ReadMinimum(string[] arguments)
{
    if (arguments.Length == 1)
        return 1;
    if (arguments.Length == 3 && arguments[1] == "--min-bytes" &&
        long.TryParse(arguments[2], NumberStyles.None, CultureInfo.InvariantCulture, out var value))
        return value;
    throw new FormatException("Ожидается необязательный параметр --min-bytes с целым числом от нуля.");
}

static List<DuplicateGroup> FindDuplicates(string folder, long minimum)
{
    var options = new EnumerationOptions
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = false,
        AttributesToSkip = FileAttributes.ReparsePoint
    };
    var bySize = new Dictionary<long, List<FileInfo>>();
    foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", options))
    {
        var size = file.Length;
        if (size < minimum)
            continue;
        if (!bySize.TryGetValue(size, out var candidates))
            bySize[size] = candidates = [];
        candidates.Add(file);
    }

    var groups = new List<DuplicateGroup>();
    foreach (var (size, candidates) in bySize.OrderByDescending(pair => pair.Key))
    {
        if (candidates.Count < 2)
            continue;

        var byDigest = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var file in candidates)
        {
            using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length != size)
                throw new IOException($"Размер файла изменился во время проверки: {file.FullName}");
            var digest = Convert.ToHexString(SHA256.HashData(stream));
            if (!byDigest.TryGetValue(digest, out var names))
                byDigest[digest] = names = [];
            names.Add(Path.GetRelativePath(folder, file.FullName));
        }

        foreach (var (digest, names) in byDigest)
        {
            if (names.Count < 2)
                continue;
            names.Sort(StringComparer.Ordinal);
            groups.Add(new DuplicateGroup(size, digest, names));
        }
    }
    return groups;
}

sealed record DuplicateGroup(long Size, string Digest, List<string> Paths);
