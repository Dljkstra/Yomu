---
name: Fluent Ink & Canvas
colors:
  surface: '#111317'
  surface-dim: '#111317'
  surface-bright: '#37393e'
  surface-container-lowest: '#0c0e12'
  surface-container-low: '#1a1c20'
  surface-container: '#1e2024'
  surface-container-high: '#282a2e'
  surface-container-highest: '#333539'
  on-surface: '#e2e2e8'
  on-surface-variant: '#c0c7d4'
  inverse-surface: '#e2e2e8'
  inverse-on-surface: '#2f3035'
  outline: '#8a919e'
  outline-variant: '#404752'
  surface-tint: '#a3c9ff'
  primary: '#a3c9ff'
  on-primary: '#00315c'
  primary-container: '#0078d4'
  on-primary-container: '#ffffff'
  inverse-primary: '#0060ab'
  secondary: '#ffb77d'
  on-secondary: '#4d2600'
  secondary-container: '#d97707'
  on-secondary-container: '#432100'
  tertiary: '#c3c0ff'
  on-tertiary: '#1d00a5'
  tertiary-container: '#6760fd'
  on-tertiary-container: '#ffffff'
  error: '#ffb4ab'
  on-error: '#690005'
  error-container: '#93000a'
  on-error-container: '#ffdad6'
  primary-fixed: '#d3e3ff'
  primary-fixed-dim: '#a3c9ff'
  on-primary-fixed: '#001c39'
  on-primary-fixed-variant: '#004883'
  secondary-fixed: '#ffdcc3'
  secondary-fixed-dim: '#ffb77d'
  on-secondary-fixed: '#2f1500'
  on-secondary-fixed-variant: '#6e3900'
  tertiary-fixed: '#e2dfff'
  tertiary-fixed-dim: '#c3c0ff'
  on-tertiary-fixed: '#0f0069'
  on-tertiary-fixed-variant: '#3323cc'
  background: '#111317'
  on-background: '#e2e2e8'
  surface-variant: '#333539'
typography:
  display-lg:
    fontFamily: Hanken Grotesk
    fontSize: 36px
    fontWeight: '700'
    lineHeight: 44px
    letterSpacing: -0.02em
  display-lg-mobile:
    fontFamily: Hanken Grotesk
    fontSize: 30px
    fontWeight: '700'
    lineHeight: 38px
    letterSpacing: -0.02em
  headline-lg:
    fontFamily: Hanken Grotesk
    fontSize: 28px
    fontWeight: '600'
    lineHeight: 36px
    letterSpacing: -0.015em
  headline-lg-mobile:
    fontFamily: Hanken Grotesk
    fontSize: 24px
    fontWeight: '600'
    lineHeight: 32px
    letterSpacing: -0.015em
  headline-md:
    fontFamily: Hanken Grotesk
    fontSize: 20px
    fontWeight: '600'
    lineHeight: 28px
    letterSpacing: -0.01em
  headline-sm:
    fontFamily: Hanken Grotesk
    fontSize: 18px
    fontWeight: '600'
    lineHeight: 24px
    letterSpacing: -0.005em
  title-md:
    fontFamily: Hanken Grotesk
    fontSize: 16px
    fontWeight: '600'
    lineHeight: 22px
  title-sm:
    fontFamily: Hanken Grotesk
    fontSize: 14px
    fontWeight: '600'
    lineHeight: 20px
  body-lg:
    fontFamily: Hanken Grotesk
    fontSize: 17px
    fontWeight: '400'
    lineHeight: 26px
  body-md:
    fontFamily: Hanken Grotesk
    fontSize: 15px
    fontWeight: '400'
    lineHeight: 22px
  body-sm:
    fontFamily: Hanken Grotesk
    fontSize: 13px
    fontWeight: '400'
    lineHeight: 18px
  label-md:
    fontFamily: Hanken Grotesk
    fontSize: 12px
    fontWeight: '500'
    lineHeight: 16px
    letterSpacing: 0.02em
  label-sm:
    fontFamily: Hanken Grotesk
    fontSize: 11px
    fontWeight: '500'
    lineHeight: 14px
    letterSpacing: 0.03em
  caption:
    fontFamily: Hanken Grotesk
    fontSize: 10px
    fontWeight: '400'
    lineHeight: 14px
