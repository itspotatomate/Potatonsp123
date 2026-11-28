namespace NxExtractor;

/// <summary>
/// Android stand-in for the Windows NxFormat wrapper. The real one calls the native nxformat.dll, which has no
/// Android build bundled, so .nx files are recognised (to give a clear message) but cannot be extracted here.
/// Core/Extractor.cs only needs these two members.
/// </summary>
public static class NxFormat
{
    public static bool IsNx(string path) => path.EndsWith(".nx", StringComparison.OrdinalIgnoreCase);

    public static void Extract(string nx, string folder, Action<string> log, LibHac.Common.IProgressReport progress) =>
        throw new NotSupportedException(".nx files are not supported in the Android version (they need the Windows-only nxformat library). " +
                                        "Convert the .nx to .nup on a PC, or extract it there.");
}
