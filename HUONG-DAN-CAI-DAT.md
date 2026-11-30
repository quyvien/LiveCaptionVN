# Hướng dẫn cài đặt và sử dụng LiveCaptionVN

LiveCaptionVN lồng tiếng Việt cho video tiếng Anh ngay trên máy tính của bạn: phụ đề Anh–Việt và giọng đọc tiếng Việt chạy theo video. Mọi thứ chạy trên máy, **không cần tài khoản, không cần khóa API, không gửi âm thanh đi đâu**.

App có ba chế độ:

- **YouTube & web**: dịch và đọc video trên **YouTube, Netflix, Udemy và Coursera** trong Chrome hoặc Edge (cần cài thêm tiện ích trình duyệt).
- **Nghe trực tiếp**: nghe mọi âm thanh tiếng Anh đang phát trên máy (video, cuộc họp…) rồi dịch và đọc.
- **Video & SRT**: mở một tệp video trong máy, kèm phụ đề tiếng Anh dạng `.srt`.

---

## 1. Máy cần có

- Windows 11, bản 64-bit. (Windows 10 có thể chạy được nhưng chưa được thử.)
- Kết nối Internet **trong lần thiết lập đầu tiên** để tải mô hình. Sau đó app chạy không cần mạng.
- Dung lượng trống trên ổ C:
  - Gói YouTube: khoảng **3 GB**.
  - Gói Nghe trực tiếp: khoảng **6 GB** (dùng chung một phần với gói YouTube).
- Loa hoặc tai nghe.
- Để dùng chế độ YouTube & web: trình duyệt **Google Chrome** hoặc **Microsoft Edge**.

## 2. Cài app

1. Mở trang phát hành: **https://github.com/quyvien/LiveCaptionVN-releases/releases/latest**
2. Tải tệp **`LiveCaptionVN-win-Setup.exe`**.
3. Bấm đúp vào tệp vừa tải.
   - Nếu Windows hiện khung xanh **“Windows đã bảo vệ PC của bạn”** (Microsoft Defender SmartScreen): bấm **Thông tin thêm** → **Vẫn chạy**. Cảnh báo này xuất hiện vì bộ cài chưa được ký số, không phải vì có virus.
4. Bộ cài chạy khoảng vài giây, **không cần quyền quản trị (admin)**, tự tạo lối tắt **LiveCaptionVN** trên màn hình Desktop và trong menu Start, rồi tự mở app.

## 3. Thiết lập lần đầu (tải mô hình)

Lần đầu mở mỗi chế độ, app hiện thẻ **“Cần cài gói …”** thay cho nội dung bình thường. Bạn chỉ cần cài gói cho chế độ mình dùng.

| Gói | Dùng cho | Tải về | Cần trống |
|---|---|---|---|
| YouTube | Chế độ YouTube & web | khoảng 1,3 GB | khoảng 3 GB |
| Nghe trực tiếp | Chế độ Nghe trực tiếp và Video & SRT | khoảng 2,7 GB (thêm khoảng 1 GB nếu chưa cài gói YouTube) | khoảng 6 GB |

Cách làm:

1. Ở thanh bên trái màu đỏ sẫm, chọn chế độ bạn muốn dùng (ví dụ **YouTube & web**).
2. Bấm **Tải và cài đặt**. Thẻ hiện bước đang làm và thanh tiến độ. Tùy tốc độ mạng, việc này mất từ vài phút đến khoảng nửa giờ.
3. Xong, thẻ tự ẩn và chế độ đó sẵn sàng dùng.

Nếu mất mạng hoặc có lỗi, thẻ hiện thông báo và nút **Thử lại**. Bấm **Thử lại**: app chạy tiếp từ bước đang dở, không tải lại những phần đã xong. Bạn cũng có thể đóng app và mở lại sau, app sẽ hỏi lại.

## 4. Dùng với YouTube, Netflix, Udemy, Coursera

### 4.1. Cài tiện ích trình duyệt (làm một lần)

