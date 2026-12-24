using System.Diagnostics;

namespace Esl.Core;

/// <summary>
/// Lock between programs: a file that is opened without sharing and deleted on close. The C++ side uses
/// the same rule. A lock that cannot be opened for any reason counts as busy.
/// </summary>
public sealed class FileLock : IDisposable
{
    public static readonly TimeSpan DefaultWait = TimeSpan.FromMilliseconds(500);

    private readonly FileStream stream;

    private FileLock(FileStream stream) => this.stream = stream;

    public static FileLock? TryAcquire(string path, TimeSpan wait)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        Stopwatch watch = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                return new FileLock(new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (watch.Elapsed >= wait)
                    return null;
            }
            Thread.Sleep(Random.Shared.Next(1, 4));
        }
    }

    /// <summary>Lock for a file that several programs write ("&lt;file&gt;.lock").</summary>
    public static FileLock ForFile(string path) => TryAcquire(path + ".lock", DefaultWait)
        ?? throw new EslException(ExitCode.OtherOperationRunning, $"„{Path.GetFileName(path)}“ wird gerade von einem anderen Programm geändert. Bitte noch einmal versuchen.");

    public void Dispose() => stream.Dispose();
}
