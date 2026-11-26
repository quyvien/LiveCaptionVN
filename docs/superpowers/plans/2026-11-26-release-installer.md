# Release Installer and First-Run Setup Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A non-technical user installs LiveCaptionVN from one `Setup.exe`, opens it, and installs the YouTube and/or live-interpretation model packs from inside the app, with auto-update from a public releases repo.

**Architecture:** Runtime data (uv, Python, venvs, models) moves to a per-user data root that `LocalModels.Discover` finds after the dev paths. A C# `SetupService` replays the two PowerShell setup scripts step by step behind injectable download/process seams, reporting progress to a `SetupCard` shown on the page whose pack is missing. Velopack packages a self-contained win-x64 publish and checks a public GitHub repo for updates.

**Tech Stack:** WPF .NET 10, Velopack (NuGet `Velopack` + `vpk` dotnet tool), uv 0.13.8, Python 3.11.18, existing `local/*.py` download scripts.

**Spec:** `docs/superpowers/specs/2026-11-26-release-installer-design.md`

## Global Constraints

- Data root: `%LOCALAPPDATA%\LiveCaptionVN\data`, same layout as the repo (`.local-runtime\…`, `models\…`).
- Discovery order: `LIVECAPTIONVN_HOME` → repo root containing `LiveCaptionVN\LiveCaptionVN.csproj` → data root.
- uv: `https://github.com/astral-sh/uv/releases/download/0.13.8/uv-x86_64-pc-windows-msvc.zip`, SHA256 `529E78A9CEC6CD7E3E014F7ECD8BDA0C113969D4ED0F2EFEEDB85C30943325B8`; Python `3.11.18`; torch `torch==2.6.0+cpu` from `https://download.pytorch.org/whl/cpu`.
- Pack sizes shown to users: YouTube "khoảng 1,3 GB"; Nghe trực tiếp "thêm khoảng 2,7 GB" with "NLLB-200: chỉ dùng phi thương mại (CC-BY-NC-4.0)".
- Disk check: refuse to start a pack with less than 2 GB (YouTube) / 5 GB (Live) free on the data drive.
- Releases repo: `quyvien/LiveCaptionVN-releases` (public); created and published to only after the user confirms each time.
- All user-facing text Vietnamese; UI uses Theme.xaml styles (Từ điển Anh–Việt world); dev `dotnet run` from the repo keeps working; all existing checks stay green.

## Review Focus

- Network drops mid-download → the step fails with a Vietnamese message and "Thử lại"; rerun skips finished steps and resumes (HF `snapshot_download` resumes; uv zip re-downloads only if hash fails).
- App closed during setup → next launch shows the card again, not a half-working mode; a pack counts as installed only when every file `MissingFiles`/pack check needs exists.
- Not enough disk space → clear message with the needed size before anything downloads.
- uv zip tampered/corrupt → hash mismatch fails the step, file deleted, no extraction.
- Running from the repo (developer) with models present → no setup card appears and nothing downloads.

---

### Task 1: Data root and app-shipped scripts

**Files:**
- Modify: `LiveCaptionVN/LocalModels.cs`, `LiveCaptionVN/LocalWorker.cs` (script paths), `LiveCaptionVN/LiveCaptionVN.csproj`
- Modify: `local/download_models.py`, `local/download_youtube_models.py` (data root from env `LIVECAPTIONVN_DATA`, default unchanged)
- Test: `LiveCaptionVN.Checks/SetupChecks.cs` (new), registered in `Program.cs`

**Interfaces:**
- Produces: `LocalModels(string root, string? scripts = null)`; `string Scripts` (dir holding `worker.py`, `youtube_worker.py`, `subtitle_translation.py`, `*requirements.txt`, download scripts); `static string DataRoot`; `static LocalModels Discover(string? baseDirectory = null)`; `bool HasYouTubePack`, `bool HasLivePack`.

