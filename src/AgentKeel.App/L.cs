using System.Globalization;

namespace AgentKeel.App;

/// <summary>
/// User-facing texts in English and German. German is used when the system language is German.
/// Kept in one place so the wording stays consistent and a resource file can replace it later.
/// Terms: catalog, group (a folder under mcp/ or skills/), apply (catalog → agents),
/// take into catalog (agent → catalog). "Übernehmen" is not used because it reads both ways.
/// </summary>
public static class L
{
    public static bool German { get; private set; } = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de";

    /// <summary>The languages a user can choose; the first follows the system.</summary>
    public static IReadOnlyList<string?> Languages { get; } = [null, "en", "de"];

    /// <summary>Sets the language from the settings before the first text is read; null follows the system.</summary>
    public static void Use(string? language)
    {
        if (language is "en" or "de")
        {
            German = language == "de";
        }
    }

    public static string T(string english, string german) => German ? german : english;

    // Navigation
    public static string NavOverview => T("Overview", "Übersicht");
    public static string NavServers => T("MCP servers", "MCP-Server");
    public static string NavSkills => T("Skills", "Skills");
    public static string NavLibrary => T("Library", "Bibliothek");
    public static string NavAgents => T("Agents", "Agenten");
    public static string NavSecrets => T("Secrets", "Secrets");
    public static string NavChats => "Chats";
    public static string NavSettings => T("Settings", "Einstellungen");
    public static string NavChanges => T("Changes", "Änderungen");

    // Shared buttons and words
    public static string Save => T("Save", "Speichern");
    public static string Cancel => T("Cancel", "Abbrechen");
    public static string Close => T("Close", "Schließen");
    public static string Delete => T("Delete…", "Löschen…");
    public static string Undo => T("Undo", "Rückgängig");
    public static string ChooseFolder => T("Choose folder…", "Ordner wählen…");
    public static string ShowInFolder => T("Show in folder", "Im Ordner zeigen");
    public static string OpenFile => T("Open file", "Datei öffnen");
    public static string ListView => T("List", "Liste");
    public static string MatrixView => T("Matrix", "Matrix");
    public static string Search => T("Search", "Suchen");
    public static string Everywhere => T("Everywhere", "Überall");
    public static string NotInCatalog => T("Only in agents", "Nur in Agenten");
    public static string TakeIntoCatalog => T("Take into catalog", "In Katalog holen");
    public static string Problems => T("Problems", "Probleme");
    public static string Group => T("Group", "Gruppe");
    public static string Name => T("Name", "Name");
    public static string Description => T("Description", "Beschreibung");

    public static string GroupTitle(string? scope) => scope switch
    {
        null => NotInCatalog,
        "common" => Everywhere,
        _ => scope,
    };

    public static string ProjectsOnlySuffix => T("projects only", "nur Projekte");

    // Changes bar and page
    public static string NothingPending => T("All agents are up to date.", "Alle Agenten sind aktuell.");
    public static string Pending(int changes, int conflicts) => T(
        (changes == 1 ? "1 change" : $"{changes} changes") + " not yet in the agents" + (conflicts switch { 0 => string.Empty, 1 => " · 1 conflict", _ => $" · {conflicts} conflicts" }),
        (changes == 1 ? "1 Änderung" : $"{changes} Änderungen") + " noch nicht in den Agenten" + (conflicts switch { 0 => string.Empty, 1 => " · 1 Konflikt", _ => $" · {conflicts} Konflikte" }));
    public static string SkillsBlocked(string error) => T($"Skills are not linked: {error}", $"Skills werden nicht verlinkt: {error}");
    public static string Review => T("Review…", "Ansehen…");
    public static string ApplyNow => T("Apply now", "Jetzt anwenden");
    public static string ChangesIntro => T(
        "This is what changes in the agents' files. Every file is backed up before it is written. A conflict means someone changed a server directly in an agent: take that version into the catalog, or overwrite it with the catalog.",
        "Das ändert sich in den Dateien der Agenten. Jede Datei wird vor dem Schreiben gesichert. Ein Konflikt heißt: Jemand hat einen Server direkt im Agenten geändert. Hol diese Version in den Katalog oder überschreib sie mit dem Katalog.");
    public static string WriteFiles(int files) => T($"Write {files} files", $"{files} Dateien schreiben");
    public static string OverwriteWithCatalog => T("Overwrite with catalog", "Mit Katalog überschreiben");
    public static string KeepForNow => T("Skip", "Überspringen");
    public static string WillOverwrite => T("will be overwritten", "wird überschrieben");
    public static string SkillLinks => T("Skill links", "Skill-Links");
    public static string ChangeAdd => T("new", "neu");
    public static string ChangeUpdate => T("changed", "geändert");
    public static string ChangeRemove => T("removed", "entfernt");
    public static string ConflictReason(Core.Sync.ConflictKind kind) => kind switch
    {
        Core.Sync.ConflictKind.ChangedInAgent => T("changed by hand in the agent", "im Agenten von Hand geändert"),
        Core.Sync.ConflictKind.RemovedButChanged => T("removed from the catalog, but changed by hand in the agent", "aus dem Katalog gelöscht, aber im Agenten von Hand geändert"),
        _ => T("the agent already has it, set up differently", "der Agent hat ihn schon, anders eingerichtet"),
    };
    public static string Wrote(int files, string? backups) => T(
        $"Wrote {files} files." + (backups is null ? string.Empty : $" Backups in {backups}."),
        $"{files} Dateien geschrieben." + (backups is null ? string.Empty : $" Sicherungen in {backups}."));
    public static string WroteWithErrors(int files, string errors) => T($"Wrote {files} files. Errors: {errors}", $"{files} Dateien geschrieben. Fehler: {errors}");
    public static string ProjectsOf(string scope, int count) => T($"Projects of {scope} ({count})", $"Projekte der Gruppe {scope} ({count})");

