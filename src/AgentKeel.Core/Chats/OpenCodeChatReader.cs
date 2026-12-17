using AgentKeel.Core.Environment;
using Microsoft.Data.Sqlite;

namespace AgentKeel.Core.Chats;

internal sealed class OpenCodeChatReader(HostEnvironment env) : IChatReader
{
    private static readonly string[] SessionTables = ["session_v2", "session"];

    public ChatAgent Agent => ChatAgent.OpenCode;

    private string DataDirectory => env.Combine(
        env.Variable("XDG_DATA_HOME") ?? env.Combine(env.Home, ".local", "share"), "opencode");

    public IEnumerable<ChatSession> List()
    {
        var databases = DatabasePaths().ToArray();
        if (databases.Length == 0)
        {
            return ListLegacy();
        }
        return databases.SelectMany(ListDatabase)
            .GroupBy(session => session.Id, StringComparer.Ordinal)
            .Select(group => group.MaxBy(session => session.UpdatedAt)!);
    }

    private IEnumerable<string> DatabasePaths()
    {
        if (env.Variable("OPENCODE_DB") is { } configured)
        {
            if (configured != ":memory:")
            {
                var path = env.IsAbsolute(configured) ? configured : env.Combine(DataDirectory, configured);
                if (File.Exists(path))
                {
                    yield return path;
                }
            }
            yield break;
        }

        if (Directory.Exists(DataDirectory))
        {
            // Prefer the migrated copy when the old and new databases have the same timestamp.
            foreach (var path in Directory.EnumerateFiles(DataDirectory, "opencode*.db").Order(StringComparer.Ordinal))
            {
                yield return path;
            }
        }
    }

    private IEnumerable<ChatSession> ListDatabase(string database)
    {
        using var connection = Open(database);
        foreach (var table in SessionTables.Where(table => HasTable(connection, table)))
        {
            foreach (var chat in ListTable(connection, database, table))
            {
                yield return chat;
            }
        }
    }

