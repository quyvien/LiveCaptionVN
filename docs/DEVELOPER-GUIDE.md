# LiveCaptionVN

Ứng dụng WPF trên Windows 11, .NET 10 LTS, chỉ thu âm thanh hệ thống sau khi bấm **Bắt đầu**. Mặc định **Lồng tiếng trên máy** với Whisper.net, NLLB-200 distilled 600M và Piper; không cần khóa API. Azure và giọng Hoài My/Nam Minh vẫn là chế độ chọn riêng. Có phụ đề nổi và luồng video + SRT dịch trước; chưa có micro, đăng nhập hay lưu bản ghi âm thanh. Xem [luồng video/YouTube và các kiểm thử mới](VIDEO-MODE.md).

Mục tiêu chính là **lồng tiếng Việt trực tiếp khi xem YouTube**: video vẫn chạy, một lần Bắt đầu mở phiên nghe → dịch → phụ đề Anh–Việt → đọc từng đoạn Việt đã chốt. Không cần bấm lại sau mỗi câu. Nút **Tắt giọng đọc** giữ phiên phụ đề; nút **Dừng** dừng cả nghe và đọc. [Hướng dẫn model, kết quả đo và thử chế độ trên máy](LOCAL-MODE.md). Tài liệu Azure bên dưới chỉ áp dụng khi chọn chế độ Azure.

## Chạy ứng dụng

Từ PowerShell, có thể ở bất kỳ thư mục nào:

```powershell
dotnet run --project "D:\Phien-dich-truc-tiep\LiveCaptionVN\LiveCaptionVN.csproj" --configuration Release
```

Hoặc mở `bin\Release\net10.0-windows\LiveCaptionVN.exe` sau khi build. Máy chạy cần Windows Desktop Runtime .NET 10 (máy phát triển đã có cùng SDK).

## Bốn chế độ

Giao diện thường chỉ hiển thị **ba chế độ**: trên máy, mô phỏng, kiểm tra âm thanh. Azure và hai giọng đám mây được ẩn theo lựa chọn người dùng; không xóa backend, kiểm thử hay tài liệu. Để mở lại giao diện Azure, thêm `-- --azure` vào lệnh chạy. Giọng Piper trong chế độ trên máy được hiển thị bằng nhãn cố định thay vì bộ chọn giọng Azure không dùng được.

- **Lồng tiếng trên máy (không khóa API)** (mặc định): Whisper.net base.en → NLLB-200 distilled 600M eng_Latn/vie_Latn → Piper vais1000 medium. Nạp model trước khi thu, phát từ RAM trong app. Cần tải model/runtime một lần; thiếu file sẽ báo đường dẫn và chỉ tới `scripts/Setup-LocalMode.ps1`. Sau khi tải xong, suy luận offline. Có độ trễ do gom đoạn và suy luận CPU.

- **Mô phỏng phụ đề (không thu âm)**: chọn chế độ này và tắt giọng đọc để thử offline. Bấm Bắt đầu để chạy câu mẫu Anh–Việt. Hai bản tạm lần lượt cập nhật cùng vùng; chỉ kết quả chốt vào lịch sử. Thanh âm lượng ở 0% vì không thu âm. Dừng và Bắt đầu để mở phiên mới.
- **Kiểm tra âm thanh hệ thống**: thu từ đầu ra mặc định của Windows, không cần Azure; thanh mức hiển thị peak của PCM đã chuyển đổi. Chưa tạo phụ đề từ video trong chế độ này.
- **YouTube / video: lồng tiếng Việt** (Azure): dùng khóa và vùng từ môi trường tiến trình, gửi âm thanh tới Azure Speech sau khi bấm Bắt đầu. `TranslationRecognizer` chạy liên tục với nguồn `en-US`, đích `vi` và `PushAudioInputStream`. Tự đọc giọng Hoài My sau mỗi câu Việt chốt. Thông báo gửi dữ liệu hiện trước khi bắt đầu.

