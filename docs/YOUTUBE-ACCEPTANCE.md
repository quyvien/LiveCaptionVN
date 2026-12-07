# Nghiệm thu lồng tiếng Việt trực tiếp trên YouTube

Cập nhật: mặc định app hiện dùng **Lồng tiếng trên máy**, không yêu cầu Azure. Xem [LOCAL-MODE.md](LOCAL-MODE.md) cho model đã tải, kết quả mẫu thật và bước thử YouTube/Piper. Các hướng dẫn cấu hình Azure bên dưới dành cho chế độ Azure được giữ lại. Chưa xác nhận YouTube thật cho cả hai chế độ.

Mục tiêu: trên Windows 11, video tiếng Anh vẫn chạy trong khi LiveCaptionVN liên tục nghe, dịch, hiển thị Anh–Việt và đọc tiếng Việt. Người dùng chỉ bấm Bắt đầu một lần cho mỗi phiên; không bấm sau mỗi câu.

## Trạng thái hiện tại

- Build Release: đạt, không lỗi/cảnh báo.
- Tự động: 64 kiểm tra logic/chuyển đổi/hàng đợi và 37 kiểm tra WPF đạt. Bao gồm mặc định lồng tiếng + Hoài My, một lần Start mở phiên và worker đọc, nút tắt giọng giữ phụ đề, câu chốt sớm vẫn được đọc, giữ lịch sử khi bỏ đoạn, hủy đọc khi Dừng/đóng và lỗi TTS không làm hỏng phiên phụ đề. Các phần TTS/playback/phiên trong kiểm tra này là giả lập.
- API process loopback: đã kích hoạt được trên Windows ở lượt kiểm tra trước, không bắt đầu thu trong phép thử.
- **Nghiệm thu YouTube thật: chưa thực hiện.** Chưa có `SPEECH_KEY` hoặc `SPEECH_REGION` trong môi trường tiến trình hay biến User trên máy triển khai. Chưa nghe giọng Azure thật, chưa xác nhận tiếng AI bị loại khỏi âm thanh thu. Không đánh dấu đạt các ca âm thanh thật dựa trên test giả lập.

## Chuẩn bị một lần

Theo README để cấu hình khóa và vùng tài nguyên Azure Speech hỗ trợ dịch và TTS. Nhập khóa thật bằng lời nhắc che ký tự trong PowerShell (không gửi khóa vào cuộc trò chuyện):

```powershell
$env:SPEECH_KEY = [System.Net.NetworkCredential]::new('', (Read-Host 'Nhập khóa Azure Speech' -AsSecureString)).Password
```

Đặt vùng đúng tài nguyên; ví dụ mẫu:

```powershell
$env:SPEECH_REGION = 'southeastasia'
```

Chạy app từ chính PowerShell đã đặt hai biến:

```powershell
dotnet run --project .\LiveCaptionVN\LiveCaptionVN.csproj --configuration Release
```

Chọn một video YouTube tiếng Anh có lời nói rõ, nhiều câu và khoảng nghỉ. Trong Windows, cho trình duyệt và LiveCaptionVN phát qua cùng một loa/tai nghe, không tắt âm video. Không dùng micro hoặc trình phát giọng bên ngoài app để thay phép thử này. App không can thiệp video, không tự giảm âm lượng tiếng Anh; chỉnh mức nghe trong Windows nếu cần.

## Các ca cần xác nhận

| Ca | Thao tác và tiêu chí đạt | Kết quả hiện tại |
|---|---|---|
| Một lần Bắt đầu | Mở video, giữ chế độ mặc định và Hoài My, bấm Bắt đầu **một lần**. Nguồn thu ghi process loopback loại LiveCaptionVN và tiến trình con. Nghe nhiều câu Việt liên tiếp và nhìn thấy phụ đề Anh–Việt theo video. | Chờ xác nhận |
| Vừa nghe AI vừa dịch | Để video chạy trong khi AI đọc. Các câu tiếng Anh kế tiếp vẫn được nhận dạng, dịch và thêm vào lịch sử. | Chờ xác nhận |
| Không thu lại tiếng AI | Tạm dừng video trong lúc đoạn Việt dài còn đang đọc. Không phát nguồn khác. Sau khi bộ đệm video hết, không có câu phụ đề mới từ tiếng AI; mức thu gần 0 dù vẫn nghe giọng AI. Phát video lại thì dịch tiếp. | Chờ xác nhận |
| Chỉ xem phụ đề | Khi đang đọc, bấm Tắt giọng đọc. Tiếng dừng, đoạn chờ không phát; phụ đề video tiếp tục. Bật lại chỉ đọc câu mới. | Chờ xác nhận |
| Dừng cả phiên | Khi AI đọc, bấm Dừng. Thu và tiếng đều dừng. Bắt đầu lại tạo phiên mới, không phát đoạn cũ. | Chờ xác nhận |
| Đóng app | Đóng cửa sổ khi đọc. Tiếng dừng và app thoát. | Chờ xác nhận |
| Theo kịp video | Với video nói nhanh, chỉ có một đoạn đọc tại mỗi thời điểm; bỏ đoạn chờ cũ nếu đầy/quá 8 giây, nhưng tất cả câu chốt còn trong lịch sử của phiên. | Chờ xác nhận |
| Lỗi TTS | Nếu Azure báo lỗi tổng hợp hoặc playback, dòng đọc báo lỗi; phụ đề tiếp tục khi dịch vẫn hoạt động. Tắt/bật đọc để thử lại. | Chờ xác nhận |

Nếu không thiết lập được process loopback, app giữ phụ đề và báo đọc không khả dụng; ca chống thu lại tiếng AI chưa đạt, không tự chuyển sang phát giọng bằng nguồn không được cách ly.

Khi báo kết quả, gửi tên hoặc URL video, thiết bị đầu ra, giọng đã chọn, có nghe Việt liên tục không, video có tiếp tục được dịch khi AI đọc không, có phụ đề phát sinh từ tiếng AI không và Dừng có ngắt tiếng không. Gửi thông báo lỗi nếu có; không gửi khóa.
