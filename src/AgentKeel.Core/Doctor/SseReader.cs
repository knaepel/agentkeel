using System.Runtime.CompilerServices;
using System.Text;

namespace AgentKeel.Core.Doctor;

/// <summary>Reads server-sent events and yields the data of each <c>message</c> event.</summary>
internal static class SseReader
{
    public static async IAsyncEnumerable<string> ReadAsync(TextReader reader, [EnumeratorCancellation] CancellationToken ct = default)
    {
        var data = new StringBuilder();
        string? eventType = null;
        while (await reader.ReadLineAsync(ct).ConfigureAwait(false) is { } line)
        {
            if (line.Length == 0)
            {
                if (data.Length > 0 && eventType is null or "message")
                {
                    yield return data.ToString();
                }
                data.Clear();
                eventType = null;
                continue;
            }

            if (line.StartsWith(':'))
            {
                continue; // comment / keep-alive
            }

            var colon = line.IndexOf(':', StringComparison.Ordinal);
            var field = colon < 0 ? line : line[..colon];
            var value = colon < 0 ? string.Empty : line[(colon + 1)..];
            if (value.StartsWith(' '))
            {
                value = value[1..];
            }

            switch (field)
            {
                case "data":
                    if (data.Length > 0)
                    {
                        data.Append('\n');
                    }
                    data.Append(value);
                    break;
                case "event":
                    eventType = value;
                    break;
            }
        }

        if (data.Length > 0 && eventType is null or "message")
        {
            yield return data.ToString();
        }
    }
}
