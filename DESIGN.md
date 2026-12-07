---
name: LiveCaptionVN
description: On-device English-to-Vietnamese dubbing for Windows, set like a bilingual dictionary.
colors:
  oxblood: "#6B1E24"
  oxblood-hover: "#7D2B31"
  oxblood-pressed: "#561419"
  rail-rule: "#8A3A40"
  rail-text: "#F7EEEE"
  rail-muted: "#DCC0C3"
  paper: "#F6F6F3"
  panel: "#FFFFFF"
  ink: "#1B1A19"
  sense-ink: "#14130F"
  muted: "#5E5A55"
  faint: "#6B665F"
  rule: "#D8D6D0"
  rule-soft: "#E9E7E2"
  hover: "#F1EFEB"
  track: "#E4E2DC"
  button-border: "#C9C6BF"
  reading: "#2F5D8A"
  late: "#8F5A0A"
  skipped: "#B42318"
  overlay-ground: "#1B1A19"
  overlay-english: "#D9D6D0"
  overlay-state: "#9FC0E0"
  overlay-control: "#2A2826"
  overlay-control-border: "#4A4642"
  overlay-frame: "#3A3633"
typography:
  sense:
    fontFamily: "Be Vietnam Pro, Segoe UI Variable Display, Segoe UI"
    fontSize: "30px"
    fontWeight: 500
    lineHeight: "40px"
  headword:
    fontFamily: "Be Vietnam Pro, Segoe UI Variable Display, Segoe UI"
    fontSize: "22px"
    fontWeight: 700
    lineHeight: "30px"
  page-title:
    fontFamily: "Be Vietnam Pro, Segoe UI Variable Display, Segoe UI"
    fontSize: "20px"
    fontWeight: 600
  brand:
    fontFamily: "Be Vietnam Pro, Segoe UI Variable Display, Segoe UI"
    fontSize: "19px"
    fontWeight: 700
  usage-label:
    fontFamily: "Be Vietnam Pro, Segoe UI Variable Display, Segoe UI"
    fontSize: "16px"
    fontWeight: 500
  entry-sense:
    fontFamily: "Be Vietnam Pro, Segoe UI Variable Display, Segoe UI"
    fontSize: "15.5px"
    fontWeight: 400
  entry-headword:
    fontFamily: "Be Vietnam Pro, Segoe UI Variable Display, Segoe UI"
    fontSize: "14px"
    fontWeight: 700
  entry-label:
    fontFamily: "Be Vietnam Pro, Segoe UI Variable Display, Segoe UI"
    fontSize: "12.5px"
    fontWeight: 400
  body:
    fontFamily: "Segoe UI Variable Text, Segoe UI"
    fontSize: "14px"
    fontWeight: 400
  note:
    fontFamily: "Segoe UI Variable Text, Segoe UI"
    fontSize: "13px"
    fontWeight: 400
  label:
    fontFamily: "Segoe UI Variable Text, Segoe UI"
    fontSize: "12px"
    fontWeight: 600
rounded:
  none: "0px"
  control: "4px"
  focus: "5px"
spacing:
  hairline: "1px"
  xs: "2px"
  sm: "6px"
  md: "10px"
  lg: "14px"
  xl: "22px"
  gutter: "28px"
  rail: "248px"
