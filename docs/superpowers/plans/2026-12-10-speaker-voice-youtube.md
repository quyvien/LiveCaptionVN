# Speaker voice for YouTube dubbing — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A new voice choice, "Giọng người nói", dubs YouTube in a voice cloned from the video's own speaker.

**Architecture:**
- The browser extension already captures the paired tab's audio in `offscreen.js` to measure pitch. When the app asks for a sample, `offscreen.js` also collects about 8 s of voiced audio and posts it once to the app at `POST /voice-sample`.
- The app enrolls the sample in the VieNeu worker (`encode_reference`) and keeps the result in memory under the name `speaker:<id>`.
- Cues that are not yet synthesized are read in that voice. Until the voice is ready, the app reads with the "Tự động" voice.

**Tech Stack:**
- WPF on .NET 10 (`LiveCaptionVN`), with checks in `LiveCaptionVN.Checks`.
- Python JSON-lines worker (`local/youtube_worker.py`) running VieNeu v3 Turbo on ONNX.
- Chrome MV3 extension (`browser-extension`), with checks in `checks.mjs`.

**Spec:** `docs/superpowers/specs/2026-12-10-speaker-voice-youtube-design.md`

## Global Constraints

- Voice label: `Giọng người nói`. Constant `VideoWindow.SpeakerVoice`.
- Enrolled voice names: `speaker:` followed by 12 lowercase hex characters.
- Sample format: mono int16 at 16000 Hz, base64 in JSON.
  - The extension aims for 8.0 s of voiced audio.
  - The app accepts 3.0–12.0 s and request bodies up to 1 MB.
- Audio is never written to disk outside a temp file that is deleted before `enroll` returns. It never goes anywhere but `http://127.0.0.1:18765`.
- The extension collects only while the app's `/state` reply says `{"voiceSample":true}`. With any other voice it behaves exactly as 0.9.0.
- Enrolment uses `denoise=False` by default.
- Cloning model files come from `pnnbao-ump/VieNeu-TTS-v3-Turbo` at revision `61b85e3d937fbbacb387714180e8182823512523`:

  | File | SHA-256 |
  |---|---|
  | `speaker_encoder.onnx` | `a6ac6a63997761ae2997373e2ee1c47040854b4b759ea41ec48e4e42df0f4d73` |
  | `denoiser.onnx` | `b7621953291cfe05e695a9c0ff4255aa2f93239fc17c26627e18b7b6b8f72f0b` |

  Both files go into `models/vieneu-v3-turbo/` next to `onnx_update/`, so VieNeu's `_resolve_root_file` finds them offline.
- Extension version: `0.10.0`. No new permissions.
- User-facing text is in Vietnamese, in the app's existing voice. Comments are in English.
- Commit only when the user asks. Each task's "Commit" step is a checkpoint to offer; it is not done automatically.

## Review Focus

1. **The video changes while a sample is being collected or enrolled.**
   - A sample for video A must never become the voice for video B.
   - The extension drops the partial sample on a video change.
   - The app checks `videoId` on arrival and again after enrolment. → Task 4 and Task 5 tests.
2. **A late sample arrives after the session ended or a new one started.** It is rejected with 410 and changes nothing. → Task 4 test.
3. **The VieNeu worker restarts (crash, Stop then Start).**
   - Names enrolled in the old process are gone. Synthesizing with one must not fail every cue.
   - The backend forgets its enrolled names when the worker restarts.
   - The window falls back to "Tự động" and asks for a new sample. → Task 3 and Task 5 tests.
4. **The user switches to another voice while a sample is in flight.**
   - The voice is enrolled and kept for the session, but not used.
   - Choosing "Giọng người nói" again uses it at once, with no new sample. → Task 5 test.
5. **Enrolment fails** (music-only sample, worker error, missing model files).
   - Reading continues in "Tự động", and the status says why.
   - The app does not ask again for the same video. → Task 5 test.

---

### Task 1: Cloning model files in the YouTube pack

**Files:**
- Modify: `local/download_youtube_models.py`
  - Download the two files into `models/vieneu-v3-turbo` and verify their SHA-256.
  - Add the argument `--speaker-voice-only`.
