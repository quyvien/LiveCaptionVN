# Kết quả phát triển LiveCaptionVN — 14/11/2026

## Điểm xuất phát

Repo gốc: `354fb8ec0e33aa734389e46d944130ded72adb6c`. Giữ tài liệu baseline đã tạo ở `LATENCY-BASELINE-2026-11-14.md`. Build đầu lượt này: đạt, 0 lỗi/0 cảnh báo; kiểm thử đầu lượt: **72 core + 42 WPF** đạt.

Đã đọc hướng dẫn VietNote, đặc biệt Phiên dịch/lồng tiếng, phụ đề nổi và Xem video: https://vietnote.vn/huong-dan. Chỉ tham khảo luồng sử dụng, không sao chép backend trong archive VietNote sang dự án.

Không có phép đo YouTube bằng bản ghi trước thay đổi. Chưa có số liệu sau thay đổi tương ứng, vì Windows Computer Use vẫn báo thiếu native pipe. Không tuyên bố cải thiện bao nhiêu giây hoặc đạt đồng bộ nghe thật.

## Đã triển khai

- Giữ WPF, Start/Stop, Whisper.net + NLLB INT8 + Piper trên máy, Azure tùy chọn và cơ chế WASAPI process loopback có fallback chỉ phụ đề.
- Cửa sổ phụ đề nổi có kéo/ghim, tiếng Việt/song ngữ và bật/tắt đọc; đồng bộ với cửa sổ chính hoặc cửa sổ video sở hữu nó.
- Trạng thái đọc theo ID đoạn trong lịch sử: chờ/tổng hợp/đang đọc/đã đọc/bỏ/hủy/lỗi. Đoạn đã chốt không biến mất khi bỏ đọc.
- Trace JSONL opt-in dùng Stopwatch C# chung, không ghi nội dung/PCM/khóa; có nhận PCM đầu, segment ID, bỏ trước ASR, nhận dạng, dịch, TTS, UI và gọi phát.
- Trình phát video cục bộ WPF MediaElement; SRT tiếng Anh UTF-8, tự nhận cùng tên, kiểm tra mốc lỗi, chuẩn bị tối đa 8 đoạn/45 giây phía trước trong RAM bằng NLLB/Piper sẵn có. Không cần khóa hay backend mới.
- Lịch đọc theo video.Position, dừng tiếng khi pause, hủy vị trí cũ khi seek, cập nhật khi đổi tốc độ. Deadline cắt audio dài ở biên nguồn/đầu đoạn kế, không phát chồng. Có lý do cắt/bỏ trong lịch sử.
- Tiện ích Chrome/Edge MV3 + server loopback ghép nối bằng token, chỉ tab đã chọn gửi vị trí YouTube thật. Đổi video bỏ SRT cũ, mất cập nhật ngắt tiếng. Chỉ đọc TextTrack tiếng Anh truy cập được hoặc SRT người dùng cung cấp; thiếu nguồn có nút về trực tiếp.
- Không thay đổi âm lượng nguồn tự động; chưa thêm ducking, time-stretch, ghi chú hay tóm tắt.

## Kiểm chứng

| Phép thử | Kết quả | Giới hạn |
|---|---|---|
| Build Release | Đạt, không lỗi/cảnh báo | Không chứng minh UI/âm thanh ngoài thực tế |
| Sau mốc 1, hồi quy | 72 core + 42 WPF đạt | Capture/TTS giả lập |
| Bộ core/WPF mở rộng | 93 core + 43 WPF đạt | Gồm SRT, seek/pause/rate, bounded look-ahead, drop ID/history, HTTP loopback thật; không gọi API |
| Script tiện ích qua Node VM | 4 nhóm kiểm tra đạt | HTML/chrome API giả lập, chưa chạy trên YouTube thật |
| Backend xem video local thật | 10/10 câu SRT có bản dịch và WAV không im lặng | Không phát tiếng, không chép audio nguồn; không phải trễ nghe |
| WPF video thật với MP4 tự tạo | 8 ca đạt: mở decoder, đồng hồ chạy, pause, seek tới/lui, 1,5×, Stop/Start, đóng lúc đọc | Video tổng hợp 70 giây, tắt âm nguồn, TTS giả; không đo tai/loa |
| Windows process loopback | Kích hoạt API loại cây tiến trình thành công | Không bắt đầu thu; chưa chứng minh video/TTS được cách ly khi chạy thật |
| YouTube + phụ đề/giọng thật, bản ghi chung | Chưa xác nhận | Cần thử thủ công như VIDEO-MODE.md |

