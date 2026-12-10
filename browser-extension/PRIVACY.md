# Chính sách quyền riêng tư / Privacy Policy

LiveCaptionVN • Đồng bộ video (tiện ích Chrome/Edge)

## Tiếng Việt

**Tóm tắt:** tiện ích không thu thập dữ liệu của bạn. Không có tài khoản, không có phân tích, không gửi gì tới máy chủ nào.

Tiện ích chỉ chạy trên YouTube, Netflix, Udemy (cả Udemy Business) và Coursera.

Giữ tạm trong trang: khi bạn bật phụ đề, trình phát của trang tự tải tệp phụ đề. Tiện ích giữ tạm bản phụ đề đó ngay trong trang để có sẵn khi bạn bấm dịch.
- YouTube: tiện ích đọc phản hồi phụ đề của YouTube (`/api/timedtext`).
- Netflix, Udemy, Coursera: tiện ích xem các phản hồi mà trang tải về và chỉ giữ lại những phản hồi là tệp phụ đề (WebVTT hoặc TTML) bằng tiếng Anh, hoặc đọc phụ đề trình phát đã gắn vào video. Với phản hồi dạng văn bản hoặc tệp nhỏ, tiện ích chỉ xem vài trăm byte đầu để nhận ra tệp phụ đề. Mọi phản hồi khác (video, dữ liệu tài khoản…) không được giữ lại và không được gửi đi.

Bản phụ đề này chỉ nằm trong tab, không được lưu lại và mất khi bạn đóng hoặc tải lại trang. Tiện ích không gửi nó đi đâu cho tới khi bạn đã ghép nối với app và bấm "Dịch video này". Tiện ích không gửi thêm yêu cầu nào tới các trang trên.

Dữ liệu tiện ích gửi đi, chỉ sau khi bạn đã ghép nối và bấm "Dịch video này" trên một trang video:
- Phụ đề (tiếng Anh, Nhật, Hàn, Trung, Pháp, Đức, Tây Ban Nha, Nga, Thái, Bồ Đào Nha) mà trình phát đã tải cho video đó, hoặc phụ đề đang hiện trên màn hình.
- Mã video (ví dụ `netflix-81234567`), vị trí phát, trạng thái tạm dừng, tốc độ phát.

Dữ liệu đó chỉ được gửi tới app LiveCaptionVN chạy trên chính máy tính của bạn, ở địa chỉ `127.0.0.1:18765`, kèm mã ghép nối bạn dán vào. Địa chỉ này không rời khỏi máy bạn. Tiện ích không liên lạc với máy chủ nào khác.

Nhận giọng nam/nữ: trong lúc dịch, tiện ích nghe âm thanh của đúng tab đã ghép nối (quyền `tabCapture`, trong một trang ẩn của tiện ích). Tiện ích đo cao độ giọng nói, khoảng 4 con số mỗi giây, rồi gửi các con số đó tới app trên máy bạn để app chọn giọng đọc nam hay nữ. Việc nghe dừng ngay khi bạn ngắt kết nối hoặc đóng tab. Trong lúc nghe, tab không phát tiếng ra loa, giống như khi bị tắt tiếng; nếu bạn chọn giữ tiếng gốc **Nhỏ** hoặc **Vừa**, trang ẩn phát lại chính âm thanh đó ra loa ở mức nhỏ, ngay trên máy bạn.

Giọng người nói: chỉ khi bạn chọn giọng đọc **Giọng người nói** trong app, tiện ích giữ khoảng 8 giây giọng của người đang nói trong video và gửi **một lần** tới app trên máy bạn (cùng địa chỉ `127.0.0.1:18765`, kèm mã ghép nối), để app tạo giọng đọc tiếng Việt giống người đó. Đoạn âm thanh này chỉ nằm trong bộ nhớ, không được ghi ra đĩa, không gửi tới nơi nào khác, và mất khi bạn dừng phiên. Với mọi giọng đọc khác, tiện ích không giữ và không gửi âm thanh nào, chỉ gửi các con số cao độ ở trên.