    // Overview
    public static string Catalog => T("Catalog", "Katalog");
    public static string CatalogSummary(int servers, int skills, int groups) => T(
        $"{servers} {(servers == 1 ? "server" : "servers")} · {skills} {(skills == 1 ? "skill" : "skills")} · {groups} {(groups == 1 ? "group" : "groups")}",
        $"{servers} Server · {skills} {(skills == 1 ? "Skill" : "Skills")} · {groups} {(groups == 1 ? "Gruppe" : "Gruppen")}");
    public static string NeedsAttention => T("To do", "Zu erledigen");
    public static string AllGood => T("All good. Nothing to do.", "Alles in Ordnung. Nichts zu erledigen.");
    public static string TestAll => T("Test all servers", "Alle Server testen");
    public static string TestAllConfirm => T(
        "This starts every server in the catalog once, the way an agent would. Servers started with npx or uvx may download packages first. Continue?",
        "Das startet jeden Server im Katalog einmal, so wie ein Agent es tut. Server, die mit npx oder uvx starten, laden dabei eventuell erst Pakete herunter. Fortfahren?");
    public static string TestAllStart => T("Start test", "Test starten");
    public static string Testing => T("Testing servers…", "Server werden getestet…");
    public static string TestedAll(int ok, int all) => T($"{ok} of {all} servers answered.", $"{ok} von {all} Servern haben geantwortet.");
    public static string Resolve => T("Resolve…", "Lösen…");
    public static string Show => T("Show", "Anzeigen");
    public static string Compare => T("Compare…", "Vergleichen…");
    public static string IssueConflict(string agent, string server, Core.Sync.ConflictKind kind) => T($"{agent}, \"{server}\": ", $"{agent}, „{server}“: ") + ConflictReason(kind);
    public static string IssueAgentError(string agent, string error) => T($"{agent} cannot be read: {error}", $"{agent} lässt sich nicht lesen: {error}");
    public static string IssueCatalogError(string error) => T($"Catalog file has an error: {error}", $"Katalog-Datei mit Fehler: {error}");
    public static string IssueConflictCopy(string file) => T($"Sync conflict copy in the catalog, merge it by hand: {file}", $"Konfliktkopie im Katalog, bitte von Hand zusammenführen: {file}");
    public static string IssueSkill(string skill, string message) => T($"Skill \"{skill}\": {message}", $"Skill „{skill}“: {message}");
    public static string IssueNoKeelRun => T("keel-run was not found: servers with secrets from the vault will not start.", "keel-run wurde nicht gefunden: Server mit Secrets aus dem Tresor starten nicht.");
    public static string IssueLocked(int servers) => T($"The vault is locked on this machine: {servers} servers will not start.", $"Der Tresor ist auf diesem Rechner gesperrt: {servers} Server starten so nicht.");
    public static string IssuePlain(int servers) => T($"Plain-text secrets in the catalog: {servers} servers", $"Secrets als Klartext im Katalog: {servers} Server");
    public static string IssueDuplicate(string a, string b) => T($"\"{a}\" and \"{b}\" look like the same server.", $"„{a}“ und „{b}“ sehen nach demselben Server aus.");
    public static string IssueTestFailed(string server, string error) => T($"\"{server}\" did not answer: {error}", $"„{server}“ hat nicht geantwortet: {error}");
    public static string IssueNoGroupFolder(string scope) => T($"Group \"{scope}\" has no project folder on this machine, so its servers and skills go nowhere.", $"Gruppe „{scope}“ hat auf diesem Rechner keinen Projektordner, ihre Server und Skills landen nirgends.");
    public static string IssueSecretMissing(string reference) => T($"{reference} is used but not in the vault.", $"{reference} wird benutzt, fehlt aber im Tresor.");
    public static string Unlock => T("Unlock…", "Entsperren…");
    public static string MoveToVault => T("Move to vault", "In Tresor verschieben");
    public static string ChoosePath => T("Choose path…", "Pfad wählen…");

