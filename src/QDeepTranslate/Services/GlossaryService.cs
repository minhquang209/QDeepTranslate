using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using MiniExcelLibs;
using QDeepTranslate.Models;

namespace QDeepTranslate.Services;

public sealed class GlossaryService : IDisposable
{
    private readonly string _baseDir;
    private readonly string _preferredFileName;
    private readonly object _sync = new();

    private FileSystemWatcher? _watcher;
    private System.Threading.Timer? _debounceTimer;
    private List<GlossaryEntry> _entries = new();
    private int _version;

    public string ActiveFilePath { get; private set; }
    public int Count { get { lock (_sync) return _entries.Count; } }
    public int Version => Volatile.Read(ref _version);

    public event EventHandler<int>? GlossaryReloaded;

    public GlossaryService(string? baseDirectory = null, string preferredFileName = "glossary.xlsx", bool watchForChanges = true)
    {
        _baseDir = string.IsNullOrWhiteSpace(baseDirectory) ? AppContext.BaseDirectory : baseDirectory;
        _preferredFileName = string.IsNullOrWhiteSpace(preferredFileName) ? "glossary.xlsx" : preferredFileName;
        ActiveFilePath = ResolveOrCreateGlossaryPath();
        Reload();

        if (watchForChanges)
            StartWatcher();
    }

    private string ResolveOrCreateGlossaryPath()
    {
        var preferred = Path.Combine(_baseDir, _preferredFileName);
        if (File.Exists(preferred)) return preferred;

        var xlsxPath = Path.Combine(_baseDir, "glossary.xlsx");
        if (File.Exists(xlsxPath)) return xlsxPath;

        var csvPath = Path.Combine(_baseDir, "glossary.csv");
        if (File.Exists(csvPath)) return csvPath;

        // Auto-create starter MEP glossary.xlsx
        CreateStarterGlossary(xlsxPath);
        return xlsxPath;
    }