components:
  button-primary:
    backgroundColor: "{colors.oxblood}"
    textColor: "{colors.panel}"
    typography: "{typography.body}"
    rounded: "{rounded.control}"
    padding: "7px 18px"
    height: "34px"
  button-primary-hover:
    backgroundColor: "{colors.oxblood-hover}"
  button-primary-pressed:
    backgroundColor: "{colors.oxblood-pressed}"
  button-action:
    backgroundColor: "{colors.panel}"
    textColor: "{colors.ink}"
    typography: "{typography.body}"
    rounded: "{rounded.control}"
    padding: "7px 14px"
    height: "34px"
  button-action-hover:
    backgroundColor: "{colors.hover}"
  button-action-pressed:
    backgroundColor: "{colors.rule-soft}"
  rail:
    backgroundColor: "{colors.oxblood}"
    textColor: "{colors.rail-text}"
    width: "248px"
  rail-nav:
    backgroundColor: "{colors.oxblood}"
    textColor: "{colors.rail-text}"
    rounded: "{rounded.control}"
    padding: "9px 12px"
  rail-nav-hover:
    backgroundColor: "{colors.oxblood-hover}"
  rail-nav-active:
    backgroundColor: "{colors.paper}"
    textColor: "{colors.ink}"
  rail-button:
    backgroundColor: "{colors.oxblood}"
    textColor: "{colors.rail-text}"
    rounded: "{rounded.control}"
    padding: "8px 12px"
  page-bar:
    backgroundColor: "{colors.panel}"
    textColor: "{colors.ink}"
    padding: "14px 28px"
  now-entry:
    backgroundColor: "{colors.panel}"
    textColor: "{colors.ink}"
    typography: "{typography.sense}"
    padding: "22px 28px"
  history-entry:
    backgroundColor: "{colors.paper}"
    textColor: "{colors.ink}"
    typography: "{typography.entry-sense}"
    padding: "10px 0px"
  progress-track:
    backgroundColor: "{colors.track}"
    textColor: "{colors.reading}"
    height: "4px"
    width: "140px"
  overlay:
    backgroundColor: "{colors.overlay-ground}"
    textColor: "{colors.panel}"
    padding: "12px 20px 16px 20px"
  overlay-button:
    backgroundColor: "{colors.overlay-control}"
    textColor: "{colors.rail-text}"
    rounded: "{rounded.control}"
    padding: "4px 12px"
    height: "30px"
---

# Design System: LiveCaptionVN

Native Windows 11 desktop (WPF, .NET 10). All sizes are WPF device-independent pixels (1 DIP = 1/96 in), so `px` in the frontmatter means DIP. Every colour, font and style lives in `LiveCaptionVN/Theme.xaml` as a resource key; the key for each token is named in the prose below. Windows load it through `Theme.Resources` (`UI/ThemeConverters.cs`), which swaps the palette for system colours in high-contrast mode, so styles read brushes with `DynamicResource` or `Theme.Brush(key)`, never a literal.

## Overview

**Creative North Star: "Từ điển Anh–Việt"** (the English–Vietnamese dictionary)

Every caption is set as a dictionary entry. The English sentence is the bold headword, the Vietnamese translation is the sense set large beneath it, and the reading state ("đang đọc", "đã đọc", "cắt giọng", "bỏ đọc") is the italic usage label beside it. The application is the book: an oxblood bookcloth rail binds the left edge of every window, and the work area is paper ruled with hairlines rather than stacked cards.

Density is that of a reference page: dense, ruled, and calm, with one large entry at the top (the sentence being heard now) and a running column of past entries below it. Status is spoken in the same typographic voice as the content, so a late or skipped sentence restyles its own label in place; nothing moves, nothing pops up. Native Windows 11 Fluent controls (combo boxes, check boxes, scroll bars, title bar) are kept as they are, under `ThemeMode="Light"`; the world is carried by the rail, the paper, the rules, and the caption type, not by restyled widgets.

This world replaces the unbranded default WPF look: the grey settings form with a big blue button and a chat-bubble caption list is what it was built against.

**Key Characteristics:**
- Oxblood bookcloth rail (248 DIP) on the left of every window, shared via `AppRail`.
- Paper work area divided only by 1 DIP hairline rules; no shadows, no floating cards.
- Captions in Be Vietnam Pro (bundled, SIL OFL); interface chrome in Segoe UI Variable.
- Headword / sense / usage-label triad for every caption, at two sizes (now entry, history entry).
- Three state colours (reading blue, late amber, skipped red) used only for reading state and progress.
- One oxblood primary button per screen.
- A separate dark "ink ground" floating caption window whose contrast never depends on the video.

