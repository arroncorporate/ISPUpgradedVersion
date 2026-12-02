using ArronInsurance.Api.Crime.DTOs;

namespace ArronInsurance.Api.Services.Crime;

public interface ICrime_GenerateSlip_Service
{
    // view page (quotation list)
    Task<List<CrimeQuoteListDto>> GetQuoteListAsync();
    Task<long> GetQuotationIdAsync(long quoteId);
    Task<CrimeResponse> DeleteQuoteAsync(long quoteId);

    // generate slip page
    Task<CrimeSlipDto> GetSlipAsync(long quoteId, long quotationId);
    Task<List<CrimeEmailRecipientDto>> SearchEmailRecipientsAsync(string searchTerm);   // Send Mail popup
}