using BuildingHub.Application.Messaging;
using BuildingHub.Infrastructure.Messaging;

namespace BuildingHub.Infrastructure.Tests.Messaging;

/// <summary>
/// The Bot API mapping on synthetic updates in the shapes the M1T step T.3b spike recorded from Bale
/// (docs/plan/spikes/m1t-3b-bale-bot.md): IDs, names and numbers are made up.
/// </summary>
public sealed class BotApiUpdatesTests
{
    private const string OwnContact = """
        {"update_id":2,"message":{"message_id":4,"from":{"id":5550001,"is_bot":false,"first_name":"Sample","last_name":"Person"},
        "date":1797607768,"chat":{"id":5550001,"type":"private","first_name":"Sample"},
        "contact":{"phone_number":"989120000501","first_name":"Sample","user_id":5550001}}}
        """;

    private const string Start = """
        {"update_id":5,"message":{"message_id":12,"from":{"id":5550001,"is_bot":false,"first_name":"Sample"},"date":1797607999,
        "chat":{"id":5550001,"type":"private","first_name":"Sample"},"text":"/start a.b~c/d","entities":[{"type":"bot_command","offset":0,"length":6}]}}
        """;

    private const string Callback = """
        {"update_id":7,"callback_query":{"id":"5165424887000000001","from":{"id":5550001,"is_bot":false,"first_name":"Sample"},
        "message":{"message_id":17,"from":{"id":5550999,"is_bot":true,"first_name":"sample_bot"},"date":1797608019,
        "chat":{"id":5550001,"type":"private","first_name":"Sample"},"text":"Menu",
        "reply_markup":{"inline_keyboard":[[{"text":"Yes","callback_data":"yes"}]]}},"chat_instance":"5550001","data":"yes"}}
        """;

    private const string Photo = """
        {"update_id":14,"message":{"message_id":32,"from":{"id":5550001,"is_bot":false,"first_name":"Sample"},"date":1797608247,
        "chat":{"id":5550001,"type":"private","first_name":"Sample"},
        "document":{"file_id":"5550001:1:0:abc","file_unique_id":"","file_name":"receipt.jpeg","mime_type":"image/jpeg","file_size":85496},
        "photo":[{"file_id":"5550001:1:0:abc","file_unique_id":"","width":633,"height":245,"file_size":85496}]}}
        """;

    [Fact]
    public void An_own_contact_keeps_the_card_user_and_the_number_as_sent()
    {
        var update = BotApiUpdates.Parse(OwnContact)!;

        Assert.Equal((2L, 5550001L, 5550001L, true, false), (update.UpdateId, update.ChatId, update.SenderId, update.PrivateChat, update.Forwarded));
        Assert.Equal(new SharedContact("989120000501", 5550001, "Sample", null), update.Contact);
        Assert.Equal("+989120000501", PlatformBot.NormalizeShared(update.Contact!.PhoneNumber));
    }

    [Fact]
    public void A_start_command_keeps_its_decoded_parameter_in_the_text()
    {
        var update = BotApiUpdates.Parse(Start)!;

        Assert.Equal("/start a.b~c/d", update.Text);
        // The message's ID, so the bot can delete a TOTP code from the chat (step T.3c).
        Assert.Equal(12L, update.MessageId);
        Assert.Null(update.Contact);
    }

    [Fact]
    public void A_callback_carries_its_data_the_presser_and_the_chat()
    {
        var update = BotApiUpdates.Parse(Callback)!;

        Assert.Equal(("5165424887000000001", "yes", 5550001L, 5550001L, true), (update.CallbackId, update.CallbackData, update.SenderId, update.ChatId, update.PrivateChat));
    }

    [Fact]
    public void A_photo_is_a_message_without_text()
    {
        var update = BotApiUpdates.Parse(Photo)!;

        Assert.Null(update.Text);
        Assert.Null(update.Contact);
    }

    [Theory]
    [InlineData("""{"update_id":3,"edited_message":{"message_id":4,"from":{"id":1},"chat":{"id":1,"type":"private"},"contact":{"phone_number":"989120000501","user_id":1}}}""")]
    [InlineData("""{"update_id":3,"pre_checkout_query":{"id":"1"}}""")]
    [InlineData("""{"message":{"text":"no update id"}}""")]
    [InlineData("{not json")]
    [InlineData("[]")]
    public void Other_kinds_and_bad_input_are_ignored(string json) =>
        Assert.Null(BotApiUpdates.Parse(json));

    [Fact]
    public void Forwarded_messages_and_group_chats_are_marked()
    {
        var forwarded = BotApiUpdates.Parse(OwnContact.Replace("\"date\":1797607768", "\"date\":1797607768,\"forward_date\":1797600000", StringComparison.Ordinal))!;
        var group = BotApiUpdates.Parse(Start.Replace("\"type\":\"private\"", "\"type\":\"group\"", StringComparison.Ordinal))!;

        Assert.True(forwarded.Forwarded);
        Assert.False(group.PrivateChat);
    }

    [Theory]
    [InlineData("[site](https://x.example)", "[site]\u200B(https://x.example)")]
    [InlineData("```[x]y```", "`\u200B``[x]y`\u200B``")]
    [InlineData("a_b_c *x* 1*2*3", "a_b_c *x* 1*2*3")]
    public void Link_and_instant_view_syntax_is_broken_but_text_stays(string text, string sent) =>
        Assert.Equal(sent, BotApiUpdates.Neutralise(text));

    [Fact]
    public void Keyboards_take_the_bot_api_shapes()
    {
        Assert.Equal("""{"keyboard":[[{"text":"Share","request_contact":true}]]}""", BotApiUpdates.Markup(new ContactRequestKeyboard("Share"))!.ToJsonString());
        Assert.Equal("""{"remove_keyboard":true}""", BotApiUpdates.Markup(new RemoveKeyboard())!.ToJsonString());
        Assert.Equal(
            """{"inline_keyboard":[[{"text":"Yes","callback_data":"a:1"},{"text":"Open","url":"https://hub.example/link"}]]}""",
            BotApiUpdates.Markup(new ChoiceKeyboard([[new Choice("Yes", "a:1"), new Choice("Open", Url: new Uri("https://hub.example/link"))]]))!.ToJsonString());
        Assert.Null(BotApiUpdates.Markup(null));
    }

    [Theory]
    [InlineData("989120000501", "+989120000501")]
    [InlineData("+989120000501", "+989120000501")]
    [InlineData("09120000501", "+989120000501")]
    [InlineData("12345", null)]
    [InlineData("", null)]
    public void Shared_numbers_are_read_in_the_accounts_form(string shared, string? normalized) =>
        Assert.Equal(normalized, PlatformBot.NormalizeShared(shared));
}
