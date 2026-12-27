using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;

namespace Pga2K25.CourseFormat;

/// <summary>
/// A file of the designer's own that couldn't be read: where the damaged one is kept now, and the time of the last good
/// copy that was put back, or null when there was none.
/// </summary>
public sealed record KeptFileDamage(string Path, string KeptAs, DateTime? RestoredFrom);

/// <summary>
/// The one way to read and write a small file holding what the designer has typed. A write goes beside the file and is
/// swapped in, so a crash or a full disk never leaves it half written, and the file it replaces stays as one ".bak". A
/// file that can't be read is set aside, never saved over, and the last good copy takes its place.
/// </summary>
public static class KeptFile
{
    /// <summary>Raised once for each damaged file, on whichever thread read it.</summary>
    public static event Action<KeptFileDamage>? Damaged;

    /// <summary>Files another program held when they were last read: a copy is kept before anything is saved over one.</summary>
    static readonly ConcurrentDictionary<string, bool> Unread = new(StringComparer.OrdinalIgnoreCase);

    static readonly object Gate = new();

    public static string BackupOf(string path) => path + ".bak";

    /// <summary>What <paramref name="parse"/> makes of the file, or null when there is none (or neither it nor its copy can be read).</summary>
    public static T? Read<T>(string path, Func<string, T?> parse) where T : class
    {
        lock (Gate)
        {
            if (!File.Exists(path)) return null;
            string text;
            try { text = File.ReadAllText(path); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Unread[path] = true;
                throw;
            }
            Unread.TryRemove(path, out _);
            if (Parsed(text, parse) is { } good) return good;
            return Restore(path, parse);
        }
    }

    /// <summary>As <see cref="Read{T}"/>, but null instead of an error when another program has the file open.</summary>
    public static T? ReadIfFree<T>(string path, Func<string, T?> parse) where T : class
    {
        try { return Read(path, parse); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    static T? Parsed<T>(string text, Func<string, T?> parse) where T : class
    {
        try { return parse(text); }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or NotSupportedException) { return null; }
    }

    static T? Restore<T>(string path, Func<string, T?> parse) where T : class
    {
        string backup = BackupOf(path);
        T? good = null;
        DateTime? from = null;
        if (File.Exists(backup) && Parsed(File.ReadAllText(backup), parse) is { } copy) { good = copy; from = File.GetLastWriteTime(backup); }
        string kept = SetAside(path);
        if (good is not null) File.Copy(backup, path);
        Damaged?.Invoke(new KeptFileDamage(path, kept, from));
        return good;
    }

    static string SetAside(string path)
    {
        string stem = $"{path}.damaged-{DateTime.Now:yyyyMMdd-HHmmss}", kept = stem;
        for (int n = 2; File.Exists(kept); n++) kept = $"{stem}-{n}";
        File.Move(path, kept);
        return kept;
    }

    /// <summary>Saves <paramref name="text"/> as the file. The one it replaces becomes the ".bak"; a damaged one is set aside instead.</summary>
    public static void Write(string path, string text)
    {
        lock (Gate)
        {
            Swap(path, text, () =>
            {
                bool unread = Unread.TryRemove(path, out _);
                if (unread || !Readable(path)) SetAside(path);
                else File.Copy(path, BackupOf(path), overwrite: true);
            });
        }
    }

    /// <summary>
    /// Writes <paramref name="text"/> beside the file, then swaps it in, so that a crash or a full disk part way through
    /// never leaves it half written. <paramref name="keepOld"/> runs just before the swap when there is a file to replace.
    /// </summary>
    public static void Swap(string path, string text, Action? keepOld = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temp = path + ".new";
        using (var f = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            f.Write(new UTF8Encoding(false).GetBytes(text));
            f.Flush(flushToDisk: true);
        }
        if (File.Exists(path)) keepOld?.Invoke();
        File.Move(temp, path, overwrite: true);
    }

    static bool Readable(string path)
    {
        if (!path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) return true;
        try { using var _ = JsonDocument.Parse(File.ReadAllBytes(path)); return true; }
        catch (JsonException) { return false; }
    }
}
