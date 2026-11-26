# Phát hành LiveCaptionVN cho nhiều người — Đợt 1: bộ cài và thiết lập lần đầu

## Mục đích
Người dùng phổ thông (không rành kỹ thuật) cài và mở LiveCaptionVN mà không chạy lệnh nào: tải một file cài đặt, bấm cài, mở app, bấm "Tải và cài đặt" cho gói mình cần, rồi dùng. Đây là đợt 1; đợt 2 (bỏ Python, chuyển model sang ONNX/CTranslate2, ghép nối tự động qua native messaging) là dự án riêng sau.

## Mục tiêu
- Một file `LiveCaptionVN-Setup.exe`: cài vào máy người dùng, có lối tắt Start menu, không cần cài .NET, không cần quyền admin.
- App tự cập nhật từ một repo GitHub công khai chỉ chứa bản phát hành (mã nguồn vẫn ở repo riêng tư).
- Lần đầu mở: màn hình "Thiết lập lần đầu" trong app thay cho `Setup-LocalMode.ps1` và `Setup-YouTubeLocal.ps1`, người dùng chọn gói:
  - **YouTube**: uv + Python 3.11 + torch CPU + OPUS-MT + VieNeu (khoảng 1,3 GB).
  - **Nghe trực tiếp**: thêm Whisper base.en + NLLB-200 + Piper (thêm khoảng 2,7 GB).
- Tiến độ hiện rõ từng bước; mất mạng hoặc đóng app thì lần sau chạy tiếp; báo lỗi bằng tiếng Việt kèm cách khắc phục.
- Gói tiện ích Chrome/Edge sẵn để nộp lên cửa hàng, kèm nội dung trang cửa hàng và chính sách quyền riêng tư.

## Không làm trong đợt này
- Bỏ Python / chuyển ONNX, thu gọn NLLB, ghép nối tự động (đợt 2).
- Ký số file cài đặt (cần chứng chỉ do người dùng mua) — chuẩn bị chỗ cắm, chưa ký.
- Tự nộp tiện ích lên cửa hàng hoặc tạo tài khoản thay người dùng.

## Phản mục tiêu (dù chạy được vẫn coi là hỏng)
- Bắt người dùng mở PowerShell, cài .NET, hay bật Developer mode của Windows.
- Âm thầm tải nhiều GB mà không nói trước dung lượng và giấy phép.
- Cập nhật app mà mất model đã tải.

## Ràng buộc
- WPF .NET 10, Windows 11 x64. Giữ nguyên các kiểm tra trong `LiveCaptionVN.Checks`.
- Chạy cho nhà phát triển (từ repo, `dotnet run`) phải tiếp tục như cũ.
- NLLB-200 là CC-BY-NC-4.0: màn hình thiết lập phải ghi rõ "chỉ dùng phi thương mại" cho gói Nghe trực tiếp.

## Các cách đã cân nhắc
- **A. Velopack + thiết lập lần đầu trong app** — đã chọn. Bộ cài nhỏ, cài theo người dùng không cần admin, có tự cập nhật từ GitHub Releases; model tải khi cần.
- B. MSIX / Microsoft Store — sandbox cản thu âm process loopback và tiến trình Python con; loại.
- C. Zip mang theo mọi thứ (khoảng 5 GB) — quá nặng, cập nhật phải tải lại hết; loại.

## Thiết kế
- **Thư mục dữ liệu:** `%LOCALAPPDATA%\LiveCaptionVN\data` chứa `.local-runtime` và `models` (cùng bố cục như repo hiện nay). Không nằm trong thư mục cài đặt nên cập nhật không đụng tới.
- **Tìm dữ liệu (`LocalModels.Discover`):** `LIVECAPTIONVN_HOME` → repo (khi chạy từ mã nguồn) → thư mục dữ liệu ở trên. Script Python (`local/*.py`) và file requirements đi kèm app (bên cạnh exe); đường dẫn worker tách khỏi gốc dữ liệu.
- **Dịch vụ thiết lập (C#):** chạy lại đúng các bước của hai script — tải uv (kiểm SHA256), `uv python install 3.11.18`, tạo venv, `uv pip install` torch CPU + requirements, chạy `download_models.py` / `download_youtube_models.py` với gốc dữ liệu mới. Mỗi bước bỏ qua nếu đã xong; ghi log vào thư mục dữ liệu; kiểm tra dung lượng trống trước khi bắt đầu.
- **Màn hình thiết lập lần đầu:** khi gói cần cho chế độ đang mở chưa có, trang đó hiện thẻ thiết lập (cùng thế giới hình ảnh Từ điển Anh–Việt): tên gói, dung lượng, giấy phép, nút chính "Tải và cài đặt", thanh tiến độ, bước hiện tại, nút "Thử lại" khi lỗi.
- **Đóng gói:** `scripts/Publish-Release.ps1` chạy `dotnet publish -r win-x64 --self-contained` rồi `vpk pack` ra `Setup.exe` + gói cập nhật; tùy chọn `vpk upload github` lên repo công khai (chỉ khi người dùng xác nhận từng lần phát hành).
- **Tự cập nhật:** khi app mở, kiểm tra bản mới trên repo công khai ở nền; có bản mới thì hiện dòng "Có bản cập nhật • Khởi động lại để cập nhật".
- **Tiện ích:** `scripts/Pack-Extension.ps1` tạo zip; `browser-extension/STORE.md` (mô tả cửa hàng, quyền cần dùng và lý do) và `PRIVACY.md` (không thu thập dữ liệu, chỉ gửi tới 127.0.0.1).

## Để người dựng tự quyết
Bố cục chi tiết thẻ thiết lập trong thế giới hình ảnh hiện có; cách phân tích dòng log thành tiến độ; tên repo công khai (đề xuất `quyvien/LiveCaptionVN-releases`, tạo khi người dùng xác nhận).
