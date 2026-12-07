# Đo hiện trạng độ trễ LiveCaptionVN — 14/11/2026

## Kết quả phiên kiểm tra

**Chưa đo được độ trễ YouTube thực tế.** Không có bản ghi màn hình/âm thanh để đánh dấu hoặc ghép câu. Không sửa hiệu năng hay mã xử lý của ứng dụng.

- Mã kiểm tra: commit `354fb8ec0e33aa734389e46d944130ded72adb6c`; working tree sạch trước khi thêm báo cáo này.
- Đã chạy `dotnet build .\LiveCaptionVN\LiveCaptionVN.csproj --configuration Release`: thành công, 0 lỗi, 0 cảnh báo.
- Đã kiểm tra file Python runtime và các file bắt buộc của Whisper, NLLB, Piper: có mặt, kích thước khác 0. Chưa xác nhận suy luận mới trong phiên này.
- Chế độ sẵn có theo mã/cấu hình: **Lồng tiếng trên máy**, Whisper base.en → NLLB-200 distilled 600M INT8 CPU → Piper vi_VN-vais1000-medium. Giao diện mặc định chọn chế độ này và bật Đọc bản dịch. Đây chưa phải xác nhận chế độ đang chạy trong cửa sổ thật. **Chế độ đã đo thực tế: chưa có**, cả trên máy lẫn API.
- Không truy cập được Windows Computer Use: `Computer Use native pipe is unavailable: failed to connect native pipe: The system cannot find the file specified. (os error 2)`. Lỗi lặp lại sau thử lại và reset phiên JavaScript.
- Vì vậy chưa xác nhận video, đoạn phát, tốc độ thực tế, tên loa/tai nghe, phụ đề hiện trên màn hình hoặc âm thanh nghe được. Tra cứu lệnh không tìm thấy ffmpeg/ffprobe/OBS/yt-dlp trong PATH; điều này không chứng minh chúng chưa được cài.

| Chỉ tiêu | Trạng thái |
|---|---|
| Số câu đo được | 0 |
| Độ trễ phụ đề/giọng câu đầu | Chưa đo |
| Trung vị/chậm nhất, riêng từng lượt và từng cách tính | Chưa đo |
| Số câu bỏ đọc, đọc trùng, không xác định | Chưa xác định |
| Giọng tụt dần khi nói nhanh | Chưa xác định |
| Chênh lệch khung hình đến giọng AI | Chưa đo; chỉ cần nếu chọn mốc hình ảnh |

Không dùng số benchmark WAV cũ trong LOCAL-MODE.md để thay các phép đo này.

## Những gì mã cho biết trước khi thử

Đây là cấu hình/luồng xử lý, không phải số đo độ trễ:

- `LocalSession.StartAsync` nạp Whisper và đợi worker NLLB/Piper sẵn sàng **trước khi bắt đầu thu âm**. Phát video khi đang nạp có thể mất đầu câu; cần ghi riêng trường hợp này thay vì coi câu không thu được là một độ trễ hữu hạn.
- `LocalSegmenter` chốt sau khoảng 0,7 giây im lặng hoặc giới hạn đoạn khoảng 6 giây, có preroll 0,2 giây. Đoạn app có thể chứa nhiều câu hoặc cắt ngang câu.
- `LocalSession` xử lý Whisper rồi NLLB tuần tự; kênh chỉ giữ 2 đoạn chờ và bỏ đoạn cũ khi đầy. Đoạn bị bỏ ở đây có thể không xuất hiện trong lịch sử phụ đề.
- `LocalWorker` dùng một semaphore chung cho dịch và tổng hợp; hai công việc chờ nhau. Piper trả về WAV hoàn chỉnh trước khi phát, chưa có đường streaming âm đầu tiên.
- `MainWindow` đưa cập nhật lên Dispatcher, cập nhật văn bản và nhãn ĐÃ CHỐT rồi xếp hàng đọc. Thời điểm gán control chưa chứng minh khung hình đó đã hiển thị.
- `ReadbackQueue` giữ tối đa 3 đoạn chờ và bỏ đoạn quá 8 giây từ lúc nhận bản chốt, kể cả kiểm tra lại sau tổng hợp. Lịch sử phụ đề độc lập với hàng đợi đọc.
- `MemoryAudioPlayer` gọi WaveOut.Play với buffer 40 ms, 2 buffer. Lúc gọi Play chưa chứng minh âm đầu tiên đã nghe qua thiết bị.
- Nguồn thu khi đọc dùng process loopback loại app và tiến trình con; nếu cách ly thất bại, mã giữ phụ đề và ngăn đọc. Cần kiểm tra giọng thực sự bật trước khi ghi chính thức.
- Chưa có log xuyên suốt dùng một đồng hồ monotonic chung. `sessionClock` phục vụ trạng thái âm thanh; `perf_counter` của worker chỉ trả thời lượng tác vụ. Không cộng các thời lượng này thành độ trễ nghe thực tế.

