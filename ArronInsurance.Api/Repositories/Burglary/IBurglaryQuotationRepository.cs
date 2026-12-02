using ArronInsurance.Api.DTOs.Burglary;

namespace ArronInsurance.Api.Repositories.Burglary;

public interface IBurglaryQuotationRepository
{
    Task<BurglaryQuotationListPage> GetQuotationsAsync(
        BurglaryQuotationListQuery query,
        long actingUserId,
        int loginType,
        int officeLocationId,
        CancellationToken cancellationToken);

    Task<BurglaryQuotationResponse?> GetAsync(
        long quoteId,
        long quotationId,
        long actingUserId,
        int loginType,
        int officeLocationId,
        CancellationToken cancellationToken);

    Task<bool> DeleteAsync(
        long quoteId,
        long actingUserId,
        int loginType,
        int officeLocationId,
        CancellationToken cancellationToken);

    Task<BurglaryQuotationSaveResponse> SaveAsync(
        BurglaryQuotationSaveRequest request,
        long? quoteId,
        long? quotationId,
        long actingUserId,
        int loginType,
        int officeLocationId,
        CancellationToken cancellationToken);

    Task<bool> MarkSlipGeneratedAsync(
        long quoteId,
        long quotationId,
        long actingUserId,
        int loginType,
        int officeLocationId,
        CancellationToken cancellationToken);

    Task<BurglaryStoredFile?> GetLocationFileAsync(
        long quoteId,
        long quotationId,
        long actingUserId,
        int loginType,
        int officeLocationId,
        CancellationToken cancellationToken);

    Task<string?> SaveLocationFileMetadataAsync(
        long quoteId,
        long quotationId,
        long actingUserId,
        int loginType,
        int officeLocationId,
        string fileName,
        string storageName,
        string contentType,
        long length,
        CancellationToken cancellationToken);

    Task<BurglaryStoredFile?> DeleteLocationFileMetadataAsync(
        long quoteId,
        long quotationId,
        long actingUserId,
        int loginType,
        int officeLocationId,
        CancellationToken cancellationToken);
}

public sealed record BurglaryStoredFile(
    string FileName,
    string StorageName,
    string ContentType,
    long Length);
