# LiveCaptionVN

Ứng dụng desktop Windows 11 / WPF / .NET 10: mô phỏng phụ đề, kiểm tra âm thanh hệ thống và phiên dịch Anh–Việt qua Azure Speech.

Có tùy chọn **Đọc bản dịch**, mặc định tắt, với giọng Hoài My/Nam Minh, hàng đợi có giới hạn và WASAPI process loopback loại tiếng của app. [Hướng dẫn giọng AI và kiểm tra chống thu lại tiếng đọc](LiveCaptionVN/READBACK.md).

Từ PowerShell trong thư mục workspace này, build:

```powershell
dotnet build .\LiveCaptionVN\LiveCaptionVN.csproj --configuration Release
```

Chạy app (mặc định Mô phỏng, chưa thu âm):

```powershell
dotnet run --project .\LiveCaptionVN\LiveCaptionVN.csproj --configuration Release
```

Chạy kiểm tra tự động trên Windows; chương trình test mở rồi đóng cửa sổ WPF tạm, không thu WASAPI và không gọi Azure:

```powershell
dotnet run --project .\LiveCaptionVN.Checks\LiveCaptionVN.Checks.csproj --configuration Release
```

Đóng cửa sổ app trước khi build lại để tránh khóa DLL. Chế độ mô phỏng không cần Internet sau khi đã restore/build. Chọn **Kiểm tra âm thanh hệ thống** và bấm **Bắt đầu** để thử thanh mức với video; chế độ này không cần Azure.

- [Hướng dẫn chi tiết, cấu hình Azure bằng PowerShell, thử video và đo độ trễ](LiveCaptionVN/README.md)
- [Kết quả build, kiểm tra tự động và các ca âm thanh/Azure còn chờ xác nhận](LiveCaptionVN/TEST-RESULTS.md)

Mã đã build và kiểm tra bằng dữ liệu tổng hợp/session giả lập. Chưa xác nhận thu video thật hoặc dịch qua Azure thật; xem bảng kiểm thử trong liên kết trên.
