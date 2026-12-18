#:property PublishAot=false
// Probes a Bale test bot for the M1T step T.3b spike (docs/plan/spikes/m1t-3b-bale-bot.md). Long-polls getUpdates
// and answers each update with what it observed, so a person on a phone can try contact sharing, deep links, buttons,
// message edits and deletes, and files. The token is read from a file and never printed. Raw updates are appended to
// the log file, which holds real names and numbers: keep it outside the repository and delete it after the spike.
//
// Usage: dotnet run build/tools/BaleProbe.cs -- --token-file <path> --log <path> [--webhook-check]
//   --webhook-check  calls setWebhook with secret_token and other Telegram parameters on an unreachable URL, reports
//                    what Bale accepts and what getWebhookInfo returns, then deletes the webhook and exits.

using System.Net.Http.Json;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

string? tokenFile = null;
string? logFile = null;
var webhookCheck = false;
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--token-file" when i + 1 < args.Length: tokenFile = args[++i]; break;
        case "--log" when i + 1 < args.Length: logFile = args[++i]; break;
        case "--webhook-check": webhookCheck = true; break;
    }
}

if (tokenFile is null || (logFile is null && !webhookCheck))
{
    Console.Error.WriteLine("Usage: dotnet run build/tools/BaleProbe.cs -- --token-file <path> --log <path> [--webhook-check]");
    return 2;
}

var token = File.ReadAllText(tokenFile).Trim();
using var http = new HttpClient { BaseAddress = new Uri($"https://tapi.bale.ai/bot{token}/"), Timeout = TimeSpan.FromSeconds(70) };

async Task<JsonNode?> Call(string method, object? body = null)
{
    using var response = body is null
        ? await http.PostAsync(method, null)
        : await http.PostAsJsonAsync(method, body);
    var text = await response.Content.ReadAsStringAsync();
    var node = JsonNode.Parse(text);
    if (node?["ok"]?.GetValue<bool>() != true)
    {
        Console.WriteLine($"{method}: HTTP {(int)response.StatusCode} {text}");
    }

    return node;
}

var me = await Call("getMe");
var botName = me?["result"]?["username"]?.GetValue<string>() ?? "?";
Console.WriteLine($"getMe: {me?["result"]?.ToJsonString()}");
Console.WriteLine($"getWebhookInfo: {(await Call("getWebhookInfo"))?.ToJsonString()}");

if (webhookCheck)
{
    var set = await Call("setWebhook", new
    {
        url = "https://webhook-check.invalid/api/buildinghub/v1/messengers/bale/updates/secret-part",
        secret_token = "probe_secret_123",
        allowed_updates = AllowedUpdates.Value,
        drop_pending_updates = false,
        max_connections = 5,
    });
    Console.WriteLine($"setWebhook with Telegram parameters: {set?.ToJsonString()}");
    Console.WriteLine($"getWebhookInfo after: {(await Call("getWebhookInfo"))?.ToJsonString()}");
    Console.WriteLine($"getUpdates while a webhook is set: {(await Call("getUpdates", new { timeout = 0 }))?.ToJsonString()}");
    Console.WriteLine($"deleteWebhook: {(await Call("deleteWebhook"))?.ToJsonString()}");
    return 0;
}

Console.WriteLine($"deleteWebhook (polling needs none): {(await Call("deleteWebhook"))?.ToJsonString()}");
Console.WriteLine();
Console.WriteLine("Open these links on the phone, one after the other:");
foreach (var param in new[] { "plain", "route_ab-12", "x".PadRight(64, 'x'), "y".PadRight(65, 'y') + "z".PadRight(100, 'z'), "a.b~c%2Fd", Uri.EscapeDataString("ساختمان") })
{
    Console.WriteLine($"  https://ble.ir/{botName}?start={param}");
}

Console.WriteLine("Then: share your contact with the button, share someone else's contact from the attachment menu,");
Console.WriteLine("press the inline buttons, send 'del', send a photo and a document, and change nothing else. Ctrl+C ends.");

