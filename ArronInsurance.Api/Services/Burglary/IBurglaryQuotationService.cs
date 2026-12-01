using ArronInsurance.Api.DTOs.Burglary;
using Microsoft.AspNetCore.Http;

namespace ArronInsurance.Api.Services.Burglary;

public interface IBurglaryQuotationService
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

    Task<BurglaryLocationFileResponse> SaveLocationFileAsync(
        long quoteId,
        long quotationId,
        IFormFile file,
        long actingUserId,
        int loginType,
        int officeLocationId,
        CancellationToken cancellationToken);

    Task<BurglaryFileDownload?> GetLocationFileAsync(
        long quoteId,
        long quotationId,
        long actingUserId,
        int loginType,
        int officeLocationId,
        CancellationToken cancellationToken);

    Task<bool> DeleteLocationFileAsync(
        long quoteId,
        long quotationId,
        long actingUserId,
        int loginType,
        int officeLocationId,
        CancellationToken cancellationToken);
}

public sealed record BurglaryFileDownload(
    Stream Content,
    string ContentType,
    string FileName);
