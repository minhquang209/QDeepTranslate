using System.Reflection;
using System.Text;

namespace QDeepTranslate.Models;

public sealed record ChangelogEntry(
    string Version,
    string Date,
    string Summary,
    string[] Highlights);

public static class AppInfo
{
    public const string AppName = "QDeepTranslate";

    public const string Author = "Nguyễn Minh Quang · 0972732750 · quang.nm200989@gmail.com";

    public const string OriginNote = "Lấy cảm hứng từ QTranslate.";

    // Sau khi tao Repo tren GitHub, dien dang "ten-tai-khoan/ten-repo" (vi du: "namnh/QDeepTranslate")
    public const string DefaultGitHubRepo = "minhquang209/QDeepTranslate";

    public static IReadOnlyList<ChangelogEntry> Changelog { get; } = new[]
    {
        new ChangelogEntry(
            "v1.1.2",
            "2026-12-17",
            "Tối ưu tốc độ, độ mượt và bộ nhớ",
            new[]
            {
                "Cửa sổ dịch vẽ bằng card đồ họa (bỏ nền trong suốt): kéo, giãn, cuộn, zoom mượt hơn và tốn ít CPU hơn; Windows 11 tự vẽ góc bo tròn, viền và bóng đổ.",
                "Mạng nhanh hơn: mở sẵn kết nối tới các nguồn dịch đang dùng (lúc khởi động và ngay khi bấm phím tắt), nhận dữ liệu nén gzip/brotli, giữ kết nối giữa các lần dịch; Claude chờ tối đa 12 giây rồi mới chuyển nguồn.",
                "Khởi động nhanh hơn: file .exe biên dịch sẵn (ReadyToRun), không nén nên không phải giải nén mỗi lần mở.",
                "Nhẹ hơn khi chạy ngầm: 30 giây sau khi đóng hết cửa sổ, app trả lại bộ nhớ không dùng cho Windows."
            }),
        new ChangelogEntry(
            "v1.1.1",
            "2026-12-16",
            "Song ngữ thêm Dịch/EN và Dịch/VN",
            new[]
            {
                "Thêm 2 kiểu song ngữ cho cả Lớp 1 và Lớp 2: Dịch/EN (bản dịch trên, tiếng Anh dưới) và Dịch/VN (bản dịch trên, tiếng Việt dưới). Nếu văn bản gốc đã là tiếng Anh / tiếng Việt thì dùng luôn bản gốc; nếu không, app tự dịch thêm 1 lần sang ngôn ngữ đó. Áp dụng cả cho Sao chép, Thay thế, ô Excel và bảng tính web."
            }),
        new ChangelogEntry(
            "v1.1.0",
            "2026-12-16",
            "Thêm tiếng Hà Lan & tiếng Khmer; lăn chuột khi ghim chỉ để cuộn",
            new[]
            {
                "Thêm 2 ngôn ngữ: NL (tiếng Hà Lan) và KM (tiếng Khmer - Campuchia) vào mọi danh sách ngôn ngữ (Lớp 1, Lớp 2, Viết lại, Cài đặt); tự nhận diện chữ Khmer và câu tiếng Hà Lan; Google, Bing và AI đều hỗ trợ.",
                "Khi đang ghim cửa sổ: lăn chuột chỉ cuộn nội dung, muốn phóng to / thu nhỏ chữ thì giữ Ctrl + lăn chuột."
            }),
        new ChangelogEntry(
            "v1.0.9",
            "2026-12-16",
            "Excel: song ngữ luôn nằm trong 1 ô + Hoàn tác",
            new[]
            {
                "Thay thế trong Excel nay luôn ghi thẳng vào từng ô (không qua clipboard) nên bản gốc + bản dịch chắc chắn nằm chung 1 ô, không nhảy thành 2 hàng; nhận diện Excel cả khi clipboard không báo là ô bảng tính.",
                "Hỗ trợ bảng tính trên trình duyệt (Google Sheets, Excel Online qua SharePoint/OneDrive): Thay thế / Sao chép dán kèm dạng bảng HTML nên song ngữ vẫn nằm gọn trong 1 ô, đúng hàng đúng cột; ô gộp trên web cũng được dựng lại y như cũ.",
                "Thêm 'Hoàn tác thay thế Excel gần nhất' ở menu khay hệ thống (Excel không cho Ctrl+Z với thay đổi ghi trực tiếp).",
                "Vùng chọn có hàng bị lọc/ẩn (số hàng copy khác vùng chọn) thì tự quay về cách dán thường để không ghi lệch ô."
            }),
        new ChangelogEntry(
            "v1.0.8",
            "2026-12-16",
            "Dịch Excel theo từng ô — song ngữ nằm gọn trong 1 ô",
            new[]
            {
                "Khi chọn các ô Excel rồi dịch, app tự nhận ra và dịch riêng từng ô; Thay thế / Sao chép dán lại đúng hàng, đúng cột, mỗi ô giữ nguyên ô của nó (ô trống vẫn trống, tối đa 300 ô mỗi lần).",
                "Bật Song ngữ thì bản gốc + bản dịch nằm chung trong 1 ô (xuống dòng trong ô như Alt+Enter), không tràn sang hàng dưới.",
                "Vùng chọn có ô gộp (Merge): Thay thế ghi thẳng vào từng ô qua Excel — giữ nguyên ô gộp, viền, font, màu; không ghi đè ô có công thức hay ô chỉ có số.",
                "Phím Dịch & thay thế (Ctrl+Shift+M) nay áp dụng luôn chế độ Song ngữ Lớp 1 và kiểu sao chép đã chọn.",
                "Sửa lỗi: danh sách 'ứng dụng loại trừ' (mặc định có EXCEL) chặn cả phím tắt Ctrl+M / Alt+W; nay chỉ tắt icon nổi và Ctrl+C+C đúng như mô tả."
            }),
        new ChangelogEntry(
            "v1.0.7",
            "2026-12-16",
            "Ghim cửa sổ giữ nguyên vị trí khi dịch đoạn mới",
            new[]
            {
                "Khi bấm Ghim (📌 / Alt+P), cửa sổ dịch đứng yên đúng chỗ và giữ nguyên độ rộng; bôi đen đoạn khác rồi bấm phím tắt dịch (vd Ctrl+Q) thì chỉ nội dung được cập nhật, không nhảy theo con trỏ và không cướp focus khỏi tài liệu đang đọc.",
                "Phím tắt mặc định cho lần cài đầu tiên: Ctrl+C+C (đúp, 150 ms), Ctrl+M dịch nhanh, Ctrl+Shift+M dịch & thay thế, Alt+M chụp OCR, Alt+W viết lại. Máy đã có cài đặt cũ giữ nguyên phím tắt đang dùng.",
                "Thêm 2 kiểu Sao chép / Thay thế: nút ↕ (có cách dòng giữa các đoạn) ⇄ ≡ (liền, không cách dòng) trên Popup; chuột phải nút ⧉ hoặc ⇄ để chọn kiểu cho riêng 1 lần. Thay thế khi đang ghim thì cửa sổ vẫn ở lại đúng chỗ.",
                "Khi đang ghim vẫn hiện icon dịch nhanh lúc bôi đen; cửa sổ tự giới hạn chiều cao để không tràn khỏi màn hình. Bỏ ghim thì mọi thứ trở lại như cũ."
            }),
        new ChangelogEntry(
            "v1.0.6",
            "2026-12-16",
            "Ưu tiên 5, nền sáng tương phản cao, Lớp 2 theo lựa chọn & Song ngữ riêng từng lớp",
            new[]
            {
                "Thêm Ưu tiên 5 (mặc định Bing) trong thứ tự nguồn dịch.",
                "Nền sáng chuyển sang trắng thuần + chữ đen thuần, viền đậm hơn, bỏ hiệu ứng chữ mờ trên Popup.",
                "Lớp 2 luôn dịch đúng ngôn ngữ đã chọn, không tự đảo khi trùng (có thể bật lại trong Cài đặt).",
                "Song ngữ tách riêng cho Lớp 1 và Lớp 2 (Tắt / EN-VI / VI-EN / Gốc-Dịch / Dịch-Gốc), chọn mặc định trong Cài đặt hoặc đổi nhanh trên Popup."
            }),
        new ChangelogEntry(
            "v1.0.5",
            "2026-12-16",
            "Nền tối tương phản cao & thông tin tác giả mới",
            new[]
            {
                "Nền tối chuyển sang đen thuần + chữ trắng thuần, viền và chữ phụ sáng hơn; chữ hiển thị sắc nét hơn (Display text mode, ClearType, làm tròn điểm ảnh).",
                "Cập nhật thông tin tác giả: Nguyễn Minh Quang · 0972732750 · quang.nm200989@gmail.com."
            }),
        new ChangelogEntry(
            "v1.0.4",
            "2026-12-16",
            "Thêm Claude API, thứ tự ưu tiên nguồn dịch và chế độ Song ngữ",
            new[]
            {
                "Thêm chế độ 'Theo thứ tự ưu tiên': chọn Ưu tiên 1–4 (Claude, Gemini, OpenAI, Google, Bing); nguồn nào lỗi, quá thời gian hoặc chưa có key sẽ tự chuyển sang nguồn kế tiếp, Google luôn làm dự phòng cuối. Nút '★ Ưu tiên' trên Popup hiện nguồn thực tế đã dùng (Ctrl+0).",
                "Thêm ô Song ngữ trên Popup (Tắt / EN/VI / VI/EN): mỗi đoạn hiện 2 ngôn ngữ, ngôn ngữ đứng trước nằm trên; Sao chép / Thay thế lấy luôn bản song ngữ.",
                "Thêm ô nhập Claude API Key (mã hóa DPAPI, hỗ trợ biến môi trường ANTHROPIC_API_KEY), chọn model claude-haiku-5-5 / claude-sonnet-5-5 / claude-opus-5-5 và nút Kiểm tra kết nối.",
                "Claude dùng được cho Dịch (nút AI), Viết lại câu (Alt+W), AI Vision OCR (Alt+Q) và Lớp dịch thứ 2; tự thử model dự phòng khi model bị gỡ hoặc quá tải (404/429/529)."
            }),
        new ChangelogEntry(
            "v1.0.3",
            "2026-12-15",
            "Lớp dịch thứ 2 song song, Zoom con lăn chuột & tối ưu AI Viết lại",
            new[]
            {
                "Thêm Lớp dịch thứ 2 song song (EN → Lớp 1: VI | Lớp 2: JA), mặc định TẮT; tự đảo đa ngữ, đổi tay trực tiếp trên Popup, nút sao chép/thay thế riêng + ⧉2, phím tắt Ctrl+Alt+C / Ctrl+Alt+Enter và bật/tắt nhanh ở System Tray.",
                "Thêm tùy chọn tự zoom to/nhỏ Popup bằng con lăn chuột không cần Ctrl (mặc định TẮT), zoom tạm thời và tự nhường cuộn dọc khi văn bản dài.",
                "Giới hạn timeout/fallback Gemini tối đa 3 model trong 12s, cache danh sách model 10 phút, chống treo trạng thái đang tải.",
                "Sửa lỗi chế độ Viết lại (Auto) tự dịch sang tiếng Anh khi câu tiếng Việt chứa thuật ngữ kỹ thuật tiếng Anh.",
                "Bổ sung thông tin tác giả, ghi nhận nền tảng QTranslate cũ, nhóm cấu hình ngôn ngữ Lớp 1 & Lớp 2 kèm ví dụ trực tiếp và khung Changelog đầy đủ trong Tab Thông tin."
            }),
        new ChangelogEntry(
            "v1.0.2",
            "2026-12-14",
            "Hỗ trợ Deskflow Client / Remote Desktop / Synergy",
            new[]
            {
                "Lọc chữ ký OwnInjectedInputTag (0x51445401) trên dwExtraInfo, nhận đầy đủ thao tác bôi đen hiện icon và phím tắt (Ctrl+C+C, Ctrl+Q, Ctrl+Shift+Q, Alt+W) qua Deskflow / RDP / Synergy.",
                "Khắc phục hiển thị dung lượng MB trong kịch bản đóng gói build_installer.ps1."
            }),
        new ChangelogEntry(
            "v1.0.1",
            "2026-12-14",
            "Bộ cài Inno Setup, Dark Mode 100%, Glossary 2 chiều & GridSplitter",
            new[]
            {
                "Hoàn thiện bộ cài đặt Inno Setup ổ C:, AppDataPaths tách dữ liệu người dùng và biểu tượng .ico đa độ phân giải.",
                "Đồng bộ Dark Mode 100% cho cả Popup & 5 Tab Cài đặt; thêm GridSplitter kéo chia ô Nguồn/Đích và tự mở rộng khung tới 78% màn hình.",
                "Nâng cấp Glossary đối chiếu 2 chiều (EN/JA ↔ VI) kèm nút + Thêm nhanh trong Tab 3; Updater hỗ trợ đường dẫn UTF-8."
            }),
        new ChangelogEntry(
            "v1.0.0",
            "2026-12-14",
            "Phát hành bản Standalone đầu tiên (.NET 8 WPF Native)",
            new[]
            {
                "Hỗ trợ đa màn hình DPI hỗn hợp (PerMonitorV2), Ctrl+C+C, Ctrl+Q, Ctrl+Shift+Q, Alt+Q (OCR), Alt+W (Viết lại 4 văn phong + Diff) và icon nổi khi bôi đen.",
                "Tích hợp Google, Bing, AI (Gemini/OpenAI) và từ điển chuyên ngành MEP (glossary.xlsx)."
            })
    };

    public static string FormatFullChangelog()
    {
        var sb = new StringBuilder();
        for (int i = 0; i < Changelog.Count; i++)
        {
            var item = Changelog[i];
            if (i > 0) sb.AppendLine();
            sb.AppendLine($"[{item.Version}] {item.Date} — {item.Summary}");
            foreach (var h in item.Highlights)
                sb.AppendLine($"  • {h}");
        }
        return sb.ToString().TrimEnd();
    }

    public static string CurrentVersion
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            if (v == null) return "1.0.0";
            return $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
        }
    }
}
