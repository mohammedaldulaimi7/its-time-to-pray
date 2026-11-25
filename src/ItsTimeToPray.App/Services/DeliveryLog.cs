using System.Text;

namespace ItsTimeToPray.App.Services;

/// <summary>
/// Append-only, persistent log of every scheduling and delivery event
/// (AppData/delivery.log), trimmed to a bounded size.
///
/// The main logcat buffer on the test device evicts itself in about two
/// minutes, which made the 2026-11-25 investigation of two missing adhans
/// impossible: the alarms were consumed, but no trace of *why* survived.
/// Every event that used to go only to logcat is mirrored here, so the next
/// incident can be read off the device weeks later — no adb watch required.
///
/// Logging must never break delivery: every failure is swallowed.
/// </summary>
public static class DeliveryLog
{
    private const long MaxBytes = 256 * 1024;
    private static readonly object Gate = new();

    /// <summary>Full path of the log file (also used by tests/diagnostics).</summary>
    public static string FilePath => Path.Combine(FileSystem.AppDataDirectory, "delivery.log");

    /// <summary>Writes one timestamped line. Never throws.</summary>
    public static void Write(string message)
    {
        try
        {
            lock (Gate)
            {
                var path = FilePath;
                var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}";
                File.AppendAllText(path, line, Encoding.UTF8);

                var info = new FileInfo(path);
                if (info.Exists && info.Length > MaxBytes)
                    Trim(path);
            }
        }
        catch
        {
            // A logging failure must never affect the adhan.
        }
    }

    /// <summary>Keeps the newest half of the file when it grows past the cap.</summary>
    private static void Trim(string path)
    {
        var lines = File.ReadAllLines(path);
        var keep = lines.Skip(lines.Length / 2).ToArray();
        File.WriteAllLines(path, keep, Encoding.UTF8);
    }
}
