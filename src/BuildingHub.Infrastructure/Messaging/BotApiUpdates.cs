using System.Text.Json.Nodes;
using BuildingHub.Application.Messaging;

namespace BuildingHub.Infrastructure.Messaging;

/// <summary>Maps between the Telegram-shaped Bot API's JSON and the neutral model (ADR 0018).</summary>
public static class BotApiUpdates
{
    /// <summary>A zero-width space: breaks Markdown syntax without changing what a person reads.</summary>
    private const string Break = "\u200B";

    /// <summary>The update, or null for kinds the bot does not handle (edited messages, payments, channel posts).
    /// An edited message is ignored, so a later edit cannot turn into a contact share.</summary>
    public static IncomingUpdate? Parse(string json)
    {
        try
        {
            return ParseOrThrow(json);
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    private static IncomingUpdate? ParseOrThrow(string json)
    {
        if (JsonNode.Parse(json) is not JsonObject update || update["update_id"] is not JsonValue id)
        {
            return null;
        }

        var updateId = id.GetValue<long>();
        if (update["callback_query"] is JsonObject callback)
        {
            var from = callback["from"] as JsonObject;
            var chat = callback["message"]?["chat"] as JsonObject;
            if (from?["id"] is null)
            {
                return null;
            }

            var senderId = from["id"]!.GetValue<long>();
            return new IncomingUpdate(
                updateId,
                chat?["id"]?.GetValue<long>() ?? senderId,
                chat is null || chat["type"]?.GetValue<string>() == "private",
                senderId,
                from["first_name"]?.GetValue<string>(),
                from["language_code"]?.GetValue<string>(),
                null,
                null,
                callback["id"]?.ToString(),
                callback["data"]?.GetValue<string>(),
                false);
        }

        if (update["message"] is not JsonObject message || message["from"] is not JsonObject sender || message["chat"] is not JsonObject chatOf)
        {
            return null;
        }

        SharedContact? contact = null;
        if (message["contact"] is JsonObject card)
        {
            contact = new SharedContact(
                card["phone_number"]?.ToString() ?? "",
                card["user_id"]?.GetValue<long>(),
                card["first_name"]?.GetValue<string>(),
                card["last_name"]?.GetValue<string>());
        }

        return new IncomingUpdate(
            updateId,
            chatOf["id"]!.GetValue<long>(),
            chatOf["type"]?.GetValue<string>() == "private",
            sender["id"]!.GetValue<long>(),
            sender["first_name"]?.GetValue<string>(),
            sender["language_code"]?.GetValue<string>(),
            message["text"]?.GetValue<string>(),
            contact,
            null,
            null,
            message["forward_from"] is not null || message["forward_from_chat"] is not null || message["forward_date"] is not null,
            message["message_id"]?.GetValue<long>());
    }

    /// <summary>Bale reads every text as Markdown and a backslash does not escape it (spike): link and instant-view
    /// syntax is broken, so a name like <c>[x](url)</c> stays text. Bold and italic stay a cosmetic effect.</summary>
    public static string Neutralise(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Replace("](", "]" + Break + "(", StringComparison.Ordinal)
            .Replace("```", "`" + Break + "``", StringComparison.Ordinal);
    }

    public static JsonObject? Markup(Keyboard? keyboard) => keyboard switch
    {
        ContactRequestKeyboard contact => new JsonObject
        {
            ["keyboard"] = new JsonArray(new JsonArray(new JsonObject { ["text"] = contact.ButtonText, ["request_contact"] = true })),
        },
        SuggestionKeyboard suggestions => new JsonObject
        {
            ["keyboard"] = new JsonArray([.. suggestions.Suggestions.Select(s => (JsonNode)new JsonArray(new JsonObject { ["text"] = s }))]),
        },
        RemoveKeyboard => new JsonObject { ["remove_keyboard"] = true },
        ChoiceKeyboard choices => new JsonObject
        {
            ["inline_keyboard"] = new JsonArray([.. choices.Rows.Select(row => (JsonNode)new JsonArray([.. row.Select(Button)]))]),
        },
        _ => null,
    };

    private static JsonNode Button(Choice choice) => choice.Url is { } url
        ? new JsonObject { ["text"] = choice.Text, ["url"] = url.AbsoluteUri }
        : new JsonObject { ["text"] = choice.Text, ["callback_data"] = choice.Data };
}