## Colors

A warm, near-neutral paper-and-ink page bound in one deep oxblood, with three small, purposeful state inks.

### Primary
- **Oxblood Bookcloth** (`Oxblood`, colour key `OxbloodColor`): the rail background on every window, the one primary button, section numbers (`§ 6`, pairing step numbers), the `LỊCH SỬ` section head, and the active rail item's one-line state. It is structural and identifying, not decorative.
- **Oxblood Lifted** (`OxbloodHover`): hover for rail items, rail buttons and the primary button.
- **Oxblood Pressed** (`OxbloodPressed`): pressed primary button.
- **Bookcloth Seam** (`RailRule`): hairline rules and outlines inside the rail (brand divider, rail button border).
- **Rail Linen** (`RailText`): primary text on the rail. The brand wordmark is pure white.
- **Rail Linen Muted** (`RailMuted`): secondary text on the rail (tagline, mode one-line states, summary labels).

### Tertiary (state inks)
- **Reading Blue** (`Reading`): "đang …" reading labels, the reading wipe under the current entry, pre-translation and input-level progress fills, the keyboard focus ring, and informational notes about the voice.
- **Late Amber** (`Late`): "cắt giọng" and cancelled labels: the voice was cut or arrived late.
- **Skipped Red** (`Skipped`): "bỏ đọc" and "lỗi" labels: the sentence was not read, or something failed.

### Neutral
- **Paper** (`Paper`): window background, the history area, the pairing panel, and the active rail item's tab.
- **Panel White** (`Panel`): raised-by-tone surfaces: the page bar, the current ("now") entry, the action button face, the empty-player panel.
- **Ink** (`Ink`): all primary text and headwords.
- **Sense Ink**: a fractionally deeper ink set directly in the `Sense` style for the large Vietnamese line (literal in Theme.xaml, not a key).
- **Muted** (`Muted`): notes and secondary copy (`Note` style).
- **Faint** (`Faint`): history timestamps, "đã đọc" and unread labels, privacy fine print.
- **Rule** (`Rule`): the structural hairlines: under the page bar, under the settings strip, under the now entry, the now entry's state-column divider, and the top of the history list.
- **Soft Rule** (`RuleSoft`): hairlines between history entries; action button pressed fill.
- **Hover Paper** (`Hover`): action button hover.
- **Track** (`Track`): the unfilled part of progress bars and the reading wipe.
- **Button Edge**: the action button's border (literal in Theme.xaml).

### Overlay (ink ground)
The floating caption window (`CaptionOverlay.cs`) inverts the page: **Overlay Ground** (same value as Ink) behind white Vietnamese, **Overlay English** linen-grey English, **Overlay State** a light reading blue for the italic state, with **Overlay Control**, **Overlay Control Border** and **Overlay Frame** for its button and 1 DIP window edge. These are literals in code today, not Theme keys.

### Named Rules
**The Bookcloth Rule.** Oxblood belongs to the binding: the rail, the single primary action, section numbers and the section head. It never fills a content area, never colours caption text, and never signals state.

**The State Ink Rule.** Blue, amber and red mean reading, late/cut and skipped/error, and nothing else. Colour comes from `ReadingBrushConverter` mapping the label's own words, so a state label and its colour cannot disagree. The label text always carries the meaning on its own; colour reinforces it.

**The Legible Amber Rule.** Late is set at `#8F5A0A` (5.3:1 on paper), not the brighter amber first sketched (`#B7791F`, 3.6:1), because the label is small italic text. State inks must hold 4.5:1 on both Paper and Panel.

**The High-Contrast Yield Rule.** In Windows high-contrast mode every palette key is replaced with a `SystemColors` brush (`Theme.Load`). New surfaces must take colour from Theme keys so they yield too.

## Typography

