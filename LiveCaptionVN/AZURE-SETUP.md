# Sửa cấu hình Azure Speech và chạy đúng môi trường

Azure hiện được ẩn khỏi giao diện thường, giữ mã để dùng sau. Những lệnh mở app bên dưới cần thêm `-- --azure` để bật giao diện Azure. Script `Start-LiveCaptionVN.ps1` đã thêm cờ này sẵn. Tác vụ Azure cũ được giữ trong `.vscode/tasks.azure.example.json`, không còn là tác vụ Run Task mặc định.

## Nguyên nhân đã xác định

Trong môi trường dùng để khởi chạy app từ Codex, cả `SPEECH_KEY` lẫn `SPEECH_REGION` đều chưa tồn tại. Kiểm tra chỉ trạng thái hiện diện cũng cho thấy cả hai biến chưa được đặt ở phạm vi Windows User/Machine. Không có `.vscode/launch.json`, `tasks.json` hoặc `launchSettings.json` đặt cấu hình trước lần sửa này. Mã trước đó dùng đúng tên biến, nhưng lỗi gộp không chỉ rõ biến nào thiếu.

Không thể suy ra từ các kiểm tra đó rằng mọi PowerShell khác trên máy đều thiếu biến. Nếu bạn đã gõ `$env:SPEECH_KEY = ...` trong terminal khác, biến chỉ nằm trong tiến trình PowerShell đó và các app con được mở sau đó. App được mở từ Codex, Explorer hoặc một VS Code đã chạy trước không nhận thay đổi đó. Đặt biến trong integrated terminal cũng không cập nhật ngược môi trường của tiến trình VS Code, nên nút Run/Debug có thể vẫn mở app thiếu cấu hình.

Mã hiện dùng `AzureSpeechSettings.Load()` để kiểm tra giá trị trống, báo chính xác từng biến thiếu, chuẩn hóa khoảng trắng/mã vùng. Không tự đọc file bí mật hoặc trộn cấu hình User/Machine. Phiên dịch giữ một snapshot cấu hình và cung cấp chính snapshot đó cho TTS, tránh đọc lại hai bộ biến vào hai thời điểm khác nhau. Snapshot không in khóa qua `ToString` và ẩn khóa khỏi hiển thị debugger thông thường.

## Lấy khóa và vùng ở đâu