Lịch sử giữ toàn bộ câu chốt của phiên trong RAM, mới nhất ở trên, độc lập với việc bỏ đoạn đọc để bắt kịp. Phiên mới xóa lịch sử cũ. Mã kết quả dùng để chống callback chốt trùng; hai câu có cùng nội dung nhưng mã khác vẫn được giữ. Kết quả tạm không thêm lịch sử. Khi Dừng, app bỏ qua callback từ phiên cũ; câu đang nói dở có thể chưa được chốt.

## Cấu hình Azure khi có tài nguyên Speech

Nếu app báo thiếu biến dù đã cấu hình trong terminal khác, xem [AZURE-SETUP.md](AZURE-SETUP.md): nguyên nhân môi trường tiến trình, chẩn đoán không in khóa, script nhập ẩn và hướng dẫn Run Task/attach debugger của VS Code.

Tên biến: `SPEECH_KEY` và `SPEECH_REGION`. Vùng là tên vùng, ví dụ `southeastasia`, cùng vùng với tài nguyên cấp khóa; không dùng URL. Đặt chúng trên máy, không gửi khóa vào cuộc trò chuyện, không thêm khóa vào mã nguồn hoặc commit.

Ví dụ PowerShell với **giá trị mẫu**, chưa phải cấu hình hoạt động:

```powershell
$env:SPEECH_KEY = '<YOUR_AZURE_SPEECH_KEY>'
$env:SPEECH_REGION = 'southeastasia'
```

Khi nhập khóa thật, dùng lời nhắc che ký tự để không đưa khóa vào câu lệnh/lịch sử PowerShell. Thực hiện trên máy của bạn; không gửi kết quả chứa khóa:

```powershell
$env:SPEECH_KEY = [System.Net.NetworkCredential]::new('', (Read-Host 'Nhập khóa Azure Speech' -AsSecureString)).Password
```

Đặt `SPEECH_REGION` đúng vùng, sau đó chạy app từ **chính cửa sổ PowerShell đó** bằng lệnh chạy ở trên. Các biến `$env:` này chỉ áp dụng cho tiến trình PowerShell hiện tại và các app con được mở sau đó. Không in `$env:SPEECH_KEY` ra terminal. Chế độ mô phỏng và kiểm tra âm thanh không cần các biến này.

Có thể dùng giao diện **Environment Variables → User variables** của Windows để đặt hai biến rồi mở lại PowerShell/app. Nếu mở app qua VS Code hoặc Codex đã chạy từ trước, cần mở lại chương trình cha để tiến trình con nhận các biến mới. App chỉ đọc biến môi trường, không tự tải file `.env`.

Khi thiếu cấu hình, app báo tên biến thiếu trước khi mở thiết bị. Lỗi xác thực/kết nối/hủy phiên từ SDK được đổi thành thông báo ngắn, không hiển thị chi tiết SDK có thể chứa thông tin nhạy cảm. Không tự nối lại: sửa nguyên nhân rồi bấm Bắt đầu.

## Luồng âm thanh và tài nguyên

`WasapiRecorder` lấy định dạng thực tế từ đầu ra `Render / Multimedia` khi chưa bật đọc. Khi bật đọc, chuyển sang process loopback thu mọi đầu ra, loại LiveCaptionVN và tiến trình con. Mỗi phiên lấy lại đầu ra mặc định. Nếu chuyển loa/tai nghe trong khi thu, Dừng rồi Bắt đầu lại; phiên hiện tại không tự chuyển thiết bị.

Âm thanh đi qua `BufferedWaveProvider` và `MediaFoundationResampler`, chuyển định dạng thiết bị (PCM hoặc IEEE float, nhiều kênh) thành PCM signed little-endian 16-bit, mono, 16 kHz. `RealtimeWaveProvider` giới hạn mỗi lần đọc đầu vào ở 20 ms; tránh bộ chuyển đổi đọc trước một giây rồi chèn quá nhiều im lặng. Đệm khởi đầu 150 ms để hấp thụ các lô WASAPI. Mỗi gói đầu ra 640 byte / 20 ms; khi thiết bị không gửi gói, bổ sung im lặng số để duy trì đồng hồ luồng. Đệm tối đa hai giây; quá tải sẽ dừng phiên và báo lỗi.