Trong một lượt UI, bài kiểm tra tốc độ dùng khoảng đo 550 ms ngay sau seek bị ảnh hưởng thời gian decoder ổn định. Đã sửa bài kiểm tra để đợi decoder chạy ổn định và đo 1.200 ms sau khi đổi tốc độ; lượt sau quan sát đồng hồ 1,500× và đạt. Không sửa kết quả này thành độ trễ lồng tiếng.

Kiểm tra scheduler cũng được sửa để tiếp tục gọi Tick như timer UI khi chờ việc hủy hoàn tất: `Active == 0` của backend giả có thể xảy ra trước khi Task bao ngoài hoàn tất. Việc chỉ tick một lần rồi đứng chờ làm bài test timeout dù host thực tế tiếp tục tick. Không nới quy tắc chống phát chồng trong mã sản phẩm.

Backend 10 câu tạo kết quả thật tại `artifacts/video-smoke/result.json`, WAV từng đoạn cùng thư mục. Lượt đã chạy: nạp NLLB/Piper 22,401 giây; thời gian dịch+tạo WAV câu đầu 4,556 giây, các câu còn lại 0,351–0,747 giây. Đây là các câu ngắn tự tạo và đo chuẩn bị từ văn bản; không đem so với benchmark JFK, không thay số đo phụ đề hiện/giọng nghe từ YouTube. Xem JSON cho thời lượng từng câu và bản dịch.

MP4 + SRT thử thao tác nằm tại `artifacts/video-fixture/ten-cues.mp4` và `ten-cues.srt`. Câu tiếng Anh do Windows Microsoft David Desktop tổng hợp, không phải đoạn video người dùng xem. Gói helper imageio-ffmpeg 0.6.0 chỉ đặt trong `artifacts/media-fixture-tools`; app không cần nó để chạy. Script tái tạo yêu cầu đường dẫn FFmpeg rõ ràng.

## Chưa thể nghiệm thu

| Chỉ tiêu thực tế (giây) | Trước thay đổi | Sau thay đổi |
|---|---|---|
| Trực tiếp: phụ đề Việt chốt − cuối câu Anh | Chưa đo | Chưa đo |
| Trực tiếp: âm Việt đầu − cuối câu Anh | Chưa đo | Chưa đo |
| Trực tiếp: âm Việt đầu − đầu câu Anh | Chưa đo | Chưa đo |
| Dịch trước: âm Việt đầu − mốc đầu cue nguồn | Chưa đo | Chưa đo |
| Trung vị/chậm nhất từng lượt ≥10 đoạn | Chưa đo | Chưa đo |
| Số bỏ/cắt/trùng trên YouTube, giọng tụt khi nói nhanh | Chưa xác định | Chưa xác định |

Không đánh dấu 0 đoạn bỏ đọc khi chưa có bản ghi. Cần cùng video, cùng khoảng, cùng thiết bị và cùng tốc độ để so sánh trước/sau. Hướng dẫn thao tác, lệnh chạy, cách ghép extension và phép đo tại `VIDEO-MODE.md`.

Các giới hạn có chủ ý: nhiều video YouTube không công khai cue qua TextTrack nên cần SRT hợp lệ hoặc chế độ trực tiếp; điều khiển tab thực hiện tại YouTube; giọng giữ tốc độ tự nhiên, có thể cắt đoạn dài; tiếp tục giữa cue có thể đọc lại đầu cue; codec local phụ thuộc Windows. Chưa kiểm chứng chống tự thu tiếng AI, màn hình toàn màn hình, âm nghe được trên thiết bị vật lý và hành vi quảng cáo YouTube thật.
