using ArronInsurance.Api.DTOs;
using ArronInsurance.Api.DTOs.CGL;

namespace ArronInsurance.Api.Repositories;

public interface ICglRepository
{
    Task<IReadOnlyList<CglClauseDto>> GetClausesAsync(
        string itemType,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CglEmailRecipientDto>> SearchEmailRecipientsAsync(
        string searchTerm,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CglQuoteListItemDto>> GetQuotesAsync(int loginId,
        CancellationToken cancellationToken = default);
    Task<CglQuoteResponse?> GetQuoteAsync(
        int quoteId,
        int? quotationId,
        CancellationToken cancellationToken = default);
    Task<bool> DeleteQuoteAsync(int quoteId, CancellationToken cancellationToken = default);
    Task<(int QuoteId, int QuotationId, string QuoteNumber)> SaveQuoteAsync(
        CglQuoteSaveRequest request,
        string actingUser,
        string companyCode,
        CancellationToken cancellationToken = default);
    Task MarkSlipGeneratedAsync(int quotationId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CglQuoteResponse>> GetInsuranceCompanyRfqsAsyncOld(
    int loginId,
    CancellationToken cancellationToken = default);


    Task<IReadOnlyList<CglInsuranceCompanyRfqDto>>GetInsuranceCompanyRfqsAsync(
        int loginId,
        CancellationToken cancellationToken = default);

    Task<InsuranceCompanyRfqResponseSaveResultDto>SaveInsuranceCompanyRfqResponseAsync(
        long assignmentId,
        InsuranceCompanyRfqResponseSaveRequest request,
        int loginId,
        CancellationToken cancellationToken = default);

    Task<InsuranceCompanyRfqResponseDto?> GetInsuranceCompanyRfqResponseAsync(
    long assignmentId,
    int loginId,
    CancellationToken cancellationToken = default);
}