Thứ tự Dừng: ngăn callback cũ cập nhật UI, hủy vòng chuyển đổi, dừng và giải phóng WASAPI, chờ vòng gửi kết thúc, đóng push stream, dừng recognizer, giải phóng recognizer/audio config/stream/format. Đóng cửa sổ cũng đi qua đường dừng này. Các thao tác SDK và thu âm chạy ngoài UI thread; chỉ cập nhật controls qua Dispatcher. Bắt đầu và Dừng được tuần tự hóa để tránh dùng chung tài nguyên giữa hai phiên.

Các đăng ký sự kiện được gỡ ở UI, bộ thu WASAPI và SDK khi giải phóng phiên. Dữ liệu đã xếp hàng về UI còn được kiểm tra mã phiên để bỏ qua callback đến muộn. Trạng thái gồm **Sẵn sàng**, **Đang kết nối**, **Đang nghe**, **Đã dừng**, **Lỗi**; mô phỏng có nhãn riêng. Khi biên độ dưới 0,3% trong ít nhất một giây, trạng thái nghe chuyển sang **chờ âm thanh**. Đây là chỉ báo có tín hiệu, không phải bộ phát hiện tiếng nói. Thanh mức lấy peak lớn nhất trong mỗi khoảng 100 ms để không bỏ sót tiếng ngắn giữa các lần cập nhật UI.

Không ghi âm thanh hoặc phụ đề ra đĩa. Không dùng micro. Azure nhận toàn bộ âm thanh được trộn trên đầu ra đã chọn, bao gồm âm thanh từ ứng dụng khác nếu đang phát. Thanh mức là biên độ peak theo thang tuyến tính, không phải phần trăm âm lượng Windows hay máy đo dB chuẩn.

## Build và kiểm tra tự động

Chạy từ `D:\Phien-dich-truc-tiep`:

```powershell
dotnet build LiveCaptionVN/LiveCaptionVN.csproj --configuration Release
```

Kiểm tra logic, chuyển đổi âm thanh tổng hợp và WPF trong chính chương trình:

```powershell
dotnet run --project LiveCaptionVN.Checks/LiveCaptionVN.Checks.csproj --configuration Release
```

Bộ kiểm tra mở một cửa sổ WPF tạm, phát sự kiện controls trong chương trình, rồi đóng cửa sổ. Không thu WASAPI, không phát âm thanh và không gọi Azure. Các biến Azure được thay đổi riêng trong tiến trình kiểm tra rồi phục hồi. Test dùng Media Foundation thật trên Windows với dữ liệu tổng hợp, kiểm tra độ dài dữ liệu, biên độ và tần số đầu ra; không chứng minh thiết bị âm thanh thật hoạt động.

Đây là chương trình kiểm tra bằng assertions, chạy bằng `dotnet run` như trên (không dùng `dotnet test`). Hiện có 64 kiểm tra logic/chuyển đổi/hàng đợi đọc và 37 kiểm tra WPF, trong đó lỗi kết nối/đóng phiên dùng session giả lập. Mã thu ở `LoopbackAudio.cs`, Azure ở `AzureTranslation.cs`, điều phối phiên/mô phỏng ở `Sessions.cs`, xử lý phụ đề ở `CaptionState.cs` và giao diện ở `MainWindow.xaml(.cs)`.

## Thử với video tiếng Anh

1. Đóng bản app cũ trước khi build để tránh lỗi DLL đang bị sử dụng. Trong terminal PowerShell của VS Code, chạy lệnh build rồi lệnh chạy ở trên.
2. Nếu chưa có Azure, chọn **Mô phỏng**, tắt đọc, rồi bấm Bắt đầu: quan sát dòng tạm thay thế tại chỗ và mỗi câu chốt thêm đúng một hàng. Bấm Dừng rồi Bắt đầu để thử phiên mới.
3. Chọn **Kiểm tra âm thanh hệ thống** rồi Bắt đầu. Mở video tiếng Anh trên YouTube hoặc trình phát; kiểm tra nghe rõ qua loa/tai nghe mặc định Windows. Thanh mức phải thay đổi theo tiếng. Chế độ này không tạo phụ đề từ video.
4. Tạm dừng video và các nguồn âm thanh khác. Sau khoảng một giây, thanh mức về gần 0%, trạng thái chờ âm thanh, không báo lỗi. Phát lại để kiểm tra có nhận tiếng lại.
5. Dừng → Bắt đầu và phát lại video, lặp ba lượt. Đóng app trong lúc đang thu, mở lại và thử lại để kiểm tra giải phóng thiết bị.
6. Sau khi cấu hình Azure hợp lệ, giữ **YouTube / video: lồng tiếng Việt** cùng đọc Hoài My, rồi Bắt đầu một lần. Kiểm tra tiếng Anh, tiếng Việt tạm, kết quả chốt và tiếng Việt được đọc trong lúc video chạy. Thử sai cấu hình và ngắt mạng theo bảng trong [TEST-RESULTS.md](reports/TEST-RESULTS.md); không tắt mạng trong lúc cần dùng dịch vụ khác.

