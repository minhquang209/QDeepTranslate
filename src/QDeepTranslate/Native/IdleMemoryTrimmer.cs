using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace QDeepTranslate.Native;

/// <summary>
/// When the app has been sitting in the tray with no window open for a while, frees unused memory and hands
/// idle pages back to Windows, so the app weighs only a few dozen MB in Task Manager while it waits.
/// </summary>
public sealed class IdleMemoryTrimmer
{
    [DllImport("kernel32.dll")]
    private static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr minimumWorkingSetSize, IntPtr maximumWorkingSetSize);

    private readonly DispatcherTimer _timer;
    private readonly Func<bool> _isIdle;

    /// <param name="delay">How long the app must stay idle before trimming.</param>
    /// <param name="isIdle">True when no window of the app is open (checked again right before trimming).</param>
    public IdleMemoryTrimmer(TimeSpan delay, Func<bool> isIdle)
    {
        _isIdle = isIdle;
        _timer = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = delay };
        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            if (_isIdle()) Trim();
        };
    }

    /// <summary>(Re)starts the idle countdown.</summary>
    public void Schedule()
    {
        _timer.Stop();
        _timer.Start();
    }

    public void Cancel() => _timer.Stop();

    private static void Trim()
    {
        try
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
            using var self = Process.GetCurrentProcess();
            SetProcessWorkingSetSize(self.Handle, new IntPtr(-1), new IntPtr(-1));
        }
        catch
        {
            // Best effort only
        }
    }
}