1. Trên cùng trang phát hành ở mục 2, tải tệp **`livecaptionvn-0.7.0.zip`** và giải nén vào một thư mục cố định (ví dụ `Documents\LiveCaptionVN-extension`). Đừng xóa thư mục này sau khi cài.
2. Mở trình duyệt và vào trang quản lý tiện ích:
   - Chrome: gõ `chrome://extensions` vào thanh địa chỉ.
   - Edge: gõ `edge://extensions`.
3. Bật **Chế độ dành cho nhà phát triển** (Developer mode).
4. Bấm **Tải tiện ích đã giải nén** (Load unpacked) và chọn thư mục vừa giải nén.
5. Tiện ích **LiveCaptionVN • Đồng bộ video** xuất hiện. Nên ghim nó lên thanh công cụ để bấm cho nhanh.

> Khi tiện ích có mặt trên Chrome Web Store / Edge Add-ons, bạn chỉ cần bấm “Thêm vào trình duyệt” thay cho các bước trên.

### 4.2. Dịch một video

1. Mở video tiếng Anh, rồi **tải lại trang (F5)**. Lần đầu sau khi cài tiện ích, bước tải lại này là bắt buộc.
2. Trong app, chọn **YouTube & web** ở thanh bên trái. Một mã dài hiện ra, bấm **Chép mã**.
3. Trên tab video, bấm biểu tượng tiện ích, dán mã vào ô và bấm **Dịch video này**. Tiện ích tắt tiếng gốc của tab để bạn nghe giọng Việt.
4. Bật phụ đề tiếng Anh trên trình phát. Nếu phụ đề đã bật sẵn, tắt rồi bật lại một lần.
   - YouTube: **CC → English** (hoặc English (auto-generated)).
   - Netflix: biểu tượng hộp thoại → **Phụ đề: English** (hoặc English [CC]).
   - Udemy: biểu tượng **CC** → **English**.
   - Coursera: biểu tượng **CC** → **English**.
5. App hiện **“Đã nhận toàn bộ phụ đề (… câu)”** và bắt đầu dịch trước cả video. Bấm phát video: câu đang nói hiện bằng tiếng Anh và tiếng Việt, giọng Việt đọc theo.

Nếu app chỉ hiện **“Đang nhận phụ đề”**, app đang dịch theo chữ hiện trên màn hình. Cách này vẫn dùng được, chỉ là không dịch trước được.

Mẹo:

- Nên tạm dừng video khoảng 20–30 giây lúc đầu để app nạp xong giọng đọc.
- Giọng đọc mặc định là **Tự động**: người nói là nữ thì app đọc bằng **Quỳnh Anh**, là nam thì đọc bằng **Xuân Vĩnh**. Khi đổi người nói, giọng đổi theo sau khoảng một câu. Nếu nhận sai (nhạc nền to, giọng trẻ em…), chọn hẳn **Xuân Vĩnh** hoặc **Quỳnh Anh** ở góc trên bên phải.
- **Tắt giọng đọc** để chỉ xem phụ đề. **Dừng phiên** để kết thúc; tiếng gốc của tab được bật lại.
- Hãy chọn đúng phụ đề tiếng Anh. Phụ đề tiếng Việt hoặc ngôn ngữ khác (kể cả phụ đề YouTube tự dịch) bị bỏ qua, và app nhắc **“Bật phụ đề tiếng Anh”**.

## 5. Nghe trực tiếp mọi âm thanh trên máy

1. Chọn **Nghe trực tiếp** ở thanh bên trái (cài gói nếu được hỏi).
2. Phát video hoặc âm thanh tiếng Anh ở bất kỳ app nào.
3. Bấm **Bắt đầu**. Phụ đề Anh–Việt hiện trong cửa sổ, giọng Việt đọc từng câu.
4. Bấm **Dừng** để kết thúc.

Chế độ này có độ trễ vài giây vì app phải nghe xong câu mới dịch được.

## 6. Video trong máy kèm phụ đề SRT

