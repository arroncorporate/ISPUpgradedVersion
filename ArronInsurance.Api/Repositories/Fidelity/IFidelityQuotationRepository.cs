using ArronInsurance.Api.DTOs.Fidelity;

namespace ArronInsurance.Api.Repositories.Fidelity;

public interface IFidelityQuotationRepository
{
    Task<FidelityQuotationSaveResponse> CreateAsync(
        FidelityQuotationSaveRequest request,
        FidelityAccessContext accessContext,
        CancellationToken cancellationToken);

    Task<FidelityQuotationSaveResponse?> UpdateAsync(
        long quoteId,
        long quotationId,
        FidelityQuotationSaveRequest request,
        FidelityAccessContext accessContext,
        CancellationToken cancellationToken);

    Task<FidelityQuotationDetails?> GetAsync(
        long quoteId,
        long quotationId,
        FidelityAccessContext accessContext,
        CancellationToken cancellationToken);

    Task<FidelityQuotationListPage> GetListAsync(
        int page,
        int pageSize,
        string? search,
        DateOnly? generatedFrom,
        DateOnly? generatedTo,
        FidelityAccessContext accessContext,
        CancellationToken cancellationToken);

    Task<bool> ArchiveAsync(
        long quoteId,
        long quotationId,
        FidelityAccessContext accessContext,
        CancellationToken cancellationToken);

    Task<bool> MarkGeneratedAsync(
        long quoteId,
        long quotationId,
        FidelityAccessContext accessContext,
        CancellationToken cancellationToken);
}
