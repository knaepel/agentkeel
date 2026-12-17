using AgentKeel.Core.Intake;

namespace AgentKeel.App;

/// <summary>Texts of the Add window and the discovery notice, in English and German (see <see cref="L"/>).</summary>
public static class LA
{
    private static string T(string english, string german) => L.T(english, german);

    public static string TrayAdd => T("Add MCP server or skill…", "MCP-Server oder Skill hinzufügen…");
    public static string AddButton => T("Add…", "Hinzufügen…");
    public static string AddTip => T("Paste an install command, snippet, link, URL, package or repository", "Installationsbefehl, Schnipsel, Link, URL, Paket oder Repo einfügen");
    public static string WindowTitle => T("AgentKeel · Add", "AgentKeel · Hinzufügen");
    public static string Heading => T("What would you like to add?", "Was möchtest du hinzufügen?");
    public static string Intro => T(
        "Paste what the instructions say, or drop a link, a file or a folder here. AgentKeel recognises the rest.",
        "Füge ein, was in der Anleitung steht, oder zieh einen Link, eine Datei oder einen Ordner hierher. AgentKeel erkennt den Rest.");
    public static string FromClipboard => T("Found in the clipboard:", "In der Zwischenablage erkannt:");
    public static string Use => T("Insert", "Einsetzen");
    public static string PasteLabel => T("Paste or drop here", "Einfügen oder hierher ziehen");
    public static string PastePlaceholder => T(
        "e.g.  claude mcp add --transport http docs https://mcp.example.com/mcp\nor    {\"mcpServers\": { … }}\nor    https://github.com/owner/skills",
        "z. B.  claude mcp add --transport http docs https://mcp.example.com/mcp\noder  {\"mcpServers\": { … }}\noder  https://github.com/owner/skills");
    public static string Recognises => T("Recognised", "Wird erkannt");
    public static string[] Formats => [
        "mcpServers JSON", T("VS Code & Cursor links", "VS-Code- & Cursor-Links"), "claude / codex / gemini mcp add", "Codex TOML",
        "npx · uvx · docker", T("Remote URL", "Remote-URL"), T("npm / PyPI package", "npm- / PyPI-Paket"), T("GitHub repository", "GitHub-Repo"),
        "npx skills add · gh skill install", "SKILL.md · .skill · Zip", T("Claude plugin", "Claude-Plugin"),
    ];
    public static string BrowseLibrary => T("Browse the library", "In der Bibliothek stöbern");

    // Library page
    public static string LibraryServers => T("MCP servers", "MCP-Server");
    public static string LibrarySkills => T("Skills", "Skills");
    public static string LibrarySearch => T("Search, e.g. browser, postgres, pdf", "Suchen, z. B. Browser, Postgres, PDF");
    public static string LibraryServersIntro => T(
        "Docker's curated MCP catalog, ready to browse. Searching also asks the official MCP Registry, which only matches names.",
        "Der kuratierte MCP-Katalog von Docker zum Stöbern. Die Suche fragt zusätzlich die offizielle MCP-Registry, die nur Namen vergleicht.");
    public static string LibrarySkillsIntro => T(
        "Well-known skill repositories. Searching asks skills.sh, a public skill directory.",
        "Bekannte Skill-Repositories. Die Suche fragt skills.sh, ein öffentliches Skill-Verzeichnis.");
    public static string AllCategories => T("All categories", "Alle Kategorien");
    public static string AddEntry => T("Add…", "Hinzufügen…");
    public static string Website => T("Website", "Website");
    public static string LibraryNothing => T("Nothing found.", "Nichts gefunden.");
    public static string LibraryUnreachable(string sources) => T($"Not reachable right now: {sources}.", $"Gerade nicht erreichbar: {sources}.");
    public static string LibrarySourceName(LibrarySource source) => source switch
    {
        LibrarySource.Registry => T("MCP Registry", "MCP-Registry"),
        LibrarySource.Docker => T("Docker catalog", "Docker-Katalog"),
        LibrarySource.SkillsSh => "skills.sh",
        _ => T("recommended", "empfohlen"),
    };
    public static string? Popularity(LibraryHit hit) => hit.Popularity <= 0 ? null : hit.Source == LibrarySource.Docker
        ? T($"{hit.Popularity:N0} pulls", $"{hit.Popularity:N0} Downloads")
        : T($"{hit.Popularity:N0} installs", $"{hit.Popularity:N0} Installationen");
    public static string EmptyForm => T("Empty form", "Leeres Formular");
    public static string NewSkill => T("Create a new skill", "Neuen Skill anlegen");
    public static string Back => T("Back", "Zurück");
    public static string Name => T("Name", "Name");
    public static string Scope => T("Group", "Gruppe");
    public static string Transport => T("Transport", "Transport");
    public static string CommandAndArgs => T("Command and arguments", "Befehl und Argumente");
    public static string Url => "URL";
    public static string Headers => T("Headers", "Header");
    public static string StillNeeded(int count) => count == 1 ? T("Still needed: 1 value", "Fehlt noch: 1 Wert") : T($"Still needed: {count} values", $"Fehlt noch: {count} Werte");
    public static string Optional => T("Optional values", "Optionale Werte");
    public static string TestRun => T("Test run", "Testlauf");
    public static string Test => T("Test", "Testen");
    public static string TestAgain => T("Test again", "Erneut testen");
    public static string Testing => T("Starting the server…", "Server wird gestartet…");
    public static string GoesTo => T("Goes to", "Geht an");
    public static string SaveOnly => T("Save only", "Nur speichern");
    public static string SaveAndRollOut => T("Save and roll out", "Speichern und ausrollen");
    public static string EditInForm => T("Open in the full form", "Im vollständigen Formular öffnen");
    public static string Looking => T("Looking it up…", "Wird nachgeschlagen…");
    public static string Nothing => T(
        "Nothing recognised yet. Paste an install command, a JSON or TOML snippet, an install link, a URL, a package or a repository.",
        "Noch nichts erkannt. Füge einen Installationsbefehl, ein JSON- oder TOML-Schnipsel, einen Install-Link, eine URL, ein Paket oder ein Repo ein.");
    public static string SeveralWays => T("Several ways to set it up were found:", "Mehrere Wege zum Einrichten gefunden:");
    public static string VaultLocked => T("The vault is locked. Unlock it so secrets go there.", "Der Tresor ist gesperrt. Entsperr ihn, damit Secrets dort landen.");
    public static string OpenVault => T("Open vault", "Tresor öffnen");
    public static string MissingValues(string names) => T($"Still missing: {names}", $"Fehlt noch: {names}");
    public static string BadName => T("Give the server a name of letters, digits and hyphens.", "Gib dem Server einen Namen aus Buchstaben, Ziffern und Bindestrichen.");
    public static string Exists(string scope) => T($"Exists in {scope}; saving replaces it.", $"Gibt es schon in {scope}; Speichern ersetzt ihn.");
    public static string Saved(string name) => T($"{name} saved in the catalog.", $"{name} im Katalog gespeichert.");