    // First start
    public static string SetupTitle => T("Set up AgentKeel", "AgentKeel einrichten");
    public static string SetupStep1 => T("Choose the catalog folder", "Katalog-Ordner wählen");
    public static string SetupStep1Text => T(
        "The catalog holds your servers, skills and encrypted secrets. Put it in a folder that syncs between your machines (Nextcloud, Dropbox, Syncthing). An existing catalog is connected, an empty folder becomes a new one.",
        "Der Katalog enthält deine Server, Skills und verschlüsselten Secrets. Leg ihn in einen Ordner, der zwischen deinen Rechnern synchronisiert wird (Nextcloud, Dropbox, Syncthing). Ein vorhandener Katalog wird verbunden, ein leerer Ordner wird zum neuen Katalog.");
    public static string SetupStep2 => T("Bring in what your agents already have", "Holen, was deine Agenten schon haben");
    public static string SetupStep2Text => T("Nothing in the agents changes. Choose how servers are assigned:", "In den Agenten ändert sich nichts. Wähle, wie Server zugeteilt werden:");
    public static string SetupVault => T("Protect your tokens", "Tokens schützen");
    public static string SetupVaultText => T(
        "A vault encrypts the tokens your servers need, so they stay out of the agents' files and out of the synced catalog. Create it now and the next step puts every token it finds straight into it.",
        "Ein Tresor verschlüsselt die Tokens deiner Server. So stehen sie weder in den Dateien der Agenten noch lesbar im synchronisierten Katalog. Leg ihn jetzt an, dann landet im nächsten Schritt jedes gefundene Token direkt darin.");
    public static string SetupVaultLocked => T(
        "This catalog already has a vault. Unlock it on this machine with its passphrase or recovery code.",
        "Dieser Katalog hat schon einen Tresor. Entsperre ihn auf diesem Rechner mit der Passphrase oder dem Wiederherstellungscode.");
    public static string SetupVaultSkip => T("Continue without vault", "Ohne Tresor weiter");
    public static string SetupVaultSkipped => T("Skipped. You can create a vault later under Secrets.", "Übersprungen. Einen Tresor kannst du später unter Secrets anlegen.");
    public static string SetupImportText(int servers) => T(
        $"Your agents have {servers} servers. AgentKeel copies them into the catalog; nothing in the agents changes yet. Choose how they are assigned:",
        $"Deine Agenten haben {servers} Server. AgentKeel kopiert sie in den Katalog; in den Agenten ändert sich noch nichts. Wähle, wie sie zugeteilt werden:");
    public static string SetupImportDone(int servers) => T($"{servers} servers in the catalog.", $"{servers} Server im Katalog.");
    public static string SetupImportNothing => T("Your agents have no servers yet. Add the first one with Add… on the Overview.", "Deine Agenten haben noch keine Server. Den ersten fügst du in der Übersicht mit Hinzufügen… hinzu.");
    public static string SetupImportSkipped => T("Skipped. The Overview offers it again while the catalog is empty.", "Übersprungen. Die Übersicht bietet es wieder an, solange der Katalog leer ist.");
    public static string SetupSkip => T("Skip", "Überspringen");
    public static string SetupApply => T("Write the catalog into your agents", "Katalog in deine Agenten schreiben");
    public static string SetupApplyText => T(
        "You see every change before it is written, and AgentKeel keeps a backup of each file it changes.",
        "Du siehst jede Änderung, bevor sie geschrieben wird, und AgentKeel sichert jede Datei, die es ändert.");
    public static string SetupHide => T("Hide these steps", "Diese Schritte ausblenden");
    public static string ImportPreferOne => T("Prefer one agent…", "Einen Agenten bevorzugen…");
    public static string ImportPreferText => T(
        "Where two agents have the same server set up differently, this agent's version goes into the catalog.",
        "Haben zwei Agenten denselben Server unterschiedlich eingerichtet, kommt die Version dieses Agenten in den Katalog.");
    public static string CatalogOtherTitle => T("This folder holds other files", "In diesem Ordner liegen andere Dateien");
    public static string CatalogOtherText(string folder) => T(
        $"{folder} is not a catalog and not empty. A catalog adds the folders mcp, skills and instructions.",
        $"{folder} ist kein Katalog und nicht leer. Ein Katalog legt die Ordner mcp, skills und instructions an.");
    public static string CatalogOtherInside => T("Create a folder for the catalog inside it", "Darin einen Ordner für den Katalog anlegen");
    public static string CatalogOtherHere => T("Use this folder itself", "Diesen Ordner selbst verwenden");
    public static string CatalogOtherHereTip => T("The catalog folders are created next to the files already there.", "Die Katalog-Ordner entstehen neben den vorhandenen Dateien.");
    public static string CatalogCreated => T("Created a new catalog.", "Neuen Katalog angelegt.");
    public static string CatalogConnected(int servers) => T($"Connected the catalog with {servers} servers.", $"Katalog mit {servers} Servern verbunden.");
    public static string EmptyServers => T("No servers yet", "Noch keine Server");
    public static string EmptyServersText => T(
        "Paste a server from a README or an install command, or pick one from the Library. AgentKeel writes it into every agent.",
        "Füg einen Server aus einer README oder einen Installationsbefehl ein, oder wähl einen aus der Bibliothek. AgentKeel schreibt ihn in jeden Agenten.");
    public static string EmptySkills => T("No skills yet", "Noch keine Skills");
    public static string EmptySkillsText => T(
        "A skill is a folder with a SKILL.md. Skills in the catalog are linked into every agent that supports them.",
        "Ein Skill ist ein Ordner mit einer SKILL.md. Skills im Katalog werden in jeden Agenten verlinkt, der sie unterstützt.");
    public static string EmptySecrets => T("No secrets yet", "Noch keine Secrets");
    public static string EmptySecretsText => T(
        "When a server needs a token, it is stored here, encrypted, instead of in the agents' files.",
        "Braucht ein Server ein Token, liegt es verschlüsselt hier statt in den Dateien der Agenten.");
    public static string Language => T("Language", "Sprache");
    public static string LanguageSystem => T("System language", "Systemsprache");
    public static string LanguageHint => T("Takes effect the next time AgentKeel starts.", "Gilt ab dem nächsten Start von AgentKeel.");
    public static string Rename => T("Rename…", "Umbenennen…");
    public static string GroupRenameText => T(
        "Servers and skills stay in the group. Skill links move when you apply. On your other machines, choose the group's folder again.",
        "Server und Skills bleiben in der Gruppe. Die Skill-Links ziehen beim Anwenden um. Auf deinen anderen Rechnern wählst du den Ordner der Gruppe neu.");
    public static string GroupRenamed(string from, string to) => T($"Renamed {from} to {to}.", $"{from} in {to} umbenannt.");
    public static string GroupDeleteTitle(string group) => T($"Delete the group {group}?", $"Gruppe {group} löschen?");
    public static string GroupDeleteText => T("The group is empty. Its folders are removed from the catalog.", "Die Gruppe ist leer. Ihre Ordner werden aus dem Katalog entfernt.");
    public static string GroupDeleted(string group) => T($"Deleted the group {group}.", $"Gruppe {group} gelöscht.");
    public static string GroupNotEmpty(string group, int servers, int skills) => T(
        $"{group} still holds {servers} servers and {skills} skills. Move or delete them first.",
        $"{group} enthält noch {servers} Server und {skills} Skills. Verschieb oder lösch sie zuerst.");
    public static string Instructions => T("Note for agents", "Hinweis für Agenten");
    public static string InstructionsIntro => T(
        "AgentKeel keeps this text as a marked block in your agents' global instruction files (CLAUDE.md, AGENTS.md). Everything outside the block stays yours.",
        "AgentKeel hält diesen Text als markierten Block in den globalen Anweisungsdateien deiner Agenten (CLAUDE.md, AGENTS.md). Alles außerhalb des Blocks bleibt deins.");
    public static string InstructionsReset => T("Use the default text", "Standardtext verwenden");
    public static string InstructionsSaved => T("Saved. Apply to write it into your agents.", "Gespeichert. Wende an, um es in deine Agenten zu schreiben.");
    public static string IssueOnlyInAgents(int servers) => T(
        servers == 1
            ? "1 server exists only in your agents, not in the catalog. Take it into the catalog to share it."
            : $"{servers} servers exist only in your agents, not in the catalog. Take them into the catalog to share them.",
        servers == 1
            ? "1 Server ist nur in deinen Agenten, nicht im Katalog. Nimm ihn in den Katalog auf, um ihn zu teilen."
            : $"{servers} Server gibt es nur in deinen Agenten, nicht im Katalog. Nimm sie in den Katalog auf, um sie zu teilen.");
    public static string Uninstall => T("Remove AgentKeel", "AgentKeel entfernen");
    public static string UninstallHint => T(
        "Takes AgentKeel's servers, skill links and note out of your agents and removes its settings from this machine. The catalog stays.",
        "Nimmt die Server, Skill-Verknüpfungen und den Hinweis von AgentKeel aus deinen Agenten und entfernt seine Einstellungen von diesem Rechner. Der Katalog bleibt.");
    public static string UninstallButton => T("Remove from this machine…", "Von diesem Rechner entfernen…");
    public static string UninstallTitle => T("Remove AgentKeel from this machine?", "AgentKeel von diesem Rechner entfernen?");
    public static string UninstallText => T(
        "Your agents lose the servers and skills AgentKeel gave them; servers that start through keel-run would stop working anyway. What you changed by hand in an agent stays. The vault key and AgentKeel's settings on this machine are removed.\n\nThe catalog folder stays, and so do the backups of your agent files.",
        "Deine Agenten verlieren die Server und Skills, die AgentKeel ihnen gegeben hat; Server, die über keel-run starten, würden ohnehin nicht mehr laufen. Was du in einem Agenten von Hand geändert hast, bleibt. Der Tresor-Schlüssel und die Einstellungen von AgentKeel auf diesem Rechner werden entfernt.\n\nDer Katalog-Ordner bleibt, ebenso die Sicherungen deiner Agenten-Dateien.");
    public static string UninstallConfirm => T("Remove", "Entfernen");
    public static string UninstallDoneTitle => T("AgentKeel is removed from this machine", "AgentKeel ist von diesem Rechner entfernt");
    public static string UninstallKept(string catalog, string backups) => T(
        $"The catalog stays in {catalog}; other machines use it. The backups of your agent files stay in {backups}. They may hold tokens, so delete them once you no longer need them.",
        $"Der Katalog bleibt in {catalog}; andere Rechner nutzen ihn. Die Sicherungen deiner Agenten-Dateien bleiben in {backups}. Sie können Tokens enthalten, lösche sie also, sobald du sie nicht mehr brauchst.");
    public static string UninstallDeleteApp => T(
        "To finish, quit and delete the AgentKeel program itself.",
        "Zum Abschluss: beenden und das Programm AgentKeel selbst löschen.");
    public static string QuitApp => T("Quit AgentKeel", "AgentKeel beenden");
    public static string QuitHint => T(
        "Closing the window keeps AgentKeel running in the background, so it can follow changes to the catalog.",
        "Beim Schließen des Fensters läuft AgentKeel im Hintergrund weiter, damit es Änderungen am Katalog folgen kann.");
    public static string ImportKeep => T("Keep each agent as it is", "Jeden Agenten so lassen, wie er ist");
    public static string ImportEverywhere => T("Every server to every agent", "Jeden Server an alle Agenten");
    public static string ImportPrefer => T("Prefer this agent's versions:", "Versionen dieses Agenten bevorzugen:");
    public static string ImportPlainTitle => T("Tokens would be copied as plain text", "Tokens würden als Klartext kopiert");
    public static string ImportPlainText(int servers) => T(
        $"{servers} servers hold tokens. Without an unlocked vault they are written as plain text into the catalog folder, which syncs to your other machines.",
        $"{servers} Server enthalten Tokens. Ohne entsperrten Tresor stehen sie als Klartext im Katalog-Ordner, der mit deinen anderen Rechnern synchronisiert wird.");
    public static string ImportPlainVaultTip => T("Then start the import again: tokens go straight into the vault.", "Starte danach den Import erneut: Tokens landen direkt im Tresor.");
    public static string ImportPlainAnyway => T("Import as plain text", "Als Klartext importieren");
    public static string ImportPlainAnywayTip => T("You can move the tokens into a vault later under Secrets.", "Du kannst die Tokens später unter Secrets in einen Tresor verschieben.");
    public static string SetupStep3Text => T("Create a vault under Secrets to keep tokens out of the agents' files.", "Leg unter Secrets einen Tresor an, damit Tokens nicht mehr in den Dateien der Agenten stehen.");
    public static string Imported(int count) => T($"Added {count} servers to the catalog.", $"{count} Server in den Katalog aufgenommen.");

