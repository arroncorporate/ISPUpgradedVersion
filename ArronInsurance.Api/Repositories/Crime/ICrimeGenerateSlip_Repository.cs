using ArronInsurance.Api.Crime.DTOs;

namespace ArronInsurance.Api.Crime.Repositories;

/// <summary>Data access only (the new Crime_* tables / stored procedures). No business rules here.</summary>
public interface ICrime_GenerateSlip_Repository
{
    // view page (quotation list)
    Task<List<CrimeQuoteListDto>> GetQuoteListAsync();
    Task<long> GetQuotationIdByQuoteAsync(long quoteId);
    Task DeleteQuoteAsync(long quoteId);

    // generate slip page
    Task<CrimeSlipHeaderRaw?> GetSlipHeaderAsync(long quoteId, long quotationId);
    Task<List<CrimeLocationDto>> GetLocationsAsync(long quotationId);               // with annexure rows + note
    Task<List<CrimeCoverageLineDto>> GetCoverageLinesAsync(long quotationId);
    Task<List<string>> GetQuotationNotesAsync(long quotationId);                    // quotation level notes

    // Send Mail popup: group / email search
    Task<List<CrimeEmailRecipientDto>> SearchEmailRecipientsAsync(string searchTerm);
}