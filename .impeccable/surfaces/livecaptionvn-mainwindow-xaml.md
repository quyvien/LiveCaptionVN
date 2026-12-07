---
version: 1
slug: "livecaptionvn-mainwindow-xaml"
primary_target: "LiveCaptionVN/MainWindow.xaml"
related_targets: ["LiveCaptionVN/Video/VideoWindow.cs","LiveCaptionVN/UI/CaptionOverlay.cs"]
---

# LiveCaptionVN desktop shell

Scope: MainWindow (Nghe trực tiếp), VideoWindow (YouTube, Video & SRT), CaptionOverlay. Mode: Operate. Platform: Windows 11 WPF.

Task: start one session, keep watching, read the current sentence in Vietnamese, see truthfully whether the voice is on time, late, cut or skipped. YouTube pairing must never show a copy action without a code.

Constraints: keep every x:Name and internal method the LiveCaptionVN.Checks smoke tests use; native WPF controls only; Vietnamese UI copy.

## Direction contract

THESIS: Each caption is set as a dictionary entry: English is the bold headword, Vietnamese is the sense, reading state is the italic usage label. Refuses the grey settings-form with a big blue button and a chat-bubble caption list.

OWN-WORLD: Oxblood bookcloth rail (#6B1E24) owns the left edge of every window; paper-white work area (#F6F6F3, panels #FFFFFF), ink #1B1A19, hairline rules #D8D6D0 instead of cards and shadows; state blue #2F5D8A (reading/progress), amber #B7791F (late/cut), red #B42318 (skipped/error). Captions in Be Vietnam Pro (falls back to Segoe UI Variable); UI chrome in Segoe UI Variable.

STORY: The user picks a mode in the rail, presses one primary button, sees the current entry fill with Vietnamese and an italic label saying "đang đọc", and trusts the history column to show what was read, cut or skipped.

FIRST VIEWPORT: 248 px oxblood rail (brand, three modes with one-line state, voice and overlay summary at the foot); top bar with source, pre-translation progress, mute and the primary action; full-width "now" entry (section number, English headword, Vietnamese sense at 30+ px, a thin blue reading wipe, a state column on the right); below, the history as dense hairline-ruled entries, two columns when wide.

FORM: Từ điển Anh–Việt, my grounded list position 3 (assigned). seed:0d0c3d847191ef81. Raises: hairline modules with no floating cards (from Japanese high-density); state restyles the row in place without moving the grid (from split-flap).

FINISH: unreviewed and undocumented is unfinished; this build ends with the finish review, the verdict, DESIGN.md, and every shipping raster carrying its provenance
