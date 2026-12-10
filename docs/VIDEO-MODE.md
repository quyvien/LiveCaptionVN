# Xem và nghe tiếng Việt trên Windows 11

## Khởi chạy

Tại PowerShell trong `D:\Phien-dich-truc-tiep`:

```powershell
dotnet run --project .\LiveCaptionVN\LiveCaptionVN.csproj --configuration Release
```

Chế độ mặc định vẫn là **Lồng tiếng trên máy**, Whisper.net → NLLB → Piper, không khóa API. Giữ Azure tùy chọn qua `-- --azure`; không cần cấu hình Azure để dùng các luồng bên dưới.

## Phiên dịch trực tiếp

1. Phát YouTube trong Chrome/Edge trên loa/tai nghe mong muốn.
2. Trong cửa sổ chính, giữ chế độ trên máy và **Đọc bản dịch**, bấm **Bắt đầu** một lần. Đợi nạp model; app chỉ bắt đầu thu sau khi nạp xong. Muốn giữ đủ câu đầu, tạm dừng video trong lúc nạp rồi phát khi app đã nghe.
3. Kiểm tra thanh mức, tiếng Anh, bản Việt **ĐÃ CHỐT** và giọng Piper. Nguồn đọc phải ghi process loopback loại app và tiến trình con. Nếu cách ly thất bại, app giữ phụ đề, báo rõ nguyên nhân và ngăn giọng tự thu lại.
4. Bấm **Phụ đề nổi**. Kéo thanh tiêu đề hoặc vùng chữ để di chuyển; **Ghim** giữ trên cùng; bỏ **Song ngữ** để chỉ xem tiếng Việt. Nút bật/tắt giọng ở cửa sổ nổi giữ phụ đề hoạt động.
5. Lịch sử ghi trạng thái chờ, tạo giọng, đang đọc, đã đọc, bỏ đọc hoặc hủy. Hàng đọc tối đa 3 đoạn; đoạn quá 8 giây từ bản chốt bị bỏ. Phụ đề của đoạn đã chốt vẫn giữ trong RAM. Đoạn bị bỏ trước nhận dạng do kênh thu đầy chưa có văn bản để đưa vào lịch sử; trace đánh dấu riêng.
6. **Dừng** hủy cả nguồn thu và giọng; **Bắt đầu** tạo phiên mới. Đóng app cũng hủy đọc.

## Video trong máy + SRT

1. Bấm **Xem video + SRT / YouTube**. Phiên trực tiếp đang chạy sẽ dừng để tránh tranh backend/đọc trùng.
2. **Mở video trong máy**, ưu tiên MP4 H.264/AAC mà Windows giải mã được. App tự tìm `.srt` cùng tên cùng thư mục. Hoặc dùng **Mở SRT tiếng Anh**. SRT cần UTF-8 và đúng bản video; không tự suy đoán lệch mốc từ file khác.
3. Bấm **Chuẩn bị** để nạp NLLB/Piper và dịch/tạo audio trước. Tối đa 8 đoạn trong 45 giây video phía trước được giữ trong RAM; trạng thái cho biết tiến độ. Lịch sử giữ các đoạn đã chuẩn bị, không chỉ đoạn đã đọc.
4. **Bắt đầu / tiếp tục** chờ đoạn mở đầu sẵn sàng rồi phát. Có thể bấm Tạm dừng/Dừng trong lúc chờ; app không tự phát lại sau yêu cầu đã hủy. Video không có SRT vẫn xem được, nhưng cần mở SRT hoặc chuyển trực tiếp để nghe dịch.
5. **Tạm dừng** ngắt giọng. Kéo thanh tua hoặc dùng phím mũi tên trên thanh để tới vị trí mới. Tua hủy công việc/audio cũ; khi đang tạm dừng, tua không tự phát video.
6. Chọn tốc độ từ 0,5× đến 2×. Lịch đọc theo đồng hồ video; **giọng Piper giữ tốc độ nói tự nhiên**, chưa có time-stretch. Khi đổi tốc độ hoặc tiếp tục giữa một đoạn đang đọc dở, app có thể đọc lại từ đầu đoạn hiện tại. Không tiếp tục âm thanh cũ của vị trí đã rời.
7. Giọng chỉ được phát trong cửa sổ mốc nguồn, kết thúc tại cuối đoạn hoặc khi đoạn kế tiếp bắt đầu. Nếu quá dài, ngắt và ghi “Cắt giọng”; chưa có bản dịch kịp thì “Bỏ đọc”. Có thể nghe thiếu phần cuối; không coi đây là đọc đủ mà không có độ trễ.
8. **Dừng** ngắt âm thanh, dừng video và giải phóng worker; Bắt đầu sẽ nạp lại. Đóng cửa sổ video giải phóng player, backend và kết nối trình duyệt.