1. Chọn **Video & SRT** ở thanh bên trái.
2. Bấm **Mở video trong máy**. Nếu cùng thư mục có tệp `.srt` trùng tên, app tự dùng; nếu không, bấm **Mở SRT tiếng Anh**.
3. Bấm **Chuẩn bị**, rồi **Bắt đầu / tiếp tục**.

## 7. Phụ đề nổi trên video toàn màn hình

Bấm **Phụ đề nổi** ở cuối thanh bên trái. Một khung phụ đề tối hiện ra: kéo nó tới chỗ bạn muốn, bật/tắt **Ghim trên cùng** và **Song ngữ**, hoặc bấm nút trong khung để bật/tắt giọng đọc.

## 8. Cập nhật

App tự kiểm tra bản mới khi mở. Khi có bản mới, thanh bên trái hiện **“Có bản cập nhật”**:

- Bấm **Khởi động lại để cập nhật** để cập nhật ngay, hoặc
- cứ dùng tiếp; bản mới được cài khi bạn đóng app.

Các mô hình đã tải **không** phải tải lại khi cập nhật.

## 9. Gỡ cài đặt

1. Mở **Cài đặt → Ứng dụng → Ứng dụng đã cài đặt**, tìm **LiveCaptionVN** và chọn **Gỡ cài đặt**.
2. Mô hình đã tải được giữ lại để lần cài sau không phải tải lại. Muốn giải phóng dung lượng, xóa thư mục:
   `%LOCALAPPDATA%\LiveCaptionVN-data`
   (dán dòng này vào thanh địa chỉ của File Explorer rồi xóa thư mục đó).
3. Gỡ tiện ích trong `chrome://extensions` hoặc `edge://extensions` nếu không dùng nữa.

## 10. Gặp lỗi?

| Hiện tượng | Cách xử lý |
|---|---|
| Windows chặn bộ cài | Bấm **Thông tin thêm → Vẫn chạy** (mục 2). |
| Thẻ thiết lập báo lỗi | Kiểm tra mạng và dung lượng trống, rồi bấm **Thử lại**. Chi tiết lỗi nằm trong tệp `%LOCALAPPDATA%\LiveCaptionVN-data\setup.log`. |
| Tiện ích báo mã không hợp lệ hoặc app từ chối kết nối | Chép lại mã trong app (mỗi lần mở app có mã mới) và dán lại. |
| App báo **“Cổng 18765 đang bận”** | Đóng các cửa sổ LiveCaptionVN khác đang mở rồi chọn lại **YouTube & web**. |
| App báo **“Video không có phụ đề tiếng Anh”** | Video này không có phụ đề tiếng Anh. Dùng chế độ **Nghe trực tiếp** thay thế. |
| App chỉ hiện **“Đang nhận phụ đề”**, không có “Đã nhận toàn bộ phụ đề” | Tải lại tab video (F5), rồi tắt và bật lại phụ đề tiếng Anh. Với Netflix, Udemy, Coursera, đôi khi trang tải phụ đề theo cách tiện ích chưa đọc được. App vẫn dịch được theo chữ hiện trên màn hình, chỉ là không dịch trước được. |
| Không nghe thấy giọng Việt | Kiểm tra nút **Tắt giọng đọc / Bật giọng đọc** và âm lượng của LiveCaptionVN trong bộ trộn âm lượng của Windows. |

## 11. Quyền riêng tư và giấy phép

- Nhận dạng giọng nói, dịch và giọng đọc đều chạy trên máy bạn. Âm thanh không được lưu và không được gửi đi.
- Tiện ích chỉ gửi phụ đề và vị trí phát tới chính app trên máy bạn (địa chỉ `127.0.0.1`), sau khi bạn ghép nối và bấm **Dịch video này**. Xem chi tiết trong `browser-extension/PRIVACY.md`.
- Mô hình dùng trong app:
  - NLLB-200 (gói Nghe trực tiếp): **chỉ dùng phi thương mại** (CC-BY-NC-4.0).
  - Opus-MT, VieNeu-TTS, MOSS Audio Tokenizer (gói YouTube): Apache-2.0.