**Caption Font:** Be Vietnam Pro (bundled under `LiveCaptionVN/Fonts/`, weights Regular, Medium, SemiBold, Bold, Italic, Medium Italic; SIL OFL), with Segoe UI Variable Display, Segoe UI as fallback. Resource key `CaptionFont`.
**UI Font:** Segoe UI Variable Text, with Segoe UI. Resource key `UiFont`.
**Icon Font:** Segoe Fluent Icons, with Segoe MDL2 Assets. Resource key `IconFont`.
**Code Font:** Cascadia Mono, Consolas, for the YouTube pairing code only.

**Character:** Be Vietnam Pro was drawn for Vietnamese, so stacked diacritics stay clear at caption sizes; it carries everything that is read (captions, entry numbers, page titles, the wordmark). Segoe UI Variable carries everything that is operated, so the interface sits naturally beside native Windows controls.

### Hierarchy
- **Sense** (`Sense` style; Medium 500, 30 DIP, line height 40): the Vietnamese translation of the current entry. The largest text on any screen. Overlay equivalent: SemiBold 27, white.
- **Headword** (`Headword` style; Bold 700, 22 DIP, line height 30): the English sentence of the current entry, above the sense. VideoWindow overrides it to 20 DIP. Overlay equivalent: Bold 18, linen-grey.
- **Page title** (Caption font SemiBold 600, 20 DIP): "Nghe trực tiếp", "YouTube", "Video & SRT" in the page bar. Panel headings ("Ghép nối với Chrome hoặc Edge" 18, "Chưa mở video" 17) use the same face and weight slightly smaller.
- **Brand** (Caption font Bold 700, 19 DIP, white): "LiveCaptionVN" at the top of the rail.
- **Usage label** (`UsageLabel` style; Medium Italic, 16 DIP): the now entry's reading state, coloured by state.
- **Entry number** (Caption font Bold, 15 DIP, oxblood): `§ n` in the now entry's left column.
- **Rail item** (UI font SemiBold 15 title, Regular 12 one-line state).
- **History entry** (Caption font: headword Bold 14, sense Regular 15.5, label Italic 12.5; UI font 12 timestamp in Faint).
- **Body** (UI font Regular 14): window default, buttons (SemiBold 14), pairing steps.
- **Note** (`Note` style; UI font Regular 13, Muted, wrapping): status lines, explanations, fine print (12 in Faint).
- **Section head** (`SectionHead` style; UI font SemiBold 12, oxblood): the history list's heading, written "LỊCH SỬ" in capitals as content, followed by a 12 DIP Note ("mới nhất trước · chỉ giữ trong bộ nhớ").

### Named Rules
**The Entry Triad Rule.** A caption is always headword (bold, English), then sense (Vietnamese, larger and lighter than the headword in the now entry), then usage label (italic, state-coloured). Never reorder, never drop the label, never put the label in a chip or badge.

**The Two Faces Rule.** Read text in Be Vietnam Pro, operated text in Segoe UI Variable. Do not set buttons, inputs or notes in the caption face, and do not set captions in Segoe.

## Layout

Every window is a two-column grid: the 248 DIP `AppRail` (Auto column) and a work area. The work area is a vertical stack of full-width bands separated by hairlines, in a fixed order:

1. **Page bar** (Panel, padding 14 × 28): title, source and status on the left (status may carry a 140 × 4 DIP progress bar); the controls and the one primary action docked right, spaced 8 DIP, primary last.
2. **Mode band** (Paper, padding 12–22 × 28): live settings strip (MainWindow), the three numbered pairing steps with code row (YouTube before pairing, max width 760), or the player with seek and transport (Video & SRT). Hidden when the mode has nothing to configure.
3. **Now entry** (Panel, padding 20–22 × 28): a three-column grid of 60 DIP number column, flexible text column (scrolls past 230–250 DIP height), and a 210 DIP state column separated by a left hairline and padded 20. In video modes a 3 DIP reading wipe sits under the text column, outside the scroll area.
4. **History head** (margin 16–18 top, 6 bottom, 28 sides) and **history list** (fills the rest, top hairline, 28 DIP side margins). Each entry: 72 DIP time column, then the triad; 10 DIP vertical padding; Soft Rule between entries.

