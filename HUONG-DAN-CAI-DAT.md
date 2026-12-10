# Hướng dẫn cài đặt và sử dụng LiveCaptionVN

LiveCaptionVN lồng tiếng Việt cho video ngay trên máy tính của bạn: phụ đề song ngữ và giọng đọc tiếng Việt chạy theo video. App dịch từ **10 ngôn ngữ**: Anh, Nhật, Hàn, Trung, Pháp, Đức, Tây Ban Nha, Nga, Thái và Bồ Đào Nha (xem mục 4). Mọi thứ chạy trên máy, **không cần tài khoản, không cần khóa API, không gửi âm thanh đi đâu**.

App có ba chế độ:

- **YouTube & web**: dịch và đọc video trên **YouTube, Netflix, Udemy và Coursera** trong Chrome hoặc Edge (cần cài thêm tiện ích trình duyệt).
- **Nghe trực tiếp**: nghe mọi âm thanh đang phát trên máy (video, cuộc họp…) rồi dịch và đọc.
- **Video & SRT**: mở một tệp video trong máy, kèm phụ đề dạng `.srt`.

---

## 1. Máy cần có

- Windows 11, bản 64-bit. (Windows 10 có thể chạy được nhưng chưa được thử.)
- Kết nối Internet **trong lần thiết lập đầu tiên** để tải mô hình. Sau đó app chạy không cần mạng.
- Dung lượng trống trên ổ C:
  - Gói YouTube: khoảng **3 GB**.
  - Gói Nghe trực tiếp: khoảng **6 GB** (dùng chung một phần với gói YouTube).
  - Gói nghe nhiều ngôn ngữ (chỉ khi nghe trực tiếp tiếng khác tiếng Anh): thêm khoảng **1 GB**.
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
| Nghe nhiều ngôn ngữ | Nghe trực tiếp tiếng Nhật, Hàn, Trung… (không cần cho tiếng Anh) | khoảng 470 MB (mô hình Whisper đa ngôn ngữ) | khoảng 1 GB nếu đã có gói Nghe trực tiếp |

Gói nghe nhiều ngôn ngữ chỉ hiện khi bạn chọn một **Ngôn ngữ nói** khác tiếng Anh (hoặc **Tự nhận diện**) ở trang Nghe trực tiếp. Nếu chưa có gói Nghe trực tiếp, app cài luôn gói đó.

Cách làm:

1. Ở thanh bên trái màu đỏ sẫm, chọn chế độ bạn muốn dùng (ví dụ **YouTube & web**).
2. Bấm **Tải và cài đặt**. Thẻ hiện bước đang làm và thanh tiến độ. Tùy tốc độ mạng, việc này mất từ vài phút đến khoảng nửa giờ.
3. Xong, thẻ tự ẩn và chế độ đó sẵn sàng dùng.

Nếu mất mạng hoặc có lỗi, thẻ hiện thông báo và nút **Thử lại**. Bấm **Thử lại**: app chạy tiếp từ bước đang dở, không tải lại những phần đã xong. Bạn cũng có thể đóng app và mở lại sau, app sẽ hỏi lại.

## 4. Chọn ngôn ngữ cần dịch

App dịch sang tiếng Việt từ: **Anh, Nhật, Hàn, Trung, Pháp, Đức, Tây Ban Nha, Nga, Thái, Bồ Đào Nha**.

- Trang **Nghe trực tiếp** có ô **Ngôn ngữ nói**; cửa sổ **YouTube & web** và **Video & SRT** có ô **Ngôn ngữ phụ đề**. Hai ô dùng chung một lựa chọn, app nhớ lựa chọn cho lần mở sau. Mặc định là **Tiếng Anh**.
- **Tự nhận diện**: app tự đoán ngôn ngữ. Tiện khi video trộn nhiều thứ tiếng, nhưng chọn đúng ngôn ngữ thì nhận dạng chính xác hơn.
- Với YouTube, Netflix, Udemy, Coursera, app theo ngôn ngữ mà trình phát ghi trên phụ đề. Ô chọn chỉ có tác dụng khi phụ đề không ghi ngôn ngữ.