Chế độ video cục bộ giữ âm lượng nguồn. Chế độ phiên dịch trực tiếp vẫn cần âm thanh nguồn để nhận dạng.

## YouTube qua tiện ích Chrome/Edge

1. Mở `chrome://extensions` hoặc `edge://extensions`, bật Developer mode, chọn **Load unpacked / Tải tiện ích đã giải nén**, chọn thư mục `D:\Phien-dich-truc-tiep\browser-extension`. Chưa phát hành trên cửa hàng; không cài tự động.
2. Mở video tại `https://www.youtube.com/watch?v=...` hoặc Shorts. Tải lại tab sau khi cài tiện ích.
3. Trong app, mở **Xem video + SRT / YouTube → Kết nối YouTube → Chép mã ghép nối**.
4. Mở popup tiện ích trên tab muốn xem, dán mã và bấm **Dịch video này** một lần. Chọn CC tiếng Anh trên YouTube. Nếu CC đang tắt thì app tự tiếp tục khi bạn bật. Khi CC bật và chưa có lời, app hiển thị **Đang chờ phụ đề**.

   Tiện ích tắt tiếng gốc của tab trong phiên. Khi bấm **Dừng**, ngắt kết nối hoặc rời video, tiếng của tab được khôi phục nếu tiện ích đã tắt tiếng cho phiên đó.
5. App dịch bằng NLLB-200 khi máy có gói Nghe trực tiếp, nếu không thì bằng OPUS-MT, và đọc bằng VieNeu-TTS v3 Turbo trên máy (đo chất lượng ở `docs/reports/YOUTUBE-TRANSLATION-2026-12-09.md`). Tải model một lần bằng `powershell -ExecutionPolicy Bypass -File .\scripts\Setup-YouTubeLocal.ps1` từ thư mục repo. Tiện ích giữ mốc TextTrack nếu có. Với chữ trên player, tiện ích gộp các dòng cuộn và có thể chốt câu có dấu kết thúc khi nội dung ổn định ít nhất 480 ms trong lúc phát. Cụm chưa có dấu kết thúc vẫn có hạn chờ 2,4 giây. Bật **Đọc bản dịch**, rồi chọn **Xuân Vĩnh** hoặc **Quỳnh Anh** trong cửa sổ video. Giọng mới áp dụng cho các đoạn được đưa vào hàng đọc sau khi chọn. **Giọng người nói** (tiện ích 0.10.0): app báo cho tiện ích trong phản hồi `/state` (`{"voiceSample":true}`); trang ẩn `offscreen.js` giữ 8 giây có giọng (16 kHz, int16) rồi gửi một lần tới `POST /voice-sample`. Worker VieNeu lấy giọng (`enroll`, không lọc ồn) và giữ trong bộ nhớ dưới tên `speaker:<mã>`; trong lúc chờ, app đọc bằng giọng Tự động. Cần thêm `speaker_encoder.onnx` và `denoiser.onnx` (khoảng 71 MB) trong `models/vieneu-v3-turbo`. Đo ở `docs/reports/SPEAKER-VOICE-2026-12-10.md`.
   **Dịch trước toàn bộ phụ đề (tiện ích 0.5.0):** khi bật CC tiếng Anh, trình phát YouTube tự tải cả track phụ đề. `caption-track.js` đọc lại chính phản hồi đó (`/api/timedtext`, json3), không gửi thêm yêu cầu nào tới YouTube, rồi gửi một lần cho app. App gộp từ (phụ đề tự động) hoặc dòng (phụ đề tải lên) thành câu: tách ở dấu kết thúc câu, khi nghỉ quá 1 giây, hoặc khi câu đạt 28 từ / 8 giây, và bỏ `[Music]`. Sau đó app chạy theo đồng hồ YouTube giống chế độ SRT. Bộ dịch dịch từ vị trí đang xem tới cuối video, mỗi lượt 8 câu trong một lần chạy model (`translate_batch`), song song với VieNeu vì hai model nằm ở hai worker riêng. Câu đã dịch được giữ trong bộ nhớ bản dịch, tách theo bộ dịch. VieNeu chỉ tạo giọng cho câu đã dịch, trong 8 câu / 45 giây phía trước. Đo ngày 24/11/2026 trên video 11 phút (95 câu): dịch xong cả 95 câu sau khoảng 105 giây, VieNeu mất khoảng 4–9 giây mỗi câu, 13/13 câu được đọc đúng mốc (lệch tối đa 0,06 giây), không bỏ câu nào. Trạng thái hiện **đã dịch trước X/Y**. Tua tới đâu, bản Việt hiện ngay ở đó vì đã dịch sẵn. Nếu giọng Việt dài hơn khoảng thời gian của câu, app tăng tốc tối đa 1,35× trước khi phải cắt. Lúc này nguồn hiện **Đã nhận toàn bộ phụ đề (N câu)** và chữ trên player bị bỏ qua. Nếu tiện ích chưa bắt được track (cài tiện ích sau khi mở tab, CC tắt, track không phải json3), app dùng luồng chữ trên player như mục 5. Chọn track dịch tự động của YouTube (`tlang`) thì không được dùng.