- Modify: `LiveCaptionVN/Local/LocalModels.cs`: add `HasSpeakerVoice`.
- Modify: `LiveCaptionVN/Core/SetupService.cs:157-162`: add a YouTube-pack step with marker `speaker-voice-models`.
- Test: `LiveCaptionVN.Checks/Checks/SetupChecks.cs`

**Interfaces:**
- Produces:
  - `LocalModels.HasSpeakerVoice : bool`. True when both `models/vieneu-v3-turbo/speaker_encoder.onnx` and `denoiser.onnx` exist.
  - Setup step `speaker-voice-models`, titled "Tải model giọng người nói", weight 5.
    - It runs `download_youtube_models.py --speaker-voice-only`.
    - Its done-check is `() => models.HasSpeakerVoice`.
    - Installs that already have the `youtube-models` marker run only this step when the user presses "Tải và cài đặt"/"Thử lại" on the YouTube & web page.

- [ ] **Step 1: Write the failing checks** in `SetupChecks.cs`:
  - `BuildSteps(SetupPack.YouTube)` contains `speaker-voice-models` right after `youtube-models`.
  - `BuildSteps(SetupPack.Live)` does not contain it.
  - `HasSpeakerVoice` is false in an empty temp root, and true after creating the two files there.
- [ ] **Step 2:** Run `dotnet run --project LiveCaptionVN.Checks -c Release`. Expected: the new checks FAIL.
- [ ] **Step 3: Implement the Python side.**
  - In `download_youtube_models.py`, use `hf_hub_download(..., revision=VIENEU_REVISION, local_dir=models / "vieneu-v3-turbo", token=False)` for each file, then the existing `verify(path, sha)`.
  - `--speaker-voice-only` skips the OPUS, VieNeu and MOSS snapshots.
- [ ] **Step 4: Implement `HasSpeakerVoice` and the new step**, following the Multilingual-step pattern.
  - If the marker exists but a file is missing, delete the marker so the step runs again.
- [ ] **Step 5:** Run the checks. Expected: all pass.
- [ ] **Step 6:** On this machine, run `.local-runtime/youtube/Scripts/python.exe local/download_youtube_models.py --speaker-voice-only` (or the venv that has `huggingface_hub`). Expected: the two files exist and pass verification.
- [ ] **Step 7: Commit** (offer). Message: `feat: download VieNeu speaker-voice models with the YouTube pack`.

### Task 2: `enroll` in the VieNeu worker

**Files:**
- Create: `local/speaker_voice.py`, the enrolment store. It is kept separate so it can be tested without VieNeu.
- Modify: `local/youtube_worker.py:64-89`, the `load_voice` and `synthesize` handlers.
- Modify: `local/youtube_worker.py:103`, which accepts op `enroll` on the synthesize worker.
- Test: `scripts/test_speaker_voice.py` (unittest, same style as `scripts/test_subtitle_translation.py`)

**Interfaces:**
- Produces:
  - `class SpeakerVoices(encode)`. `encode(wav_path: str) -> (speaker_emb, codes)` is `lambda p: tts.encode_reference(p, denoise=False)`.
  - `SpeakerVoices.enroll(pcm_base64: str, sample_rate: int) -> str`. Returns `speaker:<12 hex>`.
    - Raises `ValueError` unless `sample_rate == 16000` and the duration is 3.0–12.0 s.
    - Writes a temp WAV, calls `encode`, and deletes the temp file in `finally`.
  - `SpeakerVoices.get(name: str) -> dict | None`. Returns `{"speaker_emb", "codes"}`.
  - Keeps at most 8 voices and drops the oldest.
- Worker protocol:
  - `{"op":"enroll","pcm":"…","sr":16000}` returns `{"voice":"speaker:…"}`.
  - `synthesize` with `voice` `speaker:…` uses the stored voice. An unknown `speaker:` name raises, which the worker reports as `{"error":…}`.

