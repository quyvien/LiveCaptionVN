# Thông tin đăng lên cửa hàng / Store listing

Dùng cho Chrome Web Store và Microsoft Edge Add-ons. Phiên bản gói: xem `manifest.json` (hiện 0.5.0). Gói zip tạo bằng `scripts/Pack-Extension.ps1`.

Category suggestion / Danh mục gợi ý: Accessibility (hoặc Productivity / Tiện ích năng suất).
Privacy policy: đăng `PRIVACY.md` ở một URL công khai và dán URL đó vào ô chính sách quyền riêng tư.

## Mô tả ngắn (≤132 ký tự)

Gửi phụ đề tiếng Anh mà YouTube đã tải và vị trí phát tới app LiveCaptionVN trên máy để dịch sang tiếng Việt.

## Mô tả chi tiết (Tiếng Việt)

LiveCaptionVN • Đồng bộ YouTube là tiện ích đi kèm app LiveCaptionVN (ứng dụng Windows chạy trên máy bạn). Tiện ích không dịch gì cả và không hoạt động nếu thiếu app.

Cách dùng:
1. Mở LiveCaptionVN, chọn Xem video, rồi Kết nối YouTube và chép mã ghép nối.
2. Mở một video YouTube, bật CC tiếng Anh.
3. Bấm biểu tượng tiện ích, dán mã ghép nối, bấm "Dịch video này".

Tiện ích làm gì:
- Đọc phụ đề tiếng Anh mà trình phát YouTube đã tải sẵn cho video (không gửi thêm yêu cầu nào tới YouTube).
- Đọc vị trí phát, trạng thái tạm dừng và tốc độ phát của video.
- Gửi các dữ liệu đó tới app LiveCaptionVN trên chính máy bạn (127.0.0.1:18765) kèm mã ghép nối.
- Tắt tiếng tab YouTube trong lúc dịch để bạn nghe giọng đọc tiếng Việt từ app, và bật tiếng lại khi bạn ngắt kết nối.

Quyền riêng tư: không có tài khoản, không có phân tích, không gửi dữ liệu tới bất kỳ máy chủ nào. Mọi dữ liệu chỉ đi tới app trên máy bạn. Xem chính sách quyền riêng tư để biết chi tiết.

LiveCaptionVN là dự án cá nhân, phi thương mại.

## Detailed description (English)

LiveCaptionVN • YouTube Sync is the companion extension for the LiveCaptionVN desktop app (a Windows app running on your own computer). The extension does not translate anything itself and does nothing without the app.

How to use:
1. Open LiveCaptionVN, choose Watch video, then Connect YouTube and copy the pairing code.
2. Open a YouTube video and turn on English CC.
3. Click the extension icon, paste the pairing code, and click "Dịch video này" (Translate this video).

What it does:
- Reads the English caption track the YouTube player has already downloaded (it makes no extra requests to YouTube).
- Reads the video's playback position, paused state and playback speed.
- Sends that data to the LiveCaptionVN app on your own computer (127.0.0.1:18765) together with the pairing code.
- Mutes the YouTube tab while a session runs so you hear the Vietnamese voice from the app, and restores the sound when you disconnect.

Privacy: no account, no analytics, and nothing is sent to any server. Data goes only to the app on your computer. See the privacy policy for details.

LiveCaptionVN is a personal, non-commercial project.

## Single purpose / Mục đích duy nhất

EN: Send the English captions and playback position of the YouTube video in the current tab to the user's own LiveCaptionVN desktop app so it can show and speak a Vietnamese translation.

VI: Gửi phụ đề tiếng Anh và vị trí phát của video YouTube trong tab hiện tại tới app LiveCaptionVN trên máy người dùng để app hiển thị và đọc bản dịch tiếng Việt.

## Permission justifications

- `storage`: Keeps the current session (paired tab, pairing code, and whether the extension muted the tab) in `chrome.storage.session` so the session survives the background service worker restarting and the tab can be unmuted correctly. Session storage is cleared when the browser closes; nothing is saved long term.
- No `tabs` or `activeTab` permission: when the user clicks "Dịch video này", the extension finds the current tab with `chrome.tabs.query` and checks that its URL is a YouTube video; the YouTube host permissions below already make that URL readable, and muting/unmuting the paired tab needs no permission.
- Host permission `http://127.0.0.1:18765/*`: The only place data is sent. This is the LiveCaptionVN desktop app listening on the user's own computer.
- Host permissions `https://www.youtube.com/*` and `https://m.youtube.com/*`: Content scripts run only on YouTube pages to read the already-downloaded English caption track, the displayed captions, and the video's playback position. No other sites are accessed.
- Content scripts in the page's main world (`caption-track.js`, `player-metadata.js`): Needed to see the caption data and player state that the YouTube page itself holds. They only read, and pass the result to the extension's own content script through hidden page elements.
- Remote code: none. All code is in the package.