    // Servers
    public static string NewServer => T("New server…", "Neuer Server…");
    public static string NewServerTitle => T("New server", "Neuer Server");
    public static string NewServerText => T("How does the server run?", "Wie läuft der Server?");
    public static string KindProgram => T("Program on this computer", "Programm auf diesem Rechner");
    public static string KindProgramTip => T("Started by the agent, e.g. npx, uvx, docker (stdio)", "Wird vom Agenten gestartet, z. B. npx, uvx, docker (stdio)");
    public static string KindRemote => T("Address on the network", "Adresse im Netz");
    public static string KindRemoteTip => T("A URL, with a token or OAuth sign-in (HTTP)", "Eine URL, mit Token oder OAuth-Anmeldung (HTTP)");
    public static string KindFromAgent => T("Servers that are only in an agent are listed under \"Only in agents\"; take them into the catalog there.", "Server, die nur in einem Agenten stehen, findest du unter „Nur in Agenten“ und holst sie dort in den Katalog.");
    public static string TabSettings => T("Settings", "Einstellungen");
    public static string TabAgents => T("Agents", "Agenten");
    public static string TabTest => T("Test", "Test");
    public static string Type => T("Type", "Art");
    public static string TypeStdio => T("Program on this computer (stdio)", "Programm auf diesem Rechner (stdio)");
    public static string TypeHttp => T("Address on the network (HTTP)", "Adresse im Netz (HTTP)");
    public static string TypeSse => T("Address on the network, legacy (SSE)", "Adresse im Netz, alt (SSE)");
    public static string Command => T("Command", "Befehl");
    public static string Arguments => T("Arguments, one per line", "Argumente, eins pro Zeile");
    public static string Environment => T("Environment variables", "Umgebungsvariablen");
    public static string Url => T("URL", "URL");
    public static string Headers => T("Headers", "Header");
    public static string AddRow => T("+ Add", "+ Hinzufügen");
    public static string AddToken => T("+ Token header", "+ Token-Header");
    public static string Secret => T("Secret", "Geheim");
    public static string SecretTip => T("Stored encrypted in the vault; agents get it through keel-run.", "Wird verschlüsselt im Tresor gespeichert; Agenten bekommen ihn über keel-run.");
    public static string InVaultPlaceholder => T("in the vault (leave empty to keep it)", "im Tresor (leer lassen, um ihn zu behalten)");
    public static string ShowValues => T("Show values", "Werte anzeigen");
    public static string SignIn => T("Sign-in", "Anmeldung");
    public static string SignInNone => T("None or token in a header", "Keine oder Token im Header");
    public static string SignInOAuth => T("OAuth, the agent signs in", "OAuth, der Agent meldet sich an");
    public static string OAuthHint => T(
        "The agent opens the browser and keeps the token itself. Some servers refuse automatic client registration: then enter the client registered there. Only Claude Code and Codex get it; other agents register themselves and may fail to sign in.",
        "Der Agent öffnet den Browser und behält das Token selbst. Manche Server verweigern die automatische Client-Registrierung: Dann trag den dort registrierten Client ein. Nur Claude Code und Codex bekommen ihn; andere Agenten registrieren sich selbst und scheitern dann eventuell bei der Anmeldung.");
    public static string OAuthClientId => T("Fixed client ID (optional)", "Feste Client-ID (optional)");
    public static string OAuthCallbackPort => T("Callback port (optional)", "Callback-Port (optional)");
    public static string Enabled => T("Switched on in the agents", "In den Agenten eingeschaltet");
    public static string EnabledTip => T("Off: the server stays in the agents' files, but switched off.", "Aus: Der Server bleibt in den Dateien der Agenten, aber ausgeschaltet.");
    public static string Saved(string name) => T($"Saved {name} in the catalog.", $"{name} im Katalog gespeichert.");
    public static string NameInvalid => T("Give the server a name that works as a file name.", "Gib dem Server einen Namen, der als Dateiname taugt.");
    public static string NameTaken(string name, string scope) => T($"A server named \"{name}\" already exists in {scope}.", $"Ein Server „{name}“ existiert schon in {scope}.");
    public static string PortInvalid => T("The callback port needs a client ID and a number from 1 to 65535.", "Der Callback-Port braucht eine Client-ID und eine Zahl von 1 bis 65535.");
    public static string VaultNeeded => T("Unlock the vault under Secrets first, or untick \"Secret\".", "Entsperre zuerst den Tresor unter Secrets oder nimm den Haken bei „Geheim“ raus.");
    public static string MoveHint(string scope, string? folder) => scope == "common"
        ? T("Goes to every agent.", "Geht an alle Agenten.")
        : folder is null
            ? T($"Group {scope} goes to projects only, and has no folder on this machine.", $"Gruppe {scope} geht nur an Projekte und hat auf diesem Rechner keinen Ordner.")
            : T($"Group {scope}: only in projects under {folder}.", $"Gruppe {scope}: nur in Projekten unter {folder}.");
    public static string Duplicate => T("Duplicate", "Duplizieren");
    public static string DeleteNamed(string name) => T($"Delete \"{name}\"…", $"„{name}“ löschen…");
    public static string DeleteServerTitle(string name) => T($"Delete {name}?", $"{name} löschen?");
    public static string DeleteServerText(string agents) => agents.Length == 0
        ? T("The catalog file is moved into the backups. No agent has the server right now.", "Die Katalog-Datei wird in die Sicherungen verschoben. Kein Agent hat den Server gerade.")
        : T($"The catalog file is moved into the backups. When you apply, the server is removed from: {agents}.", $"Die Katalog-Datei wird in die Sicherungen verschoben. Beim Anwenden wird der Server entfernt aus: {agents}.");
    public static string Deleted(string name) => T($"Deleted {name} from the catalog.", $"{name} aus dem Katalog gelöscht.");
    public static string AgentColumn => T("Agent", "Agent");
    public static string StateColumn => T("State", "Stand");
    public static string WhyColumn => T("Why", "Warum");
    public static string TurnOn => T("Turn on", "Einschalten");
    public static string TurnOff => T("Turn off", "Ausschalten");
    public static string ShowDifferences => T("Differences", "Unterschiede");
    public static string TurnedOn(string server, string agent) => T($"{server} goes to {agent} when you apply.", $"{server} kommt beim Anwenden zu {agent}.");
    public static string TurnedOff(string server, string agent) => T($"{server} leaves {agent} when you apply.", $"{server} wird beim Anwenden aus {agent} entfernt.");
    public static string TookIntoCatalog(string server, string agent) => T($"The catalog now uses {agent}'s version of {server}.", $"Der Katalog nutzt jetzt die Version von {server} aus {agent}.");
    public static string Undone => T("Undone.", "Rückgängig gemacht.");