- [ ] **Step 1: Write the failing tests** in `scripts/test_speaker_voice.py`:
  - `test_enroll_returns_name_and_get_returns_voice`: 5 s of 16 kHz sine in base64, enrolled with a fake `encode`. The name matches `^speaker:[0-9a-f]{12}$`, and `get(name)` returns the fake result.
  - `test_temp_file_is_deleted`: the fake `encode` records the path. After enrolment, `os.path.exists(path)` is False, including when `encode` raises.
  - `test_rejects_short_long_and_wrong_rate`: 2.0 s, 13.0 s and `sr=44100` each raise `ValueError`.
  - `test_keeps_eight_voices`: after 9 enrolments, the first name returns `None`.
- [ ] **Step 2:** Run `PYTHONIOENCODING=utf-8 .local-runtime/venv/Scripts/python.exe -X utf8 scripts/test_speaker_voice.py`. Expected: FAIL (`ModuleNotFoundError: speaker_voice`).
- [ ] **Step 3: Implement `local/speaker_voice.py`.** Use `soundfile` to write the int16 PCM to a `tempfile.NamedTemporaryFile(suffix=".wav", delete=False)`.
- [ ] **Step 4: Wire it into `youtube_worker.py`.**
  - `load_voice` returns a handler that dispatches on `request["op"]`.
  - The voice lookup is `voices.get(name) or speakers.get(name)`.
- [ ] **Step 5:** Run both Python test files. Expected: OK.
- [ ] **Step 6: Commit** (offer). Message: `feat: enroll a speaker voice in the VieNeu worker`.

### Task 3: Enrolment through the app backend, with a real-model smoke

**Files:**
- Modify: `LiveCaptionVN/Readback/VieNeuReadbackAudio.cs`: add `EnrollAsync` and track the worker generation.
- Modify: `LiveCaptionVN/Local/LocalWorker.cs`: add `EnrollAsync(byte[] pcm16, int sampleRate, CancellationToken)`, built on the private `SendAsync`.
- Modify: `LiveCaptionVN/Local/YouTubeLocalBackend.cs`: add `EnrollSpeakerAsync` and a per-video cache.
- Create: `LiveCaptionVN.Checks/Smoke/SpeakerVoiceSmoke.cs`, registered in `Program.cs` as `--speaker-voice-smoke <wav>`.
- Test: the real-model smoke above. This needs a live VieNeu worker, so it has no fake-worker check.

**Interfaces:**
- Consumes: the worker protocol from Task 2.
- Produces:
  - `Task<string> VieNeuReadbackAudio.EnrollAsync(byte[] pcm16, int sampleRate, CancellationToken token)`. Returns the voice name.
  - `bool VieNeuReadbackAudio.Knows(string voice)`.
    - Preset names are always true.
    - A `speaker:` name is true only if it was enrolled in the current worker process. A restart clears the set.
  - `Task<string> YouTubeLocalBackend.EnrollSpeakerAsync(string videoId, byte[] pcm16, int sampleRate, CancellationToken token)`.
    - Cached by `videoId` for the backend's lifetime. The cache entry is dropped when `Knows` turns false.
  - `bool YouTubeLocalBackend.HasSpeakerVoice` (from `LocalModels`).
  - `string? YouTubeLocalBackend.SpeakerVoiceFor(string videoId)`. Returns the cached name only if it is still known.
  - If `SynthesizeAsync` is called with a voice that `Knows` rejects, it uses `VieNeuReadbackAudio.DefaultVoice`, so cues never fail because of a lost voice.

- [ ] **Step 1: Write `SpeakerVoiceSmoke.RunAsync(string wavPath)`.**
  - Read the WAV, downmix to mono and resample to 16 kHz in C#. NAudio's `WdlResamplingSampleProvider` is already referenced.
  - Take the first 8 s, enroll, synthesize "Cảm ơn các bạn đã theo dõi, hẹn gặp lại trong video tiếp theo.", and print the timings.
  - Assert the WAV is longer than 1 s.
  - Then call `Abort()`, start again, and assert that `SpeakerVoiceFor(videoId)` is null (Review Focus 3).
