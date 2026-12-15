using System.Globalization;
using System.Text;
using System.Text.Json;

return Cli.Run(args);

enum Category { Policy, Discovery, Task }

sealed class CliException(string message) : Exception(message);

readonly record struct Totals(long Before, long After)
{
    public long Delta => checked(After - Before);

    public decimal? Percent => Before == 0
        ? null
        : Math.Round((decimal)Delta * 100m / Before, 2, MidpointRounding.AwayFromZero);
}

sealed record Options(string Root, List<(Category, string)> Before, List<(Category, string)> After, bool Json);

static class Cli
{
    const char Bs = '\\';
    const char Nl = '\n';
    const char Nul = (char)0;

    static readonly string[] Names = ["policy", "discovery", "task"];

    static readonly string Usage = string.Join(Nl,
        "usage: AgentContextBench --root DIR [--before CATEGORY=PATH]... [--after CATEGORY=PATH]... [--json]",
        "",
        "Compares UTF-8 byte counts of two sets of files under a trusted local root directory.",
        "",
        "  --root DIR           existing directory; all paths are relative to it (required)",
        "  --before CAT=PATH    file on the before side (repeatable)",
        "  --after CAT=PATH     file on the after side (repeatable)",
        "  --json               write only JSON to stdout",
        "  --help               show this help",
        "",
        "CAT is one of: policy, discovery, task.",
        "Exit codes: 0 success, 2 error (message on stderr, nothing on stdout).") + Nl;