    public static string StateText(Core.Matrix.CellState state) => state switch
    {
        Core.Matrix.CellState.Match => T("✓ up to date", "✓ aktuell"),
        Core.Matrix.CellState.Differs => T("≠ differs", "≠ weicht ab"),
        Core.Matrix.CellState.Missing => T("+ when you apply", "+ beim Anwenden"),
        Core.Matrix.CellState.Disabled => T("off in the agent", "im Agenten aus"),
        Core.Matrix.CellState.Excluded => T("– off", "– aus"),
        Core.Matrix.CellState.Projects => T("in projects", "in Projekten"),
        _ => T("× not possible", "× geht nicht"),
    };

    public static string StateTip(Core.Matrix.CellState state) => state switch
    {
        Core.Matrix.CellState.Match => T("The agent has the server exactly as in the catalog.", "Der Agent hat den Server genau wie im Katalog."),
        Core.Matrix.CellState.Differs => T("The agent has the server, set up differently. Select the server and open Agents to compare.", "Der Agent hat den Server, aber anders eingerichtet. Server wählen und unter Agenten vergleichen."),
        Core.Matrix.CellState.Missing => T("Meant for the agent; written when you apply.", "Für den Agenten vorgesehen; wird beim Anwenden eingetragen."),
        Core.Matrix.CellState.Disabled => T("The agent has the server but switched off.", "Der Agent hat den Server, aber ausgeschaltet."),
        Core.Matrix.CellState.Excluded => T("You turned the server off for this agent. Click to turn it on.", "Du hast den Server für diesen Agenten ausgeschaltet. Klicken zum Einschalten."),
        Core.Matrix.CellState.Projects => T("The server's group goes to the projects in its folder, not to the agent's own file.", "Die Gruppe des Servers geht an die Projekte in ihrem Ordner, nicht in die Datei des Agenten."),
        _ => T("The agent cannot use this kind of server, e.g. Claude Desktop takes only local servers.", "Der Agent kann diese Art Server nicht nutzen, z. B. nimmt Claude Desktop nur lokale Server."),
    };

    public static string Reason(Core.Catalog.ServerAssignment assignment, string scope) => assignment switch
    {
        Core.Catalog.ServerAssignment.Gets => string.Empty,
        Core.Catalog.ServerAssignment.AgentNotSynced => T("AgentKeel does not write to this agent (Agents)", "AgentKeel schreibt nicht in diesen Agenten (Agenten)"),
        Core.Catalog.ServerAssignment.Excluded => T("turned off by you", "von dir ausgeschaltet"),
        Core.Catalog.ServerAssignment.NotIncluded => T("only meant for other agents", "nur für andere Agenten vorgesehen"),
        Core.Catalog.ServerAssignment.Unsupported => T("the agent cannot use this kind of server", "der Agent kann diese Art Server nicht nutzen"),
        Core.Catalog.ServerAssignment.ProjectsOnly => T($"group {scope}: only in its projects", $"Gruppe {scope}: nur in ihren Projekten"),
        _ => T($"group {scope} has no folder on this machine (Settings)", $"Gruppe {scope} hat auf diesem Rechner keinen Ordner (Einstellungen)"),
    };

    public static string NoClientInAgent => T("fixed client ID missing in the agent", "feste Client-ID fehlt im Agenten");

    // Test
    public static string TestNow => T("Test now", "Jetzt testen");
    public static string TestIntro => T("Starts the server once the way an agent would and asks for its tools.", "Startet den Server einmal so wie ein Agent und fragt nach seinen Tools.");
    public static string TestOk(int tools, int tokens, double ms) => T($"Answered in {ms:0} ms with {tools} tools (about {tokens} tokens per prompt).", $"Antwort nach {ms:0} ms mit {tools} Tools (etwa {tokens} Tokens pro Prompt).");
    public static string TestHint(Core.Doctor.DoctorStatus status) => status switch
    {
        Core.Doctor.DoctorStatus.NeedsAuth => T("The server wants a sign-in. For OAuth servers that is normal: the agent signs in itself. If an agent fails to sign in, check the fixed client ID, then sign in again in the agent.", "Der Server will eine Anmeldung. Bei OAuth-Servern ist das normal: Der Agent meldet sich selbst an. Scheitert die Anmeldung im Agenten, prüf die feste Client-ID und meld dich im Agenten neu an."),
        Core.Doctor.DoctorStatus.NeedsVault => T("The server uses secrets from the vault. Unlock it under Secrets.", "Der Server nutzt Secrets aus dem Tresor. Entsperr ihn unter Secrets."),
        Core.Doctor.DoctorStatus.Timeout => T("No answer in time. A first start may download packages; try again.", "Keine Antwort in der Zeit. Ein erster Start lädt eventuell Pakete; versuch es noch einmal."),
        Core.Doctor.DoctorStatus.Unsupported => T("This kind of server cannot be tested.", "Diese Art Server lässt sich nicht testen."),
        _ => T("Check the command, the arguments and the secrets.", "Prüf Befehl, Argumente und Secrets."),
    };

