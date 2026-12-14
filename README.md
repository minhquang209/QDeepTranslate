# QDeepTranslate v1.0

Ứng dụng dịch thuật & viết lại câu siêu nhẹ cho Windows (.NET 8 WPF Native), kế thừa trải nghiệm bật nhanh của QTranslate và tích hợp sức mạnh AI đa ngữ cảnh, OCR 2 chế độ và từ điển thuật ngữ Excel/CSV.

## Tính năng nổi bật

- **Phím tắt tức thì (tùy biến được):**
  - `Ctrl + C + C` *(mặc định)*: Dịch nhanh đoạn văn bản vừa copy ngay cạnh con trỏ.
  - **Bôi đen chuột:** Hiện icon kính lúp nhỏ cạnh con trỏ (không cướp focus của AutoCAD / Excel / PDF).
  - `Ctrl + Q`: Tự copy đoạn đang chọn và dịch nhanh.
  - `Ctrl + Shift + Q`: Dịch và dán thay thế trực tiếp tại chỗ.
  - `Alt + W`: Viết lại câu chuẩn văn phong (4 chế độ: *Chuẩn hóa / Email CĐT / Kỹ thuật / Trao đổi* + tô màu Diff thêm/bớt tự động + tự hợp nhất câu pha Anh–Việt).
  - `Alt + Q`: Chụp vùng màn hình OCR 2 chế độ (*Windows OCR* offline EN/JA + tự chuyển *AI Vision OCR* cho tiếng Việt/bản vẽ CAD).
- **Co giãn khung dịch thông minh:** Kéo viền phải, viền dưới hoặc góc dưới-phải; chữ tự phóng êm theo độ rộng; giữ `Ctrl + Lăn chuột` để đổi cỡ chữ; nhấp đúp thanh tiêu đề để đặt lại mặc định.
- **Đa nguồn dịch & BYOK (mỗi người tự dùng key cá nhân):**
  - Mặc định dùng ngay không cần key (**Google Translate Free** + dự phòng **Bing**).
  - Cắm thêm **Gemini API Key** (miễn phí từ Google AI Studio) hoặc OpenAI Key trong **Cài đặt → Nguồn dịch & API** (lưu mã hóa Windows DPAPI cục bộ).
- **Từ điển thuật ngữ (`glossary.xlsx` / `.csv`):** Đặt cạnh file `.exe` với 3 cột `Source | Target | Note`; hỗ trợ vừa mở sửa bằng Excel vừa bấm `Ctrl+S` là app tự nạp lại tức thì.
- **Tự động cập nhật 1-click:** Chuột phải icon khay hệ thống → **Thông tin & Cập nhật...** (giữ nguyên `settings.json` và `glossary.xlsx`).

## Tải về & Sử dụng

Tải file `QDeepTranslate.exe` mới nhất tại: https://github.com/ndnam7693/QDeepTranslate/releases/latest và chạy trực tiếp (bản Standalone tự chạy trên Windows 10/11 64-bit, không cần cài thêm thư viện).

## Tự biên dịch từ mã nguồn

Yêu cầu `.NET 8 SDK` (`net8.0-windows10.0.19041.0`):

```powershell
dotnet test QDeepTranslate.sln
powershell -ExecutionPolicy Bypass -File .\publish_selfcontained.ps1
```
