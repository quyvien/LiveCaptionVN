# Lồng tiếng trên máy: Whisper.net → NLLB-200 → VieNeu hoặc Piper (10 ngôn ngữ nguồn)

Chế độ này xử lý trên Windows, không đọc `SPEECH_KEY`, `SPEECH_REGION` hoặc khóa API khác. Cần Internet để cài thư viện/tải model **một lần**; sau đó suy luận dùng file tại máy, không gọi Azure hoặc Hugging Face. Model không được tự tải trong lúc bấm Bắt đầu.

## Chạy ngay trên máy hiện tại

Các runtime và model đã được tải trong workspace này, đã thử suy luận bằng mẫu tiếng Anh thật. Mở app:

```powershell
dotnet run --project "D:\Phien-dich-truc-tiep\LiveCaptionVN\LiveCaptionVN.csproj" --configuration Release
```

Mặc định chọn **Lồng tiếng trên máy (không khóa API)** và bật **Đọc bản dịch**. Chọn **VieNeu • Xuân Vĩnh**, **VieNeu • Quỳnh Anh** hoặc **Piper • vais1000 medium** cạnh nút đọc. Khi có sẵn model và runtime VieNeu, app ưu tiên Xuân Vĩnh. Nếu chưa có, app mặc định Piper và có thể cài hai giọng VieNeu bằng `scripts/Setup-YouTubeLocal.ps1`. Mở video tiếng Anh rồi bấm **Bắt đầu** một lần. **Tắt giọng đọc** chỉ dừng đọc. **Dừng** dừng cả nguồn thu, xử lý và phát.

**Tự bắt kịp** là tốc độ mặc định. Câu đang đọc giữ tốc độ đã chọn lúc bắt đầu. Câu tiếp theo tự dùng 1×, 1,15× hoặc 1,25× tùy số đoạn chờ, hoặc dùng tốc độ cố định trong danh sách. App rút ngắn WAV bằng cách ghép chồng các cửa sổ sóng tương đồng ở cùng tần số lấy mẫu để giữ cao độ. Trong lúc phát, app có thể tổng hợp trước một đoạn kế tiếp. Các đoạn vẫn phát lần lượt, và đoạn quá hạn có thể bị bỏ đọc trong khi phụ đề đã chốt còn trong lịch sử.

