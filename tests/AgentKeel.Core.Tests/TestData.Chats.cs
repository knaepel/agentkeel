using System.Text.Json;
using AgentKeel.Core.Tests.Skills;
using Microsoft.Data.Sqlite;

namespace AgentKeel.Core.Tests;

internal static partial class TestData
{
    public const string ChatQuestion = "Find the overdue invoices.\nKeep the output in CSV.";
    public const string ChatAnswer = "I found the query.\nThe date filter is still missing.";

    public static void WriteChat(TempMachine machine, string project, string source)
    {
        var cwd = JsonSerializer.Serialize(project);
        var question = JsonSerializer.Serialize(ChatQuestion);
        var answer = JsonSerializer.Serialize(ChatAnswer);
        var (file, lines) = source switch
        {
            "Claude Code" => (ClaudeChatPath(machine), $$$"""
                {"type":"user","cwd":{{{cwd}}},"message":{"role":"user","content":{{{question}}}}}
                {"type":"user","isMeta":true,"message":{"role":"user","content":"Ignore this context"}}
                {"type":"assistant","isSidechain":true,"message":{"role":"assistant","content":[{"type":"text","text":"Ignore this side chat"}]}}
                {"type":"user","message":{"role":"user","content":[{"type":"tool_result","content":"Ignore this output"}]}}
                {"type":"assistant","message":{"role":"assistant","content":[{"type":"thinking","thinking":"Ignore this reasoning"},{"type":"text","text":{{{answer}}}}]}}
                {"type":
                """),
            "Codex" => (machine.Path("home", ".codex", "sessions", "2026", "01", "04", "rollout-session.jsonl"), $$$"""
                {"type":"session_meta","payload":{"cwd":{{{cwd}}}}}
                {"type":"response_item","payload":{"type":"message","role":"user","content":[{"type":"input_text","text":"<environment_context>Ignore this context</environment_context>"}]}}
                {"type":"response_item","payload":{"type":"message","role":"user","content":[{"type":"input_text","text":{{{question}}}}]}}
                {"type":"event_msg","payload":{"type":"user_message","message":{{{question}}}}}
                {"type":"response_item","payload":{"type":"function_call_output","output":"Ignore this output"}}
                {"type":"response_item","payload":{"type":"message","role":"assistant","content":[{"type":"output_text","text":{{{answer}}}}]}}
                """),
            "pi" => (machine.Path("home", ".pi", "agent", "sessions", "--invoices--", "session.jsonl"), $$$"""
                {"type":"session","version":3,"id":"example","cwd":{{{cwd}}}}
                {"type":"message","id":"start","parentId":null,"message":{"role":"user","content":{{{question}}}}}
                {"type":"message","id":"abandoned","parentId":"start","message":{"role":"assistant","content":[{"type":"text","text":"Ignore this old branch"}]}}
                {"type":"message","id":"active","parentId":"start","message":{"role":"assistant","content":[{"type":"text","text":{{{answer}}}},{"type":"toolCall","name":"read"}]}}
                {"type":"message","id":"result","parentId":"active","message":{"role":"toolResult","content":[{"type":"text","text":"Ignore this output"}]}}
                """),
            _ => throw new ArgumentOutOfRangeException(nameof(source)),
        };
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, lines);
    }

    private static string ClaudeChatPath(TempMachine machine) =>
        machine.Path("home", ".claude", "projects", "-invoices", "session.jsonl");

    public static void AppendClaudeChatTitle(TempMachine machine, string title, bool custom = false)
    {
        var (type, key) = custom ? ("custom-title", "customTitle") : ("ai-title", "aiTitle");
        File.AppendAllText(ClaudeChatPath(machine),
            $"\n{{\"type\":\"{type}\",\"{key}\":{JsonSerializer.Serialize(title)},\"sessionId\":\"session\"}}");
    }

    public static void WriteOpenCodeDatabase(TempMachine machine, string project, bool v2)
    {
        var file = Path.Combine(machine.Dir("home", ".local", "share", "opencode"), v2 ? "opencode-next.db" : "opencode.db");
        using var database = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = file,
            Pooling = false,
        }.ToString());
        database.Open();
        using var command = database.CreateCommand();
        command.CommandText = v2 ? """
            CREATE TABLE session_v2 (id TEXT, title TEXT, directory TEXT, time_updated INTEGER);
            CREATE TABLE session_message (id TEXT, session_id TEXT, type TEXT, seq INTEGER, data TEXT);
            CREATE TABLE session_part (session_id TEXT, message_id TEXT, ordinal INTEGER, type TEXT, data TEXT);
            INSERT INTO session_v2 VALUES ('ses_1', 'Invoice query', $project, 1770100000000);
            INSERT INTO session_message VALUES
                ('msg_2','ses_1','assistant',2,'{}'),
                ('msg_1','ses_1','user',1,json_object('text',$question));
            INSERT INTO session_part VALUES
                ('ses_1','msg_2',1,'text',json_object('text',$answer)),
                ('ses_1','msg_2',0,'tool','{"text":"Ignore the tool"}');
            """ : """
            CREATE TABLE session (id TEXT, title TEXT, directory TEXT, time_updated INTEGER);
            CREATE TABLE message (id TEXT, session_id TEXT, time_created INTEGER, data TEXT);
            CREATE TABLE part (session_id TEXT, message_id TEXT, id TEXT, data TEXT);
            INSERT INTO session VALUES ('ses_1', 'Invoice query', $project, 1770100000000);
            INSERT INTO message VALUES
                ('msg_2','ses_1',2,'{"role":"assistant"}'),
                ('msg_1','ses_1',1,'{"role":"user"}');
            INSERT INTO part VALUES
                ('ses_1','msg_2','prt_4',json_object('type','text','text',$answer)),
                ('ses_1','msg_2','prt_3','{"type":"tool","text":"Ignore the tool"}'),
                ('ses_1','msg_1','prt_2',json_object('type','text','text',$question)),
                ('ses_1','msg_1','prt_1','{"type":"text","synthetic":true,"text":"Ignore the synthetic text"}');
            """;
        command.Parameters.AddWithValue("$project", project);
        command.Parameters.AddWithValue("$question", ChatQuestion);
        command.Parameters.AddWithValue("$answer", ChatAnswer);
        command.ExecuteNonQuery();
    }

    public static void WriteChatLauncher(TempMachine machine)
    {
        var bin = machine.Dir("bin");
        WriteExecutable(Path.Combine(bin, "xdg-terminal-exec"), "#!/bin/sh\nexit 1\n");
        WriteExecutable(Path.Combine(bin, "fixture-terminal"), """
            #!/bin/sh
            [ "$1" = "-e" ] || exit 2
            shift
            exec "$@"
            """);
        WriteExecutable(Path.Combine(bin, "opencode"), """
            #!/bin/sh
            [ "$#" = 2 ] || exit 3
            [ "$1" = "--prompt" ] || exit 4
            pwd > working-directory.txt
            printf '%s' "$2" > prompt.txt
            """);
    }

    private static void WriteExecutable(string path, string script)
    {
        File.WriteAllText(path, script);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }
}