    private IEnumerable<ChatSession> ListTable(SqliteConnection connection, string database, string table)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT id, title, directory, time_updated FROM {table}
            WHERE directory IS NOT NULL AND directory <> ''
            """;
        using var rows = command.ExecuteReader();
        while (rows.Read())
        {
            yield return new ChatSession(Agent, rows.IsDBNull(1) ? Agent.Name : rows.GetString(1), rows.GetString(2),
                DateTimeOffset.FromUnixTimeMilliseconds(rows.GetInt64(3)))
            {
                Id = rows.GetString(0),
                Location = database,
            };
        }
    }

    public IEnumerable<ChatMessage> Read(ChatSession session) => session.Id is { } id
        ? ReadDatabase(session.Location, id)
        : ReadLegacy(session.Location);

    private static IEnumerable<ChatMessage> ReadDatabase(string database, string id)
    {
        using var connection = Open(database);
        using var command = connection.CreateCommand();
        command.CommandText = IsV2Session(connection, id) ? """
            SELECT message.id, message.type,
                CASE message.type WHEN 'user' THEN json_extract(message.data, '$.text')
                    ELSE json_extract(part.data, '$.text') END
            FROM session_message AS message
            LEFT JOIN session_part AS part ON message.type = 'assistant' AND part.message_id = message.id
                AND part.session_id = message.session_id AND part.type = 'text'
            WHERE message.session_id = $session AND message.type IN ('user', 'assistant')
            ORDER BY message.seq, part.ordinal
            """ : """
            SELECT message.id, json_extract(message.data, '$.role'), json_extract(part.data, '$.text')
            FROM message
            JOIN part ON part.message_id = message.id AND part.session_id = message.session_id
            WHERE message.session_id = $session
              AND json_extract(message.data, '$.role') IN ('user', 'assistant')
              AND json_extract(part.data, '$.type') = 'text'
              AND COALESCE(json_extract(part.data, '$.synthetic'), 0) = 0
              AND COALESCE(json_extract(part.data, '$.ignored'), 0) = 0
            ORDER BY message.time_created, message.id, part.id
            """;
        command.Parameters.AddWithValue("$session", id);

        using var rows = command.ExecuteReader();
        var parts = new List<string>();
        string? previousId = null;
        string? role = null;
        while (rows.Read())
        {
            var messageId = rows.GetString(0);
            if (previousId != messageId)
            {
                if (parts.Count > 0)
                {
                    yield return new ChatMessage(role!, string.Join("\n\n", parts));
                    parts.Clear();
                }
                previousId = messageId;
                role = rows.GetString(1);
            }
            if (!rows.IsDBNull(2) && !string.IsNullOrWhiteSpace(rows.GetString(2)))
            {
                parts.Add(rows.GetString(2));
            }
        }
        if (parts.Count > 0)
        {
            yield return new ChatMessage(role!, string.Join("\n\n", parts));
        }
    }

    private static bool HasTable(SqliteConnection connection, string table)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1 FROM sqlite_schema WHERE type = 'table' AND name = $name";
        command.Parameters.AddWithValue("$name", table);
        return command.ExecuteScalar() is not null;
    }

    private static bool IsV2Session(SqliteConnection connection, string id)
    {
        if (!HasTable(connection, "session_v2"))
        {
            return false;
        }
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1 FROM session_v2 WHERE id = $session";
        command.Parameters.AddWithValue("$session", id);
        return command.ExecuteScalar() is not null;
    }

    private IEnumerable<ChatSession> ListLegacy()
    {
        var sessions = env.Combine(DataDirectory, "storage", "session");
        if (!Directory.Exists(sessions))
        {
            yield break;
        }
        foreach (var project in Directory.EnumerateDirectories(sessions))
        {
            foreach (var file in Directory.EnumerateFiles(project, "ses_*.json"))
            {
                using var document = ChatJson.Parse(File.ReadAllText(file));
                if (document?.RootElement.Text("directory") is { Length: > 0 } directory)
                {
                    var row = document.RootElement;
                    var updated = row.Field("time").Field("updated").TryGetInt64Value() is { } time
                        ? DateTimeOffset.FromUnixTimeMilliseconds(time)
                        : new DateTimeOffset(File.GetLastWriteTimeUtc(file));
                    yield return new ChatSession(Agent, row.Text("title") ?? Agent.Name, directory, updated)
                    {
                        Location = file,
                    };
                }
            }
        }
    }

    private IEnumerable<ChatMessage> ReadLegacy(string file)
    {
        var storage = env.Combine(DataDirectory, "storage");
        var messages = env.Combine(storage, "message", Path.GetFileNameWithoutExtension(file));
        if (!Directory.Exists(messages))
        {
            yield break;
        }
        foreach (var messageFile in Directory.EnumerateFiles(messages, "msg_*.json").Order(StringComparer.Ordinal))
        {
            using var message = ChatJson.Parse(File.ReadAllText(messageFile));
            var role = message?.RootElement.Text("role");
            if (role is not ("user" or "assistant"))
            {
                continue;
            }

            var parts = env.Combine(storage, "part", Path.GetFileNameWithoutExtension(messageFile));
            if (!Directory.Exists(parts))
            {
                continue;
            }
            var texts = new List<string>();
            foreach (var partFile in Directory.EnumerateFiles(parts, "prt_*.json").Order(StringComparer.Ordinal))
            {
                using var part = ChatJson.Parse(File.ReadAllText(partFile));
                if (part?.RootElement is { } row && row.Text("type") == "text"
                    && !row.Flag("synthetic") && !row.Flag("ignored")
                    && row.Text("text") is { } text && !string.IsNullOrWhiteSpace(text))
                {
                    texts.Add(text);
                }
            }
            if (texts.Count > 0)
            {
                yield return new ChatMessage(role, string.Join("\n\n", texts));
            }
        }
    }

    private static SqliteConnection Open(string path)
    {
        var settings = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
            DefaultTimeout = 5,
        };
        var connection = new SqliteConnection(settings.ToString());
        try
        {
            connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }
}