Mô hình dùng cho từng ngôn ngữ:

| | Tiếng Anh | Các tiếng khác |
|---|---|---|
| Nghe trực tiếp | Whisper base.en + NLLB-200 (gói Nghe trực tiếp) | Whisper small đa ngôn ngữ + NLLB-200 (**cần thêm gói nghe nhiều ngôn ngữ**) |
| YouTube & web | NLLB-200 nếu máy có gói Nghe trực tiếp, nếu không thì Opus-MT (gói YouTube) | NLLB-200 (**cần thêm gói Nghe trực tiếp**) |
| Video & SRT | NLLB-200 (gói Nghe trực tiếp) | NLLB-200 (gói Nghe trực tiếp) |

Giọng đọc luôn là tiếng Việt (VieNeu hoặc Piper), bất kể ngôn ngữ gốc.

## 5. Dùng với YouTube, Netflix, Udemy, Coursera

### 5.1. Cài tiện ích trình duyệt (làm một lần)

1. Trên cùng trang phát hành ở mục 2, tải tệp **`livecaptionvn-0.8.0.zip`** (bản 0.8.0 trở lên mới nhận phụ đề khác tiếng Anh) và giải nén vào một thư mục cố định (ví dụ `Documents\LiveCaptionVN-extension`). Đừng xóa thư mục này sau khi cài.
2. Mở trình duyệt và vào trang quản lý tiện ích:
   - Chrome: gõ `chrome://extensions` vào thanh địa chỉ.
   - Edge: gõ `edge://extensions`.
3. Bật **Chế độ dành cho nhà phát triển** (Developer mode).
4. Bấm **Tải tiện ích đã giải nén** (Load unpacked) và chọn thư mục vừa giải nén.
5. Tiện ích **LiveCaptionVN • Đồng bộ video** xuất hiện. Nên ghim nó lên thanh công cụ để bấm cho nhanh.

> Khi tiện ích có mặt trên Chrome Web Store / Edge Add-ons, bạn chỉ cần bấm “Thêm vào trình duyệt” thay cho các bước trên.

### 5.2. Dịch một video

1. Mở video, rồi **tải lại trang (F5)**. Lần đầu sau khi cài tiện ích, bước tải lại này là bắt buộc.
2. Trong app, chọn **YouTube & web** ở thanh bên trái. Một mã dài hiện ra, bấm **Chép mã**.
3. Trên tab video, bấm biểu tượng tiện ích, dán mã vào ô và bấm **Dịch video này**. Tiện ích tắt tiếng gốc của tab để bạn nghe giọng Việt. Muốn vẫn nghe tiếng gốc thật nhỏ phía sau (như phim lồng tiếng), chọn **Nhỏ (10%)** hoặc **Vừa (25%)** ở ô **Tiếng gốc khi app đọc tiếng Việt** trong tiện ích.
4. Bật phụ đề **bằng ngôn ngữ gốc của video** (một trong 10 ngôn ngữ ở mục 4) trên trình phát. Nếu phụ đề đã bật sẵn, tắt rồi bật lại một lần.
   - YouTube: **CC →** ngôn ngữ của video, ví dụ **English**, **Japanese** hoặc **English (auto-generated)**.
   - Netflix: biểu tượng hộp thoại → **Phụ đề:** ví dụ **English [CC]**, **日本語**, **한국어**.
   - Udemy, Coursera: biểu tượng **CC** → ngôn ngữ của bài giảng.
5. App hiện **“Đã nhận toàn bộ phụ đề (… câu)”** và bắt đầu dịch trước cả video. Bấm phát video: câu đang nói hiện bằng ngôn ngữ gốc và tiếng Việt, giọng Việt đọc theo.

Nếu app chỉ hiện **“Đang nhận phụ đề”**, app đang dịch theo chữ hiện trên màn hình. Cách này vẫn dùng được, chỉ là không dịch trước được.

Mẹo:

- Nên tạm dừng video khoảng 20–30 giây lúc đầu để app nạp xong giọng đọc.
- Giọng đọc mặc định là **Tự động**: người nói là nữ thì app đọc bằng **Quỳnh Anh**, là nam thì đọc bằng **Xuân Vĩnh**. Khi đổi người nói, giọng đổi theo sau khoảng một câu. Nếu nhận sai (nhạc nền to, giọng trẻ em…), chọn hẳn **Xuân Vĩnh** hoặc **Quỳnh Anh** ở góc trên bên phải.
- Video hội thoại (phim, phỏng vấn): chọn giọng **Hai giọng (hội thoại)**. Mỗi khi phụ đề đổi lượt người nói (dòng bắt đầu bằng `-` hoặc `>>`), app đổi sang giọng còn lại.
- **Đọc bằng giọng của chính người nói:** chọn giọng **Giọng người nói** (cần tiện ích 0.10.0 trở lên).
  - Khi người trong video bắt đầu nói, tiện ích giữ khoảng 8 giây giọng của họ và gửi một lần cho app trên máy. App tạo giọng đọc tiếng Việt giống người đó; các câu tiếp theo được đọc bằng giọng này.
  - Trong lúc chờ người trong video nói đủ khoảng 8 giây, app đọc bằng giọng **Tự động**. Dòng trạng thái báo khi giọng đã sẵn sàng.
  - Mỗi video lấy giọng một lần. Video nhiều người nói vẫn dùng chung một giọng, của người nói đầu tiên.
  - Lần đầu dùng, app cần tải thêm khoảng 71 MB mô hình: mở trang **YouTube & web** và bấm **Tải và cài đặt**.
  - Đoạn âm thanh chỉ nằm trong bộ nhớ của app, không được lưu ra đĩa và không rời khỏi máy.
- Mở lại một video đã xem: các câu đã dịch được lấy lại ngay từ bộ nhớ đệm trên máy, không phải chờ dịch lại.
- **Tắt giọng đọc** để chỉ xem phụ đề. **Dừng phiên** để kết thúc; tiếng gốc của tab được bật lại.
- Phụ đề tiếng Việt, phụ đề YouTube tự dịch và các ngôn ngữ ngoài danh sách ở mục 4 bị bỏ qua; app nhắc **“Bật phụ đề (CC)”**.
- Đổi phụ đề giữa chừng (ví dụ từ English sang 日本語) thì app chuyển theo: dịch phụ đề đang hiện, rồi dịch trước cả video khi trình phát tải xong phụ đề mới.
- Phụ đề khác tiếng Anh được dịch bằng NLLB-200 nên cần cả gói Nghe trực tiếp. Nếu chưa cài, app báo lỗi kèm hướng dẫn.
- **Muốn bản dịch YouTube chính xác hơn, cài thêm gói Nghe trực tiếp.** Khi máy có gói này, phụ đề tiếng Anh cũng được dịch bằng NLLB-200 thay cho Opus-MT. NLLB-200 hiểu lời nói tự nhiên tốt hơn hẳn (ví dụ “garlic” ra “tỏi” thay vì “nấm”, “subscribe button” ra “nút đăng ký”). Dòng trạng thái trong cửa sổ video cho biết app đang dùng bộ dịch nào.

## 6. Nghe trực tiếp mọi âm thanh trên máy

1. Chọn **Nghe trực tiếp** ở thanh bên trái (cài gói nếu được hỏi).
2. Chọn **Ngôn ngữ nói** (mục 4). Nếu chọn tiếng khác tiếng Anh lần đầu, app hiện thẻ **“Cần cài gói nghe nhiều ngôn ngữ”**: bấm **Tải và cài đặt**.
3. Phát video hoặc âm thanh ở bất kỳ app nào.
4. Bấm **Bắt đầu**. Phụ đề song ngữ hiện trong cửa sổ, giọng Việt đọc từng câu. Ở chế độ **Tự nhận diện**, câu tiếng Việt được giữ nguyên, câu bằng ngôn ngữ ngoài danh sách hiện dòng “Chưa hỗ trợ dịch”.
5. Bấm **Dừng** để kết thúc.

Chế độ này có độ trễ vài giây vì app phải nghe xong câu mới dịch được.

## 7. Video trong máy kèm phụ đề SRT