6. Khi đang đọc một đoạn, app có thể tạo giọng sẵn cho đoạn kế tiếp. Giọng Việt tự dùng 1×, 1,15× hoặc 1,25× tùy số đoạn chờ. Tua, đổi video, đóng tab hoặc bấm **Dừng** sẽ bỏ hàng cũ. Tạm dừng YouTube ngắt giọng đang phát. Để mở lại sau khi bấm **Dừng**, bấm **Dịch video này** trong tiện ích.
7. Nếu muốn dùng SRT, chọn **Mở SRT tiếng Anh** sau khi app hiển thị đúng video ID, rồi bấm **Chuẩn bị**. Đổi video sẽ bỏ SRT đã gắn.

Để cập nhật tiện ích đã cài, bấm **Tải lại** trên thẻ LiveCaptionVN ở trang quản lý tiện ích, rồi tải lại tab YouTube và ghép lại bằng mã của app bản mới.

## Các lệnh kiểm thử

```powershell
dotnet build .\LiveCaptionVN\LiveCaptionVN.csproj --configuration Release
dotnet run --project .\LiveCaptionVN.Checks\LiveCaptionVN.Checks.csproj --configuration Release
node .\browser-extension\checks.mjs
dotnet run --project .\LiveCaptionVN.Checks\LiveCaptionVN.Checks.csproj --configuration Release -- --browser-ui-smoke
dotnet run --project .\LiveCaptionVN.Checks\LiveCaptionVN.Checks.csproj --configuration Release -- --browser-ui-local
```

Thử backend local thật trên 10 câu tự tạo, không phát tiếng, không gọi API:

```powershell
dotnet run --project .\LiveCaptionVN.Checks\LiveCaptionVN.Checks.csproj --configuration Release -- --video-smoke .\samples\ten-cues.en.srt
```

Kết quả JSON và 10 WAV ở `artifacts/video-smoke/`. Đây là thời gian chuẩn bị từ văn bản, không phải độ trễ hình/tiếng.

MP4 thử đã tạo tại `artifacts/video-fixture/ten-cues.mp4`, SRT cùng tên, 70 giây với 10 câu **tiếng Anh tổng hợp bằng Microsoft David Desktop**, không phải YouTube. Có thể mở ngay để thử thao tác. Tái tạo khi có FFmpeg và Windows English desktop voice:

```powershell
.\scripts\New-VideoFixture.ps1 -Ffmpeg 'C:\duong-dan\ffmpeg.exe'
dotnet run --project .\LiveCaptionVN.Checks\LiveCaptionVN.Checks.csproj --configuration Release -- --video-ui-smoke .\artifacts\video-fixture\ten-cues.mp4
```

FFmpeg dùng tạo fixture nằm riêng ở `artifacts/media-fixture-tools`; không phải phụ thuộc của app. Bài test UI này dùng decoder WPF thật, tắt âm nguồn và dùng TTS giả để kiểm tra đồng hồ/hủy phát. Không đo âm nghe được.

## Ghi để đo độ trễ thật