    // Skills
    public static string NewSkill => T("New skill…", "Neuer Skill…");
    public static string NewSkillTitle => T("New skill", "Neuer Skill");
    public static string SkillNameInvalid => T("Use lowercase letters, digits and single hyphens, at most 64 characters.", "Nur Kleinbuchstaben, Ziffern und einzelne Bindestriche, höchstens 64 Zeichen.");
    public static string SkillNameTaken(string name) => T($"A skill named \"{name}\" already exists.", $"Einen Skill „{name}“ gibt es schon.");
    public static string SkillDescriptionMissing => T("Describe in one sentence when the agent should use the skill.", "Beschreib in einem Satz, wann der Agent den Skill nutzen soll.");
    public static string SkillNameHint => T("lowercase letters, digits and hyphens", "Kleinbuchstaben, Ziffern und Bindestriche");
    public static string SkillDescriptionHint => T("When should the agent use it? One sentence.", "Wann soll der Agent ihn nutzen? Ein Satz.");
    public static string MoveToGroup => T("Move to group…", "In Gruppe verschieben…");
    public static string OpenSkillFile => T("Open SKILL.md", "SKILL.md öffnen");
    public static string SkillLinkedIn(int count) => T($"Linked in {count} places after applying", $"Nach dem Anwenden an {count} Stellen verlinkt");
    public static string SkillSeenBy => T("Seen by", "Gesehen von");
    public static string SkillScopeHint(string? folder) => folder is null
        ? T("Every agent, everywhere.", "Alle Agenten, überall.")
        : T($"Only in projects under {folder}.", $"Nur in Projekten unter {folder}.");
    public static string SkillDeleteTitle(string name) => T($"Delete {name}?", $"{name} löschen?");
    public static string SkillDeleteText => T("The skill folder is moved into the backups. Its links are removed when you apply.", "Der Skill-Ordner wird in die Sicherungen verschoben. Seine Links werden beim Anwenden entfernt.");
    public static string SkillLocalText => T("This skill exists only in an agent's folder on this machine. Take it into the catalog to share it with every agent and machine.", "Diesen Skill gibt es nur im Ordner eines Agenten auf diesem Rechner. Hol ihn in den Katalog, um ihn mit allen Agenten und Rechnern zu teilen.");
    public static string SkillCellLinked => T("✓ linked", "✓ verlinkt");
    public static string SkillCellRepos => T("in projects", "in Projekten");
    public static string SkillCellCopy => T("old copy", "alte Kopie");
    public static string SkillCellMissing => T("+ when you apply", "+ beim Anwenden");
    public static string SkillCellLocal => T("local only", "nur lokal");
    public static string SkillCellCopyTip => T("An old copy instead of a link. Applying backs it up and replaces it with a link.", "Eine alte Kopie statt eines Links. Beim Anwenden wird sie gesichert und durch einen Link ersetzt.");
    public static string SkillCellMissingTip => T("Not linked yet; linked when you apply.", "Noch nicht verlinkt; wird beim Anwenden verlinkt.");
    public static string SkillCellReposTip => T("Only inside this group's folder, in every repository there.", "Nur im Ordner dieser Gruppe, dort in jedem Repo.");
    public static string SkillCellLinkedTip => T("The agent sees this skill everywhere.", "Der Agent sieht diesen Skill überall.");
    public static string SkillCellLocalTip => T("Exists only on this machine, not in the catalog.", "Gibt es nur auf diesem Rechner, nicht im Katalog.");
    public static string SkillCreated(string name) => T($"Created {name}. Edit its SKILL.md, then apply to link it.", $"{name} angelegt. SKILL.md bearbeiten, dann anwenden, um ihn zu verlinken.");
    public static string SkillMoved(string name, string scope) => T($"Moved {name} to {scope}.", $"{name} nach {scope} verschoben.");

    // Agents
    public static string AgentsIntro => T(
        "AgentKeel keeps the core agents up to date until you stop syncing one; then it leaves that agent's servers, skills and note alone. Further programs that can use MCP are shown once installed; AgentKeel writes to them only after you start syncing them.",
        "Die Kern-Agenten hält AgentKeel aktuell, bis du den Abgleich für einen ausschaltest; dann lässt es dessen Server, Skills und Notiz in Ruhe. Weitere Programme mit MCP erscheinen, sobald sie installiert sind; AgentKeel schreibt erst hinein, wenn du den Abgleich einschaltest.");
    public static string AgentSynced => T("✓ kept up to date", "✓ wird abgeglichen");
    public static string AgentInstalled => T("installed, not synced", "installiert, nicht abgeglichen");
    public static string AgentMissing => T("not installed", "nicht installiert");
    public static string AgentNoFile => T("installed, no file yet", "installiert, noch keine Datei");
    public static string StartSyncing => T("Start syncing", "Abgleich einschalten");
    public static string StopSyncing => T("Stop syncing", "Abgleich ausschalten");
    public static string AgentCounts(int servers) => T($"{servers} servers", $"{servers} Server");
    public static string AgentGets => T("gets it", "bekommt ihn");
    public static string ShowBackups => T("Show backups", "Sicherungen zeigen");