Tham khảo kỹ thuật giữ cao độ: [Verhelst và Roelands, WSOLA cho tiếng nói](https://www.isca-archive.org/eurospeech_1993/roelands93_eurospeech.html).

Azure và giọng Hoài My/Nam Minh hiện được **ẩn khỏi giao diện thường**, nhưng toàn bộ mã và tài liệu được giữ lại. Khi đã cấu hình và muốn dùng lại, thêm `-- --azure` vào lệnh chạy hoặc dùng script Azure riêng `Start-LiveCaptionVN.ps1`. Chạy bình thường và tác vụ Run Task mặc định của VS Code không hỏi khóa. Có thể chạy với `-- --mock` để mở chế độ mô phỏng đã tắt đọc.

## Cài lại trên máy hoặc workspace khác

Chạy từ thư mục workspace:

```powershell
& .\scripts\Setup-LocalMode.ps1 -DownloadSample
```

Script tải uv 0.13.8, kiểm tra SHA-256, tạo Python 3.11.18 và môi trường riêng dưới `.local-runtime`. Cài PyTorch CPU 2.6.0, Transformers 4.46.3, Piper 1.8.0 cùng các phiên bản trong `local/requirements.txt`. Python được cài với `--no-registry --no-bin`: không đăng ký vào Registry hoặc thêm PATH hệ thống. Không cần Python đang cài sẵn, quyền quản trị hay CUDA.

Model khoảng 2,7 GB; runtime, thư viện và cache cần thêm vài GB. Không commit `.local-runtime`, `models` hoặc `artifacts` lên GitHub. Script có thể chạy lại để tải phần còn thiếu. `-RuntimeOnly` chỉ cài thư viện; không tải model. `-DownloadSample` thêm mẫu công khai JFK từ kho whisper.cpp vào `artifacts/samples/jfk.wav`, không phải ghi âm thiết bị của người dùng.

Tải bằng Python sau khi đã có runtime (thêm `--multilingual` để tải Whisper small cho tiếng khác tiếng Anh):

```powershell
& .\.local-runtime\venv\Scripts\python.exe .\local\download_models.py --sample --multilingual
```

## Thư mục và nguồn model

```text
D:\Phien-dich-truc-tiep\
  .local-runtime\venv\Scripts\python.exe
  local\worker.py
  models\
    whisper\ggml-base.en.bin
    whisper\ggml-small.bin          (chỉ khi nghe tiếng khác tiếng Anh)
    nllb-200-distilled-600M\
      config.json
      generation_config.json
      pytorch_model.bin
      sentencepiece.bpe.model
      tokenizer.json
      tokenizer_config.json
      special_tokens_map.json
      README.md
    piper\
      vi_VN-vais1000-medium.onnx
      vi_VN-vais1000-medium.onnx.json
      MODEL_CARD
```

- Whisper base English: [ggml-base.en.bin từ whisper.cpp](https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-base.en.bin), dùng [Whisper.net](https://github.com/sandrohanea/whisper.net). Runtime .NET CPU đã khai báo qua NuGet; tải model không thay thế NuGet runtime.
- Whisper small đa ngôn ngữ: [ggml-small.bin từ whisper.cpp](https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small.bin), khoảng 470 MB, SHA-256 `1be3a9b2…fea987b`. Dùng khi **Ngôn ngữ nói** khác tiếng Anh hoặc **Tự nhận diện**; tiếng Anh vẫn dùng `base.en` cho nhanh. App cài nó qua thẻ **“Cần cài gói nghe nhiều ngôn ngữ”** (gói `Multilingual`); nếu đã có gói Nghe trực tiếp thì chỉ tải file này.
- NLLB: [facebook/nllb-200-distilled-600M](https://huggingface.co/facebook/nllb-200-distilled-600M/tree/main). Cần đủ weights và các file tokenizer/config ở trên, không chỉ `config.json`. Đích `vie_Latn`. Nguồn theo ngôn ngữ đã chọn: `eng_Latn`, `jpn_Jpan`, `kor_Hang`, `zho_Hans`, `fra_Latn`, `deu_Latn`, `spa_Latn`, `rus_Cyrl`, `tha_Thai`, `por_Latn`; worker từ chối mã khác. Bước làm sạch phụ đề (`subtitle_translation.py`) chỉ áp dụng cho tiếng Anh.
- Piper: [model và config vi_VN-vais1000-medium](https://huggingface.co/rhasspy/piper-voices/tree/main/vi/vi_VN/vais1000/medium). Giữ nguyên tên `.onnx` và `.onnx.json`; giọng đơn, PCM16 mono 22.050 Hz. Giữ cả `MODEL_CARD` khi sao chép model.

Mặc định app tìm workspace qua project ở thư mục cha. Nếu chép bản build sang vị trí khác, có thể đặt `LIVECAPTIONVN_HOME` trong PowerShell thành đường dẫn workspace chứa `models`, `local` và `.local-runtime`, rồi chạy app từ cùng terminal. Đây là đường dẫn, không phải khóa API.

Nếu thiếu file, app liệt kê **đường dẫn cụ thể** còn thiếu và chỉ tới `Setup-LocalMode.ps1`; lỗi này không yêu cầu khóa Azure. Không đổi tên file downloaded thành các tên khác. Nếu file bị hỏng, thay đúng file từ nguồn tương ứng rồi thử lại.

## Luồng xử lý và giới hạn bản thử nghiệm

- `LoopbackAudio` vẫn cung cấp PCM16 mono 16 kHz. Khi đọc được bật, WASAPI process loopback loại tiến trình LiveCaptionVN và tiến trình con, gồm Python worker. Video và Piper được phép phát cùng một loa/tai nghe.
- Mở process loopback thất bại: giữ phụ đề bằng nguồn thường, báo lý do và không cho Piper phát để tránh tự thu lại. Nguồn process loopback của Windows thu các đầu ra hệ thống, không giới hạn vào một tab YouTube.
- `LocalSegmenter` dùng năng lượng âm thanh, giữ 200 ms đầu đệm và chốt đoạn sau 360 ms im lặng hoặc khi đoạn đạt 4 giây. Whisper nhận 120 ms đuôi âm thanh ở đoạn chốt theo im lặng. Âm thanh thu chỉ ở RAM. Kênh nhận dạng tối đa hai đoạn chờ và bỏ đoạn cũ khi quá tải. Biên 4 giây có thể cắt ngang từ hoặc câu nói liên tục.
- Whisper.net có thể nhận dạng đoạn kế tiếp khi NLLB đang dịch. App hiện câu gốc tạm trong khi dịch đoạn tương ứng, giữ đúng thứ tự. Kết quả Việt hoàn tất được thêm vào lịch sử và hàng đợi đọc đúng một lần.
- NLLB CPU dùng dynamic INT8 cho các lớp Linear để giảm thời gian và bộ nhớ; vẫn dùng checkpoint distilled 600M. Chất lượng có thể thay đổi so với FP32. Không tuyên bố độ chính xác dựa trên một mẫu. Đầu vào tối đa 256 token cho mỗi đoạn. Giải mã greedy (`num_beams=1`), số token sinh tối đa bằng 3× độ dài đầu vào + 12 (trong khoảng 24–256). Đo ngày 23/11/2026 trên 3 câu mẫu sau khi model đã nạp: trung vị khoảng 0,87 giây/câu so với 1,17 giây khi dùng 3 beam, bản dịch gần như giống nhau.
- NLLB và giọng đọc dùng các tiến trình Python riêng. Khi đang tạo giọng, NLLB vẫn có thể dịch đoạn tiếp theo. Piper chỉ nạp khi được chọn để đọc. Các worker nhận lệnh JSON qua stdin/stdout, chạy offline và không mở cổng mạng. Whisper chạy trong tiến trình C#.
- Giọng chờ tối đa 3 đoạn, bỏ đoạn cũ hoặc quá 8 giây; tất cả câu **đã chốt** vẫn giữ trong lịch sử RAM. Đoạn bị bỏ trước nhận dạng vì quá tải không thể có trong lịch sử.
- Tắt đọc hủy playback và hàng đợi. Nếu giọng đang được tổng hợp, worker đọc bỏ phản hồi đó để giữ giao thức đồng bộ. Phụ đề tiếp tục. Dừng/đóng app hủy Whisper, dừng thu, kết thúc các worker Python và hủy bộ phát trong app.

Đây là xử lý theo đoạn, không phải dịch đồng thời từng từ. Độ trễ còn gồm thời gian gom đoạn, suy luận, cạnh tranh CPU và hàng đợi. Nhạc nền có thể kích hoạt bộ phát hiện năng lượng và gây chép sai/hallucination; nên thử video lời rõ, ít nhạc. Có thể dùng CPU khi chưa cài CUDA dù máy có GPU. Không tự tải CUDA hay thay driver trong bản này.

## Giấy phép và phạm vi dùng

NLLB-200 distilled 600M được Meta phát hành theo **CC-BY-NC-4.0**, hướng tới nghiên cứu, không phải model triển khai sản phẩm thương mại. Bản tích hợp này dành cho **thử nghiệm cá nhân phi thương mại** theo yêu cầu. Đọc [model card](https://huggingface.co/facebook/nllb-200-distilled-600M) trước khi mở rộng phân phối/sử dụng.

Piper engine hiện tại là GPL-3.0-or-later; Whisper.net là MIT. Voice vais1000 có dataset ghi CC-BY-4.0 trong `MODEL_CARD`, đồng thời ghi nguồn fine-tune. Giữ thông tin model và nguồn; không tự coi mọi thành phần có cùng giấy phép. Model/runtime không được đưa vào repository nguồn.

## Build và kiểm tra

```powershell
dotnet build .\LiveCaptionVN\LiveCaptionVN.csproj --configuration Release
```

```powershell
dotnet run --project .\LiveCaptionVN.Checks\LiveCaptionVN.Checks.csproj --configuration Release
```

Thử **ba model thật** bằng file tiếng Anh mẫu, đồng thời thử phát 700 ms rồi hủy:

```powershell
dotnet run --project .\LiveCaptionVN.Checks\LiveCaptionVN.Checks.csproj --configuration Release -- --local-smoke .\artifacts\samples\jfk.wav --play
```

Phép thử này xóa hai biến Azure riêng trong tiến trình test. Kết quả ở `artifacts/local-smoke/result.json` và giọng Việt mẫu ở `artifacts/local-smoke/translated.wav`. Chỉ sample công khai được xuất WAV; app không ghi âm thanh loopback ra đĩa. Kết quả này chưa xác nhận luồng thu YouTube hoặc nghe giọng bằng tai người dùng.

## Kết quả thật trên máy phát triển — 14/11/2026

Windows 11 x64, 16 GB RAM, CPU inference; RTX 3060 không được dùng. Mẫu JFK đã chép được nội dung tiếng Anh và dịch thành tiếng Việt, Piper sinh WAV không im lặng 7,45 giây. Không đặt khóa Azure.

| Hạng mục | Lần đo CPU INT8 cuối |
|---|---:|
| Nạp Whisper + NLLB + Piper | 15,34 giây |
| Chép mẫu bằng Whisper.net | 1,22 giây |
| Dịch NLLB | 2,70 giây |
| Tổng hợp Piper | 0,43 giây |
| Thời gian hủy phát sau 700 ms phát thử | 32,29 ms |
| Kết thúc worker giữa lúc dịch | 36,42 ms |

Lần đo FP32 trước tối ưu mất 6,53 giây dịch; cùng mẫu với INT8 mất khoảng 2,5–2,7 giây. Đây là vài phép đo trên mẫu, không phải benchmark thống kê hay cam kết độ trễ YouTube. Đã thử hủy một yêu cầu tổng hợp rồi tiếp tục dịch thành công bằng cùng worker. Đã thử hủy worker khi đang dịch, tiến trình kết thúc. Playback đã gọi thiết bị Windows thành công và hủy được; chất giọng/nghe được ở thiết bị người dùng vẫn cần xác nhận.

## Thử YouTube trên Windows

1. Đóng bản app cũ. Chạy lệnh mở app ở đầu tài liệu. Giữ **Lồng tiếng trên máy**, bật đọc; **không nhập khóa Azure**.
2. Cho trình duyệt và LiveCaptionVN phát trên cùng loa/tai nghe. Mở YouTube tiếng Anh ít nhạc nền rồi bấm Bắt đầu một lần. Chờ nạp model xong, kiểm tra nguồn ghi process loopback loại app và tiến trình con.
3. Kiểm tra thanh mức theo video, tiếng Anh xuất hiện, tiếp theo bản Việt và tiếng Piper. Giữ video chạy khi AI đọc để xác nhận vẫn dịch câu tiếp theo.
4. Tạm dừng video lúc AI còn đọc. Sau khi đệm video hết, không được có phụ đề mới từ tiếng AI. Phát lại để kiểm tra dịch tiếp. Chưa xác nhận ca này bằng YouTube thật trong phiên triển khai.
5. Bấm Tắt giọng đọc: tiếng dừng nhưng phụ đề tiếp tục. Bấm Dừng khi AI đọc: cả thu và giọng dừng; Bắt đầu lại không đọc đoạn cũ. Thử đóng app khi đang đọc.
6. Đo 10 câu: ghi lúc từ cuối câu tiếng Anh phát xong (`t_end`), lúc bản dịch chốt (`t_final`), lúc giọng Việt bắt đầu (`t_voice`). Tính `t_final - t_end` và `t_voice - t_end`, ghi từng lượt, trung vị và lớn nhất. Đo tay chỉ xấp xỉ; không dùng thời điểm Bắt đầu hay độ dài file mẫu thay mốc kết thúc lời nói.

Khi báo kết quả, gửi thiết bị, video, có nghe giọng Việt không, có tiếp tục dịch khi AI đọc không, AI có tạo thêm phụ đề không, Dừng có ngắt tiếng không và nội dung lỗi. Nếu chậm, đóng ứng dụng nặng và dùng câu ngắn; không đánh đồng test WAV đạt với nghiệm thu YouTube đạt.
