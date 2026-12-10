# Giọng người nói cho YouTube: đo (10/12/2026)

Máy đo: Ryzen 5 5600H, chỉ dùng CPU. Mô hình: VieNeu v3 Turbo (ONNX), cùng revision với gói YouTube.

## Độ giống

Bản thử với `jfk.wav`, bản ghi năm 1961 có nhiều tiếng rè. Điểm do bộ nhận dạng giọng của chính VieNeu chấm (0: khác hẳn, 1: giống hệt). Vì mô hình chấm cũng là mô hình dùng để lấy giọng, điểm này chỉ để tham khảo; tai người nghe mới là thước đo thật.

| Giọng đọc 3 câu tiếng Việt | Điểm giống JFK |
|---|---|
| Lấy từ mẫu thô | 0,72–0,82 |
| Lấy từ mẫu có lọc ồn | 0,62–0,72 |
| Xuân Vĩnh (giọng có sẵn) | 0,10 |

Người dùng đã nghe bản thử và xác nhận giọng đủ giống. App lấy giọng từ mẫu thô (`denoise=False`).

## Thời gian

Đo qua `--speaker-voice-smoke artifacts/samples/jfk.wav`, chạy qua app như khi dùng thật:

| Việc | Thời gian |
|---|---|
| Nạp sẵn mô hình lấy giọng (khi chọn "Giọng người nói") | 3–6 s trên một luồng nền, trong lúc tiện ích gom mẫu |
| Câu đọc ngay sau khi chọn giọng | 4,8 s một lần (worker nạp thư viện cắt mẫu trước khi trả lời), sau đó như thường |
| Lấy giọng khi mẫu tới (đã nạp sẵn) | 0,8–1,0 s |
| Lấy giọng nếu chưa kịp nạp sẵn | 6,5–15,6 s |
| Lấy lại cho cùng video | dưới 50 ms (từ bộ nhớ) |
| Đọc một câu khoảng 5 giây bằng giọng người nói | 2,3 s, ngang giọng có sẵn |

Trên YouTube, thời gian chờ chủ yếu là lúc người trong video nói đủ khoảng 8 giây; lấy giọng sau đó mất khoảng 1 giây.

Trên Windows, luồng nạp nền bị đứng khi import `scipy` lần đầu trong lúc worker chờ lệnh trên stdin, nên worker import thư viện này ở luồng chính trước khi khởi động luồng nạp.

Trong lúc chờ, app đọc bằng giọng Tự động.

## Chưa đo

- Video YouTube thật, với tiện ích 0.10.0 cài dạng giải nén:
  - Thời gian từ lúc phát đến khi dòng trạng thái báo "đã sẵn sàng".
  - Độ giống trên video có nhạc nền.
- Có nên lọc ồn mẫu với video có nhạc nền hay không. Lọc ồn chậm hơn nhiều ở lần đầu: 42 giây trong bản thử.
