using System.Diagnostics;
using System.Runtime.InteropServices;

namespace QDeepTranslate.Native;

/// <summary>
/// A reference to the block of cells the user had selected in Excel when the text was captured.
/// </summary>
public sealed class ExcelSelectionRef
{
    internal ExcelSelectionRef(object range, int rows, int columns, bool hasMergedCells, string address)
    {
        Range = range;
        Rows = rows;
        Columns = columns;
        HasMergedCells = hasMergedCells;
        Address = address;
    }

    internal object Range { get; }
    public int Rows { get; }
    public int Columns { get; }
    public bool HasMergedCells { get; }
    public string Address { get; }
}

/// <summary>
/// Talks to the running Excel (late-bound COM) so translations can be written straight into cells.
/// Writing each value into its cell (top-left cell of a merged area) keeps multi-line / bilingual text inside
/// ONE cell and leaves merges, borders, fonts and formulas intact — a clipboard paste can't guarantee that.
/// Excel's own Ctrl+Z can't undo COM writes, so the previous values are kept for <see cref="UndoLastWrite"/>.
/// Every call is best effort: on any problem it returns null / -1 and the caller falls back to the clipboard.
/// </summary>
public static class ExcelComBridge
{
    private sealed record UndoEntry(object Cell, object? OldValue, object? OldWrap, bool WrapChanged, object WrapTarget);
    private static List<UndoEntry>? _lastUndo;

    /// <summary>True when the last write into Excel can still be undone with <see cref="UndoLastWrite"/>.</summary>
    public static bool CanUndo => _lastUndo is { Count: > 0 };

    [DllImport("ole32.dll", CharSet = CharSet.Unicode)]
    private static extern int CLSIDFromProgID(string lpszProgID, out Guid pclsid);

    [DllImport("oleaut32.dll")]
    private static extern int GetActiveObject(ref Guid rclsid, IntPtr pvReserved, [MarshalAs(UnmanagedType.IUnknown)] out object ppunk);

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);

    private const uint GA_ROOT = 2;

    public static bool IsExcelForeground()
    {
        try
        {
            var hwnd = Win32Api.GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return false;
            Win32Api.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0) return false;
            using var p = Process.GetProcessById((int)pid);
            return string.Equals(p.ProcessName, "EXCEL", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static dynamic? GetRunningExcel()
    {
        try
        {
            if (CLSIDFromProgID("Excel.Application", out Guid clsid) != 0) return null;
            if (GetActiveObject(ref clsid, IntPtr.Zero, out object app) != 0) return null;
            return app;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Captures the current Excel selection (single rectangular block only). Must run on an STA thread (UI thread).
    /// Returns null when Excel is not in front, there are several Excel windows we can't match, or the selection is not cells.
    /// </summary>
    public static ExcelSelectionRef? CaptureSelection()
    {
        if (!IsExcelForeground()) return null;
        try
        {
            dynamic? app = GetRunningExcel();
            if (app == null) return null;

            // Make sure the Excel instance we reached is the window in front (several Excel processes can run).
            IntPtr fg = GetAncestor(Win32Api.GetForegroundWindow(), GA_ROOT);
            IntPtr appHwnd = new IntPtr((int)app.Hwnd);
            if (fg != IntPtr.Zero && appHwnd != IntPtr.Zero && fg != appHwnd) return null;

            dynamic selection = app.Selection;
            if ((int)selection.Areas.Count != 1) return null;

            int rows = (int)selection.Rows.Count;
            int cols = (int)selection.Columns.Count;
            if (rows <= 0 || cols <= 0 || (long)rows * cols > 100_000) return null;

            // MergeCells: true = all merged, false = none, DBNull = mixed
            object merge = selection.MergeCells;
            bool hasMerged = !(merge is bool b && !b);

            string address;
            try { address = (string)selection.Address; } catch { address = string.Empty; }

            return new ExcelSelectionRef((object)selection, rows, cols, hasMerged, address);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Writes values into the captured cells. <paramref name="valueAt"/> gets (row, column) offsets inside the
    /// block (0-based) and returns the new value, or null to leave that cell untouched.
    /// Cells with formulas and non top-left cells of a merged area are never written.
    /// Returns the number of cells written, or -1 if Excel could not be reached (caller should fall back).
    /// </summary>
    public static int WriteCells(ExcelSelectionRef selection, Func<int, int, string?> valueAt)
    {
        dynamic? app = null;
        bool screenUpdatingOff = false;
        var undo = new List<UndoEntry>();
        try
        {
            dynamic range = selection.Range;
            app = range.Application;
            try { app.ScreenUpdating = false; screenUpdatingOff = true; } catch { }

            int written = 0;
            for (int r = 0; r < selection.Rows; r++)
            {
                for (int c = 0; c < selection.Columns; c++)
                {
                    string? value = valueAt(r, c);
                    if (value == null) continue;

                    dynamic cell = range.Cells[r + 1, c + 1];
                    if ((bool)cell.HasFormula) continue;

                    if ((bool)cell.MergeCells)
                    {
                        dynamic area = cell.MergeArea;
                        if ((int)area.Row != (int)cell.Row || (int)area.Column != (int)cell.Column)
                            continue; // only the top-left cell of a merged block holds the value
                    }

                    object? oldValue = cell.Value2;
                    dynamic target = (bool)cell.MergeCells ? cell.MergeArea : cell;
                    object? oldWrap = null;
                    bool wrapChanged = false;

                    cell.Value2 = value;
                    if (value.Contains('\n'))
                    {
                        // Show the in-cell line break (like Alt+Enter) — on the whole merged block if merged
                        try
                        {
                            oldWrap = target.WrapText;
                            if (!(oldWrap is bool wrap && wrap)) { target.WrapText = true; wrapChanged = true; }
                        }
                        catch { }
                    }
                    undo.Add(new UndoEntry((object)cell, oldValue, oldWrap, wrapChanged, (object)target));
                    written++;
                }
            }
            if (undo.Count > 0) _lastUndo = undo;
            return written;
        }
        catch
        {
            // Partial write: still remember what was changed so it can be undone
            if (undo.Count > 0) _lastUndo = undo;
            return undo.Count > 0 ? undo.Count : -1;
        }
        finally
        {
            if (screenUpdatingOff)
            {
                try { app!.ScreenUpdating = true; } catch { }
            }
        }
    }

    /// <summary>Puts back the values (and wrap setting) from before the last write. Returns cells restored, or -1.</summary>
    public static int UndoLastWrite()
    {
        var undo = _lastUndo;
        if (undo == null || undo.Count == 0) return 0;
        try
        {
            int restored = 0;
            for (int i = undo.Count - 1; i >= 0; i--)
            {
                var u = undo[i];
                dynamic cell = u.Cell;
                cell.Value2 = u.OldValue;
                if (u.WrapChanged)
                {
                    try { dynamic t = u.WrapTarget; t.WrapText = u.OldWrap; } catch { }
                }
                restored++;
            }
            _lastUndo = null;
            return restored;
        }
        catch
        {
            _lastUndo = null;
            return -1;
        }
    }

    /// <summary>True when the captured Excel block has the same shape as the copied text grid (no filtered/hidden rows lost).</summary>
    public static bool MatchesGrid(ExcelSelectionRef selection, IReadOnlyList<IReadOnlyList<string>> grid) =>
        grid.Count == selection.Rows && grid.Count > 0 && grid.Max(r => r.Count) == selection.Columns;
}