    // Secrets
    public static string SecretsIntro => T(
        "Passwords and tokens are stored encrypted in the catalog. Agents never see them: servers that need them start through keel-run, which reads them with the key kept on this machine.",
        "Passwörter und Tokens liegen verschlüsselt im Katalog. Die Agenten sehen sie nie: Server, die sie brauchen, starten über keel-run, das sie mit dem Schlüssel liest, der auf diesem Rechner liegt.");
    public static string VaultNone => T("No vault yet.", "Noch kein Tresor.");
    public static string VaultLocked => T("Locked on this machine", "Auf diesem Rechner gesperrt");
    public static string VaultUnlocked => T("Unlocked on this machine", "Auf diesem Rechner entsperrt");
    public static string CreateVault => T("Create vault…", "Tresor anlegen…");
    public static string Lock => T("Lock", "Sperren");
    public static string ChangePassphrase => T("Change passphrase…", "Passphrase ändern…");
    public static string Passphrase => T("Passphrase", "Passphrase");
    public static string PassphraseOrCode => T("Passphrase or recovery code", "Passphrase oder Wiederherstellungscode");
    public static string NewPassphrase => T("New passphrase (at least 8 characters)", "Neue Passphrase (mindestens 8 Zeichen)");
    public static string RepeatPassphrase => T("Repeat the passphrase", "Passphrase wiederholen");
    public static string PassphrasesDiffer => T("The passphrases do not match.", "Die Passphrasen stimmen nicht überein.");
    public static string RecoveryTitle => T("Write down the recovery code", "Wiederherstellungscode notieren");
    public static string RecoveryText => T("It unlocks the vault if you forget the passphrase. It is shown only now.", "Er entsperrt den Tresor, wenn du die Passphrase vergisst. Er wird nur jetzt angezeigt.");
    public static string RecoveryTextLocked => T(
        $"{RecoveryText}\n\nThis machine has no keychain; the next step asks where the key is kept.",
        $"{RecoveryText}\n\nDieser Rechner hat keinen Schlüsselbund; der nächste Schritt fragt, wo der Schlüssel liegen soll.");
    public static string KeyFileTitle => T("This machine has no keychain", "Dieser Rechner hat keinen Schlüsselbund");
    public static string KeyFileText(string reason) => T(
        $"{reason}\n\nAgentKeel can keep the vault key in a file only your user account can read. Your servers then start without asking, as with a keychain. Any program running as you can read that file; a keychain protects the key better. Locking the vault removes the file.",
        $"{reason}\n\nAgentKeel kann den Tresor-Schlüssel in einer Datei ablegen, die nur dein Benutzerkonto lesen kann. Deine Server starten dann ohne Rückfrage, wie mit einem Schlüsselbund. Jedes Programm, das unter deinem Konto läuft, kann diese Datei lesen; ein Schlüsselbund schützt den Schlüssel besser. Beim Sperren des Tresors wird die Datei entfernt.");
    public static string KeyFileConfirm => T("Keep the key in a file", "Schlüssel in einer Datei ablegen");
    public static string UnlockedKeyFile => T("Unlocked. The key is kept in a file only you can read.", "Entsperrt. Der Schlüssel liegt in einer Datei, die nur du lesen kannst.");
    public static string RecoveryDone => T("I have written it down", "Ich habe ihn notiert");
    public static string Unlocked => T("Unlocked. The key is kept in this machine's keychain.", "Entsperrt. Der Schlüssel liegt im Schlüsselbund dieses Rechners.");
    public static string Locked => T("Locked. Servers with vault secrets start again after unlocking.", "Gesperrt. Server mit Secrets aus dem Tresor starten erst nach dem Entsperren wieder.");
    public static string PassphraseChanged => T("Passphrase changed.", "Passphrase geändert.");
    public static string SecretServer => T("Server", "Server");
    public static string SecretName => T("Name", "Name");
    public static string SecretUsedBy => T("Used by", "Benutzt von");
    public static string Replace => T("Replace…", "Ersetzen…");
    public static string SetValue => T("Set…", "Setzen…");
    public static string NotUsed => T("not used by any server", "von keinem Server benutzt");
    public static string MissingInVault => T("! missing", "! fehlt");
    public static string NewValue => T("New value", "Neuer Wert");
    public static string SecretSaved(string reference) => T($"Saved {reference}.", $"{reference} gespeichert.");
    public static string SecretDeleteTitle(string reference) => T($"Delete {reference}?", $"{reference} löschen?");
    public static string SecretDeleteText(string users) => users.Length == 0
        ? T("No server uses it. This cannot be undone.", "Kein Server benutzt ihn. Das lässt sich nicht rückgängig machen.")
        : T($"Still used by {users}; those servers will fail to start. This cannot be undone.", $"Noch benutzt von {users}; diese Server starten dann nicht mehr. Das lässt sich nicht rückgängig machen.");
    public static string SecretDeleted(string reference) => T($"Deleted {reference}.", $"{reference} gelöscht.");
    public static string Moved(int servers) => T($"Moved the secrets of {servers} servers into the vault. Apply to switch the agents to keel-run.", $"Secrets von {servers} Servern in den Tresor verschoben. Anwenden, um die Agenten auf keel-run umzustellen.");
    public static string Field(Core.Vault.SecretField field, string key) => field switch
    {
        Core.Vault.SecretField.Environment => T($"variable {key}", $"Variable {key}"),
        Core.Vault.SecretField.Header => T($"header {key}", $"Header {key}"),
        Core.Vault.SecretField.Argument => T($"argument {key}", $"Argument {key}"),
        _ => "URL",
    };

    // Settings
    public static string CatalogFolderHint => T("Put the catalog in a synced folder such as Nextcloud to share it between machines.", "Leg den Katalog in einen synchronisierten Ordner wie Nextcloud, um ihn zwischen Rechnern zu teilen.");
    public static string ChooseOtherFolder => T("Choose another folder…", "Anderen Ordner wählen…");
    public static string Groups => T("Groups", "Gruppen");
    public static string GroupsIntro => T(
        "A group is a folder under mcp/ and skills/. \"Everywhere\" goes to every agent. Any other group either goes to every agent too (it only sorts), or only to the projects in its folder on this machine.",
        "Eine Gruppe ist ein Ordner unter mcp/ und skills/. „Überall“ geht an alle Agenten. Jede andere Gruppe geht entweder auch an alle Agenten (sie sortiert nur) oder nur an die Projekte in ihrem Ordner auf diesem Rechner.");
    public static string GroupAllAgents => T("all agents", "alle Agenten");
    public static string GroupProjectsOnly => T("projects in its folder", "Projekte in ihrem Ordner");
    public static string NoFolder => T("no folder on this machine", "kein Ordner auf diesem Rechner");
    public static string RemoveFolder => T("Remove folder", "Ordner entfernen");
    public static string NewGroup => T("New group…", "Neue Gruppe…");
    public static string GroupNameInvalid => T("A group needs a folder name other than 'common'.", "Eine Gruppe braucht einen Ordnernamen, nicht 'common'.");
    public static string Automation => T("Automation", "Automatik");
    public static string AutoApply => T("Apply catalog changes from other machines automatically", "Katalog-Änderungen von anderen Rechnern automatisch anwenden");
    public static string AutoLink => T("Link skills and project servers into new repositories automatically", "Skills und Projekt-Server automatisch in neue Repos verlinken");
    public static string Autostart => T("Start AgentKeel in the tray when I log in", "AgentKeel beim Anmelden im Tray starten");
    public static string Updates => T("Version", "Version");
    public static string VersionInstalled(string version) => T($"AgentKeel {version}", $"AgentKeel {version}");
    public static string VersionFromSource => T("built from source", "aus dem Quellcode gebaut");
    public static string Version(Version version) => T($"Version {version}", $"Version {version}");
    public static string CheckUpdates => T("Look for a new version once a day", "Einmal am Tag nach einer neuen Version sehen");
    public static string CheckUpdatesHint => T(
        "AgentKeel reads the list of releases on GitHub. Nothing about this machine or your catalog is sent.",
        "AgentKeel liest die Liste der Releases bei GitHub. Über diesen Rechner oder deinen Katalog wird nichts gesendet.");
    public static string CheckUpdatesNow => T("Check now", "Jetzt prüfen");
    public static string WhatsNew => T("What's new…", "Was ist neu…");
    public static string UpdateAvailable(Version version) => T($"AgentKeel {version} is available", $"AgentKeel {version} ist verfügbar");
    public static string UpdateInstalled(string version) => T($"Installed: {version}", $"Installiert: {version}");
    public static string UpdateNone => T("This is the newest version.", "Das ist die neueste Version.");
    public static string UpdateNoNotes => T("No release notes.", "Keine Release-Notes.");
    public static string UpdateDownload => T("Open download page", "Download-Seite öffnen");
    public static string UpdateCheckFailed(string reason) => T($"Could not look for a new version: {reason}", $"Konnte nicht nach einer neuen Version sehen: {reason}");
    public static string Advanced => T("Advanced", "Erweitert");
    public static string KeelRunPath => T("Path to keel-run", "Pfad zu keel-run");
    public static string KeelRunPlaceholder => T("empty: the copy next to AgentKeel", "leer: die Kopie neben AgentKeel");
    public static string KeelRunFound(string path) => T($"Found: {path}", $"Gefunden: {path}");
    public static string KeelRunMissing => T("Not found. Servers with vault secrets will not start.", "Nicht gefunden. Server mit Secrets aus dem Tresor starten nicht.");
    public static string SettingsFile(string path) => T($"Settings of this machine: {path}", $"Einstellungen dieses Rechners: {path}");
    public static string SettingsSaved => T("Settings saved.", "Einstellungen gespeichert.");
    public static string NoCatalog => T("Choose a catalog folder first (Overview).", "Wähle zuerst einen Katalog-Ordner (Übersicht).");