- [ ] **Step 2:** Run `dotnet run --project LiveCaptionVN.Checks -c Release -- --speaker-voice-smoke artifacts/samples/jfk.wav`. Expected: FAIL at compile time, because `EnrollSpeakerAsync` is missing.
- [ ] **Step 3: Implement the three files.** The JSON request is `{op:"enroll", pcm:<base64>, sr}`, and the reply field is `voice`.
- [ ] **Step 4:** Run the smoke. Expected: "PASS enrolled speaker voice", a synthesis time under 6 s, and "PASS voice forgotten after restart".
- [ ] **Step 5:** Run all checks (`dotnet run --project LiveCaptionVN.Checks -c Release`). Expected: all pass.
- [ ] **Step 6: Commit** (offer). Message: `feat: enroll and cache a speaker voice per YouTube video`.

### Task 4: `/voice-sample` on the bridge, and the request flag in `/state`

**Files:**
- Modify: `LiveCaptionVN/Video/BrowserBridge.cs`
- Test: `LiveCaptionVN.Checks/Checks/VideoChecks.cs`, which uses a real `BrowserBridge` on loopback, as `BrowserUiSmoke` does.

**Interfaces:**
- Produces:
  - `public sealed record BrowserVoiceSample(Guid SessionId, string VideoId, int SampleRate, string Pcm)`.
  - `public static bool BrowserBridge.IsValid(BrowserVoiceSample s)`. True when all of these hold:
    - The session is not `Guid.Empty`.
    - The video id matches the same regex as snapshots.
    - `SampleRate == 16000`.
    - The decoded PCM has an even length and lasts 3.0–12.0 s.
  - `public event Action<BrowserVoiceSample, byte[]>? VoiceSample`. Its arguments are the sample and its decoded PCM.
  - `public Guid CurrentSession { get; set; }`. The window sets it to the open browser session, or `Guid.Empty` when none.
  - `public volatile bool WantVoiceSample`. While true, a 200 reply to `POST /state` has the body `{"voiceSample":true}`; otherwise `{}`. The `Content-Length` header must match the body.
  - `POST /voice-sample HTTP/1.1` uses the same token check, with `Content-Length` from 1 to 1_000_000.
    - It returns 410 when the session matches `endedSession`, and also when it differs from `CurrentSession`.
    - It returns 200 after raising `VoiceSample`.

- [ ] **Step 1: Write the failing checks.**
  - `IsValid` rejects a 2 s sample, a 13 s sample, sample rate 44100, odd byte length, an empty session, and video id `"x"`.
  - A loopback POST with a wrong token returns 403.
  - A body over 1 MB returns 403.
  - A sample for a stale session returns 410 and does not raise `VoiceSample`.
  - A valid sample returns 200 and raises the event once with the decoded bytes.
  - With `WantVoiceSample = true`, `/state` replies with `{"voiceSample":true}`.
- [ ] **Step 2:** Run the checks. Expected: the new checks FAIL.
- [ ] **Step 3: Implement it** in the existing request loop. The response line is built from the body so `Content-Length` stays right.
- [ ] **Step 4:** Run the checks. Expected: all pass, including the old bridge and token checks.
- [ ] **Step 5: Commit** (offer). Message: `feat: accept a speaker voice sample from the extension`.

### Task 5: "Giọng người nói" in the video window

**Files:**
- Modify: `LiveCaptionVN/Video/VideoWindow.cs`
  - Constants near lines 48–50.
  - The ComboBox items at line 67.
  - `UpdateEffectiveVoice` at line 418.
  - Snapshot handling near line 886, where it subscribes to `VoiceSample` and sets `bridge.CurrentSession`.
  - The status line.
- Test: `LiveCaptionVN.Checks/Checks/VideoChecks.cs` (WPF checks section)

**Interfaces:**
- Consumes:
  - Task 3: `EnrollSpeakerAsync`, `SpeakerVoiceFor` and `HasSpeakerVoice`.
  - Task 4: `VoiceSample`, `WantVoiceSample` and `CurrentSession`.