- [ ] Step 1: Write checks: `Discover` with `LIVECAPTIONVN_HOME` set returns it; with a base directory that has no repo above it returns `DataRoot` with `Scripts` = `<base>\local`; `HasYouTubePack` false on an empty temp root and true after creating `.local-runtime\youtube\Scripts\python.exe`, `models\opus-mt-en-vi\config.json`, `models\vieneu-v3-turbo\onnx_update\` (non-empty file).
- [ ] Step 2: Run `dotnet run --project LiveCaptionVN.Checks -c Release`; expect the new checks to fail to compile/FAIL.
- [ ] Step 3: Implement; csproj copies `..\local\*.py` and `..\local\*requirements.txt` to `$(OutDir)local\` (`Link`, `CopyToOutputDirectory=PreserveNewest`); `LocalWorker` uses `models.Scripts` for `worker.py`/`youtube_worker.py`; download scripts read `os.environ.get("LIVECAPTIONVN_DATA")`.
- [ ] Step 4: Run all checks; expect all PASS.
- [ ] Step 5: Commit `feat: discover per-user data root for installed builds`.

### Task 2: SetupService

**Files:**
- Create: `LiveCaptionVN/SetupService.cs`
- Test: `LiveCaptionVN.Checks/SetupChecks.cs`

**Interfaces:**
- Consumes: Task 1 `LocalModels`.
- Produces:
  - `enum SetupPack { YouTube, Live }`
  - `sealed record SetupProgress(string Step, double Fraction, string? Detail)`
  - `interface ISetupHost { Task DownloadAsync(Uri url, string path, IProgress<double> progress, CancellationToken token); Task<int> RunAsync(string exe, IReadOnlyList<string> args, IReadOnlyDictionary<string,string> env, Action<string> line, CancellationToken token); long FreeBytes(string path); }` with default `SystemSetupHost`.
  - `sealed class SetupService(LocalModels models, ISetupHost? host = null)`: `Task InstallAsync(SetupPack pack, IProgress<SetupProgress> progress, CancellationToken token)`; `static long RequiredFreeBytes(SetupPack pack)`; throws `UserMessageException` with Vietnamese text on any failure; writes `setup.log` under the data root.
- Steps it replays (skip each when its output exists): uv zip + SHA256 + extract; `uv python install 3.11.18 --no-bin --no-registry` (env `UV_PYTHON_INSTALL_DIR`, `UV_CACHE_DIR`, `PYTHONUTF8=1`, `HF_HUB_DISABLE_TELEMETRY=1`); base `venv`; torch + `requirements.txt` into base venv; for YouTube: `youtube` venv, torch + `youtube_requirements.txt`, `download_youtube_models.py`; for Live: `download_models.py`. Child env sets `LIVECAPTIONVN_DATA`.

- [ ] Step 1: Write checks with a fake host: YouTube pack issues uv download, then runs in order `python install`, `venv`, `pip install torch`, `pip install -r requirements.txt`, `venv youtube`, `pip install torch`, `pip install -r youtube_requirements.txt`, `download_youtube_models.py`; a second run after creating every output issues no commands; a wrong-hash zip throws and deletes the file; `FreeBytes` below `RequiredFreeBytes(YouTube)` throws before any download; a non-zero exit throws a message naming the step; progress fractions are non-decreasing and end at 1.
- [ ] Step 2: Run checks; expect FAIL.
- [ ] Step 3: Implement `SetupService` + `SystemSetupHost` (HttpClient streaming with progress; Process with redirected output).
- [ ] Step 4: Run checks; expect PASS.
- [ ] Step 5: Commit `feat: in-app setup service replacing the PowerShell setup scripts`.

### Task 3: SetupCard in both windows

**Files:**
- Create: `LiveCaptionVN/SetupCard.cs`
- Modify: `LiveCaptionVN/MainWindow.xaml(.cs)` (Live pack, shown above the settings band when `!HasLivePack`), `LiveCaptionVN/VideoWindow.cs` (YouTube pack, replaces the pairing panel when `!HasYouTubePack`)
- Test: `LiveCaptionVN.Checks/UiSmoke.cs` or a new WPF check in `SetupChecks.cs`

**Interfaces:**
- Consumes: Task 2 `SetupService`, `SetupPack`, `SetupProgress`.
- Produces: `sealed class SetupCard : Border` — `SetupCard(SetupPack pack, Func<SetupService> service)`; `event Action? Installed`; states idle (title, size, licence line for Live, primary "Tải và cài đặt"), running (step text, ProgressBar, "Hủy"), error (message, "Thử lại").

- [ ] Step 1: Write a WPF check: a `SetupCard` with a fake-host service shows "Tải và cài đặt"; clicking runs to completion and raises `Installed`; a failing fake shows the error text and "Thử lại".
- [ ] Step 2: Run checks; expect FAIL.
- [ ] Step 3: Implement card in Theme styles (panel, hairline border, oxblood primary, Reading-on-Track progress); wire into both windows; on `Installed` hide the card and re-run the page's normal state (`UpdateModeControls`/`ApplyMode`). Start stays disabled while the pack is missing.
- [ ] Step 4: Run all checks + `--browser-ui-smoke`; expect PASS (tests run from the repo, so packs count as installed and no card shows).
- [ ] Step 5: Commit `feat: first-run setup card for YouTube and live packs`.

### Task 4: Velopack packaging and update check

**Files:**
- Create: `LiveCaptionVN/Program.cs` (custom `Main`: `VelopackApp.Build().Run()` then WPF `App`), `LiveCaptionVN/UpdateCheck.cs`, `scripts/Publish-Release.ps1`
- Modify: `LiveCaptionVN/LiveCaptionVN.csproj` (`<PackageReference Include="Velopack" />`, `StartupObject`, `ApplicationIcon` if present, `Version`), `LiveCaptionVN/App.xaml` (remove `StartupUri`, `App.OnStartup` creates `MainWindow`), MainWindow (update notice in the rail foot)

**Interfaces:**
- Produces: `UpdateCheck.RunAsync(Action<string> notify)` — no-op when not installed by Velopack (`UpdateManager.IsInstalled == false`), else checks `GithubSource("https://github.com/quyvien/LiveCaptionVN-releases", null, false)`, downloads, and notifies "Có bản cập nhật • khởi động lại để cập nhật".
- `Publish-Release.ps1 -Version 1.0.0 [-Upload]`: `dotnet publish LiveCaptionVN -c Release -r win-x64 --self-contained -o artifacts\publish`, `vpk pack -u LiveCaptionVN -v $Version -p artifacts\publish -e LiveCaptionVN.exe -o artifacts\releases`; `-Upload` runs `vpk upload github --repoUrl https://github.com/quyvien/LiveCaptionVN-releases --publish --releaseName "LiveCaptionVN $Version" --tag v$Version --token $env:GITHUB_TOKEN`.

