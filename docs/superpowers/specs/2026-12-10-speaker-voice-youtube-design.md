# Lồng tiếng YouTube bằng giọng của chính người nói

Ngày: 10/12/2026. Trạng thái: chờ duyệt.

## Mục đích

Khi xem YouTube, app đọc bản dịch tiếng Việt bằng giọng nghe giống người đang nói trong video, thay cho giọng có sẵn (Xuân Vĩnh, Quỳnh Anh). Người dùng thấy đây là tính năng hay. Bản thử ngày 10/12 cho thấy giọng đủ giống: VieNeu v3 Turbo lấy giọng từ `jfk.wav` rồi đọc tiếng Việt. Điểm giống theo bộ nhận dạng giọng của VieNeu là 0,72–0,82, so với 0,10 của Xuân Vĩnh.

## Mục tiêu

- Thêm lựa chọn **Giọng người nói** vào ô chọn giọng của cửa sổ video, dùng cho YouTube và các trang web mà tiện ích hỗ trợ.
- Dùng một giọng cho cả video. Mẫu giọng lấy trong vài chục giây đầu có người nói.
- Chạy hoàn toàn trên máy, không cần mạng sau khi đã tải mô hình.

## Không làm trong bản này

- Nhận ra nhiều người nói, mỗi người một giọng.
- Video trên máy và bản lồng tiếng đã lưu. Làm sau, dùng lại phần lấy giọng của bản này.
- Lưu giọng đã lấy giữa các lần mở app, hoặc xuất giọng ra tệp.

## Điều không được để xảy ra

- **Âm thanh rời khỏi máy, hoặc bị ghi ra đĩa.** Mẫu chỉ đi từ tiện ích tới app qua `127.0.0.1` và chỉ nằm trong bộ nhớ.
- **Tiện ích gửi âm thanh khi người dùng chưa chọn Giọng người nói.** Với mọi giọng khác, tiện ích chạy y như 0.9.0.
- **Lời cam kết quyền riêng tư sai với hành vi thật.** Phải sửa `PRIVACY.md` và `STORE.md` trong cùng thay đổi.
- **Người dùng phải chờ.** Trong lúc chưa có mẫu, app vẫn đọc ngay bằng giọng Tự động.

## Ràng buộc

- Khi tiện ích nghe tab (`tabCapture` trong `offscreen.js`), tab không phát ra loa. Vì vậy app không thể tự thu âm thanh hệ thống để lấy mẫu.
- Tiện ích 0.9.0 đã có quyền `tabCapture` và `offscreen`, nên không cần xin thêm quyền.
- Cầu nối (`BrowserBridge`) nhận JSON tối đa 2 MB, có kiểm tra token. 8 giây ở 16 kHz, mono, int16 là 256 KB, khoảng 342 KB sau khi mã hoá base64.
- VieNeu lấy tối đa 8 giây mẫu (`_MAX_REF_SECONDS`).
- Lấy giọng cần thêm hai tệp ở thư mục gốc của kho `pnnbao-ump/VieNeu-TTS-v3-Turbo`, cùng revision đang ghim: `speaker_encoder.onnx` (28 MB) và `denoiser.onnx` (43 MB). Phần mã hoá âm thanh (MOSS encoder) đã có trong gói YouTube.
- Số đo từ bản thử (CPU):
  - Lấy giọng từ mẫu thô: 0,9 giây.
  - Lấy giọng có lọc ồn: 42 giây ở lần đầu, phần lớn là thời gian nạp phiên chạy.
  - Đọc một câu: 2,3–4,2 giây, ngang giọng có sẵn.

## Các cách đã cân nhắc

| Cách | Đánh đổi | Kết luận |
|---|---|---|
| **Tiện ích lấy mẫu từ luồng âm thanh tab đang nghe và gửi cho app** | Phải sửa lời cam kết quyền riêng tư; mẫu có thể lẫn nhạc nền | **Đã chọn** |
| App tự thu âm thanh hệ thống (WASAPI loopback) | Tab bị tiện ích làm im nên app không nghe thấy gì | Loại |
| App tải âm thanh video từ YouTube | Phải gửi thêm yêu cầu tới YouTube, trái nguyên tắc chỉ đọc lại những gì trình phát đã tải | Loại |

Người dùng chọn làm YouTube trước, video trên máy sau.

## Cách làm

### Tiện ích (0.10.0)

- **Bật theo lựa chọn giọng.** App báo cho tiện ích biết người dùng có chọn Giọng người nói không. Đề xuất: thêm một trường vào phản hồi `/state`, hiện luôn là `{}`. Chỉ khi có cờ này, `offscreen.js` mới bắt đầu gom mẫu.
- **Gom mẫu trong `offscreen.js`**, từ đúng luồng đang đo cao độ:
  - Giữ lại các đoạn 250 ms có giọng (bộ đo cao độ hiện có nhận ra giọng nói).
  - Hạ về 16 kHz mono.
  - Khi đủ khoảng 8 giây có giọng, gửi một lần, rồi xoá khỏi bộ nhớ.
  - Gom lại từ đầu khi sang video khác, hoặc khi app yêu cầu lấy lại.