    public static int Run(string[] args)
    {
        try
        {
            if (args is ["--help"])
            {
                Write(Usage);
                return 0;
            }

            var options = Parse(args);
            var root = Path.GetFullPath(options.Root);
            if (!Directory.Exists(root) || File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint))
                throw new CliException("root is not an existing directory");

            var before = Measure(root, options.Before);
            var after = Measure(root, options.After);

            var categories = new Totals[Names.Length];
            long totalBefore = 0, totalAfter = 0;
            for (int i = 0; i < categories.Length; i++)
            {
                categories[i] = new Totals(before[i], after[i]);
                totalBefore = checked(totalBefore + before[i]);
                totalAfter = checked(totalAfter + after[i]);
            }

            var total = new Totals(totalBefore, totalAfter);
            Write(options.Json ? RenderJson(categories, total) : RenderText(categories, total));
            return 0;
        }
        catch (CliException e)
        {
            Console.Error.WriteLine("error: " + e.Message);
            return 2;
        }
        catch (Exception)
        {
            Console.Error.WriteLine("error: input could not be read or measured");
            return 2;
        }
    }

    static Options Parse(string[] args)
    {
        string? root = null;
        bool json = false;
        List<(Category, string)> before = [];
        List<(Category, string)> after = [];

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--json":
                    json = true;
                    break;
                case "--root":
                    if (root is not null)
                        throw new CliException("--root given more than once");
                    root = Value(args, ref i);
                    break;
                case "--before":
                    before.Add(ParseEntry(Value(args, ref i)));
                    break;
                case "--after":
                    after.Add(ParseEntry(Value(args, ref i)));
                    break;
                default:
                    throw new CliException("unknown argument");
            }
        }

        if (string.IsNullOrEmpty(root))
            throw new CliException("--root is required");

        return new Options(root, before, after, json);
    }

    static string Value(string[] args, ref int i) =>
        ++i < args.Length ? args[i] : throw new CliException("missing option value");

    static (Category, string) ParseEntry(string value)
    {
        int split = value.IndexOf('=');
        if (split <= 0 || split == value.Length - 1)
            throw new CliException("entries must be CATEGORY=PATH");

        Category category = value[..split] switch
        {
            "policy" => Category.Policy,
            "discovery" => Category.Discovery,
            "task" => Category.Task,
            _ => throw new CliException("unknown category"),
        };
        return (category, value[(split + 1)..]);
    }

    static string[] Segments(string path)
    {
        if (path.Length == 0
            || Path.IsPathRooted(path)
            || path[0] is '/' or Bs
            || (path.Length > 1 && path[1] == ':')
            || path.Contains(Nul))
            throw new CliException("invalid path");

        var segments = new List<string>();
        foreach (var segment in path.Split('/', Bs))
        {
            if (segment.Length == 0 || segment == ".")
                continue;
            if (segment == ".." || (OperatingSystem.IsWindows() && segment.Contains(':')))
                throw new CliException("invalid path");
            segments.Add(segment);
        }

        return segments.Count == 0 ? throw new CliException("invalid path") : [.. segments];
    }

    static long[] Measure(string root, List<(Category, string)> entries)
    {
        var sums = new long[Names.Length];
        var comparer = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal;
        var seen = new HashSet<string>(comparer);

        foreach (var (category, raw) in entries)
        {
            var segments = Segments(raw);
            if (!seen.Add(string.Join('/', segments)))
                throw new CliException("duplicate path within a side");

            int index = (int)category;
            sums[index] = checked(sums[index] + CountUtf8(Locate(root, segments)));
        }

        return sums;
    }

    static string Locate(string root, string[] segments)
    {
        var current = root;
        for (int i = 0; i < segments.Length; i++)
        {
            current = Path.Combine(current, segments[i]);
            FileSystemInfo info = i == segments.Length - 1
                ? new FileInfo(current)
                : new DirectoryInfo(current);

            if (!info.Exists)
                throw new CliException("path is not an existing regular file under root");
            if (info.LinkTarget is not null || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new CliException("symlinks and reparse points are not allowed");
        }

        return current;
    }

    static long CountUtf8(string path)
    {
        using var stream = new FileStream(path, new FileStreamOptions
        {
            Mode = FileMode.Open,
            Access = FileAccess.Read,
            Share = FileShare.Read,
            BufferSize = 0,
            Options = FileOptions.SequentialScan,
        });

        var decoder = new UTF8Encoding(false, true).GetDecoder();
        var bytes = new byte[81920];
        var chars = new char[bytes.Length + 4];
        long total = 0;

        try
        {
            int read;
            while ((read = stream.Read(bytes, 0, bytes.Length)) > 0)
            {
                total = checked(total + read);
                decoder.GetChars(bytes.AsSpan(0, read), chars, false);
            }

            decoder.GetChars(ReadOnlySpan<byte>.Empty, chars, true);
        }
        catch (DecoderFallbackException)
        {
            throw new CliException("input is not valid UTF-8");
        }

        return total;
    }

    static string RenderJson(Totals[] categories, Totals total)
    {
        static object Counts(Totals t) => new
        {
            beforeBytes = t.Before, afterBytes = t.After,
            deltaBytes = t.Delta, deltaPercent = t.Percent,
        };
        return JsonSerializer.Serialize(new
        {
            total = Counts(total),
            categories = Names.Zip(categories).ToDictionary(pair => pair.First, pair => Counts(pair.Second)),
        }) + Nl;
    }

    static string RenderText(Totals[] categories, Totals total)
    {
        var rows = new List<string[]> { new[] { "category", "before", "after", "delta", "delta%" } };
        for (int i = 0; i < Names.Length; i++)
            rows.Add(Row(Names[i], categories[i]));
        rows.Add(Row("total", total));

        var widths = new int[5];
        foreach (var row in rows)
            for (int c = 0; c < row.Length; c++)
                widths[c] = Math.Max(widths[c], row[c].Length);

        var sb = new StringBuilder();
        foreach (var row in rows)
        {
            var line = new StringBuilder(row[0].PadRight(widths[0]));
            for (int c = 1; c < row.Length; c++)
                line.Append("  ").Append(row[c].PadLeft(widths[c]));
            sb.Append(line).Append(Nl);
        }

        return sb.ToString();
    }

    static string[] Row(string name, Totals t) =>
    [
        name,
        t.Before.ToString(CultureInfo.InvariantCulture),
        t.After.ToString(CultureInfo.InvariantCulture),
        t.Delta.ToString("+0;-0;0", CultureInfo.InvariantCulture),
        t.Percent is { } p ? p.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture) + "%" : "n/a",
    ];

    static void Write(string text)
    {
        using var stdout = Console.OpenStandardOutput();
        stdout.Write(new UTF8Encoding(false).GetBytes(text));
    }
}
