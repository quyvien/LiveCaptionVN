# Dịch phụ đề YouTube: đo và tối ưu (09/12/2026)

Máy đo: Ryzen 5 5600H, CPU, 4 luồng cho model. Bộ thử: 32 câu kiểu YouTube. Gồm câu phụ đề tự động viết thường, ít dấu câu (công nghệ, nấu ăn, vlog) và câu phụ đề tải lên có tên riêng, giờ, tiền, phần trăm. Đo qua đúng giao thức JSON của worker mà app dùng.

## Vấn đề tìm thấy

- **OPUS-MT dịch kém câu nói tự nhiên.** Một số câu lệch nghĩa:
  - "under the hood" ra "dưới các mũ"
  - "garlic" ra "nấm"
  - "battery" ra "Quy bộ"
  - "subscribe button" ra "báo chí"

  Khoảng một nửa số câu bị sai nghĩa hoặc lặp chữ.
- **Bản dịch thường đúng nhưng bị bỏ.** Có hai nguyên nhân:
  - "I'll" và "Japanese" bị coi là tên riêng phải giữ nguyên.
  - Kiểm tra số đòi chữ giống hệt, nên "09:30" → "9 giờ 30" và "$1,200" → "1,200 đô" bị coi là mất số.
- **Đường dự phòng dịch từng mẩu câu tạo ra rác.** Mẩu "in" ra "& Xuất hiện". Mẩu "and costs about $" ra "giá trị gói góiunitunit…".
- **Phụ đề tự động viết "i" thường,** làm mô hình hiểu sai ("Anh yêu những gì em yêu").
- **Dịch trước gửi từng câu một,** 4 câu mỗi lượt, nối tiếp nhau.

## Đã sửa

1. **Xử lý câu dùng chung** (`local/subtitle_translation.py`):
   - Đại từ và tên ngôn ngữ, quốc tịch không còn bị coi là tên riêng.
   - Con số được so theo chữ số, nên "9 giờ 30" vẫn tính là giữ "09:30".
   - Tên riêng đi qua mô hình dưới dạng token "Xa", như từ điển thuật ngữ.
   - Không bao giờ dịch từng mẩu câu, trừ khi phải giữ một thuật ngữ trong từ điển.
   - Chữ "i" viết thường trong phụ đề tự động được viết hoa.
2. **Dịch theo lô** (`translate_many`, lệnh `translate_batch` ở cả hai worker):
   - Mỗi lượt chạy model dịch nhiều câu một lúc.
   - Câu có tên riêng cần thêm một lượt.
   - Kết quả của OPUS-MT giống hệt khi dịch từng câu.
3. **Chọn bộ dịch cho YouTube:**
   - Có gói Nghe trực tiếp thì phụ đề tiếng Anh được dịch bằng NLLB-200, nếu không thì bằng OPUS-MT.
   - Bộ nhớ bản dịch tách theo bộ dịch, và giờ dùng cho cả chế độ chữ trên player.
4. **Dịch trước 8 câu một lượt.** Nếu lượt lỗi thì app thử lại từng câu, để một câu lỗi không kéo theo cả lượt.

## Số đo (32 câu)

| | Một câu/lần | 8 câu/lần |
|---|---|---|
| OPUS-MT, trước khi sửa | 14,3 s | (chưa có) |
| OPUS-MT, sau khi sửa | 11,0 s | 5,6 s |
| NLLB-200 (một câu: greedy; lô: 2 beam) | 17,5 s (trung vị 0,57 s/câu) | 7,3 s (0,23 s/câu) |

Đã thử và không dùng:

- **Nén int8 cho OPUS-MT:** nhanh hơn khoảng 1,5 lần nhưng làm hỏng một số câu fp32 dịch đúng (câu "John Smith…" thành chuỗi rác).
- **NLLB greedy cho lô:** nhanh gấp đôi so với 2 beam, nhưng 2 beam dịch tốt hơn ở 6/32 câu.

Chạy thật qua app (`--youtube-translate-smoke`):

- NLLB-200 nạp trong 14,6 s.
- 16 câu dịch theo lô trong 5,1 s, có cả lượt dịch lại câu có tên riêng.
- Lần sau lấy lại từ bộ nhớ trong 2 ms.
- Một câu ở chế độ chữ trên player mất 0,59 s.
- Tên riêng và số đều giữ, không còn câu rác.

## Còn hạn chế

- **Câu thiếu ngữ cảnh vẫn có thể sai từ.** NLLB dịch "terminal" thành "nhà ga" và "the trick is" thành "Trù là".
- **Chế độ chữ trên player chậm hơn khoảng 0,25 s mỗi câu với NLLB.** Đổi lại bản dịch đúng hơn hẳn. Chế độ dịch trước cả track không bị ảnh hưởng.
- **Máy chỉ có gói YouTube vẫn dùng OPUS-MT.** App nhắc cài gói Nghe trực tiếp để dịch tốt hơn.