    public static string SlotHint(MissingValue missing, string server)
    {
        var found = missing.Found.Length == 0
            ? T("Empty in the snippet.", "Im Schnipsel leer.")
            : missing.Optional
                ? T($"Reads {missing.Found} from the environment if you leave it empty.", $"Liest {missing.Found} aus der Umgebung, wenn du es leer lässt.")
                : T($"Placeholder {missing.Found} recognised.", $"Platzhalter {missing.Found} erkannt.");
        return missing.Secret
            ? found + " " + T($"The value goes straight into the vault as vault:{server}/{missing.VaultName} and into no agent file.",
                $"Der Wert geht direkt in den Tresor als vault:{server}/{missing.VaultName} und landet in keiner Agent-Datei.")
            : found;
    }

    public static string NameHint(NameOrigin origin) => origin switch
    {
        NameOrigin.Package => T("from the package name", "aus dem Paketnamen abgeleitet"),
        NameOrigin.Image => T("from the image name", "aus dem Image-Namen abgeleitet"),
        NameOrigin.Host => T("from the address", "aus der Adresse abgeleitet"),
        NameOrigin.Command => T("from the command", "aus dem Befehl abgeleitet"),
        _ => T("from the snippet", "aus dem Schnipsel"),
    };

    public static string RecognisedAs(SnippetKind kind) => T("Recognised as ", "Erkannt als ") + Kind(kind);

    public static string Kind(SnippetKind kind) => kind switch
    {
        SnippetKind.McpServersJson => "mcpServers-JSON",
        SnippetKind.VsCodeJson => "VS Code mcp.json",
        SnippetKind.OpenCodeJson => T("OpenCode configuration", "OpenCode-Konfiguration"),
        SnippetKind.ZedJson => "Zed context_servers",
        SnippetKind.ServerEntryJson => T("server entry (JSON)", "Server-Eintrag (JSON)"),
        SnippetKind.CodexToml => "Codex config.toml",
        SnippetKind.CursorLink => T("Cursor install link", "Cursor-Installationslink"),
        SnippetKind.VsCodeLink => T("VS Code install link", "VS-Code-Installationslink"),
        SnippetKind.VisualStudioLink => T("Visual Studio install link", "Visual-Studio-Installationslink"),
        SnippetKind.LmStudioLink => T("LM Studio install link", "LM-Studio-Installationslink"),
        SnippetKind.KiroLink => T("Kiro install link", "Kiro-Installationslink"),
        SnippetKind.GooseLink => T("Goose install link", "Goose-Installationslink"),
        SnippetKind.CommandLine => T("launch line", "Startzeile"),
        SnippetKind.RemoteUrl => "Remote-URL",
        SnippetKind.Package => T("package", "Paket"),
        SnippetKind.RegistryEntry => T("MCP Registry entry", "MCP-Registry-Eintrag"),
        SnippetKind.Repository => T("repository", "Repository"),
        SnippetKind.SkillCommand => T("skill install command", "Skill-Installationsbefehl"),
        SnippetKind.SkillSource => T("skill source", "Skill-Quelle"),
        SnippetKind.SkillText => "SKILL.md",
        SnippetKind.InstallerCommand => T("installer command", "Installer-Befehl"),
        SnippetKind.LibraryEntry => T("library entry", "Bibliothekseintrag"),
        _ => Recognition.Describe(kind),
    };

