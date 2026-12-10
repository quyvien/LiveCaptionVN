# LiveCaptionVN

> **Người dùng:** chỉ cần tải `LiveCaptionVN-win-Setup.exe` và làm theo **[Hướng dẫn cài đặt và sử dụng](HUONG-DAN-CAI-DAT.md)**. Không cần cài .NET, Python hay chạy lệnh nào. Phần bên dưới dành cho người phát triển.

**Luồng mới:** nút **Phụ đề nổi** mở cửa sổ kéo thả, ghim, chọn song ngữ/Việt và bật/tắt giọng. Nút **Xem video + SRT / YouTube** mở trình phát video cục bộ, tự nhận SRT cùng tên và chuẩn bị NLLB/Piper trước mốc phát. Tiện ích Chrome/Edge đồng bộ vị trí YouTube thật; nếu không có track tiếng Anh có thể truy cập, dùng SRT được phép sử dụng hoặc chuyển sang phiên dịch trực tiếp. Xem [cách chạy và kiểm thử](docs/VIDEO-MODE.md) và [kết quả triển khai](docs/reports/IMPLEMENTATION-2026-11-14.md).

Mục tiêu chính: **lồng tiếng Việt trực tiếp khi xem YouTube trên Windows 11**. Một lần bấm **Bắt đầu** mở cả phiên nghe tiếng Anh, dịch, phụ đề song ngữ và giọng AI trong khi video tiếp tục chạy. Ứng dụng dùng WPF / .NET 10, có backend trên máy và backend Azure chọn riêng.

Cập nhật 14/11/2026: mặc định chọn **Lồng tiếng trên máy**, dùng Whisper.net + NLLB-200 distilled 600M + Piper vi_VN-vais1000-medium, **không cần bất kỳ khóa API nào**. Model đã được tải và thử trên mẫu tiếng Anh ở workspace hiện tại. [Cách tải/cài lại model, kết quả đo và thử YouTube](docs/LOCAL-MODE.md).

Mở video tiếng Anh, giữ chế độ mặc định **Lồng tiếng trên máy**, rồi bấm **Bắt đầu**. Nút **Tắt giọng đọc** chuyển sang chỉ xem phụ đề mà vẫn nghe/dịch video; **Dừng** dừng cả thu âm và giọng AI. Có xử lý theo đoạn và độ trễ vài giây; xem số đo trong hướng dẫn. Azure, Hoài My/Nam Minh được ẩn khỏi giao diện thường vì máy chưa có cấu hình; mã và tài liệu vẫn giữ để dùng sau.

Giao diện thường chỉ hiện lồng tiếng trên máy, mô phỏng và kiểm tra âm thanh. Tác vụ chạy VS Code mở bản trên máy, không hỏi khóa. Khi cần khôi phục giao diện Azure, chạy cùng lệnh app với `-- --azure` sau khi cấu hình; tác vụ Azure cũ được giữ ở `.vscode/tasks.azure.example.json` để tham khảo, không nằm trong danh sách Run Task mặc định.

Từ PowerShell trong thư mục workspace này, build:

```powershell
dotnet build .\LiveCaptionVN\LiveCaptionVN.csproj --configuration Release
```

Chạy app (mặc định trên máy, chưa thu âm):

```powershell
dotnet run --project .\LiveCaptionVN\LiveCaptionVN.csproj --configuration Release
```

Chạy kiểm tra tự động trên Windows; chương trình test mở rồi đóng cửa sổ WPF tạm, không thu WASAPI và không gọi Azure:

```powershell
dotnet run --project .\LiveCaptionVN.Checks\LiveCaptionVN.Checks.csproj --configuration Release
```

Đóng cửa sổ app trước khi build lại để tránh khóa DLL. Chế độ mô phỏng không cần Internet sau khi đã restore/build. Chọn **Kiểm tra âm thanh hệ thống** và bấm **Bắt đầu** để thử thanh mức với video; chế độ này không cần Azure.

Khi thử offline, chọn **Mô phỏng** và tắt giọng đọc trước khi Bắt đầu. Khi chỉ kiểm tra đầu ra mặc định, chọn **Kiểm tra âm thanh hệ thống** và tắt đọc trước khi Bắt đầu.

- [Hướng dẫn chi tiết, cấu hình Azure bằng PowerShell, thử video và đo độ trễ](docs/DEVELOPER-GUIDE.md)
- [Kết quả build, kiểm tra tự động và các ca âm thanh/Azure còn chờ xác nhận](docs/reports/TEST-RESULTS.md)
- [Nghiệm thu lồng tiếng YouTube trên cùng loa/tai nghe](docs/YOUTUBE-ACCEPTANCE.md)
- [Sửa lỗi thiếu cấu hình Azure, nhập khóa ẩn và chạy/debug đúng môi trường](docs/AZURE-SETUP.md)

Mã đã build và kiểm tra bằng dữ liệu tổng hợp/session giả lập. Chưa xác nhận thu video thật hoặc dịch qua Azure thật; xem bảng kiểm thử trong liên kết trên.

Đã thử thêm **ba model trên máy thật** bằng WAV tiếng Anh công khai, sinh giọng Việt và phát/hủy bằng bộ phát Windows. Đây chưa phải nghiệm thu YouTube hoặc xác nhận bằng tai người dùng. NLLB có giấy phép phi thương mại; chế độ này dành cho bản thử nghiệm cá nhân. Models/runtime nằm trong `models/`, `.local-runtime/` và được Git bỏ qua.

## Giấy phép

Mã nguồn dùng giấy phép [MIT](LICENSE). Phông Be Vietnam Pro dùng giấy phép SIL OFL ([OFL.txt](LiveCaptionVN/Fonts/OFL.txt)).

Các mô hình app tải về máy (Whisper, NLLB-200, OPUS-MT, VieNeu-TTS…) không nằm trong repo và theo giấy phép riêng của từng mô hình. NLLB-200 chỉ cho phép dùng phi thương mại.