1. Chọn **Video & SRT** ở thanh bên trái.
2. Bấm **Mở video trong máy**. Nếu cùng thư mục có tệp `.srt` trùng tên, app tự dùng; nếu không, bấm **Mở SRT**. Tệp SRT không ghi ngôn ngữ, nên hãy chọn đúng **Ngôn ngữ phụ đề** (mục 4); đổi lựa chọn sau khi đã chuẩn bị thì app dịch lại.
3. Bấm **Chuẩn bị**, rồi **Bắt đầu / tiếp tục**.

Video không có phụ đề: bấm **Tạo phụ đề từ âm thanh**. Whisper nghe cả video trên máy (mất vài phút) và lưu tệp `.srt` cùng tên cạnh video, lần sau app tự dùng.

Lưu để xem lại không cần mạng: bấm **Lưu bản lồng tiếng**. App dịch và tạo giọng cho cả video, lưu vào thư mục `<tên video>.lcvn-dub` cạnh video, kèm phụ đề tiếng Việt `<tên video>.vi.srt` dùng được với mọi trình phát. Bạn vẫn xem tiếp được trong lúc app lưu; bấm **Dừng lưu** để dừng, lần sau bấm lại thì app làm tiếp từ câu đang dở. Lần sau mở video, app phát ngay bản đã lưu mà không cần nạp mô hình. Muốn chép video sang máy khác, chép cả thư mục `.lcvn-dub` đi kèm. Trong lúc lưu, dòng trạng thái cho biết còn khoảng bao lâu. Muốn lấy lại dung lượng, bấm **Xóa bản đã lưu**: chỉ giọng đọc đã lưu bị xóa, video và các tệp phụ đề vẫn còn.

## 7a. Từ điển thuật ngữ, sổ tay và biên bản

- **Từ điển thuật ngữ** (thanh bên trái): mỗi dòng một thuật ngữ, dạng `machine learning = học máy`. App vẫn dịch cả câu nhưng luôn dùng đúng chữ bạn chọn. Muốn giữ nguyên một tên riêng, viết nó ở cả hai bên (`Claude Code = Claude Code`). Áp dụng cho phụ đề tiếng Anh. Dòng viết sai (thiếu dấu `=` hoặc thiếu một bên) được chỉ rõ số dòng ngay dưới khung. Nút **Xóa bộ nhớ bản dịch** xóa các câu app đã nhớ, để video mở lại được dịch lại từ đầu.
- **Sổ tay**: nhấn đúp một câu trong **Lịch sử** (hoặc chuột phải → **Lưu vào sổ tay**, hoặc phím **S**) để lưu câu đó. Mở **Sổ tay** ở thanh bên trái để ôn: gõ vào ô **Tìm** để lọc câu (gõ không dấu cũng được), tích **Che bản dịch** để tự kiểm tra rồi bấm vào một câu (hoặc phím cách) để lật xem nghĩa, bấm **Xuất cho Anki…** để tạo tệp nhập vào Anki (Tệp → Nhập).
- **Lưu biên bản…** (cạnh tiêu đề Lịch sử): lưu cả phiên thành tệp văn bản, gồm giờ, câu gốc và bản dịch. Dùng được cho cuộc họp, buổi học hay video.

## 8. Phụ đề nổi trên video toàn màn hình

Bấm **Phụ đề nổi** ở cuối thanh bên trái. Một khung phụ đề tối hiện ra: kéo nó tới chỗ bạn muốn, bật/tắt **Ghim trên cùng** và **Song ngữ**, hoặc bấm nút trong khung để bật/tắt giọng đọc.

## 9. Cập nhật

App tự kiểm tra bản mới khi mở. Khi có bản mới, thanh bên trái hiện **“Có bản cập nhật”**:

- Bấm **Khởi động lại để cập nhật** để cập nhật ngay, hoặc
- cứ dùng tiếp; bản mới được cài khi bạn đóng app.

Các mô hình đã tải **không** phải tải lại khi cập nhật.

## 10. Gỡ cài đặt

