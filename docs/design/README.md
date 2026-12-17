# AgentKeel design system

The look and the voice of the AgentKeel app. The values live in [tokens.json](tokens.json); the app reads them from
`src/AgentKeel.App/Theme/Colors.axaml` (colours, both themes) and `Theme/Styles.axaml` (type, boxes, buttons, lists).
Views use those classes and brushes, never a hex value of their own. How texts are written: [Voice.md](Voice.md).

| Night (default) | Day |
| --- | --- |
| ![Overview, Night](screenshots/overview-night.png) | ![Overview, Day](screenshots/overview-day.png) |
| ![MCP servers, Night](screenshots/servers-night.png) | ![MCP servers, Day](screenshots/servers-day.png) |

More pages: [skills](screenshots/skills-night.png), [library](screenshots/library-night.png), [agents](screenshots/agents-night.png),
[secrets](screenshots/secrets-night.png), [chats](screenshots/chats-night.png), [changes](screenshots/changes-night.png),
[add](screenshots/add-night.png).

AgentKeel keeps one catalog of MCP servers and agent skills and writes it into every coding agent on the machine. The app is a desktop tool for people who set agents up; the CLI `keel` is for agents and scripts. This system covers the app (Avalonia, Linux, macOS, Windows) in both themes and both languages.

The picture behind the name: a keel holds a boat on course whatever the wind does. The catalog is the keel, the agents are the boats. The visual language borrows from nautical charts: cool water neutrals, chart magenta for the one thing that matters, chart blue for what happens next, hairlines instead of boxes.

## Principles

- **One thing is loud.** Each screen has at most one `accent` element: the primary action or the pending count. Everything else is `ink`, `ink-muted` and hairlines.
- **State is never colour alone.** Every status carries a glyph and a word: `✓ aktuell`, `≠ weicht ab`, `+ beim Anwenden`, `– aus`, `× geht nicht`. `ok` and `danger` differ mostly in hue, so the glyph is required, not decoration.
- **Show what will change before it changes.** Edits land in the catalog; agents change only when the person applies. The changes dock at the bottom always says how many changes wait and offers Review and Apply.
- **Paths, commands and names are code.** Set them in `mono`, never in the sans.
- **Flat by default.** Cards are `surface` on `ground` with a `line` hairline, no shadow. Only dialogs and flyouts get `shadow-dialog`.

## Colour

Night (`dark`) is the default theme; Day (`light`) follows the system setting when the person picks "System".

- Window: `ground`. Sidebar: `sidebar`. Panels, cards, dialogs: `surface`. Text fields and the paste box: `surface-sunken` with a `line-strong` border.
- Text: `ink` for content, `ink-muted` for secondary lines and hints, `ink-faint` only for placeholders and uppercase group headings.
- `accent` (chart magenta) for: the primary button, the selected sidebar item's marker and label, links, the pending count in the dock, the focus ring (`focus`). Selected rows get `accent-soft` with `ink` text. Text on an accent fill is `on-accent`.
- `info` (chart blue) means "happens when you apply": `+ beim Anwenden`, `wird verlinkt`, the notice line after an action.
- `ok`, `warn`, `danger` only for status, each on its `-soft` ground as a pill or a notice. A destructive button is `danger` fill with `on-danger` text and is never the default button of a dialog.
- Code previews (TOML, JSON, diffs) sit on `code` with `code-ink`, keys in `code-key`, in both themes.
- Never hard-code a hex value in XAML. Every brush comes from a token resource (`AkInk`, `AkSurface`, …) so both themes stay in step.

## Type

Instrument Sans for the interface, JetBrains Mono for code; both are OFL and ship inside the app, so it looks the same on every platform.

- `display` once per page for its title. `title` for the selected item in a detail pane and for dialog titles. `section` for headings inside a page.
- `body` for everything else; `body-strong` for row titles and button labels. `small` for hints under fields and metadata lines.
- `eyebrow` (uppercase, tracked) for group headings in lists: `ÜBERALL`, `NUR IN AGENTEN`, a group name.
- `mono` for commands, arguments, paths, environment variable names and `vault:` references; `mono-small` for summaries under agent rows.
- Sentence case everywhere, including buttons and tabs. No title case, no all-caps outside `eyebrow`.

## Space and shape

- 4px grid: `space-1` … `space-7`. Page padding `space-5`; card padding `space-4`; gap between list and detail `space-4`.
- Controls are `control-height` (32px) tall with `radius-md`. Cards, the paste box, code blocks and dialogs use `radius-lg`. Pills and matrix cells use `radius-sm`; count badges `radius-full`.
- Focus: a 2px `focus` ring with a 2px gap on every focusable control. Never remove it.

## Layout

The window is three zones:

1. **Sidebar** (`sidebar-width`, `sidebar` ground): the mark and name on top, the task pages (Overview, MCP servers, Skills, Library, Agents, Secrets, Chats), then Settings at the bottom. The selected item has an `accent-soft` ground and a 3px `accent` bar at its left edge. Counts that need attention sit right-aligned as a `warn` badge.
2. **Page** (`ground`): a header row with the `display` title on the left and the page's actions on the right, the primary one as an accent button. List pages split into a list (`list-width`) and a detail pane on `surface`.
3. **Changes dock** (`dock-height`, under the page only): neutral when nothing waits ("Alle Agenten sind aktuell."); `accent-soft` with the count in `accent` when changes wait, with Undo, Review and Apply now.

Notices after an action appear as one line under the page header on `info-soft` (or `danger-soft` for errors) and close by themselves after a few seconds unless they are errors.

## Iconography

Glyphs, not an icon font: `✓ ≠ + – × ! ⋯ ↻ ✕` set in the sans. They always sit next to a word except for the overflow menu `⋯`, refresh `↻` and close `✕`, which carry a tooltip. No emoji in the interface; the old 🔒/🔓 in the vault state become words ("Gesperrt", "Entsperrt") with a `warn` or `ok` pill.

## Logo

The mark is a K whose stem is a keel with its bulb, in `accent`, the arms in `ink`, on a `ground` tile: [logo/agentkeel-mark.svg](logo/agentkeel-mark.svg). It stays legible from 16px (tray) to 256px (window icon); the app ships it as `Assets/agentkeel.png`, `.ico` and `.svg`.

## Writing

The app speaks plainly and precisely, in English and in German with "du". The full guide, with the glossary both languages share, is [Voice.md](Voice.md).

## Implementation notes

- Colour tokens become `Ak<Name>` brushes (`ink-muted` → `AkInkMuted`) in `Theme/Colors.axaml`, one dictionary per theme. Fluent's own control keys (`ButtonBackground`, `TextControlBorderBrush`, …) point at the same values there.
- Status colours that depend on data come from `Tones` (`src/AgentKeel.App/Tones.cs`): a view model picks a `Tone`, the view binds its `Background` and `Foreground`.
- Instrument Sans and JetBrains Mono (both SIL OFL 1.1, licences next to the files) are embedded under `src/AgentKeel.App/Assets/Fonts`. Instrument Sans ships as fixed Regular, Medium, SemiBold and Bold cuts made from the variable font at width 100.
- Screenshots: `build/screenshots.sh` builds an invented machine in a throw-away home and renders every picture here and in `docs/assets`, in English. Run it after a change that shows in them. Underneath, `AgentKeel --page <n> --theme dark|light [--open add|changes] --screenshot <file.png>` renders the window and quits; never point it at real agents.