- Produces (for checks):
  - `internal const string SpeakerVoice = "Giọng người nói"`.
  - `internal string SpeakerVoiceState`, with values `"off"`, `"collecting"`, `"enrolling"`, `"ready"` and `"failed"`.
  - `internal Func<string, byte[], int, CancellationToken, Task<string>>? EnrollSpeaker`. It defaults to `youtubeLocal.EnrollSpeakerAsync`, and checks replace it.
  - `internal Task AcceptVoiceSampleAsync(BrowserVoiceSample sample, byte[] pcm)`.

**Behaviour:**
- `effectiveVoice` is chosen as follows:
  - **Selected `SpeakerVoice` and state `ready`** for the current `browserId`: the enrolled name.
  - **Selected `SpeakerVoice` in any other state:** `speakerGender.Voice`, as with "Tự động".
- `bridge.WantVoiceSample` is true only when all of these hold:
  - `SpeakerVoice` is selected.
  - The state is `collecting`.
  - `HasSpeakerVoice` is true.
  - A browser session is open.
- Missing model files, when `SpeakerVoice` is selected:
  - The status reads: "Giọng người nói cần thêm khoảng 71 MB mô hình. Mở trang YouTube & web và bấm “Tải và cài đặt”."
  - Reading stays in "Tự động".
- A new `browserId` (video change):
  - Use the cached `SpeakerVoiceFor(id)` if present (state `ready`).
  - Otherwise the state becomes `collecting`, unless enrolment already failed for this id.
- A sample whose `VideoId` is not the current `browserId` is ignored. The id is compared again after enrolment returns.
- Statuses:
  - Collecting: "Giọng người nói • đang lấy mẫu…".
  - Ready: "Giọng người nói • đã sẵn sàng".
  - Failed: "Giọng người nói • không lấy được giọng ({reason}), đọc bằng {effectiveVoice}".

- [ ] **Step 1: Write the failing WPF checks**, with a fake `EnrollSpeaker`:
  - Selecting `SpeakerVoice` before any sample reads cues with the gender voice and sets `WantVoiceSample`.
  - `AcceptVoiceSampleAsync` for the current video makes `VoiceFor(cue)` return `speaker:abc123abc123` and clears `WantVoiceSample`.
  - A sample for another video id changes nothing (Review Focus 1).
  - An enrolment that finishes after the video changed is cached for the old video only. It does not apply to the new one (Review Focus 1).
  - Switching to Xuân Vĩnh while enrolment runs leaves `VoiceFor` returning Xuân Vĩnh. Switching back returns the enrolled name with no second call to `EnrollSpeaker` (Review Focus 4).
  - A throwing `EnrollSpeaker` sets state `failed`, puts the reason in the status, keeps the gender voice, and does not set `WantVoiceSample` again for that video (Review Focus 5).
  - When `SpeakerVoiceFor` returns null after a worker restart, the state goes back to `collecting` (Review Focus 3).
- [ ] **Step 2:** Run the checks. Expected: the new checks FAIL.
- [ ] **Step 3: Implement it.** Add the voice to the ComboBox items, and extend the tooltip with one sentence about "Giọng người nói".
- [ ] **Step 4:** Run all checks and `--browser-ui-local`. Expected: all pass. The loopback smoke still reads with the preset voices.
- [ ] **Step 5: Commit** (offer). Message: `feat: dub YouTube in the speaker's own voice`.

### Task 6: Sample collection in the extension (0.10.0)

**Files:**
- Create: `browser-extension/voice-sample.js`. It defines `LiveCaptionVoiceSample`, a pure collector with no DOM or chrome APIs, and is loaded by `offscreen.html` after `pitch.js`.
- Modify: `browser-extension/offscreen.js`
  - Feed the collector from the same 50 ms tick, using the analyser buffer and the `hz` voiced flag.
  - Handle the messages `{target:'offscreen', type:'voice-sample', want:boolean, videoId}`.
  - Send `{type:'voice-sample-ready', videoId, sampleRate:16000, pcm}` to background.
- Modify: `browser-extension/background.js`
  - Read the `/state` reply JSON. When `voiceSample` changes, or the video id changes, forward `want` and `videoId` to offscreen.
  - Post `voice-sample-ready` to `POST /voice-sample` with the token, with a 5000 ms timeout.