- **Gửi cho app** qua `background.js` bằng một đường mới `POST /voice-sample`, cùng token với `/state`. Nội dung gồm `sessionId`, `videoId`, `sampleRate`, và `pcm` (int16, base64).
- **Sửa lời cam kết quyền riêng tư** trong `PRIVACY.md` (cả tiếng Việt và tiếng Anh), `STORE.md` và chú thích đầu `offscreen.js`. Nội dung phải nói rằng: chỉ khi chọn Giọng người nói, tiện ích gửi khoảng 8 giây âm thanh tới app trên máy để tạo giọng đọc; âm thanh không lưu ra đĩa và không gửi đi nơi khác.

### App

- **`BrowserBridge`:** nhận `/voice-sample`.
  - Kiểm tra token, kích thước (tối đa khoảng 1 MB), tần số lấy mẫu, độ dài từ 3 đến 12 giây, và phiên đang mở.
  - Sau đó phát sự kiện cho cửa sổ video.
- **`VideoWindow`:**
  - Thêm `SpeakerVoice = "Giọng người nói"` vào ô chọn giọng.
  - Khi đã chọn mà chưa có giọng: đọc như Tự động (theo nam hay nữ). Dòng trạng thái ghi "Giọng người nói • đang lấy mẫu…".
  - Khi có giọng: các câu chưa tạo âm thanh dùng giọng mới. Câu đã tạo âm thanh giữ nguyên, giống cách đổi giọng hiện nay.
- **`youtube_worker.py`** (phần VieNeu): thêm lệnh `enroll`.
  - Nhận `{pcm, sr}`, ghi tạm vào bộ nhớ (hoặc tệp tạm xoá ngay), gọi `encode_reference`, rồi giữ `{speaker_emb, codes}` trong bộ nhớ dưới một mã giọng.
  - Lệnh `synthesize` nhận tên giọng dạng `speaker:<mã>`.
  - Khi đóng worker là mất giọng.
- **`VieNeuReadbackAudio` / `YouTubeLocalBackend`:** thêm `EnrollAsync(pcm, sampleRate)` trả về tên giọng. Cache theo `videoId` trong phiên, để tua lại hay mở lại cùng video không phải lấy mẫu lại.

### Tải mô hình

- `download_youtube_models.py` tải thêm `speaker_encoder.onnx` và `denoiser.onnx`, cùng revision đang ghim, có kiểm tra SHA-256 như các tệp khác.
- `LocalModels` có thêm `HasSpeakerVoice`, đúng khi hai tệp này có mặt.
- Máy đã cài gói YouTube mà thiếu hai tệp: lựa chọn Giọng người nói vẫn hiện. Khi chọn, app nhắc tải thêm khoảng 71 MB và cho tải ngay từ trang YouTube & web, không phải cài lại cả gói.

### Các trường hợp biên (tôi tự chốt, bạn có thể sửa)

- **Đổi sang giọng khác giữa chừng:** tiện ích ngừng gom mẫu. Giọng đã lấy vẫn giữ trong phiên, nên chọn lại Giọng người nói thì dùng ngay.
- **Lấy giọng thất bại** (mẫu toàn nhạc, worker lỗi): app tiếp tục đọc bằng giọng Tự động và ghi lý do lên dòng trạng thái. App không tự lấy mẫu lại liên tục; chỉ thử lại một lần ở video sau.
- **Hai chế độ YouTube:** áp dụng cho cả chế độ dịch trước cả track và chế độ đọc chữ trên trình phát, vì cả hai cùng chọn giọng qua `VoiceFor`.
- **Kết hợp với Hai giọng (hội thoại):** không hỗ trợ trong bản này. Giọng người nói là một lựa chọn riêng.

## Để người làm tự quyết

- **Có lọc ồn mẫu không.** Bản thử cho thấy mẫu thô giống giọng hơn mà nhanh. Đề xuất: mặc định không lọc. Đo trên 2–3 video có nhạc nền rồi chốt.
- **Cách hạ tần số lấy mẫu trong tiện ích** (`OfflineAudioContext` hay tự lọc), và kích thước mỗi đoạn.
- **Câu chữ trên giao diện và dòng trạng thái**, giữ giọng văn hiện có của app.
- **Cách báo cho tiện ích** (trường trong phản hồi `/state`, hay cách khác tương đương), miễn tiện ích không gom mẫu khi không được yêu cầu.

## Kiểm tra

- **Kiểm tra lõi:**
  - `/voice-sample` từ chối token sai, quá lớn, quá ngắn, hoặc sai phiên.
  - Chọn Giọng người nói mà chưa có mẫu thì đọc bằng giọng Tự động.
  - Có mẫu thì câu sau dùng giọng mới.
- **Kiểm tra tiện ích (`checks.mjs`):**
  - Bộ gom mẫu chỉ lấy đoạn có giọng, gửi một lần khi đủ 8 giây.
  - Không gom gì khi không được yêu cầu.
- **Smoke với mô hình thật:** gửi `jfk.wav` qua đúng giao thức worker (`enroll`, rồi `synthesize`). Kiểm tra có âm thanh, và điểm giống theo bộ nhận dạng giọng của VieNeu từ 0,6 trở lên.
- **Thử tay trên YouTube thật:**
  - Đo thời gian từ lúc bắt đầu phát đến khi giọng người nói được dùng.
  - Nghe trên một video nói chuyện và một video có nhạc nền.