Khi báo kết quả, gửi tên chế độ, tên thiết bị hiển thị, thanh mức có phản hồi không, Bắt đầu lại có hoạt động không và nội dung lỗi nếu có. Không gửi khóa. Nếu thanh mức đứng 0 khi vẫn nghe video, kiểm tra trình phát có dùng đúng đầu ra mặc định không; Dừng rồi Bắt đầu sau khi đổi đầu ra. Nếu build báo DLL bị khóa, đóng cửa sổ LiveCaptionVN đang chạy rồi build lại.

Gói được cố định: NAudio 3.3.0 (API `WasapiRecorderBuilder`, process loopback), Microsoft.CognitiveServices.Speech 1.53.0. `global.json` tại thư mục cha chọn SDK 10.0.404. Các gói được restore qua NuGet.

## Đo độ trễ bản dịch chốt

1. Chọn video tiếng Anh có câu rõ và khoảng nghỉ sau câu. Giữ nguyên video, thiết bị, đường mạng và âm lượng giữa các lượt.
2. Dùng chế độ Azure sau khi xác nhận khóa/vùng. Khi từ cuối của câu phát xong, ghi thời điểm `t_end`; khi dòng dịch chuyển sang **ĐÃ CHỐT**, ghi `t_final`.
3. `độ trễ = t_final - t_end`. Đo ít nhất 10 câu; ghi từng giá trị, trung vị và giá trị lớn nhất. Mốc giờ trong lịch sử chỉ cho biết thời điểm UI thêm kết quả chốt, không tự cho biết khi lời nói kết thúc.
4. Đo tay bằng đồng hồ bấm giờ chỉ cho kết quả xấp xỉ do phản xạ người đo. Nếu cần chính xác hơn, dùng công cụ đo bên ngoài để ghi đồng thời màn hình và âm thanh của video thử được phép ghi, rồi so khung hình/timeline. LiveCaptionVN không tự ghi âm. Cần tính cả độ phân giải thời gian của công cụ đo.

Độ trễ này bao gồm đệm thu/chuyển đổi, mạng, thời gian Azure quyết định câu đã kết thúc và cập nhật UI. Không lấy thời điểm bấm Bắt đầu hoặc sự xuất hiện phụ đề tạm làm mốc kết thúc lời nói. Chưa có số đo từ Azure thật ở phiên triển khai này.

## Tài liệu API tham khảo

- [Azure: định dạng audio stream](https://learn.microsoft.com/en-us/azure/ai-services/speech-service/how-to-use-audio-input-streams)
- [Azure: dịch giọng nói liên tục](https://learn.microsoft.com/en-us/azure/ai-services/speech-service/how-to-translate-speech)
- [NAudio: WASAPI recorder và process loopback](https://github.com/naudio/NAudio/blob/main/Docs/WasapiRecorder.md)

Xem [TEST-RESULTS.md](reports/TEST-RESULTS.md) để phân biệt build, kiểm tra tự động và các bước kiểm thử thật còn chờ xác nhận.

## Đọc bản dịch bằng giọng AI

Bật **Đọc bản dịch**, chọn **Hoài My** hoặc **Nam Minh**. Xem [hướng dẫn đọc, giới hạn hàng đợi và kiểm tra chống thu lại giọng AI](READBACK.md). Mô phỏng phụ đề vẫn chạy offline khi không bật đọc; giọng AI luôn cần cấu hình Azure và mạng.
