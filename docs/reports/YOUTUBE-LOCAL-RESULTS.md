# Kết quả chạy OPUS-MT và VieNeu-TTS trên Windows

Máy thử dùng Ryzen 5 5600H. OPUS-MT chạy PyTorch CPU và VieNeu-TTS v3 Turbo chạy ONNX CPU với giọng Xuân Vĩnh. Hai worker đọc model trên máy ở chế độ offline.

| Môi trường thử | Kết quả |
| --- | --- |
| Chromium Windows, extension thật, DOM phụ đề kiểm soát | Một lần bấm popup mở phiên. Bật CC sau khi mở. Dòng tiếng Anh sửa nhiều lần được gửi đúng một lần khi chốt. Đóng tab gửi dừng. |
| App WPF, HTTP loopback và model thật | App nhận CC mô phỏng trong phiên YouTube, hiện bản Việt và hoàn tất phát VieNeu-TTS. Tên John Smith, Codex, Claude và số 25 còn nguyên. |
| YouTube thật trên Chromium Windows | Video `M7lc1UVf-VE` phát và metadata báo có tiếng Anh. Yêu cầu tải CC của player trả HTTP 200 với nội dung rỗng. Phiên chuyển từ nhắc bật CC sang đang chờ và gửi dừng khi đóng tab. Chưa thu được chữ CC thật để chạy tiếp đến giọng Việt. |

## Kiểm tra câu và thời gian

Đã chạy 10 câu từ cùng video MP4 mẫu và thêm 3 câu kiểm tra tên riêng, thuật ngữ, số liệu. Thời gian từ gửi văn bản đến khi WAV hoàn chỉnh, sau khi model đã nạp, có trung vị **1,02 giây** và lớn nhất **7,47 giây** trên Windows. Lượt trực tiếp qua worker tạo đủ 13 WAV. Phép thử này chưa đo khoảng từ cuối lời gốc đến khi nghe tiếng Việt qua loa hoặc số đoạn bỏ đọc trong một phiên YouTube thật.

- Câu 3, “Please listen carefully to each sentence”, bị dịch thành “Hãy lắng nghe cho sẵn sàng trong câu”, mất ý “lắng nghe kỹ từng câu”.
- Câu 10, “this lesson” thành “chương trình này”.
- Câu 11 giữ John Smith, Codex, Claude và 25, nhưng “review changes” thành “ôn lại 25 các thay đổi”.
- Câu 12 giữ Grace Hopper, API và 12.5% nhưng làm sai ý độ trễ API giảm. Đây là câu tạo WAV chậm nhất.
- Câu 13 giữ 1,200 và 09:30 nhưng sai nghĩa về chi phí và giờ chạy, đồng thời có chữ lặp.

Dữ liệu chi tiết của lượt thử và WAV ở `artifacts/opus-vieneu-check/`. Các câu kỹ thuật là mẫu kiểm tra bổ sung. Đo nghiệm thu YouTube cần một đoạn 10–20 câu có CC thật đang hiển thị và một bản ghi Windows chứa cả âm gốc lẫn tiếng Việt.
