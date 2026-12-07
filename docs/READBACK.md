# Đọc bản dịch bằng Azure TTS

## Sử dụng

1. Cấu hình `SPEECH_KEY` và `SPEECH_REGION` như README; tài nguyên Azure cần hỗ trợ Speech Synthesis và hai giọng Việt. Không đưa khóa vào file mã nguồn hoặc nhật ký.
2. Mở LiveCaptionVN. Chế độ **YouTube / video: lồng tiếng Việt** và **Đọc bản dịch** đã được chọn sẵn, mặc định **Hoài My** (`vi-VN-HoaiMyNeural`). Mở video tiếng Anh rồi bấm **Bắt đầu** một lần cho cả phiên. Có thể chọn **Nam Minh** (`vi-VN-NamMinhNeural`). Chưa bấm Bắt đầu thì không mở thiết bị hoặc gọi TTS.
3. Các câu Việt đã chốt được đọc tự động; phụ đề tạm không được đọc. Những câu chốt đến trong lúc khởi động/thiết lập đọc được giữ tối đa 3 đoạn chờ và áp dụng cùng hạn 8 giây trước khi phát. Bật đọc giữa phiên không đọc lại lịch sử có trước đó. Khi đọc lỗi/không khả dụng, phụ đề vẫn tiếp tục nhưng không đưa câu vào hàng đợi đọc.
4. Bấm **Tắt giọng đọc** để dừng ngay giọng đang phát và hủy hàng đợi, giữ phụ đề. Bấm **Bật giọng đọc** để đọc lại từ câu mới. Đổi giọng cũng hủy đoạn đang đọc/hàng đợi; giọng mới áp dụng từ câu mới tiếp theo. **Dừng** hoặc đóng cửa sổ hủy đọc trước khi giải phóng nguồn thu/recognizer.
5. Lỗi tổng hợp/phát âm được báo tại dòng trạng thái đọc riêng. Phiên phụ đề tiếp tục. Sau khi sửa mạng/cấu hình/quyền TTS, tắt rồi bật đọc để thử lại.

Mô phỏng phụ đề không cần khóa, nhưng bật giọng AI trong chế độ mô phỏng vẫn cần Azure thật và mạng. Khi bật đọc, văn bản dịch tiếng Việt được gửi tới Azure TTS. Âm thanh tổng hợp chỉ ở RAM; không tạo WAV/MP3 trên đĩa, không mở trình phát bên ngoài.

## Tránh thu lại tiếng AI

`WasapiRecorderBuilder.WithProcessLoopback(Environment.ProcessId, ExcludeTargetProcessTree)` dùng WASAPI process loopback của Windows để loại tiếng từ chính LiveCaptionVN và tiến trình con. Bộ phát `WaveOut` nằm trong tiến trình LiveCaptionVN. `SpeechSynthesizer` được tạo với `AudioConfig = null`, tổng hợp về `AudioData`, không tự phát ra loa bằng SDK.

Nguồn process loopback là nguồn hệ thống **mọi đầu ra**, không gắn riêng với loa/tai nghe mặc định. Windows cung cấp lọc theo tiến trình cho nguồn ảo này. App hiển thị phạm vi đó ở dòng thiết bị. Phiên lồng tiếng mặc định thiết lập process loopback ngay từ đầu, trước khi cho phát TTS. Khi đọc tắt từ đầu phiên, nguồn thường vẫn là loopback của đầu ra mặc định. Sau khi từng bật đọc thành công trong phiên, nguồn process loopback được giữ đến hết phiên, kể cả khi tắt đọc, để tránh thu phần đuôi tiếng AI còn ở bộ đệm.

Khi bật đọc giữa phiên: ngừng nguồn thu cũ, thiết lập process loopback, rồi mới bật worker tổng hợp/phát. Có thể có một khoảng ngắt âm thanh ngắn khi đổi nguồn; lịch sử và recognizer không được tạo lại. Nếu không thiết lập được process loopback, app giải phóng nguồn thử và khôi phục nguồn thường, báo lý do ở trạng thái đọc, không cho worker đọc chạy. Nếu cả việc khôi phục nguồn thu thất bại, app báo lỗi phiên để người dùng bắt đầu lại.

App kiểm tra Windows build 20348 trở lên và xử lý lỗi API/driver. Thiết lập process loopback quá 10 giây sẽ chuyển sang đường khôi phục; kết quả kích hoạt đến muộn được giải phóng, không bắt đầu thu. Điều này không chứng minh mọi driver/thiết bị đều hỗ trợ; cần kiểm tra trên thiết bị thật.

## Hàng đợi và vòng đời

- Một worker tổng hợp rồi phát lần lượt, tối đa một đoạn đang xử lý/phát và **3 đoạn đang chờ**. Đầy hàng đợi sẽ bỏ đoạn chờ cũ nhất, giữ thứ tự các đoạn còn lại.
- Đoạn chờ quá **8 giây** không được tổng hợp. Nếu tổng hợp xong mà đoạn đã quá 8 giây, không phát đoạn đó. Không cắt ngang đoạn đang phát chỉ vì có bản dịch mới; khi đoạn đó xong, ưu tiên các đoạn chờ còn mới.
- Mã câu và kết quả `CaptionState.Apply` bảo đảm chỉ bản chốt mới được đưa vào hàng đợi một lần. Đoạn đã bị bỏ vì trễ không được tự xếp lại. Hai câu giống nội dung nhưng mã khác vẫn là hai câu riêng.
- Giới hạn hàng đợi chỉ áp dụng cho đọc. Toàn bộ câu chốt vẫn nằm trong lịch sử của phiên, chỉ trong RAM; Bắt đầu phiên mới xóa lịch sử cũ.
- Hủy khi tắt đọc/Dừng/đóng: bỏ toàn bộ đoạn chờ, hủy tổng hợp bằng `StopSpeakingAsync`, chờ thao tác SDK kết thúc trước khi dispose; hủy playback bằng `WaveOut.Stop`, giải phóng player và stream bộ nhớ. Callback đọc cũ có mã thế hệ riêng nên không cập nhật trạng thái của worker mới.

