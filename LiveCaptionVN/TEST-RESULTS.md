# Kết quả và kiểm thử thủ công

Ngày: 13/11/2026, Windows 11 x64, SDK 10.0.404, cấu hình Release.

## Đã kiểm tra

- WPF ban đầu đã được người dùng mở và gửi ảnh ở mốc 1.
- Bản có các chế độ mới build Release thành công, 0 warning, 0 error.
- 47 kiểm tra logic/âm thanh tổng hợp/hàng đợi đọc đạt: cập nhật tạm, chốt không trùng, câu lặp hợp lệ, giữ toàn bộ lịch sử trong phiên, reset, kết quả rỗng, kết quả chốt thiếu dịch, trạng thái có tiếng/im lặng, chặn Bắt đầu mô phỏng trùng, dừng mô phỏng không phát callback muộn, mở lại mô phỏng, thiếu cấu hình Azure, vùng dạng URL bị từ chối trước khi gọi mạng.
- Chuyển đổi tổng hợp IEEE float stereo 48 kHz, PCM16 stereo 44,1 kHz, PCM16 mono 16 kHz sang PCM16 mono 16 kHz: một giây tạo đúng 32.000 byte; biên độ và tần số 440 Hz được giữ trong sai số kiểm tra.
- Luồng tổng hợp không có gói tạo im lặng số; tín hiệu mới xuất hiện trong hai lần đọc 20 ms; hết tín hiệu quay lại im lặng.
- 33 kiểm tra WPF trong chương trình đạt: khởi tạo cửa sổ, trạng thái nút khi chạy, phụ đề tạm chưa thêm lịch sử, hai dòng và lịch sử chốt, UI đứng yên sau Dừng, phiên mới xóa lịch sử, cảnh báo gửi Azure, báo thiếu cấu hình và phục hồi nút, đóng cửa sổ khi mô phỏng đang chạy. Với session giả lập: trạng thái đang kết nối, chặn Bắt đầu trùng khi chuyển trạng thái, chờ âm thanh, mức và trạng thái khi có tiếng, im lặng, bản dịch tạm, kết quả chốt lặp, lỗi/hủy phiên giải phóng đúng một lần, callback cũ không tác động phiên mới, Dừng phiên thay thế, Dừng khi đang kết nối, đóng cửa sổ khi phiên đang chạy.
- Công cụ điều khiển cửa sổ Windows bên ngoài chưa dùng được: lỗi `Computer Use native pipe is unavailable`. Kiểm tra WPF ở trên là test trong chương trình, không phải xác nhận thao tác chuột thật hoặc đánh giá bố cục bằng ảnh.

## Chưa kiểm thử bằng âm thanh thật

### Bổ sung tính năng đọc bản dịch

- Đã nâng NAudio lên 3.3.0; build Release và các kiểm tra chuyển đổi âm thanh tổng hợp vẫn đạt.
- Kiểm tra Windows API thật: kích hoạt process loopback loại cây tiến trình thành công; không bắt đầu thu hoặc phát trong phép thử. Chưa xác nhận cách ly bằng âm thanh thật.
- Hàng đợi và worker được thử FIFO, chống trùng, giới hạn 3 đoạn chờ, bỏ đoạn quá 8 giây, bỏ đoạn trễ trong lúc tổng hợp, hủy tổng hợp/phát, lựa chọn giọng và lỗi TTS. WPF được thử mặc định tắt, không khởi tạo TTS khi chỉ bật tùy chọn ở trạng thái dừng, thiếu cấu hình TTS vẫn chạy mô phỏng, tắt đọc giữ phụ đề, Dừng/đóng hủy tiếng, lỗi cách ly không cho TTS chạy. Đây đều là TTS/playback/session giả lập.
- Chờ người dùng: nghe cả Hoài My/Nam Minh; video và tiếng AI trên cùng đầu ra; tiếp tục dịch video khi AI đọc; tạm dừng video và xác nhận tiếng AI không tạo phụ đề; Dừng và đóng app phải ngắt tiếng thật. Xem [READBACK.md](READBACK.md) để làm từng bước.

Chưa mở WASAPI trong bộ kiểm tra tự động, chưa xác nhận thanh mức theo video. Chưa có khóa/vùng Azure trong môi trường của tiến trình triển khai; chưa xác nhận bản dịch từ dịch vụ, sai khóa/vùng từ dịch vụ, mất mạng hoặc độ trễ thật. Chưa đánh dấu các ca dưới đây đạt.

| Ca kiểm thử | Thao tác | Kết quả cần đạt | Trạng thái |
|---|---|---|---|
| Chưa Bắt đầu | Mở app, phát video | Không thu, thanh mức 0% | Chờ người dùng |
| Có âm thanh | Chọn Kiểm tra âm thanh hệ thống, Bắt đầu, phát video tiếng Anh nghe rõ | Hiện thiết bị và định dạng; thanh mức thay đổi | Chờ người dùng |
| Im lặng | Tạm dừng video và các nguồn phát khác, chờ một giây | Thanh mức về gần 0%; không báo lỗi | Chờ người dùng |
| Mở lại thiết bị | Dừng, Bắt đầu, phát lại video; lặp ba lượt | Mức về 0 khi dừng; mở lại vẫn thu; không lỗi thiết bị bận | Chờ người dùng |
| Thay thiết bị | Dừng, đổi đầu ra mặc định Windows, Bắt đầu | Hiển thị và thu từ đầu ra mới | Chờ người dùng |
| Đóng khi thu | Đóng cửa sổ khi đang Kiểm tra âm thanh | App thoát; mở lại thu được | Chờ người dùng |
| Dịch thật | Có cấu hình đúng, chọn Azure, Bắt đầu, phát video | Cảnh báo gửi âm thanh; phụ đề tạm cập nhật; câu chốt vào lịch sử một lần | Chờ Azure |
| Im lặng với Azure | Tạm dừng video sau một câu; tiếp tục sau 10 giây | Câu được chốt; không thêm hàng rỗng; tiếp tục dịch | Chờ Azure |
| Khóa/vùng sai | Đặt giá trị sai trên máy rồi mở lại app và Bắt đầu Azure | Báo lỗi xác thực/kết nối, dừng thu; sửa cấu hình mở lại được | Chờ Azure |
| Mất mạng | Khi Azure đang dịch, người dùng tắt mạng rồi chờ SDK báo ngắt | UI phản hồi, báo lỗi, dừng thu và giải phóng; có mạng bấm Bắt đầu để mở lại | Chờ Azure |
| Trùng lịch sử thật | Nói/phát một câu dài có nhiều bản tạm | Một câu chốt chỉ một hàng; nói lại câu đó vẫn thêm hàng mới | Chờ Azure |
| Độ trễ | Đo 10 câu theo README | Ghi từng phép đo, trung vị, lớn nhất; chưa đặt ngưỡng khi chưa có dữ liệu | Chờ Azure |

Đối với ca mất mạng, SDK có thể chỉ báo lỗi sau thời gian timeout của dịch vụ. Chưa kiểm chứng thời gian phát hiện và dừng trong điều kiện mạng thật. Không tự chuyển thiết bị hoặc tự nối lại Azure trong bản này.
