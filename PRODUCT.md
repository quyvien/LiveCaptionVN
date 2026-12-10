# Product

<!-- impeccable:product-schema 1 -->

## Platform

windows

Native Windows 11 desktop app (WPF, .NET 10). Not web, iOS or Android; follow Windows 11 desktop conventions (title bar, keyboard focus, high contrast, DPI scaling).

## Users

Today: the developer, watching English YouTube videos on Windows 11 and wanting to hear and read them in Vietnamese. Intended next: if it works well, release it to many Vietnamese speakers, including people who are not comfortable with English or with technical setup. The interface must therefore survive a first-time user, not only its author.

## Product Purpose

LiveCaptionVN dubs English video into Vietnamese on the user's own machine: Vietnamese captions plus an AI Vietnamese voice that follows the video, with no API key and no audio leaving the computer. Success: press one control, keep watching, and understand the video in Vietnamese with the voice landing on the right sentence.

## Positioning

Fully on-device (Whisper.net, NLLB-200, Piper, OPUS-MT, VieNeu-TTS); no account, no API key, no per-minute cost. For YouTube it pre-translates the whole English caption track the player already downloaded, so Vietnamese is ready before it is spoken, and it reads each sentence on the YouTube clock.

## Operating Context

Two equal main modes (user decision):
- **YouTube via the Chrome/Edge extension:** pair with a 48-character code, the extension mutes the tab and relays position plus the caption track; NLLB-200 when the live pack is installed, otherwise OPUS-MT, + VieNeu (voices Xuân Vĩnh, Quỳnh Anh, or "Giọng người nói": a voice cloned on the device from ~8 s of the video's own speaker, sent once by the extension 0.10.0).
- **Live interpretation of any system audio:** WASAPI loopback → Whisper → NLLB → Piper, for any source without captions.

Secondary: local video file + English SRT in the built-in player; simulation and system-audio check modes for testing. Optional Azure backend is hidden from the normal UI (`--azure`).

Placement varies (user decision): sometimes the app window sits beside the browser showing captions, history and status; sometimes the user watches full screen and relies on the draggable, pinnable floating caption window.

## Capabilities and Constraints

- Controls today: Start/Stop, mute voice (captions continue), voice choice, catch-up tempo (auto, 1×, 1.15×, 1.25×), floating captions (bilingual or Vietnamese only, pin), history of finalized sentences with per-sentence reading state (preparing, reading, read, skipped, cut).
- First run loads models for 10–60 s; the UI must make that wait legible.
- YouTube pairing: the code exists only after "Kết nối YouTube"; the copy button must never appear to work without a code.
- All UI text is Vietnamese. Captions show English and Vietnamese.
- Must keep working with the automated checks in `LiveCaptionVN.Checks` (UI smoke tests drive real WPF windows).
- NLLB is non-commercial licensed; a wide release would need a licensing decision (undecided).

## Brand Commitments

Name: LiveCaptionVN. No logo, palette or typeface has been committed; the current look is unbranded default WPF.

## Evidence on Hand

Measured on 24/11/2026 with a real 11-minute YouTube track: 95/95 sentences pre-translated in about 105 s, 13/13 sentences read on time (max 0.06 s late). No users, testimonials or download numbers exist; do not invent them.

## Product Principles

1. One action to start; the video keeps playing while the app catches up.
2. Status is always truthful: say what is loading, late, skipped or not working, never imply audio or translation that is not there.
3. The captions are the product: readable at a glance, beside the browser or over a full-screen video.
4. Private by default: nothing leaves the machine, and the UI never asks for a key in the normal path.
5. Approachable for someone who is not technical; developer detail stays out of the way.

## Accessibility & Inclusion

Vietnamese diacritics must render clearly at caption sizes. Captions must stay legible over arbitrary video (contrast independent of the background). Respect Windows text scaling and high-contrast mode; full keyboard operation of Start/Stop and mute.