Mã chính: `Readback.cs` (chính sách và worker), `AzureReadbackAudio.cs` (TTS và playback), `LoopbackAudio.cs` (WASAPI), `Sessions.cs` (đổi nguồn an toàn), `MainWindow.xaml(.cs)` (tùy chọn và vòng đời).

## Kiểm thử đã thực hiện

- Build Release thành công, 0 lỗi/cảnh báo.
- 64 kiểm tra logic/âm thanh tổng hợp/hàng đợi và 37 kiểm tra WPF đạt. Có các ca FIFO, chống trùng, bỏ cũ khi đầy/quá tuổi, không đọc bản tạm, giữ toàn bộ lịch sử, không phát chồng, chọn giọng, hủy trong tổng hợp/phát, hủy khi tắt đọc/Dừng/đóng, lỗi TTS không dừng phụ đề và từ chối đọc nếu không cách ly nguồn thu được. Backend TTS/playback và lỗi process loopback trong các ca này là giả lập.
- Kiểm tra API trên Windows thật: kích hoạt nguồn process loopback loại cây tiến trình thành công, sau đó dispose. **Không gọi StartRecording, không phát âm thanh, không gọi Azure trong phép thử này.** Đây chỉ là kiểm tra khả năng kích hoạt API, chưa chứng minh lọc âm hoạt động.
- Môi trường triển khai chưa có `SPEECH_KEY`/`SPEECH_REGION`. Chưa tổng hợp hai giọng thật, chưa kiểm tra video và tiếng AI đồng thời, chưa xác nhận mức âm từ video hoặc giọng AI không sinh thêm phụ đề.

Lệnh kiểm tra offline từ workspace:

```powershell
dotnet run --project .\LiveCaptionVN.Checks\LiveCaptionVN.Checks.csproj --configuration Release
```

Lệnh kiểm tra kích hoạt API, không bắt đầu thu:

```powershell
dotnet run --project .\LiveCaptionVN.Checks\LiveCaptionVN.Checks.csproj --configuration Release -- --probe-isolation
```

## Các bước người dùng cần xác nhận trên Windows thật

1. Cấu hình Azure, mở lại app từ PowerShell nhận hai biến. Thử Mô phỏng + Đọc bản dịch để kiểm tra lần lượt Hoài My/Nam Minh. Khi tắt đọc, giọng cần dừng; phụ đề mẫu vẫn cập nhật.
2. Đặt video tiếng Anh và LiveCaptionVN phát trên **cùng loa/tai nghe** trong Windows. Chọn Azure, bật đọc rồi Bắt đầu. Dòng thiết bị phải có **Process loopback • mọi đầu ra • loại LiveCaptionVN và tiến trình con**. Nếu hiện lý do không khả dụng, giữ đọc tắt; không thử phát TTS bằng app khác để lách kiểm tra.
3. Phát video có nhiều câu rõ. Trong lúc AI đọc tiếng Việt, xác nhận phụ đề Anh–Việt mới vẫn tiến triển theo video.
4. Tạm dừng video trong khi một đoạn AI còn đang đọc. Không phát nguồn âm khác. App không được sinh thêm phụ đề từ chính giọng AI; thanh mức sau khi đệm thu cũ hết phải gần 0 dù vẫn nghe AI. Thử một đoạn dài để quan sát đủ lâu. Sau đó phát lại video để xác nhận dịch tiếp.
5. Thử tắt đọc giữa câu, bật lại, đổi giọng, Bắt đầu–Dừng–Bắt đầu và đóng app trong lúc đang đọc: tiếng đọc phải dừng, đoạn cũ không tự phát lại. Với video nhanh, kiểm tra thông báo bỏ đoạn chờ nhưng lịch sử phụ đề vẫn giữ đầy đủ các câu chốt.
6. Nếu gặp lỗi TTS, ghi thông báo ở dòng đọc và kiểm tra phụ đề vẫn tiếp tục. Không gửi khóa. Báo tên thiết bị, giọng đã chọn, tiếng AI có gây thêm phụ đề không, và Dừng có dừng tiếng không.

Thử cả bật đọc trước Bắt đầu và bật giữa phiên. Kiểm tra đổi đầu ra bằng Dừng rồi Bắt đầu lại. Kết quả các ca thật cần cập nhật vào [TEST-RESULTS.md](reports/TEST-RESULTS.md), không coi các test giả lập là nghiệm thu thu/phát thật.

Luồng mặc định một lần Bắt đầu, nút tắt giọng và câu chốt đến trong lúc khởi động đã được bổ sung vào kiểm tra WPF. Xem [YOUTUBE-ACCEPTANCE.md](YOUTUBE-ACCEPTANCE.md) để thực hiện và ghi nhận các ca nghiệm thu thực tế.

## Tài liệu API

- [Microsoft: application process loopback sample](https://github.com/microsoft/Windows-classic-samples/tree/main/Samples/ApplicationLoopback)
- [Microsoft: exclude target process tree](https://learn.microsoft.com/en-us/windows/win32/api/audioclientactivationparams/ne-audioclientactivationparams-process_loopback_mode)
- [NAudio: WasapiRecorder](https://github.com/naudio/NAudio/blob/main/Docs/WasapiRecorder.md)
- [Azure: tổng hợp âm thanh trong bộ nhớ](https://learn.microsoft.com/azure/ai-services/speech-service/how-to-speech-synthesis?pivots=programming-language-csharp)