rounded:
  sm: 0.25rem
  DEFAULT: 0.5rem
  md: 0.75rem
  lg: 1rem
  xl: 1.5rem
  full: 9999px
spacing:
  gutter: 1rem
  gutter-compact: 0.5rem
  margin: 1.25rem
  margin-compact: 1rem
  space-xs: 0.25rem
  space-sm: 0.5rem
  space-md: 0.75rem
  space-lg: 1.25rem
  space-xl: 2rem
---

## Brand & Style
The design system fuses Microsoft's Fluent Design ethos—specifically Mica surface layering, Acrylic translucent materials, and directional light models—into a dedicated mobile reading experience. Built for long-form literature, webtoons, and high-density manga, it balances immersive content consumption with structured utility. 

The aesthetic is quiet, architectural, and tactile. UI chrome recedes during active reading sessions to prioritize visual clarity, reappearing through natural gestures as layered, translucent surfaces. Interactions feel calibrated rather than bouncy, prioritizing precision, structural borders, and controlled ambient depth over exaggerated novelty.

## Colors
The palette balances active system operations against prolonged reading states:
- **Primary (`#0078D4`)**: The quintessential Windows active accent used for primary interactive highlights, focus states, reading progress bars, and high-priority indicators.
- **Secondary (`#D97706`)**: A calibrated sepia/amber tone designated for reader personalization, eye-comfort overlays, warm reading modes, annotation highlights, and bookmarking anchors.
- **Tertiary (`#4F46E5`)**: Electric indigo accent applied to manga-specific actions, library tagging, volume collections, and secondary navigation cues.
- **Neutral Canvas (`#0F1115`)**: Deep charcoal-slate foundation tuned to prevent OLED smear while avoiding harsh absolute-black contrast. Sub-surfaces transition through layered tonal steppings (`#181B20`, `#22272E`, `#2D333B`).
- **Surface Outlines**: Standardized 1px semi-transparent borders (`rgba(255, 255, 255, 0.08)` in dark mode; `rgba(0, 0, 0, 0.08)` in light mode) ground all floating panels and sheets without visual weight.

## Typography
Typographic scale and geometry mirror the precision of native Windows shell systems, utilizing **Hanken Grotesk** for its crisp geometry, open counters, and legible rendering at small scales. 

- **Titles & Display**: Display and headline styles use tightened letter-spacing (`-0.02em` to `-0.01em`) and medium-to-bold weights to convey solid hierarchy in library grids and chapter navigation.
- **Reading Body**: Standard reading body sizes (`body-lg` at 17px, `body-md` at 15px) provide extended line heights (`1.45` to `1.55`) for prolonged scanability without optical fatigue.
- **Micro-Copy & Labels**: Labels, badge markers, and metadata chips leverage uppercase-compatible tracking (`+0.02em` to `+0.03em`) at medium weight to remain readable against semi-translucent Acrylic backings.

## Layout & Spacing
The layout follows an 8pt base grid with an inner 4pt sub-grid for tight control alignment:
- **Mobile Grid**: A responsive 4-column layout on handheld devices, expanding to 8 columns on foldables and tablets. Manga and book cover views switch dynamically between 2-column large covers and 3-to-4-column compact catalog layouts.
- **Margins & Safe Zones**: Canvas edges enforce a minimum `1.25rem` margin. In active reader mode, margins dynamically collapse to zero for edge-to-edge panel immersion, reserving `1rem` safe-area padding for tap-to-reveal floating heads-up displays (HUDs).
- **Touch-First Clearances**: All interactive targets adhere to a minimum 44×44px bounding box, isolated by `space-sm` or `space-md` gaps to eliminate mis-taps during one-handed thumb navigation.

