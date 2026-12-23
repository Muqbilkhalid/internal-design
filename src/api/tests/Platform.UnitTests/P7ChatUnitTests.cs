using Platform.Modules.Chat.Application;
using Platform.Modules.Chat.Domain;
using Platform.SharedKernel;

namespace Platform.UnitTests;

/// <summary>p7 M1 t1: the chat rules that need no database.</summary>
public sealed class P7ChatUnitTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("  hi  ", "hi")]
    public void Body_is_trimmed_and_empty_becomes_null(string? input, string? expected)
        => Assert.Equal(expected, ChatRules.CleanBody(input));

    [Fact]
    public void A_message_needs_text_or_an_attachment()
    {
        Assert.Equal("body_or_attachment_required", ChatRules.ValidateNewMessage(null, [])!.Errors!["body"][0]);
        Assert.Null(ChatRules.ValidateNewMessage("hi", []));
        Assert.Null(ChatRules.ValidateNewMessage(null, [Guid.NewGuid()]));
    }

    [Fact]
    public void Text_is_limited_to_4000_characters_and_attachments_to_10()
    {
        Assert.Null(ChatRules.ValidateNewMessage(new string('x', 4000), []));
        Assert.Equal("max_4000", ChatRules.ValidateNewMessage(new string('x', 4001), [])!.Errors!["body"][0]);
        Assert.Null(ChatRules.ValidateNewMessage("hi", Enumerable.Range(0, 10).Select(_ => Guid.NewGuid()).ToList()));
        Assert.Equal("max_10", ChatRules.ValidateNewMessage("hi", Enumerable.Range(0, 11).Select(_ => Guid.NewGuid()).ToList())!.Errors!["fileIds"][0]);
    }

    [Theory]
    [InlineData("1234", null)]
    [InlineData("12345", "12345")]
    [InlineData("  Abusive language  ", "Abusive language")]
    public void The_hide_reason_is_5_to_500_characters(string input, string? expected)
        => Assert.Equal(expected, ChatRules.CleanHideReason(input));

    [Fact]
    public void A_hide_reason_over_500_characters_is_refused()
        => Assert.Null(ChatRules.CleanHideReason(new string('x', 501)));

    [Fact]
    public void Preview_is_80_characters_a_paperclip_for_files_and_empty_when_hidden()
    {
        Assert.Equal(80, ChatRules.Preview(new string('a', 200), false, false).Length);
        Assert.Equal("📎", ChatRules.Preview(null, true, false));
        Assert.Equal(string.Empty, ChatRules.Preview("secret", true, true));
    }

    [Fact]
    public void The_chat_role_is_admin_then_freelancer_then_client()
    {
        Assert.Equal("ADMIN", ChatSenderRoles.For(new CurrentUser(Guid.NewGuid(), [Roles.Freelancer, Roles.Admin])));
        Assert.Equal("FREELANCER", ChatSenderRoles.For(new CurrentUser(Guid.NewGuid(), [Roles.Freelancer])));
        Assert.Equal("CLIENT", ChatSenderRoles.For(new CurrentUser(Guid.NewGuid(), [Roles.Client])));
    }

    [Fact]
    public async Task The_default_event_hook_does_nothing_and_does_not_throw()
    {
        IChatEvents hook = new NoOpChatEvents();
        await hook.MessageCreatedAsync(new ChatMessageCreated(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, Guid.NewGuid(), "CLIENT", true, 0, DateTimeOffset.UtcNow), default);
        await hook.MessageHiddenAsync(new ChatMessageHidden(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow), default);
    }
}
