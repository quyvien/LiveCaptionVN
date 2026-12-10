# Thông tin đăng lên cửa hàng / Store listing

Dùng cho Chrome Web Store và Microsoft Edge Add-ons. Phiên bản gói: xem `manifest.json` (hiện 0.7.0). Gói zip tạo bằng `scripts/Pack-Extension.ps1`.

Category suggestion / Danh mục gợi ý: Accessibility (hoặc Productivity / Tiện ích năng suất).
Privacy policy: đăng `PRIVACY.md` ở một URL công khai và dán URL đó vào ô chính sách quyền riêng tư.

## Mô tả ngắn (≤132 ký tự)

Gửi phụ đề (Anh, Nhật, Hàn, Trung…) của YouTube, Netflix, Udemy, Coursera tới app LiveCaptionVN trên máy để dịch và đọc tiếng Việt.

## Mô tả chi tiết (Tiếng Việt)

LiveCaptionVN • Đồng bộ video là tiện ích đi kèm app LiveCaptionVN (ứng dụng Windows chạy trên máy bạn). Tiện ích không dịch gì cả và không hoạt động nếu thiếu app.

Dùng được trên YouTube, Netflix, Udemy (cả Udemy Business) và Coursera.

Cách dùng:
1. Mở LiveCaptionVN, chọn "YouTube & web" ở thanh bên và chép mã ghép nối.
2. Mở một video, bật phụ đề (Anh, Nhật, Hàn, Trung…) trên trình phát.
3. Bấm biểu tượng tiện ích, dán mã ghép nối, bấm "Dịch video này".

Tiện ích làm gì:
- Đọc phụ đề mà trình phát của trang đã tải sẵn cho video, hoặc phụ đề đang hiện trên màn hình (không gửi thêm yêu cầu nào tới trang).
- Đọc vị trí phát, trạng thái tạm dừng và tốc độ phát của video.
- Gửi các dữ liệu đó tới app LiveCaptionVN trên chính máy bạn (127.0.0.1:18765) kèm mã ghép nối.
- Nghe âm thanh của tab video đang dịch (tab không phát ra loa) để đo cao độ giọng, giúp app chọn giọng đọc nam hay nữ.
- Chỉ khi bạn chọn giọng đọc **Giọng người nói**: gửi một lần khoảng 8 giây giọng người nói trong video tới app trên máy bạn, để app đọc tiếng Việt bằng giọng giống người đó. Âm thanh không được lưu ra đĩa và không gửi đi nơi khác.

Quyền riêng tư: không có tài khoản, không có phân tích, không gửi dữ liệu tới bất kỳ máy chủ nào. Mọi dữ liệu chỉ đi tới app trên máy bạn. Xem chính sách quyền riêng tư để biết chi tiết.

LiveCaptionVN là dự án cá nhân, phi thương mại.

## Detailed description (English)

LiveCaptionVN • Video Sync is the companion extension for the LiveCaptionVN desktop app (a Windows app running on your own computer). The extension does not translate anything itself and does nothing without the app.

Works on YouTube, Netflix, Udemy (including Udemy Business) and Coursera.

How to use:
1. Open LiveCaptionVN, choose "YouTube & web" in the side rail and copy the pairing code.
2. Open a video and turn on subtitles in the player (English, Japanese, Korean, Chinese…).
3. Click the extension icon, paste the pairing code, and click "Dịch video này" (Translate this video).

What it does:
- Reads the caption track the site's player has already downloaded, or the captions shown on screen (it makes no extra requests to the site).
- Reads the video's playback position, paused state and playback speed.
- Sends that data to the LiveCaptionVN app on your own computer (127.0.0.1:18765) together with the pairing code.
- Listens to the paired video tab (which then stays silent) to measure the speaking pitch, so the app can read with a male or female voice.
- Only when you choose the **Giọng người nói** (speaker voice) reading voice: sends about 8 seconds of the speaker's voice once to the app on your computer, so it can read the Vietnamese in a similar voice. The audio is never saved to disk or sent anywhere else.

Privacy: no account, no analytics, and nothing is sent to any server. Data goes only to the app on your computer. See the privacy policy for details.

LiveCaptionVN is a personal, non-commercial project.

## Single purpose / Mục đích duy nhất

EN: Send the captions and playback position of the video in the current tab (YouTube, Netflix, Udemy or Coursera) to the user's own LiveCaptionVN desktop app so it can show and speak a Vietnamese translation.

VI: Gửi phụ đề và vị trí phát của video trong tab hiện tại (YouTube, Netflix, Udemy hoặc Coursera) tới app LiveCaptionVN trên máy người dùng để app hiển thị và đọc bản dịch tiếng Việt.

## Permission justifications

- `tabCapture`: Listens to the paired tab only while a session runs, to measure the speaker's pitch (male or female voice). Pitch values (about four numbers per second) go to the local app. Only when the user picks the speaker-voice reading voice and the app asks, about 8 seconds of the speaker's voice are sent once to the same local app (127.0.0.1) to make a similar Vietnamese reading voice; that audio is kept in memory only and never sent elsewhere. Capturing also keeps the tab from playing through the speakers, replacing muting; if the user picks a Low or Medium original-sound level, the hidden page plays the tab audio back locally at that level.
- `offscreen`: A hidden extension page (`offscreen.html`) holds the tab audio stream and runs the pitch measurement (and, when asked, keeps the speaker-voice sample), because a service worker cannot use audio.
- `storage`: Keeps the current session (paired tab, pairing code, and whether the extension muted the tab) in `chrome.storage.session` so the session survives the background service worker restarting and the tab can be unmuted correctly. Session storage is cleared when the browser closes. The only long-term value is the original-sound level the user picked (Off, Low, Medium), in `chrome.storage.local`.
- No `tabs` or `activeTab` permission: when the user clicks "Dịch video này", the extension finds the current tab with `chrome.tabs.query` and checks that its URL is a supported video page; the host permissions below already make that URL readable, and muting/unmuting the paired tab needs no permission.
- Host permission `http://127.0.0.1:18765/*`: The only place data is sent. This is the LiveCaptionVN desktop app listening on the user's own computer.
- Host permissions for `www.youtube.com`, `m.youtube.com`, `www.netflix.com`, `www.udemy.com`, `*.udemy.com` (Udemy Business) and `www.coursera.org`: Content scripts run only on these sites to read the already-downloaded English caption track, the displayed captions, and the video's playback position. No other sites are accessed.
- Content scripts in the page's main world (`caption-track.js`, `player-metadata.js` on YouTube; `sites.js`, `site-captions.js` on Netflix, Udemy and Coursera): Needed to see the caption data and player state that the page itself holds. They only read: on Netflix, Udemy and Coursera they keep only responses that are English WebVTT/TTML caption files, and pass the result to the extension's own content script through a hidden page element.
- Remote code: none. All code is in the package.
