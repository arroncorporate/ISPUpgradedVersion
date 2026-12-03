using ArronInsurance.Api.Peei.DTOs;

namespace ArronInsurance.Api.Peei.Repositories;

/// <summary>Data access only (existing stored procedures / tables). No business rules here.</summary>
public interface IPEEIGenerateSlip_Repository
{
    // lookups
    Task<List<ListedEntityDto>> GetListedEntitiesAsync();
    Task<List<CompanyCodeDto>> GetCompanyCodesAsync(int entityId);
    Task<List<LookupDto>> GetInsuranceCompaniesAsync();
    Task<List<LookupDto>> GetCountriesAsync();
    Task<List<LookupDto>> GetStatesAsync();
    Task<List<LookupDto>> GetDistrictsAsync(int stateId);
    Task<string> GetFireZoneAsync(int countryId, int stateId, int districtId);
    Task<decimal> GetEqRateAsync(string zone, DateTime asOn);
    Task<PeeiRatesDto> GetRatesAsync(DateTime asOn);          // GST + STFI + Terror (EQ filled by service)
    Task<decimal> GetFireBaseRateAsync(string occupancy);
    Task<List<PeeiAddonDto>> GetAddonsAsync();
    Task<List<PeeiClauseDto>> GetClausesAsync();
    Task<PeeiClientDto?> FindClientAsync(int locationId, string clientName);
    Task<List<PeeiEmailRecipientDto>> SearchEmailRecipientsAsync(string searchTerm);   // Send Mail popup: group / email search

    // quotation (header + master + locations + claims + addons in ONE transaction)
    Task<(int QuotationId, long QuoteId)> SaveQuotationAsync(PeeiSavePackage pkg, PeeiCaller caller);
    Task<long> GetQuoteIdAsync(int quotationId);

    // read back
    Task<List<PeeiLocationDto>> GetLocationsAsync(int quotationId);
    Task<List<PeeiClaimDto>> GetClaimsAsync(int quotationId);

    // view page (quotation list)
    //Task<List<PeeiQuoteListDto>> GetQuoteListAsync();
    Task<List<PeeiQuoteListDto>> GetQuoteListAsync(long loginId);

    Task<Dictionary<long, string>> GetQuoteNumbersAsync();       // QuoteId -> QuoteNumber
    Task<string> GetQuoteNumberAsync(long quoteId);
    Task<long> GetQuotationIdByQuoteAsync(long quoteId);
    Task DeleteQuoteAsync(long quoteId);

    // generate slip page
    Task<PeeiSlipHeaderRaw?> GetSlipHeaderAsync(long quoteId, long quotationId);
    Task<List<PeeiSlipLocationRaw>> GetSlipLocationsAsync(long quotationId);
    Task<List<PeeiSlipAddonRaw>> GetQuotationAddonsAsync(long quotationId);

    // add to compare page: insurer responses of the PEEI RFQ (one entry per insurance company)
    Task<List<PeeiRfqComparisonCompanyDto>> GetRfqComparisonAsync(long quoteId, long quotationId);
}