- Modify: `browser-extension/manifest.json`: set the version to `0.10.0`.
- Modify: the header comment of `browser-extension/offscreen.js`, `browser-extension/PRIVACY.md` (Vietnamese line 23 and English line 53) and `browser-extension/STORE.md` (lines 27, 48 and 62).
- Test: `browser-extension/checks.mjs`

**Interfaces:**
- Produces:
  - `LiveCaptionVoiceSample.create({ targetSeconds = 8, rate = 16000 })` returns a collector with these methods:
    - `push(samples: Float32Array, sampleRate: number, voiced: boolean)`. It resamples to 16 kHz by linear interpolation and keeps only voiced chunks.
    - `ready(): boolean`.
    - `take(): string`, which returns base64 int16 PCM and empties the collector.
    - `reset()`.
  - Since a tick reads the last 2048 analyser samples, consecutive ticks overlap. The collector must take only the new samples per tick: `context.sampleRate * 0.05`, the tail of the buffer.

- [ ] **Step 1: Write the failing checks** in `checks.mjs`. Load `voice-sample.js` in a vm context, like `pitch.js` at line 484.
  - Pushing 8.5 s of voiced 48 kHz chunks makes `ready()` true. `take()` decodes to 8.0 s ±0.05 s of int16 at 16 kHz.
  - Unvoiced chunks are never counted.
  - `reset()` empties the collector.
  - `take()` empties the collector.
  - The offscreen wiring, driven by a fake `chrome.runtime` and AudioContext:
    - No `voice-sample-ready` message is ever sent while `want` is false.
    - A video id change resets the partial sample (Review Focus 1).
    - Exactly one message is sent per `want:true` period.
- [ ] **Step 2:** Run `cd browser-extension && node checks.mjs`. Expected: FAIL.
- [ ] **Step 3: Implement** `voice-sample.js`, then the `offscreen.js` and `background.js` wiring.
- [ ] **Step 4: Rewrite the privacy text.** It must say:
  - Only when "Giọng người nói" is chosen, about 8 seconds of the tab's speech go once to the app on this computer to make the reading voice.
  - The audio is not saved and not sent anywhere else.
  - Otherwise, only pitch numbers are sent, as before.
- [ ] **Step 5:** Run `node checks.mjs`. Expected: all pass. Repackage the zip the way 0.9.0 was built (`artifacts/extension/livecaptionvn-<version>.zip`), and check that the manifest in the zip says 0.10.0.
- [ ] **Step 6: Commit** (offer). Message: `feat(extension): send a speaker voice sample when asked (0.10.0)`.

### Task 7: Docs and a real YouTube run

**Files:**
- Modify:
  - `HUONG-DAN-CAI-DAT.md`, section 5.2 tips: what the option does, the 10–15 s wait, and the extra download.
  - `docs/VIDEO-MODE.md`, item 5.
  - `PRODUCT.md`, the YouTube bullet.
- Create: `docs/reports/SPEAKER-VOICE-<date>.md` with measurements.

- [ ] **Step 1:** Load the unpacked 0.10.0 extension and pair it with a Release build of the app.
  - On one talking-head video and one with background music, choose "Giọng người nói".
  - Record the seconds from play to "đã sẵn sàng".
  - Note whether the voice sounds like the speaker.
  - Check that no `.wav` appears in `%TEMP%` after enrolment.
- [ ] **Step 2: Decide the denoise default.** If the music video's voice is clearly worse, try `denoise=True` on it and record the time and the result. Change the default only if it is clearly better at an acceptable time.
- [ ] **Step 3:** Update the three docs and write the report.
- [ ] **Step 4:** Run everything:
  - The full checks.
  - Both Python test files.
  - `node checks.mjs`.
  - `--speaker-voice-smoke artifacts/samples/jfk.wav`.
  - `--browser-ui-local`.

  Expected: all pass.
- [ ] **Step 5: Commit** (offer). Message: `docs: speaker voice for YouTube`.