The 28 DIP gutter is the page margin for every band. Windows open at 1180 × 820–880 DIP and have a 900 × 620–680 DIP minimum; the rail does not collapse. The settings strip uses a WrapPanel so controls reflow at narrow widths rather than truncating.

### Named Rules
**The Fixed Grid Rule.** State never moves the grid. A sentence changing from "đang đọc" to "cắt giọng" restyles its label in place; bands appear or hide by mode, but within a mode their geometry is stable.

## Elevation & Depth

Flat. There are no drop shadows anywhere in the system. Depth is tonal and ruled: Panel White surfaces (page bar, now entry) sit on Paper, and every boundary is a 1 DIP hairline (`Rule` for structure, `RuleSoft` between history entries). The rail reads as the darkest, most "bound" plane purely by colour. The floating caption overlay is a separate top-most OS window with a 1 DIP Overlay Frame border, again no shadow of its own.

### Named Rules
**The Hairline Rule.** Separate with a 1 DIP rule or a tone step, never a shadow and never a floating card. If a surface needs a border on all four sides (an action button, the empty-player panel, the pairing code box), it is a 1 DIP border at most.

## Shapes

Rectilinear. Bands, the now entry, history entries, the rail and the overlay are square-cornered. The only rounding is on things you press: buttons and rail items at a 4 DIP radius, and the keyboard focus ring at a 5 DIP radius drawn 3 DIP outside the control (`Focus` style, 2 DIP Reading Blue stroke). Progress bars and the reading wipe are flat 3–4 DIP strips with square ends. Native Fluent controls keep their own Windows 11 shapes.

## Components

### Buttons
Restrained and bookish: flat faces, a hairline edge, SemiBold 14 labels.
- **Shape:** gently rounded (4 DIP), 1 DIP border, minimum height 34 DIP.
- **Primary** (`PrimaryButton`): Oxblood face and border, white label, padding 7 × 18, usually `MinWidth` 104–112. Used once per screen for the action that starts or ends the session ("Bắt đầu", "Dừng phiên", "Chép mã", "Mở video trong máy", "Bắt đầu / tiếp tục").
- **Action** (`ActionButton`): Panel face, Button Edge border, Ink label, padding 7 × 14. All secondary actions ("Tắt giọng đọc", "Dừng", transport).
- **Hover / Pressed:** face shifts one tone (Oxblood Lifted / Pressed; Hover Paper / Soft Rule). No motion, no lift.
- **Focus:** the shared `Focus` ring (Reading Blue, 2 DIP, 5 DIP radius, 3 DIP outset).
- **Disabled:** whole control at 40% (primary) or 45% (action) opacity; label unchanged.
- **Labels name the action they will take:** the mute button reads "Tắt giọng đọc" while the voice is on and "Bật giọng đọc" while it is off.

### Rail
The bookcloth binding (`AppRail`, 248 DIP, Oxblood).
- **Brand block:** wordmark (Brand type) and tagline "Lồng tiếng Việt ngay trên máy" (12, Rail Linen Muted), padding 22, Bookcloth Seam hairline below.
- **Mode navigation** (`RailNav`, a RadioButton group): three items, each a title (15 SemiBold) and a live one-line state (12) such as "Đã ghép nối với trình duyệt". Padding 9 × 12, 4 DIP radius, 2 DIP between items. Hover: Oxblood Lifted. Active: the item becomes a Paper tab with Ink title and oxblood state line.
- **Foot:** the "Phụ đề nổi" rail button (`RailButton`: transparent, Bookcloth Seam border, Fluent "open in new window" icon at 14 DIP + label) and a three-row summary (Giọng / Tốc độ / Phụ đề nổi), 82 DIP label column in Rail Linen Muted 12.5, values SemiBold Rail Linen.

