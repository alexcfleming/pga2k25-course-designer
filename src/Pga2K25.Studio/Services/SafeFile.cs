namespace Pga2K25.Studio.Services;

/// <summary>Writes a small file so that a crash or a full disk part way through never leaves it half written.</summary>
public static class SafeFile
{
    public static string BackupOf(string path) => path + ".bak";

    /// <summary>
    /// Writes <paramref name="text"/> beside <paramref name="path"/>, then swaps it in. With <paramref name="backup"/> the
    /// file it replaces is kept as one ".bak".
    /// </summary>
    public static void Write(string path, string text, bool backup = false)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temp = path + ".new";
        using (var f = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            f.Write(System.Text.Encoding.UTF8.GetBytes(text));
            f.Flush(flushToDisk: true);
        }
        if (backup && File.Exists(path)) File.Copy(path, BackupOf(path), overwrite: true);
        File.Move(temp, path, overwrite: true);
    }
}