Mở [Azure portal](https://portal.azure.com/), chọn **tài nguyên Azure Speech đã có**. Trong **Resource Management → Keys and Endpoint**, lấy một khóa (Key 1 hoặc Key 2) và mã vùng của đúng tài nguyên đó. Vùng dùng mã như `southeastasia`, không dùng URL endpoint hay tên hiển thị có khoảng trắng. Khóa và vùng phải thuộc cùng tài nguyên.

Xem [hướng dẫn Speech của Microsoft](https://learn.microsoft.com/en-us/azure/ai-services/speech-service/get-started-speech-translation) và [quy định mã vùng](https://learn.microsoft.com/en-us/azure/ai-services/speech-service/regions). Tài nguyên cũng cần hỗ trợ TTS/giọng Việt để đọc Hoài My/Nam Minh. Nếu chưa có tài khoản/tài nguyên/khóa, bạn cần chuẩn bị chúng trước; app và script không tạo tài nguyên, không thay đổi thiết lập toàn máy.

## Cách chạy khuyến nghị: cùng một PowerShell

Đóng bản LiveCaptionVN cũ. Chạy lần lượt trong **cùng một terminal PowerShell** (có thể là integrated terminal của VS Code). Nhập khóa thật ở lời nhắc che ký tự, không đặt khóa thật trong câu lệnh hoặc gửi qua chat:

```powershell
$env:SPEECH_KEY = [System.Net.NetworkCredential]::new('', (Read-Host 'Nhập khóa Azure Speech' -AsSecureString)).Password
```

Nhập mã vùng đúng tài nguyên:

```powershell
$env:SPEECH_REGION = (Read-Host 'Nhập mã vùng Azure Speech, ví dụ southeastasia').Trim()
```

Chạy đúng project từ terminal vừa cấu hình (không cần đang ở thư mục project):

```powershell
dotnet run --project "D:\Phien-dich-truc-tiep\LiveCaptionVN\LiveCaptionVN.csproj" --configuration Release -- --azure
```

Hai biến chỉ được đặt trong tiến trình PowerShell và truyền cho app con; không dùng `setx`, không ghi Registry User/Machine. Không in `$env:SPEECH_KEY`, không dùng `Get-ChildItem Env:` để gửi chẩn đoán và không ghi khóa vào README, `launch.json`, file `.env` hay log.

Nếu muốn một lệnh hỏi khóa ẩn/vùng rồi tự chạy đúng project:

```powershell
& "D:\Phien-dich-truc-tiep\scripts\Start-LiveCaptionVN.ps1"
```

Script dùng biến sẵn có trong tiến trình nếu có, chỉ hỏi phần còn thiếu. Script không thể sửa khóa sai hoặc tự xác thực Azure; thông báo “variables present” chỉ có nghĩa cấu hình đã được nhập. Đừng chạy hai bản app cùng lúc khi thử lồng tiếng.

## Kiểm tra mà không in khóa

```powershell
& "D:\Phien-dich-truc-tiep\scripts\Start-LiveCaptionVN.ps1" -CheckConfiguration
```

Lệnh chỉ in `configured` hoặc `missing/blank` cho từng tên biến ở Process/User/Machine; không mở thiết bị, không gọi Azure. Chạy từ terminal bạn muốn dùng để mở app. Nếu Process thiếu nhưng User có, hãy mở lại chương trình cha để nhận biến hoặc nhập lại vào chính terminal này. Nếu chỉ một terminal khác có biến, chạy app từ terminal đó hoặc dùng lời nhắc ẩn trong script trên.

## Run/Debug trong VS Code

- Tác vụ Run Task mặc định hiện chạy trên máy, không hỏi khóa. Nếu muốn bật lại task Azure, tham khảo `.vscode/tasks.azure.example.json`; hoặc chạy script Azure từ terminal. Không có khóa trong task hoặc launch JSON.
- Hoặc chạy script/`dotnet run` từ terminal đã cấu hình. Sau đó mở Run and Debug, chọn **LiveCaptionVN: attach to app started from terminal**, bấm F5 và chọn tiến trình `LiveCaptionVN`. Debugger gắn vào app đã nhận cấu hình đúng, không khởi chạy một app mới từ môi trường trống.
- Nút Run tự động của C# Dev Kit có thể dùng môi trường của VS Code thay vì terminal con. Nếu dùng cách đó, cần mở VS Code từ môi trường đã cấu hình khi các tiến trình VS Code cũ đã thoát. Đường chạy terminal rồi attach ở trên tránh phụ thuộc việc VS Code tái sử dụng tiến trình cũ.

Xem [tài liệu cấu hình debugger C# của VS Code](https://code.visualstudio.com/docs/csharp/debugger-settings). Cấu hình attach đã được kiểm tra cú pháp JSON; việc chọn tiến trình/F5 thực tế cần người dùng xác nhận trong VS Code.

## Phân biệt thông báo

| Thông báo | Ý nghĩa và xử lý |
|---|---|
| Thiếu cấu hình: SPEECH_KEY | Khóa thiếu/trống trong tiến trình app; chưa gọi Azure. Nhập khóa ẩn và chạy lại từ cùng terminal. |
| Thiếu cấu hình: SPEECH_REGION | Vùng thiếu/trống; chưa gọi Azure. Nhập mã vùng và chạy lại. |
| Thiếu cả hai tên | Tiến trình app chưa nhận cả hai biến; kiểm tra cách khởi chạy. |
| Cấu hình SPEECH_REGION không hợp lệ | Dùng mã vùng, không dùng URL endpoint. |
| Azure Speech Translation/Azure TTS từ chối xác thực | SDK đã đọc cấu hình nhưng Azure từ chối khóa/vùng/quyền. Kiểm tra tài nguyên và vùng tương ứng; đừng khắc phục bằng cách chỉ mở lại app. |
| Mất kết nối Azure Speech Translation/Azure TTS | SDK báo lỗi kết nối; kiểm tra mạng/tường lửa/vùng. Thông báo thiếu cấu hình không được dùng cho ca này. |
| Lỗi đọc giọng AI | Lỗi TTS được hiển thị riêng; phụ đề tiếp tục khi phiên dịch vẫn hoạt động. |

Không chuyển `ErrorDetails` thô của SDK lên UI hoặc log. Có cấu hình về mặt cú pháp không bảo đảm tài nguyên/quyền/hạn mức hợp lệ; cần thử với Azure thật.

## Kiểm tra đã thực hiện và phần còn chờ

File sửa/bổ sung cho cấu hình: `AzureSpeechSettings.cs` (đọc/kiểm tra và thông báo lỗi an toàn), `AzureTranslation.cs`/`AzureReadbackAudio.cs` (dùng chung cấu hình), `Sessions.cs`/`MainWindow.xaml.cs` (truyền snapshot), `Readback.cs` (giữ nguyên lỗi TTS đã được làm an toàn), `scripts/Start-LiveCaptionVN.ps1`, `.vscode/tasks.json`, `.vscode/launch.json`, `ConfigurationChecks.cs`, `ReadbackChecks.cs`, `UiSmoke.cs` và điểm chạy test trong `Program.cs`. Các README và biên bản nghiệm thu đã được cập nhật.

- Build Release: 0 lỗi, 0 cảnh báo.
- 64 kiểm tra logic/chuyển đổi/hàng đợi/cấu hình và 37 kiểm tra WPF đạt. Bao gồm thiếu từng biến/cả hai, null/khoảng trắng, mã vùng viết hoa/URL, không lộ khóa qua chẩn đoán, dùng chung snapshot cho dịch/TTS, lỗi xác thực/kết nối được phân biệt, PowerShell con nhận biến từ cha, mô phỏng không cần Azure và tiếp tục khi TTS thiếu cấu hình.
- Chẩn đoán thật tại máy: hai biến thiếu ở Process/User/Machine; không gọi Azure khi kiểm tra.
- Các kiểm tra lỗi SDK dùng mã lỗi giả lập; chưa xác nhận xác thực hoặc kết nối với Azure thật. Không có khóa/vùng hợp lệ để thử dịch, TTS hoặc YouTube trong phiên sửa này.
- Sau khi cấu hình, mở YouTube tiếng Anh, dùng cùng loa/tai nghe với app, bấm Bắt đầu. Cần thấy Anh–Việt và nghe giọng Việt, vẫn dịch khi AI đọc; tạm dừng video để xác nhận AI không tự tạo phụ đề. Bấm Dừng phải dừng cả thu và đọc. Chi tiết ở [YOUTUBE-ACCEPTANCE.md](YOUTUBE-ACCEPTANCE.md).