    // Remote checks
    public static string ChecksTitle => T("AgentKeel checked", "AgentKeel hat nachgesehen");
    public static string CheckStreamable => T("Streamable HTTP", "Streamable HTTP");
    public static string CheckStreamableText => T("The server answers initialize.", "Der Server antwortet auf initialize.");
    public static string CheckSse => T("Legacy SSE", "Veraltetes SSE");
    public static string CheckSseText => T("Agents that only speak Streamable HTTP cannot use it.", "Agenten, die nur Streamable HTTP sprechen, können ihn nicht nutzen.");
    public static string CheckOAuth => T("Sign-in with OAuth", "Anmeldung per OAuth");
    public static string CheckOAuthText => T("401 with resource_metadata. You need no token: each agent signs in itself on first start.",
        "Antwort 401 mit resource_metadata. Du brauchst keinen Token: Jeder Agent meldet sich beim ersten Start selbst an.");
    public static string CheckToken => T("Token needed", "Token nötig");
    public static string CheckTokenText => T("The server wants credentials in a header.", "Der Server erwartet Zugangsdaten in einem Header.");
    public static string CheckOpen => T("No sign-in needed", "Keine Anmeldung nötig");
    public static string CheckUnknown => T("No answer yet", "Noch keine Antwort");
    public static string Checking => T("Asking the server…", "Server wird gefragt…");
    public static string CheckName => T("Name from the address", "Name aus der Adresse");

    // Targets
    public static string TargetConnectors => T("only through Connectors", "nur über Connectors");
    public static string TargetUnsupported => T("cannot run it", "kann ihn nicht ausführen");
    public static string TargetAfter(string note) => T($"then {note}", $"danach {note}");

    // Skills
    public static string SkillsFound(int count) => T($"{count} skills found", $"{count} Skills gefunden");
    public static string InScope => T("In group", "In Gruppe");
    public static string SelectAll => T("Select all", "Alle auswählen");
    public static string SelectNone => T("None", "Keine");
    public static string FromCommand => T("from the command", "aus dem Befehl");
    public static string SkillExists(string scope) => T($"Exists in {scope}. Adding it replaces that one (kept as a backup).", $"Gibt es schon in {scope}. Hinzufügen ersetzt ihn (als Sicherung aufbewahrt).");
    public static string OriginNote => T("Source and commit are remembered. 'Check for updates' shows new versions later.",
        "Herkunft und Commit werden gemerkt. 'Auf Updates prüfen' zeigt später neue Versionen.");
    public static string AddSkills(int count) => count == 1 ? T("Add and link 1 skill", "1 Skill hinzufügen und verlinken") : T($"Add and link {count} skills", $"{count} Skills hinzufügen und verlinken");
    public static string SkillsAdded(int count) => T($"{count} skills added and linked.", $"{count} Skills hinzugefügt und verlinkt.");
    public static string CheckUpdates => T("Check for updates", "Auf Updates prüfen");
    public static string AddSkill => T("Add skill…", "Skill hinzufügen…");

    // Discovery
    public static string DiscoveredTitle(string agent) => T($"New server in {agent}", $"Neuer Server in {agent}");
    public static string DiscoveredText(string server, string agent) => T(
        $"{server} was added directly in {agent}. Take it into the catalog and roll it out to all agents?",
        $"{server} wurde direkt in {agent} eingetragen. In den Katalog holen und an alle Agenten verteilen?");
    public static string RollOutEverywhere => T("Roll out everywhere", "Überall ausrollen");
    public static string OnlyIn(string agent) => T($"Only {agent}", $"Nur {agent}");
    public static string Ignore => T("Ignore", "Ignorieren");
    public static string FromSource => T("Add from a source…", "Aus Quelle hinzufügen…");
    public static string NoUpdates => T("No skill remembers a source yet. Skills added from a repository do.", "Noch kein Skill kennt seine Quelle. Aus einem Repo übernommene schon.");
    public static string UpdatesTitle => T("Skill updates", "Skill-Updates");
    public static string TakeUpdates => T("Get new versions", "Neue Versionen holen");
    public static string UpdatesTaken(int count) => T($"{count} skills updated; the previous versions are in the backups.", $"{count} Skills aktualisiert; die vorherigen Versionen liegen in den Sicherungen.");
    public static string AllUpToDate => T("All skills are up to date.", "Alle Skills sind aktuell.");
    public static string CheckingUpdates => T("Checking the sources…", "Quellen werden geprüft…");
    public static string MoreChanges => T("Saved. Other changes are pending too: review them, then apply.", "Gespeichert. Es stehen noch weitere Änderungen an: ansehen und dann anwenden.");

    // Design refresh
    public static string RecognisesHeading => T("RECOGNISED", "WIRD ERKANNT");
    public static string RollOutHint => T("Roll out writes the server into the agents right away.", "Ausrollen schreibt den Server sofort in die Agenten.");
    public static string InCatalog => T("In the catalog", "So steht er im Katalog");
}