## Tự ghi để hoàn tất phép đo

1. Dùng OBS Studio, đặt YouTube và LiveCaptionVN cạnh nhau, nhìn rõ vùng **ĐÃ CHỐT**, câu Việt, lịch sử và trạng thái đọc. Chọn **Display Capture** cho vùng màn hình đó; đặt 60 fps nếu máy đáp ứng. Dùng **Desktop Audio** hoặc một **Audio Output Capture** trỏ đúng loa/tai nghe chung, tắt Mic/Aux nếu không dùng. Tránh thu cùng đầu ra hai lần hoặc bật monitoring gây vọng. OBS có hướng dẫn [nguồn hình](https://obsproject.com/kb/Sources-Guide) và [nguồn âm thanh](https://obsproject.com/kb/audio-sources).
2. Ghi thử một đoạn ngắn có cả tiếng Anh và Piper; dừng, mở file và nghe lại. Chỉ ghi chính thức khi nghe rõ cả hai, không clipping/vọng, chữ đọc được. Giữ sync offset mặc định 0 và ghi lại nếu đã thay đổi. Desktop Audio xác nhận âm đầu ra số; nếu cần chứng minh âm thật qua loa/tai nghe, ghi thêm bằng mic/thiết bị ngoài cùng bản ghi và ghi rõ phương pháp, vị trí thu.
3. Chọn video tiếng Anh lời rõ, ít nhạc, đoạn ít nhất 10 câu có khoảng nghỉ; giữ **1×**. Ghi URL/tên video, khoảng thời gian video, ngày giờ, tên thiết bị đầu ra và chế độ/giọng. Chưa có video được chọn/xác nhận trong phiên Codex này.
4. **Lượt mở mới:** đóng app cũ, bắt đầu ghi trước khi mở app bằng lệnh bên dưới. Giữ chế độ trên máy và Đọc bản dịch, quay được thao tác Bắt đầu và quá trình nạp. Để YouTube tạm dừng, phát ngay khi app chuyển sang nghe; ghi mốc mở app/Bắt đầu/sẵn sàng/phát video để tách thời gian khởi tạo khỏi trễ câu đầu. Nếu muốn thử phát ngay trong lúc nạp, làm thêm lượt riêng và đánh dấu câu đầu bị mất nếu có.
5. **Lượt ổn định:** giữ nguyên phiên đã nạp, sau khi giọng cũ phát hết, phát lại cùng đoạn và đo ít nhất 10 câu. Không bấm Dừng rồi Bắt đầu vì thao tác này nạp lại model. Ghi rõ các mốc quay lại video.
6. **Lượt nói nhanh:** trong cùng phiên, sau khi hàng đợi trước hết, phát đoạn nói liên tục ít nhất 1–2 phút ở 1×; tiếp tục ghi sau khi video dừng cho tới khi giọng/hàng đợi hết. Ghi rõ mọi thao tác tạm dừng. Giữ nguyên mức âm lượng, thiết bị và tải máy giữa các lượt.
7. Gửi lại file ghi gốc MKV/MP4 có cả hình và tiếng, kèm URL + khoảng thời gian cho từng lượt, tên loa/tai nghe và xác nhận có nghe Piper. Không cắt/nối hoặc tăng tốc bản ghi. Nếu tiếng chồng nhau khó ghép, có thể ghi thêm track riêng trình duyệt và LiveCaptionVN nhưng vẫn giữ track chung cùng timeline; xem [hướng dẫn OBS](https://obsproject.com/kb/application-audio-capture-guide).

Lệnh chạy từ PowerShell:

```powershell
dotnet run --project "D:\Phien-dich-truc-tiep\LiveCaptionVN\LiveCaptionVN.csproj" --configuration Release
```

## Cách đánh dấu và bảng kết quả chờ bản ghi

Tất cả mốc tính bằng giây kể từ đầu **cùng file ghi**, không lấy đồng hồ YouTube trừ đồng hồ log. Mốc YouTube chỉ dùng mô tả đoạn nguồn. Mỗi hàng ứng với đoạn thực tế app dịch; giữ cả nội dung Anh/Việt và nội dung thực sự đọc để ghép đúng.

- `t_start`: âm tiếng Anh đầu tiên của đoạn nguồn tương ứng.
- `t_end`: âm tiếng Anh cuối cùng của đoạn đó.
- `t_final`: khung hình đầu tiên thấy đúng bản Việt hoàn tất với nhãn ĐÃ CHỐT hoặc trong lịch sử. Không lấy bản tạm.
- `t_voice`: âm Việt đầu tiên xác định được của đúng đoạn, không lấy status “Đang đọc” hay đầu container WAV có im lặng.
- Trễ phụ đề = `t_final − t_end`; trễ giọng sau kết thúc câu = `t_voice − t_end`; từ bắt đầu nói đến giọng Việt = `t_voice − t_start`. Báo riêng, không trộn hai cách tính giọng.
- Nếu dùng mốc hình: ghi `t_frame`, mô tả khung hình và tính thêm `t_voice − t_frame`.

| Lượt/đoạn | Nội dung Anh → Việt / lời AI | Anh bắt đầu (s) | Anh kết thúc (s) | Việt chốt hiện (s) | Giọng AI nghe (s) | Trễ phụ đề (s) | Trễ giọng từ kết thúc (s) | Từ bắt đầu đến giọng (s) | Ghi chú |
|---|---|---|---|---|---|---|---|---|---|
| Chưa có bản ghi | Chưa ghép được | — | — | — | — | — | — | — | Không có số liệu thực tế |

Với đoạn gộp nhiều câu, dùng đầu câu đầu và cuối câu cuối, liệt kê các câu được gộp. Với đoạn cắt ngang câu, dùng đúng biên âm thanh nguồn thực sự khớp đoạn nhận dạng; ghi “cắt câu” và độ chắc chắn. Không ép ghép 1:1 theo dấu chấm nếu app dịch khác ranh giới.

Đánh dấu riêng: bỏ đọc (có phụ đề nhưng không có giọng sau khi đã đợi hết hàng đợi), mất trước nhận dạng, trùng, không ghép được. Không gán trễ 0 cho câu thiếu. Tách tổng số câu nguồn, số đoạn chốt, số đoạn nghe được và số hàng có đủ mốc. Tính trung vị/max trên các hàng hợp lệ của từng chỉ tiêu, báo mẫu số tương ứng; giữ dòng thiếu trong bảng.

Với lượt nhanh, so sánh trễ theo thứ tự đoạn và đầu/cuối lượt, đồng thời kiểm đếm đoạn mất. Trễ không tăng có thể do app bỏ đoạn; chỉ kết luận sau khi xét cả hai. Báo sai số theo fps, độ rõ biên âm thanh và khả năng chồng tiếng; nếu âm/hình bị lệch chưa biết, chưa kết luận độ trễ phụ đề tuyệt đối.

Nếu sau bản ghi cần truy nguyên, thêm log chẩn đoán opt-in dùng một nguồn `Stopwatch.GetTimestamp` tại tiến trình C# cho nhận PCM/chốt đoạn/chốt ASR/nhận bản dịch/nhận audio TTS/gọi phát, kèm session ID, segment ID và lý do bỏ đoạn. Mốc nhận WAV đầy đủ phải được gọi đúng tên, không coi là TTS streaming first audio. Ghép log với một mốc đồng bộ xuất hiện trong bản ghi. Log chỉ phân rã công đoạn; bản ghi vẫn xác nhận hiển thị và âm đầu ra. Chưa thêm log ở lượt này để giữ nguyên mã baseline.
