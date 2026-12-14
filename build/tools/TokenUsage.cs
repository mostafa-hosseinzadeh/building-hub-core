#:property PublishAot=false
// Sums the model token usage of Claude Code sessions, for the usage record of each pull request
// (handbook AGT-15, docs/agent-usage/). Reads session transcripts (JSON lines, one per session, under
// ~/.claude/projects/<project>/<session>.jsonl) and counts each model response once, by its message id, since a
// transcript repeats the usage on every streamed part of one response.
//
// Usage: dotnet run build/tools/TokenUsage.cs -- [--since 2026-12-14T16:00:00Z] <transcript.jsonl>...
// Prints the Models, Requests, Tokens and Duration lines of the record. "input" counts input the model processed anew
// (uncached input and prompt-cache writes); "cached" counts prompt-cache reads.

using System.Globalization;
using System.Text.Json;

DateTimeOffset? since = null;
var files = new List<string>();
for (var i = 0; i < args.Length; i++)
{
    if (args[i] == "--since" && i + 1 < args.Length)
    {
        since = DateTimeOffset.Parse(args[++i], CultureInfo.InvariantCulture);
    }
    else
    {
        files.Add(args[i]);
    }
}

if (files.Count == 0)
{
    Console.Error.WriteLine("Usage: dotnet run build/tools/TokenUsage.cs -- [--since <ISO time>] <transcript.jsonl>...");
    return 2;
}

var seen = new HashSet<string>(StringComparer.Ordinal);
var models = new SortedSet<string>(StringComparer.Ordinal);
long input = 0, cacheWrite = 0, cacheRead = 0, output = 0;
DateTimeOffset? first = null, last = null;
foreach (var file in files)
{
    foreach (var line in File.ReadLines(file))
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            continue;
        }

        using var document = JsonDocument.Parse(line);
        var root = document.RootElement;
        if (!root.TryGetProperty("type", out var type) || type.GetString() != "assistant"
            || !root.TryGetProperty("message", out var message)
            || !message.TryGetProperty("usage", out var usage) || usage.ValueKind != JsonValueKind.Object)
        {
            continue;
        }

        DateTimeOffset? at = root.TryGetProperty("timestamp", out var timestamp)
            ? DateTimeOffset.Parse(timestamp.GetString()!, CultureInfo.InvariantCulture)
            : null;
        if (since is { } start && at < start)
        {
            continue;
        }

        var id = message.TryGetProperty("id", out var messageId) ? messageId.GetString() : null;
        if (id is null || !seen.Add(id))
        {
            continue;
        }

        if (at is { } moment)
        {
            first = first is null || moment < first ? moment : first;
            last = last is null || moment > last ? moment : last;
        }

        if (message.TryGetProperty("model", out var model) && model.GetString() is { Length: > 0 } name && !name.StartsWith('<'))
        {
            models.Add(name);
        }

        input += Number(usage, "input_tokens");
        cacheWrite += Number(usage, "cache_creation_input_tokens");
        cacheRead += Number(usage, "cache_read_input_tokens");
        output += Number(usage, "output_tokens");
    }
}

var span = first is { } from && last is { } to ? to - from : TimeSpan.Zero;
Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  Models: {string.Join(", ", models)} · Requests: {seen.Count:N0}"));
Console.WriteLine(string.Create(
    CultureInfo.InvariantCulture,
    $"  Tokens: input {input + cacheWrite:N0} (cache writes {cacheWrite:N0}) · output {output:N0} · cached {cacheRead:N0} · Source: tool"));
Console.WriteLine(string.Create(
    CultureInfo.InvariantCulture,
    $"  Duration: {first:yyyy-MM-dd HH:mm} to {last:yyyy-MM-dd HH:mm} UTC, {(int)span.TotalHours} h {span.Minutes} min (session time, waits included)"));
return 0;

static long Number(JsonElement usage, string name) =>
    usage.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetInt64() : 0;
