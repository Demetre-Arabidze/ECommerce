namespace ECommerce.Application.DTOs.Email;

public sealed record EmailMessageDto(string RecipientAddress, string Subject, string Body, bool IsHtml = false)
{
    /// <summary>An optional plain-text version of an HTML body.</summary>
    public string? PlainTextAlternative { get; init; }
}