1. Mở **Cài đặt → Ứng dụng → Ứng dụng đã cài đặt**, tìm **LiveCaptionVN** và chọn **Gỡ cài đặt**.
2. Mô hình đã tải được giữ lại để lần cài sau không phải tải lại. Muốn giải phóng dung lượng, xóa thư mục:
   `%LOCALAPPDATA%\LiveCaptionVN-data`
   (dán dòng này vào thanh địa chỉ của File Explorer rồi xóa thư mục đó).
3. Gỡ tiện ích trong `chrome://extensions` hoặc `edge://extensions` nếu không dùng nữa.

## 11. Gặp lỗi?

| Hiện tượng | Cách xử lý |
|---|---|
| Windows chặn bộ cài | Bấm **Thông tin thêm → Vẫn chạy** (mục 2). |
| Thẻ thiết lập báo lỗi | Kiểm tra mạng và dung lượng trống, rồi bấm **Thử lại**. Chi tiết lỗi nằm trong tệp `%LOCALAPPDATA%\LiveCaptionVN-data\setup.log`. |
| Tiện ích báo mã không hợp lệ hoặc app từ chối kết nối | Chép lại mã trong app (mỗi lần mở app có mã mới) và dán lại. |
| App báo **“Cổng 18765 đang bận”** | Đóng các cửa sổ LiveCaptionVN khác đang mở rồi chọn lại **YouTube & web**. |
| App báo **“Video không có phụ đề bằng ngôn ngữ app dịch được”** | Video không có phụ đề nào trong 10 ngôn ngữ ở mục 4. Dùng chế độ **Nghe trực tiếp** thay thế. |
| App chỉ hiện **“Đang nhận phụ đề”**, không có “Đã nhận toàn bộ phụ đề” | Tải lại tab video (F5), rồi tắt và bật lại phụ đề. Với Netflix, Udemy, Coursera, đôi khi trang tải phụ đề theo cách tiện ích chưa đọc được. App vẫn dịch được theo chữ hiện trên màn hình, chỉ là không dịch trước được. |
| Nghe trực tiếp bị khóa nút **Bắt đầu**, có thẻ **“Cần cài gói nghe nhiều ngôn ngữ”** | Bạn đang chọn **Ngôn ngữ nói** khác tiếng Anh. Bấm **Tải và cài đặt** trên thẻ, hoặc chọn lại **Tiếng Anh**. |
| Phụ đề Nhật/Hàn/Trung… trên web báo cần mô hình NLLB-200 | Cài gói **Nghe trực tiếp** (mở trang Nghe trực tiếp, bấm **Tải và cài đặt**). |
| Bản dịch sai hẳn nghĩa, như dịch nhầm từ ngôn ngữ khác | Kiểm tra ô **Ngôn ngữ nói / Ngôn ngữ phụ đề** (mục 4): chọn đúng ngôn ngữ thay vì **Tự nhận diện**. |
| Không nghe thấy giọng Việt | Kiểm tra nút **Tắt giọng đọc / Bật giọng đọc** và âm lượng của LiveCaptionVN trong bộ trộn âm lượng của Windows. |

## 12. Quyền riêng tư và giấy phép

- Nhận dạng giọng nói, dịch và giọng đọc đều chạy trên máy bạn. Âm thanh không được lưu và không được gửi đi.
- Trên máy bạn, app lưu: bản dịch đã làm (bộ nhớ đệm, để mở lại video nhanh), từ điển thuật ngữ và sổ tay trong `%LOCALAPPDATA%\LiveCaptionVN-data`. Bản lồng tiếng và biên bản chỉ được lưu khi bạn bấm nút lưu, ở chỗ bạn chọn hoặc cạnh video.
- Tiện ích chỉ gửi phụ đề và vị trí phát tới chính app trên máy bạn (địa chỉ `127.0.0.1`), sau khi bạn ghép nối và bấm **Dịch video này**. Xem chi tiết trong `browser-extension/PRIVACY.md`.
- Mô hình dùng trong app:
  - NLLB-200 (gói Nghe trực tiếp): **chỉ dùng phi thương mại** (CC-BY-NC-4.0).
  - Whisper (gói Nghe trực tiếp và gói nghe nhiều ngôn ngữ): MIT.
  - Opus-MT, VieNeu-TTS, MOSS Audio Tokenizer (gói YouTube): Apache-2.0.
