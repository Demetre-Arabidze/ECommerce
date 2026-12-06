namespace ECommerce.Application.DTOs.Email;

public sealed record EmailMessageDto(string RecipientAddress, string Subject, string Body, bool IsHtml = false);
