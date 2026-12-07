# Google Cloud cho phiên YouTube

> Tài liệu cấu hình cho bản 0.3.0. Bản 0.4.0 dùng các model cục bộ theo [hướng dẫn chế độ video](VIDEO-MODE.md).

Phiên **Dịch video này** dùng Cloud Translation Advanced, model `general/nmt` từ `en` sang `vi`, và Cloud Text-to-Speech `vi-VN-Chirp3-HD-Aoede`. Chọn **Charon** trong cửa sổ video nếu muốn đổi giọng. App gửi CC tiếng Anh tới Cloud Translation và gửi bản Việt tới Cloud Text-to-Speech khi bật **Đọc bản dịch**. Video cục bộ với SRT và chế độ thu âm trên máy dùng backend cục bộ hiện có.

## Cấu hình trên Windows

1. Cài [Google Cloud CLI](https://docs.cloud.google.com/sdk/docs/install). Chọn dự án Google Cloud đã bật billing. Tài khoản ADC cần quyền `roles/cloudtranslate.user` trên dự án dịch và `roles/serviceusage.serviceUsageConsumer` trên dự án tính hạn mức. Người bật API cần quyền `serviceusage.services.enable`.
2. Chạy PowerShell và thay `your-project-id` bằng Project ID. Đăng nhập bằng tài khoản được cấp quyền.

   ```powershell
   $env:GOOGLE_CLOUD_PROJECT = 'your-project-id'
   gcloud init
   gcloud services enable translate.googleapis.com texttospeech.googleapis.com --project $env:GOOGLE_CLOUD_PROJECT
   gcloud auth application-default login
   gcloud auth application-default set-quota-project $env:GOOGLE_CLOUD_PROJECT
   dotnet run --project .\LiveCaptionVN\LiveCaptionVN.csproj --configuration Release
   ```

   Chạy lệnh cuối từ thư mục repo, trong cùng PowerShell. Muốn mở app từ một tiến trình khác, có thể đặt `GOOGLE_CLOUD_PROJECT` trong biến môi trường User của Windows và khởi chạy app từ tiến trình đã nhận biến mới.

3. Vào `chrome://extensions` hoặc `edge://extensions`, bấm **Tải lại** LiveCaptionVN. Nếu chưa nạp tiện ích, chọn **Load unpacked** và trỏ đến thư mục `browser-extension`. Tải lại tab YouTube sau đó.
4. Trong app chọn **Xem video + SRT / YouTube → Kết nối YouTube → Chép mã ghép nối**. Dán mã vào popup trên tab video, bật CC tiếng Anh và bấm **Dịch video này** một lần. Giữ **Đọc bản dịch** bật nếu muốn nghe.

ADC ở môi trường cục bộ của Windows. Tiện ích chỉ giữ mã ghép nối của app. Nếu app báo 401, đăng nhập lại ADC. Với 403, kiểm tra API, billing và IAM. Với 429, kiểm tra hạn mức. Sau khi sửa cấu hình, bấm **Dừng** và mở phiên lại. Nếu thay đổi biến môi trường, khởi động lại app.

Tài liệu Google về [NMT](https://docs.cloud.google.com/translate/docs/advanced/nmt-model), [ADC và quota project](https://docs.cloud.google.com/text-to-speech/docs/authentication), và [giọng vi-VN](https://docs.cloud.google.com/text-to-speech/docs/list-voices-and-types).

## Nghiệm thu và đo trên Windows

- Từ cùng một video có CC, chọn đoạn 10–20 câu có tên người, tên sản phẩm, số liệu và thuật ngữ. So từng câu Anh–Việt. App đánh dấu các tên nhiều từ nhận diện được, tên sản phẩm trong danh sách, các số và một số thuật ngữ để NMT giữ nguyên. Tên hiếm hoặc tên bị CC viết sai có thể cần kiểm tra bằng mắt.
- Quay màn hình với âm thanh đầu ra của Windows, có cả video gốc và giọng Việt. Ghi ba mốc trên cùng bản ghi cho từng cụm: lời gốc kết thúc, chữ Việt xuất hiện, giọng Việt bắt đầu nghe được. Tính trung vị và lớn nhất cho từng độ trễ. Đếm cụm bị bỏ đọc, tách các cụm chưa có bản dịch.
- Với trace tùy chọn `LIVECAPTIONVN_TRACE`, đối chiếu `youtube_caption_assigned`, `youtube_read_dropped`, `youtube_translation_dropped` và `playback_request`. Trace chỉ giúp xác định sự kiện nội bộ. Để đo tiếng nghe thực tế, dùng bản ghi.
- Bắt đầu với CC tắt rồi bật CC trong cùng phiên. Thử CC tự động, tạm dừng trong lúc đọc, tua và đổi video trong cùng tab. Kiểm tra app chỉ đọc cụm đã chốt và giọng cũ dừng. Kiểm tra thêm MP4 cục bộ với SRT.
