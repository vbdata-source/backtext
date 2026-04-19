using System;
using System.IO;

namespace Backtext.Helpers;

/// <summary>
/// Append-only Diagnose-Log unter %AppData%\Backtext\debug.log.
/// Einfach gehalten – kein Logging-Framework, damit der Single-File-Build klein bleibt.
/// Eine leichte Thread-Lock-Schranke reicht, die Rate ist niedrig (Hotkey-Events, Pipeline-Checkpoints).
/// </summary>
public static class DiagnosticLog
{
    private static readonly object _lock = new();
    private static readonly string _dir = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Backtext");
    private static readonly string _path = System.IO.Path.Combine(_dir, "debug.log");

    public static string FilePath => _path;

    public static void Write(string message)
    {
        try
        {
            lock (_lock)
            {
                Directory.CreateDirectory(_dir);
                var line = $"{DateTime.Now:HH:mm:ss.fff} {message}{Environment.NewLine}";
                File.AppendAllText(_path, line);
            }
        }
        catch { /* nie throwen – Diagnose-Pfad darf die App nicht stören */ }

        System.Diagnostics.Debug.WriteLine(message);
    }

    public static void Reset(string banner)
    {
        try
        {
            lock (_lock)
            {
                Directory.CreateDirectory(_dir);
                File.WriteAllText(_path,
                    $"=== {DateTime.Now:yyyy-MM-dd HH:mm:ss} {banner} ==={Environment.NewLine}");
            }
        }
        catch { }
    }
}
