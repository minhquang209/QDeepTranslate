# QDeepTranslate v1.0

Ứng dụng dịch thuật & viết lại câu siêu nhẹ cho Windows (.NET 8 WPF Native), kế thừa trải nghiệm bật nhanh của QTranslate và tích hợp sức mạnh AI đa ngữ cảnh, OCR 2 chế độ và từ điển thuật ngữ Excel/CSV.

## Tính năng nổi bật

- **Phím tắt tức thì (tùy biến được):**
  - `Ctrl + C + C` *(mặc định)*: Dịch nhanh đoạn văn bản vừa copy ngay cạnh con trỏ.
  - **Bôi đen chuột:** Hiện icon kính lúp nhỏ cạnh con trỏ (không cướp focus của AutoCAD / Excel / PDF).
  - `Ctrl + M`: Tự copy đoạn đang chọn và dịch nhanh.
  - `Ctrl + Shift + M`: Dịch và dán thay thế trực tiếp tại chỗ.
  - `Alt + W`: Viết lại câu chuẩn văn phong (4 chế độ: *Chuẩn hóa / Email CĐT / Kỹ thuật / Trao đổi* + tô màu Diff thêm/bớt tự động + tự hợp nhất câu pha Anh–Việt).
  - `Alt + M`: Chụp vùng màn hình OCR 2 chế độ (*Windows OCR* offline EN/JA + tự chuyển *AI Vision OCR* cho tiếng Việt/bản vẽ CAD).
- **Co giãn khung dịch thông minh:** Kéo viền phải, viền dưới hoặc góc dưới-phải; chữ tự phóng êm theo độ rộng; giữ `Ctrl + Lăn chuột` để đổi cỡ chữ; nhấp đúp thanh tiêu đề để đặt lại mặc định.
- **Đa nguồn dịch & BYOK (mỗi người tự dùng key cá nhân):**
  - Mặc định dùng ngay không cần key (**Google Translate Free** + dự phòng **Bing**).
  - Cắm thêm **Gemini API Key** (miễn phí từ Google AI Studio) hoặc OpenAI Key trong **Cài đặt → Nguồn dịch & API** (lưu mã hóa Windows DPAPI cục bộ).
  - **Claude (Anthropic):** tạo key tại console.anthropic.com → dán vào ô **Claude API Key**, chọn **AI Provider = Anthropic Claude**, bấm **Kiểm tra kết nối**. Model gợi ý: `claude-haiku-5-5` (nhanh, rẻ) hoặc `claude-sonnet-5-5` (chất lượng cao). Có thể đặt biến môi trường `ANTHROPIC_API_KEY` thay cho việc nhập key.
  - **Thứ tự ưu tiên:** Cài đặt → Nguồn dịch & API → Nguồn dịch mặc định = *Theo thứ tự ưu tiên*, rồi chọn Ưu tiên 1–5 (ví dụ Claude → Gemini → OpenAI → Google → Bing). Nguồn lỗi/chưa có key sẽ tự bỏ qua; Google luôn là dự phòng cuối. Viết lại câu và AI Vision OCR cũng theo thứ tự các AI trong danh sách.
  - **Song ngữ:** chọn riêng cho Lớp 1 và Lớp 2 (Tắt / EN/VI / VI/EN / Gốc trên–Dịch dưới / Dịch trên–Gốc dưới / Dịch/EN / Dịch/VN) trong Cài đặt hoặc ngay trên cửa sổ dịch; nút Sao chép/Thay thế lấy cả bản song ngữ.
  - **Lớp 2:** luôn dịch sang đúng ngôn ngữ đã chọn; muốn tự đảo khi trùng ngôn ngữ thì tick ô *Tự đảo nếu trùng nguồn hoặc Lớp 1* trong Cài đặt.
- **Từ điển thuật ngữ (`glossary.xlsx` / `.csv`):** Đặt cạnh file `.exe` với 3 cột `Source | Target | Note`; hỗ trợ vừa mở sửa bằng Excel vừa bấm `Ctrl+S` là app tự nạp lại tức thì.
- **Tự động cập nhật 1-click:** Chuột phải icon khay hệ thống → **Thông tin & Cập nhật...** (giữ nguyên `settings.json` và `glossary.xlsx`).

## Tải về & Sử dụng

Tải file `QDeepTranslate.exe` mới nhất tại: https://github.com/minhquang209/QDeepTranslate/releases/latest và chạy trực tiếp (bản Standalone tự chạy trên Windows 10/11 64-bit, không cần cài thêm thư viện).

## Tự biên dịch từ mã nguồn

Yêu cầu `.NET 8 SDK` (`net8.0-windows10.0.19041.0`):

```powershell
dotnet test QDeepTranslate.sln
powershell -ExecutionPolicy Bypass -File .\publish_selfcontained.ps1
```

## Tác giả

Nguyễn Minh Quang · 0972732750 · quang.nm200989@gmail.com
