# 14. One design system for the app

Date: 2026-11-30

## Status

Accepted. Replaces the font choice in ADR 11 (bundled Inter).

## Context

The app used Fluent's defaults with a few local styles and colours written into XAML and view models. Pages drifted apart,
the dark and light themes were not designed, and texts mixed terms ("übernehmen" in both directions, "Scope" next to "Gruppe").

## Decision

- `docs/design/` holds the design system: tokens, rules, voice and glossary, logo and screenshots. The app implements it in
  `Theme/Colors.axaml` and `Theme/Styles.axaml`; views use its classes and brushes only.
- Two designed themes: Night (default look) and Day. Chart magenta is the single accent; blue means "happens when you apply";
  every status carries a glyph and a word besides its colour.
- Instrument Sans and JetBrains Mono (OFL) are embedded, so the app renders the same on every platform.
- New mark: a K whose stem is a keel. It replaces the earlier illustration in the app, the tray, the AppImage and the README.
- Texts follow `docs/design/Voice.md`: factual, short, German with "du", one term per concept.

## Consequences

A new page or control starts from the existing classes. A colour that a view model chooses goes through `Tones`.
Changing a token means changing `tokens.json` and `Theme/Colors.axaml` together.