Lưu trữ: phiên hiện tại (tab, mã ghép nối, việc tiện ích đã tắt tiếng tab hay chưa) được giữ trong bộ nhớ phiên của trình duyệt và bị xóa khi bạn ngắt kết nối hoặc đóng trình duyệt. Mức tiếng gốc bạn chọn (Tắt, Nhỏ, Vừa) được nhớ trong bộ nhớ của tiện ích để dùng cho lần sau. Tiện ích không lưu lịch sử xem, không dùng cookie, không theo dõi bạn.

Không bán, không chia sẻ, không dùng dữ liệu cho quảng cáo hay mục đích nào khác ngoài việc dịch trong app của bạn.

Tắt tiếng: trong lúc dịch, tiện ích tắt tiếng tab video đang ghép nối và bật lại khi bạn ngắt kết nối.

Việc app LiveCaptionVN xử lý dữ liệu trên máy bạn (ví dụ dịch bằng mô hình cục bộ) nằm ngoài tiện ích này và diễn ra trên máy của bạn.

Liên hệ: https://github.com/quyvien/LiveCaptionVN-releases/issues

## English

**Summary:** the extension does not collect your data. No account, no analytics, nothing is sent to any server.

The extension runs only on YouTube, Netflix, Udemy (including Udemy Business) and Coursera.

Held in the page: when you turn on subtitles, the site's player downloads a caption file. The extension keeps that caption track inside the page so it is ready when you click translate.
- YouTube: the extension reads YouTube's caption response (`/api/timedtext`).
- Netflix, Udemy, Coursera: the extension looks at the responses the page downloads and keeps only those that are caption files in a language the app translates (WebVTT or TTML), or reads the caption track the player attached to the video. For text or small untyped responses the extension looks only at the first few hundred bytes to recognise a caption file. Every other response (video, account data and so on) is neither kept nor sent.

The track stays in the tab only, is never stored, and is gone when you close or reload the page. The extension sends it nowhere until you have paired with the app and clicked "Dịch video này" (Translate this video). It makes no extra requests to these sites.

What the extension sends, only after you have paired and clicked "Dịch video này" on a video page:
- The captions (English, Japanese, Korean, Chinese, French, German, Spanish, Russian, Thai, Portuguese) the player has already downloaded for that video, or the captions shown on screen.
- The video ID (for example `netflix-81234567`), playback position, paused state and playback speed.

This data is sent only to the LiveCaptionVN app running on your own computer, at `127.0.0.1:18765`, together with the pairing code you pasted. That address never leaves your machine. The extension contacts no other server.

Male/female voice: while a session runs, the extension listens to the audio of the paired tab only (`tabCapture` permission, in a hidden extension page). It measures the speaking pitch, about four numbers per second, and sends those numbers to the app on your computer so it can read with a male or female voice. Listening stops as soon as you disconnect or close the tab. While it listens, the tab does not play through your speakers, as if muted; if you choose to keep the original **Low** or **Medium**, the hidden page plays that same audio back through your speakers at a low level, on your computer only.

Speaker voice: only when you choose the **Giọng người nói** reading voice in the app, the extension keeps about 8 seconds of the speaker's voice in the video and sends them **once** to the app on your computer (the same `127.0.0.1:18765` address, with the pairing code), so the app can read the Vietnamese in a similar voice. That audio stays in memory, is never written to disk or sent anywhere else, and is gone when you stop the session. With any other reading voice the extension keeps and sends no audio, only the pitch numbers above.

Storage: the current session (tab, pairing code, whether the extension muted the tab) is kept in the browser's session storage and is removed when you disconnect or close the browser. The original-sound level you pick (Off, Low, Medium) is kept in the extension's local storage for next time. The extension keeps no watch history, uses no cookies and does not track you.

Nothing is sold, shared, or used for advertising or any purpose other than translating in your own app.

Muting: while a session runs, the extension mutes the paired video tab and restores the sound when you disconnect.

What the LiveCaptionVN app does with the data on your computer (for example local translation) is outside this extension and happens on your machine.

Contact: https://github.com/quyvien/LiveCaptionVN-releases/issues