    public void Reload()
    {
        var path = ActiveFilePath;
        if (!File.Exists(path))
        {
            var csvFallback = Path.Combine(_baseDir, "glossary.csv");
            if (File.Exists(csvFallback))
                path = csvFallback;
            else
                return;
        }

        ActiveFilePath = path;
        var parsed = LoadEntries(path);

        // Sort longest-match-first so multi-word terms take priority
        parsed = parsed
            .Where(e => !string.IsNullOrWhiteSpace(e.Source) && !string.IsNullOrWhiteSpace(e.Target))
            .GroupBy(e => e.Source.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderByDescending(e => e.Source.Length)
            .ToList();

        lock (_sync)
        {
            _entries = parsed;
        }

        Interlocked.Increment(ref _version);
        GlossaryReloaded?.Invoke(this, parsed.Count);
    }

    public IReadOnlyList<GlossaryEntry> GetAllEntries()
    {
        lock (_sync)
            return _entries.ToList();
    }

    public IReadOnlyList<GlossaryEntry> FindMatches(string? sourceText, int maxResults = 25)
    {
        if (string.IsNullOrWhiteSpace(sourceText)) return Array.Empty<GlossaryEntry>();

        List<GlossaryEntry> snapshot;
        lock (_sync)
            snapshot = _entries;

        if (snapshot.Count == 0) return Array.Empty<GlossaryEntry>();

        var matches = new List<GlossaryEntry>();
        foreach (var entry in snapshot)
        {
            if (IsMatch(sourceText, entry.Source))
            {
                matches.Add(entry);
                if (matches.Count >= maxResults)
                    break;
            }
        }
        return matches;
    }

    private static bool IsMatch(string text, string term)
    {
        if (string.IsNullOrWhiteSpace(term)) return false;

        // CJK / Japanese terms do not rely on ASCII word boundaries
        bool containsCjk = term.Any(c =>
            (c >= '\u3040' && c <= '\u30FF') ||
            (c >= '\u4E00' && c <= '\u9FFF'));

        if (containsCjk)
            return text.Contains(term, StringComparison.OrdinalIgnoreCase);

        // For Latin/alphanumeric terms, enforce word boundaries when boundary chars are alphanumeric
        string escaped = Regex.Escape(term);
        string prefix = char.IsLetterOrDigit(term[0]) ? @"\b" : "";
        string suffix = char.IsLetterOrDigit(term[^1]) ? @"\b" : "";
        return Regex.IsMatch(text, $"{prefix}{escaped}{suffix}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private static List<GlossaryEntry> LoadEntries(string path)
    {
        var results = new List<GlossaryEntry>();
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            bool isCsv = path.EndsWith(".csv", StringComparison.OrdinalIgnoreCase);
            var rows = isCsv
                ? MiniExcel.Query(fs, useHeaderRow: true, excelType: ExcelType.CSV)
                : MiniExcel.Query(fs, useHeaderRow: true, excelType: ExcelType.XLSX);

            foreach (IDictionary<string, object> row in rows)
            {
                string src = ExtractCol(row, "Source", "Term", "English", "Nguồn", "TuNguon");
                string tgt = ExtractCol(row, "Target", "Translation", "Vietnamese", "Đích", "Dich");
                string note = ExtractCol(row, "Note", "Notes", "Context", "Ghi chú", "GhiChu");

                if (!string.IsNullOrWhiteSpace(src) && !string.IsNullOrWhiteSpace(tgt))
                {
                    results.Add(new GlossaryEntry(src.Trim(), tgt.Trim(), note.Trim()));
                }
            }
        }
        catch
        {
            // Keep previous glossary in memory if file is temporarily mid-save
        }
        return results;
    }

    private static string ExtractCol(IDictionary<string, object> row, params string[] candidates)
    {
        foreach (var kv in row)
        {
            var key = kv.Key?.Trim() ?? string.Empty;
            if (candidates.Any(c => string.Equals(c, key, StringComparison.OrdinalIgnoreCase)))
                return kv.Value?.ToString() ?? string.Empty;
        }
        return string.Empty;
    }

    private static void CreateStarterGlossary(string xlsxPath)
    {
        try
        {
            var dir = Path.GetDirectoryName(xlsxPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            var starter = new[]
            {
                new { Source = "Air Handling Unit", Target = "Bộ xử lý không khí (AHU)", Note = "HVAC" },
                new { Source = "AHU", Target = "Bộ xử lý không khí (AHU)", Note = "HVAC" },
                new { Source = "Fan Coil Unit", Target = "Dàn lạnh FCU", Note = "HVAC" },
                new { Source = "Chiller", Target = "Máy làm lạnh nước (Chiller)", Note = "HVAC" },
                new { Source = "Cooling Tower", Target = "Tháp giải nhiệt", Note = "HVAC" },
                new { Source = "Variable Air Volume", Target = "Hộp điều chỉnh lưu lượng gió (VAV)", Note = "HVAC" },
                new { Source = "Fire Damper", Target = "Van chặn lửa (FD)", Note = "HVAC / PCCC" },
                new { Source = "Smoke Exhaust", Target = "Hệ thống hút khói", Note = "PCCC" },
                new { Source = "Sprinkler", Target = "Đầu phun chữa cháy tự động", Note = "PCCC" },
                new { Source = "Fire Alarm", Target = "Hệ thống báo cháy", Note = "PCCC" },
                new { Source = "Cleanroom", Target = "Phòng sạch", Note = "Cleanroom" },
                new { Source = "HEPA Filter", Target = "Phin lọc HEPA", Note = "Cleanroom" },
                new { Source = "Airlock", Target = "Buồng đệm khí", Note = "Cleanroom" },
                new { Source = "Pressure Differential", Target = "Chênh lệch áp suất", Note = "Cleanroom" },
                new { Source = "Building Management System", Target = "Hệ thống quản lý tòa nhà (BMS)", Note = "ELV / Controls" },
                new { Source = "Switchgear", Target = "Tủ đóng cắt trung/hạ thế", Note = "Electrical" },
                new { Source = "給気", Target = "Cấp khí tươi (SA)", Note = "HVAC (JP)" },
                new { Source = "排気", Target = "Thải khí / Hút thải (EA)", Note = "HVAC (JP)" },
                new { Source = "空調機", Target = "Máy điều hòa không khí", Note = "HVAC (JP)" },
                new { Source = "消火栓", Target = "Họng nước chữa cháy", Note = "PCCC (JP)" }
            };

            MiniExcel.SaveAs(xlsxPath, starter, overwriteFile: true);
        }
        catch
        {
            // Fallback silently if directory is read-only
        }
    }

    private void StartWatcher()
    {
        try
        {
            if (!Directory.Exists(_baseDir)) return;
            _watcher = new FileSystemWatcher(_baseDir)
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                IncludeSubdirectories = false,
                EnableRaisingEvents = true
            };
            _watcher.Changed += OnFileEvent;
            _watcher.Created += OnFileEvent;
            _watcher.Renamed += OnFileEvent;
        }
        catch
        {
            // Ignore watcher init issues
        }
    }

    private void OnFileEvent(object sender, FileSystemEventArgs e)
    {
        var ext = Path.GetExtension(e.FullPath);
        if (!ext.Equals(".xlsx", StringComparison.OrdinalIgnoreCase) &&
            !ext.Equals(".csv", StringComparison.OrdinalIgnoreCase))
            return;

        if (Path.GetFileName(e.FullPath).StartsWith("~$", StringComparison.Ordinal))
            return;

        _debounceTimer?.Dispose();
        _debounceTimer = new System.Threading.Timer(_ => Reload(), null, 300, Timeout.Infinite);
    }

    public void Dispose()
    {
        _debounceTimer?.Dispose();
        _watcher?.Dispose();
    }
}