    // Chats
    public static string ChatSearch => T("Search chats, folders or agents", "Chats, Ordner oder Agenten suchen");
    public static string ChatTarget => T("Choose another agent", "Anderen Agenten wählen");
    public static string ContinueChat => T("Continue chat", "Chat weiterführen");
    public static string Refresh => T("Refresh", "Aktualisieren");
    public static string NoChats => T("No matching chats found.", "Keine passenden Chats gefunden.");
    public static string LoadingChats => T("Loading chats…", "Chats werden geladen…");
    public static string StartingChat => T("Opening the chat in a terminal…", "Chat wird im Terminal geöffnet…");
    public static string ChatStarted(string agent) => T($"{agent} opened in the project folder.", $"{agent} wurde im Projektordner geöffnet.");
    public static string ChatStartFailed(string error) => T($"Could not open the chat. {error}", $"Der Chat konnte nicht geöffnet werden. {error}");
    public static string ChatProjectMissing(string folder) => T($"The project folder is missing. {folder}", $"Der Projektordner fehlt. {folder}");
    public static string ChatNoText => T("This chat has no text to hand off.", "Dieser Chat enthält keinen Text für die Übergabe.");
    public static string ChatLaunchLinux => T("Continuing a chat in a terminal is available on Linux.", "Chats lassen sich unter Linux im Terminal weiterführen.");
    public static string ChatsIntro => T("Continue a local conversation in another agent, e.g. when one reached its usage limit.", "Führ ein lokales Gespräch in einem anderen Agenten weiter, z. B. wenn einer sein Nutzungslimit erreicht hat.");

    // Design refresh: page parts, column heads (uppercase eyebrows) and short hints
    public static string SetupIntro => T(
        "One catalog for every coding agent on this machine. Four short steps; the vault and bringing in servers can be skipped.",
        "Ein Katalog für alle Coding-Agenten auf diesem Rechner. Vier kurze Schritte; den Tresor und das Holen der Server kannst du überspringen.");
    public static string SetupStep2Preview => T("AgentKeel reads the servers your agents already have. Nothing in the agents changes.", "AgentKeel liest die Server, die deine Agenten schon haben. In den Agenten ändert sich dabei nichts.");
    public static string CatalogHeading => T("CATALOG", "KATALOG");
    public static string VaultHeading => T("VAULT", "TRESOR");
    public static string ShowSecrets => T("Show secrets", "Secrets anzeigen");
    public static string ImportPreferGo => T("Bring in", "Holen");
    public static string OnlyProblems => T("Only with problems", "Nur mit Problemen");
    public static string SearchServers => T("Search servers", "Server suchen");
    public static string MoreActions => T("More actions", "Weitere Aktionen");
    public static string AddVariable => T("+ Variable", "+ Variable");
    public static string AddHeader => T("+ Header", "+ Header");
    public static string RemoveRow => T("Remove row", "Zeile entfernen");
    public static string SaveHint => T("Saves to the catalog. The agents change when you apply.", "Speichert in den Katalog. Die Agenten ändern sich erst beim Anwenden.");
    public static string MatrixHint => T("Click a cell to turn the server on or off for that agent. Drag a server onto an agent to add it there.", "Klick auf eine Zelle schaltet den Server für diesen Agenten ein oder aus. Zieh einen Server auf einen Agenten, um ihn dort einzutragen.");
    public static string ServerColumn => T("SERVER", "SERVER");
    public static string SkillColumn => T("SKILL", "SKILL");
    public static string ColAgent => T("AGENT", "AGENT");
    public static string ColState => T("STATE", "STAND");
    public static string ColUsedBy => T("USED BY", "BENUTZT VON");
    public static string FileColumn => T("FILE", "DATEI");
    public static string ServersColumn => T("SERVERS", "SERVER");
    public static string SecretReference => T("REFERENCE", "VERWEIS");
    public static string SecretStored => T("✓ stored", "✓ gesetzt");
    public static string VaultUnlockedPill => T("✓ Unlocked", "✓ Entsperrt");
    public static string VaultLockedPill => T("! Locked", "! Gesperrt");
    public static string VaultNonePill => T("No vault", "Kein Tresor");
    public static string PlainSecretsFormat => T("{0} servers keep secrets as plain text in the catalog.", "{0} Server haben Secrets im Klartext im Katalog.");
    public static string ChatContinueHeading => T("CONTINUE IN ANOTHER AGENT", "IN ANDEREM AGENTEN WEITERFÜHREN");
    public static string ChatPickOne => T("Choose a chat on the left.", "Wähl links einen Chat.");
    public static string ChatTargetLabel => T("Continue in", "Weiterführen in");
    public static string ChatContinueHint => T("Opens a terminal in the project folder and starts the agent with the conversation so far.", "Öffnet ein Terminal im Projektordner und startet den Agenten mit dem bisherigen Verlauf.");

    // Tray
    public static string TrayOpen => T("Open AgentKeel", "AgentKeel öffnen");
    public static string TrayApply => T("Apply catalog now", "Katalog jetzt anwenden");
    public static string TrayQuit => T("Quit", "Beenden");
}
