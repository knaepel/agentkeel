# Voice

Every text in the app exists twice, English and German, side by side in `L.cs` and `AddTexts.cs` (`L.T(english, german)`). Both versions are written, not translated: each reads as if it had been written in that language first.

## Tone

- **Factual and precise.** Say what is true and what happens next. No jokes, no exclamation marks, no "Oops".
- **Short sentences, active voice.** One idea per sentence. Subject first: "AgentKeel schreibt nicht in diesen Agenten."
- **German uses "du"**, lower case, and the imperative for instructions: "Wähl einen Ordner", "Entsperr den Tresor". English uses the plain imperative: "Choose a folder".
- **Name things the way the person sees them.** "Programm auf diesem Rechner", not "stdio"; the technical term may follow in brackets where people search for it: "Programm auf diesem Rechner (stdio)".
- **No apologies, no blame.** An error says what failed and what to do: "„github“ hat nicht geantwortet. Prüf Befehl, Argumente und Secrets."

## Patterns

| Where | Rule | English | German |
| --- | --- | --- | --- |
| Page title | The task, as a noun | MCP servers | MCP-Server |
| Primary button | Verb + object, says exactly what happens | Save and roll out | Speichern und ausrollen |
| Button that opens a dialog | Ends with "…" | New server… | Neuer Server… |
| Confirmation after an action | Past tense, names the thing, full stop | Saved github in the catalog. | github im Katalog gespeichert. |
| Status in a pill | Glyph + one or two words, lower case | ✓ up to date | ✓ aktuell |
| Hint under a field | One sentence, no "Please" | When should the agent use it? One sentence. | Wann soll der Agent ihn nutzen? Ein Satz. |
| Empty state | What is missing + the one action that fixes it | No vault yet. Create one to keep tokens out of the agents' files. | Noch kein Tresor. Leg einen an, damit Tokens nicht in den Dateien der Agenten stehen. |
| Destructive dialog | Title asks, text says the consequence, button repeats the verb | Delete github? · Delete | github löschen? · Löschen |
| Progress | Present continuous, ends with "…" | Testing servers… | Server werden getestet… |

German typography: quotation marks „…“, no space before "…", a non-breaking space in "z. B." English uses "…" with straight quotes in code, curly quotes in prose.

## Glossary

These words mean one thing each. Use them, and no synonyms.

| Concept | English | German | Never |
| --- | --- | --- | --- |
| The synced folder with servers, skills and secrets | catalog | Katalog | library (that is the Library page), repository |
| A folder under `mcp/` and `skills/` | group | Gruppe | scope (in the UI), category |
| The group that goes to every agent | Everywhere | Überall | common |
| Write the catalog into the agents | apply | anwenden | sync, push, übernehmen |
| Copy an agent's version into the catalog | take into catalog | in den Katalog holen | import, übernehmen |
| Replace an agent's version with the catalog's | overwrite with catalog | mit Katalog überschreiben | reset |
| Save a new server and apply it at once | roll out | ausrollen | deploy |
| The encrypted store for tokens | vault | Tresor | keychain (that is the OS store), safe |
| A password, token or key | secret | Secret | Geheimnis, credential |
| Coding agent such as Claude Code or Codex | agent | Agent | client, tool, IDE |
| Keeping an agent up to date | syncing | Abgleich | Synchronisierung |
| Files written before overwriting | backups | Sicherungen | Backups |
| A change that waits for Apply | pending change | Änderung (noch nicht in den Agenten) | Entwurf |

"Übernehmen" is not used anywhere: it reads in both directions.

## Before and after

| Today | Better | Why |
| --- | --- | --- |
| Braucht deine Aufmerksamkeit | Zu erledigen | Shorter, says what to do. |
| Nichts braucht deine Aufmerksamkeit. | Alles in Ordnung. Alle Agenten sind aktuell. | Says why nothing is listed. |
| 🔒 Auf diesem Rechner gesperrt | Gesperrt auf diesem Rechner | No emoji; the pill carries the state. |
| Übernehmen (clipboard) | Einsetzen | "Übernehmen" is banned; this puts text into the box. |
| In Scope | In Gruppe | "Scope" is a file-format word; the UI says group. |
| Entsperre ihn im Tab Tresor | Entsperr ihn unter Secrets | There is no Vault tab; the page is Secrets. |
| Neue Versionen übernehmen | Neue Versionen holen | Avoids "übernehmen". |