### Inputs / Fields
Native Fluent Light combo boxes, check boxes and sliders, unstyled. Labels to their left in the `Note` style. The pairing code is a read-only TextBox in Cascadia Mono 14, padding 6 × 8, with the primary "Chép mã" docked to its right; it is disabled until a code exists.

### Progress
A flat 4 DIP strip: Track ground, Reading Blue fill, no border, no rounding. Used for pre-translation progress in the page bar (140 DIP, beside "Đã dịch trước n/N câu") and the input level (150 DIP, with a right-aligned percentage).

### Now Entry (signature component)
The sentence being heard now, set as the dictionary's open entry on a Panel band: `§ n` in oxblood in the 60 DIP left column; Headword over Sense in the text column; a 3 DIP **reading wipe** below the text that fills left to right in Reading Blue as the video clock passes through the sentence's time slot (a `ScaleTransform` on X, driven by playback position, not an animation); and the 210 DIP state column holding the Usage Label (state-coloured) over a Note (timing detail or explanation). In the live mode the label reads "tạm thời · đang cập nhật" while a sentence is partial and "đã chốt" once final; there is no wipe in live mode.

### History Entry (signature component)
The same triad at reference size on Paper: 72 DIP timestamp column (`HH:mm:ss`, Faint 12), then headword Bold 14, sense 15.5, usage label Italic 12.5 coloured by `ReadingBrushConverter`. Entries are separated by a Soft Rule, have no selection chrome (`EntryItem`: not focusable, no highlight), and list newest first. They are read, not selected.

### Floating Caption Overlay (signature component)
A separate top-most window (`CaptionOverlay`, 760 × 220 DIP default, minimum 380 × 150) under Fluent Dark: Overlay Ground with a 1 DIP Overlay Frame edge, padding 12 / 20 / 16. A tool row (native "Ghim trên cùng" and "Song ngữ" check boxes, `OverlayButton` for mute), then English Bold 18 (hidden when not bilingual), Vietnamese SemiBold 27 white, state Italic 13.5 in Overlay State. Empty state: "Phụ đề sẽ hiện ở đây khi phiên bắt đầu." at 18 DIP, 60% opacity. Dragging the caption text moves the window.

### Empty Player
Before a local video opens, the player area is a Panel box with a 1 DIP Rule border (padding 22 × 24): a caption-face heading ("Chưa mở video", 17 SemiBold), a Note explaining what happens, and the single primary action. Never a black rectangle.

## Do's and Don'ts

### Do:
- **Do** take every colour, font and style from `Theme.xaml` keys (`DynamicResource` in XAML, `Theme.Brush` / `Theme.Font` / `Theme.Style` in code) so high-contrast mode can replace them.
- **Do** put the `AppRail` on the left of every new window, with the active mode checked and its one-line state kept truthful.
- **Do** set every caption as the Entry Triad: bold English headword, Vietnamese sense, italic state label coloured by `ReadingBrushConverter`.
- **Do** separate regions with 1 DIP `Rule` / `RuleSoft` hairlines and Panel-on-Paper tone, and keep the 28 DIP page gutter.
- **Do** keep exactly one `PrimaryButton` per screen, for the action that starts or ends the session.
- **Do** keep native Fluent Light controls (Fluent Dark on the overlay) for combo boxes, check boxes, sliders and scroll bars.
- **Do** keep state inks at 4.5:1 or better on Paper and Panel.

### Don't:
- **Don't** use drop shadows, floating cards or rounded content panels; rounding is for pressable controls only (4 DIP).
- **Don't** use oxblood for state, caption text or content backgrounds, and don't use blue, amber or red for anything but reading state, progress and focus.
- **Don't** set buttons, inputs or notes in Be Vietnam Pro, or captions in Segoe UI.
- **Don't** show caption history as chat bubbles, or the settings as a grey form with a big blue button; that is the look this world replaced.
- **Don't** move or resize the grid when a sentence's state changes; restyle the label in place.
- **Don't** let the overlay's caption contrast depend on the video behind it; it keeps its own ink ground.