1. Chọn cùng một video tiếng Anh ít nhạc, ít nhất 10 câu, cùng loa/tai nghe, 1×. Ghi URL, khoảng video, tên thiết bị, chế độ local/API, bản build và tốc độ. Với dịch trước, dùng SRT đúng bản đó; có thể dùng MP4 fixture để kiểm tra trước nhưng không thay nghiệm thu YouTube.
2. Dùng OBS Display Capture ghi cả video, vùng phụ đề và lịch sử; Desktop Audio/Audio Output Capture đúng đầu ra để có cả tiếng Anh và Piper. Nghe lại clip thử trước; tránh thu trùng nguồn. Desktop audio là tín hiệu đầu ra số; nếu cần xác nhận âm qua thiết bị vật lý, ghi thêm mic/thiết bị ngoài và ghi rõ phương pháp. [Tài liệu nguồn âm thanh OBS](https://obsproject.com/kb/audio-sources).
3. Ghi lượt mở mới từ trước khi khởi chạy app, lượt ổn định cùng đoạn, rồi 1–2 phút nói nhanh. Với dịch trước, quay cả tiến độ chuẩn bị. Tiếp tục ghi cho tới hết audio/hàng đợi. Thử thêm pause, seek tới/lui, 0,75×/1,5×, đổi video, thiếu SRT, Start–Stop–Start và đóng khi đang đọc.
4. Dùng giây từ đầu **cùng bản ghi** để đánh dấu từng đoạn: `en_start`, `en_end`, `caption_visible_final`, `voice_audible`, và `source_cue_start` với chế độ dịch trước. Nếu app gộp câu, dùng biên thực tế của đoạn gộp; giữ hàng bỏ đọc/trùng/không ghép được với mốc thiếu, không gán 0.
5. Trực tiếp: trễ phụ đề = `caption_visible_final − en_end`; trễ giọng = `voice_audible − en_end`; từ bắt đầu lời nói = `voice_audible − en_start`. Dịch trước: lệch lịch = `voice_audible − source_cue_start`, âm là sớm, dương là trễ. Báo riêng chế độ và lượt, trung vị, trễ lớn nhất và số đoạn bỏ/cắt giọng. Không bỏ qua các đoạn mất khi kết luận có tụt dần hay không.
6. Gửi file ghi gốc MKV/MP4 với thông tin ở bước 1. Chưa có bản ghi này nên chưa có bảng số đo nghe thực tế trước/sau cho phiên bản mới.

Log chẩn đoán tùy chọn, trước khi mở app:

```powershell
$env:LIVECAPTIONVN_TRACE = 'D:\Phien-dich-truc-tiep\artifacts\latency-trace.jsonl'
dotnet run --project .\LiveCaptionVN\LiveCaptionVN.csproj --configuration Release
```

Khi cần phân biệt lỗi lặp của CC, bản dịch, TTS và trình phát, đặt thêm biến
`$env:LIVECAPTIONVN_TRACE_YOUTUBE_MEDIA = '1'` trước khi mở app. Biến này cho phép
ghi chữ Anh–Việt của phiên YouTube và WAV tổng hợp trong thư mục cạnh log có đuôi
`.audio`. App không ghi mã ghép nối hoặc khóa vào trace. Tắt tùy chọn sau khi thử
và chỉ chia sẻ đoạn log/WAV cần xem.

Lọc log theo `id` (phiên, lần đổi vị trí, mã đoạn). `youtube_cc_received` có video
ID, vị trí phát, mốc quan sát và cờ `duplicate`. Đếm `youtube_cc_final`,
`tts_request`, `tts_audio_complete` và `playback_request` theo cùng ID; có thể có
nhiều lần nhận vì retry. `youtube_translation_final` ghi bản dịch và
`youtube_tts_wave_saved` chỉ tới WAV để nghe riêng. Nếu lỗi xuất hiện, ghi lại URL,
khoảng thời gian (kèm vài giây trước khi nghe lặp), tốc độ, câu tiếng Anh và từ
tiếng Việt bị lặp. Dùng âm thanh bản ghi Windows để đo thời điểm thực sự nghe.

Extension 0.4.4 gửi quan hệ `continues` khi một dòng đã chốt được nối dài.
Nếu phần trước chưa bắt đầu phát, app dùng câu đầy đủ và bỏ tiếng của phần
cũ. Nếu đã bắt đầu, app chỉ đọc phần nối. Trace `youtube_translate_request`
ghi phần tiếng Anh thực sự đưa vào bộ dịch khi bật lưu chữ.

Để đo gần đúng khi thiếu bản ghi âm, lấy `playback_request.seconds` trừ
`youtube_cc_received.seconds` của lần nhận đầu. Đây là thời gian xử lý desktop.
Cộng thêm `ObservedAgeMs / 1000` để ước lượng thời gian từ lúc extension thấy
CC đến lúc app gọi phát. Phép cộng này chưa gồm thời gian chuyển tiếp HTTP và
thiết bị phát. Với cue có `Start` và video phát liên tục, dùng
`(Position - Start) / Rate` cộng thời gian xử lý desktop để ước lượng từ mốc
video. Với CC từ DOM, `Observed` chỉ là mốc lần đầu thấy chữ.

Thư mục log phải có sẵn. Mốc `seconds` dùng một nguồn Stopwatch trong app C#. Trace mặc định chỉ ghi siêu dữ liệu. Dùng bản ghi Windows để xác định lúc chữ thực sự xuất hiện và âm thanh bắt đầu nghe được. Khi so trước/sau, giữ cùng cấu hình trace và ghi âm để tải đo tương đương.