long offset = 0;
long? lastChat = null;
while (true)
{
    var updates = await Call("getUpdates", new { offset, limit = 100, timeout = 50 });
    foreach (var update in updates?["result"]?.AsArray() ?? [])
    {
        if (update is null)
        {
            continue;
        }

        var id = update["update_id"]!.GetValue<long>();
        offset = Math.Max(offset, id + 1);
        await File.AppendAllTextAsync(logFile!, update.ToJsonString() + "\n");
        var keys = string.Join(",", update.AsObject().Select(p => p.Key));
        Console.WriteLine($"update {id}: {keys}");

        if (update["callback_query"] is JsonNode cb)
        {
            var answer = await Call("answerCallbackQuery", new { callback_query_id = cb["id"]!.ToString(), text = "answered" });
            var msg = cb["message"];
            var report = $"callback id={cb["id"]} data={cb["data"]} from={cb["from"]?["id"]} message present={msg is not null} answer ok={answer?["ok"]}";
            if (msg is not null)
            {
                var edit = await Call("editMessageText", new
                {
                    chat_id = msg["chat"]!["id"]!.GetValue<long>(),
                    message_id = msg["message_id"]!.GetValue<long>(),
                    text = "edited after " + cb["data"],
                    reply_markup = new { inline_keyboard = new[] { new[] { new { text = "again", callback_data = "again" } } } },
                });
                report += $" edit ok={edit?["ok"]}";
                await Say(msg["chat"]!["id"]!.GetValue<long>(), report);
            }

            Console.WriteLine("  " + report);
            continue;
        }

        var message = update["message"] ?? update["edited_message"];
        if (message is null)
        {
            continue;
        }

        var chat = message["chat"]!["id"]!.GetValue<long>();
        var chatType = message["chat"]!["type"]?.ToString();
        lastChat = chat;
        var from = message["from"]?["id"]?.GetValue<long>();
        var lines = $"chat type={chatType} from.id={from} chat.id={chat} language_code={message["from"]?["language_code"]}\n";

        if (message["contact"] is JsonNode contact)
        {
            var phone = contact["phone_number"]?.ToString() ?? "";
            var shape = new string(phone.Select(c => char.IsDigit(c) ? '9' : c).ToArray());
            var userId = contact["user_id"]?.GetValue<long>();
            lines += $"contact: user_id={userId?.ToString(CultureInfo.InvariantCulture) ?? "absent"} equals from.id={userId == from} phone shape={shape} (length {phone.Length})\n";
            lines += $"forwarded={message["forward_from"] is not null || message["forward_date"] is not null}";
            await Call("sendMessage", new { chat_id = chat, text = lines, reply_markup = new { remove_keyboard = true } });
        }
        else if (message["text"]?.ToString() is string text && text.StartsWith("/start", StringComparison.Ordinal))
        {
            var param = text.Length > 6 ? text[7..] : "";
            lines += $"start parameter: [{param}] length {param.Length}\n";
            lines += $"entities={message["entities"]?.ToJsonString()}";
            await Call("sendMessage", new
            {
                chat_id = chat,
                text = lines,
                reply_markup = new { keyboard = new[] { new object[] { new { text = "Share my contact", request_contact = true } } } },
            });
            await Call("sendMessage", new
            {
                chat_id = chat,
                text = "Inline buttons: *bold* _italic_ [link](https://example.org)",
                reply_markup = new { inline_keyboard = new[] { new[] { new { text = "Yes", callback_data = "yes" }, new { text = "No", callback_data = "no" } } } },
            });
        }
        else if (message["text"]?.ToString() == "del")
        {
            var sent = await Call("sendMessage", new { chat_id = chat, text = "this will be deleted" });
            var sentId = sent?["result"]?["message_id"]?.GetValue<long>();
            var own = await Call("deleteMessage", new { chat_id = chat, message_id = sentId });
            var theirs = await Call("deleteMessage", new { chat_id = chat, message_id = message["message_id"]!.GetValue<long>() });
            await Say(chat, $"delete own ok={own?["ok"]}, delete incoming ok={theirs?["ok"]}");
        }
        else if ((message["document"] ?? message["photo"]?.AsArray().LastOrDefault()) is JsonNode file)
        {
            var got = await Call("getFile", new { file_id = file["file_id"]!.ToString() });
            var path = got?["result"]?["file_path"]?.ToString();
            var size = got?["result"]?["file_size"];
            long? downloaded = null;
            if (path is not null)
            {
                using var dl = new HttpClient();
                downloaded = (await dl.GetByteArrayAsync($"https://tapi.bale.ai/file/bot{token}/{path}")).LongLength;
            }

            await Say(chat, lines + $"file: file_size={size} downloaded bytes={downloaded} file_unique_id={file["file_unique_id"]}");
        }
        else
        {
            await Say(chat, lines + $"text=[{message["text"]}]");
        }
    }
}

async Task Say(long chat, string text) => await Call("sendMessage", new { chat_id = chat, text });

internal static class AllowedUpdates
{
    public static readonly string[] Value = ["message", "callback_query"];
}
