using Android.Content;
using Android.Database;
using Android.OS;
using Android.Provider;
using AUri = Android.Net.Uri;

namespace NxExtractorApp;

/// <summary>
/// Turns a Storage Access Framework content:// URI into a normal file path the unchanged core code can open.
///
/// Fast path: open a read-only file descriptor and expose it as a symlink named like the original file
/// (…/inputs/3/Game.xci -> /proc/self/fd/57). No copy is made, which matters for multi-GB XCI files, and the
/// real extension is kept because Extractor decides how to parse a file from its extension.
///
/// Fallback: some providers (cloud drives, streams) hand out pipes that cannot seek, or refuse the /proc reopen.
/// Those are copied into the app cache instead.
/// </summary>
public sealed class PickedFile : IDisposable
{
    public string DisplayName { get; init; }
    public string Path { get; init; }
    public bool WasCopied { get; init; }

    internal ParcelFileDescriptor Pfd;
    internal string Dir;

    public void Dispose()
    {
        try { Pfd?.Close(); } catch { }
        try { if (Dir != null && Directory.Exists(Dir)) Directory.Delete(Dir, true); } catch { }
    }
}

public static class InputResolver
{
    private static int _counter;

    public static string QueryName(Context ctx, AUri uri)
    {
        string name = null;
        try
        {
            using ICursor c = ctx.ContentResolver.Query(uri, new[] { IOpenableColumns.DisplayName }, null, null, null);
            if (c != null && c.MoveToFirst()) name = c.GetString(0);
        }
        catch { }
        name ??= uri.LastPathSegment ?? "file";
        // Keep only the file name and make it safe for the filesystem.
        name = System.IO.Path.GetFileName(name.Replace('\\', '/'));
        foreach (char ch in System.IO.Path.GetInvalidFileNameChars()) name = name.Replace(ch, '_');
        return string.IsNullOrWhiteSpace(name) ? "file" : name;
    }

    public static PickedFile Resolve(Context ctx, AUri uri, string workDir, Action<string> log)
    {
        string name = QueryName(ctx, uri);
        string dir = System.IO.Path.Combine(workDir, "inputs", Interlocked.Increment(ref _counter).ToString());
        Directory.CreateDirectory(dir);
        string link = System.IO.Path.Combine(dir, name);

        ParcelFileDescriptor pfd = null;
        try
        {
            pfd = ctx.ContentResolver.OpenFileDescriptor(uri, "r");
            if (pfd != null)
            {
                File.CreateSymbolicLink(link, $"/proc/self/fd/{pfd.Fd}");
                // The core opens the file by path, so prove that works and that it can seek (random access is required).
                using var probe = new FileStream(link, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                if (probe.CanSeek && probe.Length > 0)
                    return new PickedFile { DisplayName = name, Path = link, Pfd = pfd, Dir = dir };
            }
        }
        catch (Exception ex)
        {
            log?.Invoke($"  [i] {name}: direct access failed ({ex.Message}), copying instead");
        }

        // Fallback: copy to cache.
        try { pfd?.Close(); } catch { }
        try { if (File.Exists(link) || new FileInfo(link).LinkTarget != null) File.Delete(link); } catch { }
        log?.Invoke($"  Copying {name} to app cache (this provider is not seekable)...");
        using (var input = ctx.ContentResolver.OpenInputStream(uri) ?? throw new FileNotFoundException(name))
        using (var output = new FileStream(link, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
            input.CopyTo(output, 1 << 20);
        return new PickedFile { DisplayName = name, Path = link, WasCopied = true, Dir = dir };
    }

    /// <summary>Copies a small file (a .keys file) into app-private storage.</summary>
    public static void CopyTo(Context ctx, AUri uri, string destination)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(destination)!);
        using var input = ctx.ContentResolver.OpenInputStream(uri) ?? throw new FileNotFoundException(uri.ToString());
        using var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None);
        input.CopyTo(output);
    }
}