- [ ] Step 1: Add the package and tool (`dotnet tool install -g vpk`); build; run all checks (custom Main must not break the test project, which constructs windows directly).
- [ ] Step 2: Run `scripts\Publish-Release.ps1 -Version 0.1.0`; expect `artifacts\releases\LiveCaptionVN-win-Setup.exe`.
- [ ] Step 3: Install it into the user profile, launch from Start menu; expect the app opens with setup cards (data root empty of models) — then uninstall.
- [ ] Step 4: Commit `build: Velopack installer and update check`.

### Task 5: Extension store package

**Files:**
- Create: `scripts/Pack-Extension.ps1`, `browser-extension/STORE.md`, `browser-extension/PRIVACY.md`
- Modify: `.gitignore` (`artifacts/`)

- [ ] Step 1: Script zips `manifest.json`, `*.js`, `popup.html` (not `checks.mjs`, not docs) to `artifacts\extension\livecaptionvn-<version>.zip`; run it and list the zip.
- [ ] Step 2: Write STORE.md (Vietnamese + English description, permission justifications for `storage`, `activeTab`, host permissions) and PRIVACY.md (no data collected; only talks to 127.0.0.1:18765).
- [ ] Step 3: Commit `chore: package the browser extension for store submission`.

### Task 6: Real first-run verification

- [ ] Step 1: With `LIVECAPTIONVN_HOME` pointing to an empty temp folder, launch the built app, open YouTube, run the setup card for the YouTube pack for real; expect it to finish and the pairing panel to appear.
- [ ] Step 2: Pair with the feeder (`scratchpad/yt/feeder.mjs`) and confirm a sentence is translated and read.
- [ ] Step 3: Close mid-way through a second run of the Live pack, relaunch, confirm the card resumes (cancel before NLLB to save disk).
- [ ] Step 4: Update docs (`README.md` install section for end users; `LOCAL-MODE.md` note that scripts remain for developers); commit `docs: end-user install`.
