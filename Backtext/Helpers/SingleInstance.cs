using System.Threading;

namespace Backtext;

/// <summary>
/// Global mutex so only one Backtext instance runs at a time.
/// </summary>
internal static class SingleInstance
{
    private static Mutex? _mutex;

    public static bool Acquire(string name)
    {
        _mutex = new Mutex(true, name, out var createdNew);
        return createdNew;
    }

    public static void Release()
    {
        try { _mutex?.ReleaseMutex(); } catch { }
        _mutex?.Dispose();
        _mutex = null;
    }
}