## Elevation & Depth
Elevation is achieved through material density and lighting instead of stark dropshadows:
- **Mica Base**: Solid, low-luminance substrate (`#0F1115` base with subtle tinting) serving as the structural backdrop for the reader viewport and catalog screens.
- **Acrylic Glass (HUD & Overlays)**: Translucent surface layers with high backdrop-filter blur (`backdrop-filter: blur(24px) saturate(180%)`) paired with a semi-opaque background fill (`rgba(24, 27, 32, 0.72)`).
- **Subtle Surface Stroke**: Every elevated surface, popover, and card possesses an inner hairline boundary: `border: 1px solid rgba(255, 255, 255, 0.08)`. In light modes, this shifts to `rgba(0, 0, 0, 0.08)`.
- **Directional Ambient Shadow**: Floating panels utilize directional top-lit lighting:
  - *Tier 1 (Cards, Chips)*: `0 2px 4px rgba(0, 0, 0, 0.24)`
  - *Tier 2 (Floating Action Bars, Sheet Headers)*: `0 8px 16px -2px rgba(0, 0, 0, 0.36), 0 2px 4px rgba(0, 0, 0, 0.18)`
  - *Tier 3 (Modals, Context Menus)*: `0 16px 32px -4px rgba(0, 0, 0, 0.48), 0 4px 8px rgba(0, 0, 0, 0.24)`

## Shapes
The structural geometry uses controlled roundedness (`0.5rem` / `8px` baseline) matching Fluent Design standards:
- **Standard Controls (`rounded`, 8px)**: Input fields, list tiles, cover thumbnails, dropdown items, and tooltips.
- **Containers & Surfaces (`rounded-lg`, 16px)**: Floating Acrylic panels, reader HUD controllers, bottom sheets, filter dialogs, and large cover preview modules.
- **Pills & Selectors (`rounded-xl` to Full-Pill)**: Filter tags, status pills, slider handles, and quick-access reading mode toggles (Scroll, Webtoon, Double Page).

## Components

### Buttons
- **Primary**: Solid Windows Blue (`#0078D4`) fill, white text, 8px border radius, subtle top inner highlight (`inset 0 1px 0 rgba(255, 255, 255, 0.2)`).
- **Subtle / Secondary**: Transparent or surface-tinted background (`rgba(255, 255, 255, 0.05)`), hairline 1px border, hover/pressed fill shifts to `rgba(255, 255, 255, 0.09)`.
- **Icon Buttons**: Minimum 44×44px tap zone with an internal 36×36px visual boundary. 8px corner radius with low-contrast active states.

### Reader HUD & Floating Toolbars
- Floating pill-like bottom toolbars nested inside an Acrylic blur shell (`rounded-lg`, 16px) bounded by hairline strokes. Holds scrubbing bars, page thumbnails, and reading settings (reading direction, brightness, sepia tone).

### Cards & Media Covers
- **Manga / Novel Cards**: 8px rounded corners with `overflow: hidden`, wrapped in a 1px boundary stroke. Hover and touch-press trigger a slight elevation lift and an active stroke color shift to `#0078D4`.
- **Badges**: Floating on-cover indicators (e.g., "Unread", "Ch. 142") use 4px-padded rounded pill containers with a dense frosted glass background (`rgba(15, 17, 21, 0.85)`).

### Slider & Scrubbers
- Custom reader progress scrubber featuring an amber or blue filled track (3px height), an unread background track (`rgba(255, 255, 255, 0.12)`), and an 18px circular thumb with subtle elevation and center indicator.

### Input Fields & Search
- Surface-recessed fields (`#181B20`) with an 8px radius, 1px default stroke (`rgba(255, 255, 255, 0.08)`). Focus transitions the bottom border to a 2px active accent `#0078D4`.

### Lists & Navigation
- Flat list items with a 6px inner padding border-radius on press. Multi-level chapter tables include alternating row contrast or subtle dividers (`1px solid rgba(255, 255, 255, 0.04)`), paired with trailing download and read-state checkboxes.