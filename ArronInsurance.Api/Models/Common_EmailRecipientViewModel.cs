namespace ArronInsurance.Api.Models.Common;

public sealed record EmailRecipientViewModel(
    string EmailAddress,
    string GroupName,
    string DisplayName);
