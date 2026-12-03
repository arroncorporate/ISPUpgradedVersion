using ArronInsurance.Api.Peei.DTOs;

namespace ArronInsurance.Api.Peei.Services;

public interface IPEEIGenerateSlip_Service
{
    // lookups
    Task<List<ListedEntityDto>> GetListedEntitiesAsync();
    Task<List<CompanyCodeDto>> GetCompanyCodesAsync(int entityId);
    Task<List<LookupDto>> GetInsuranceCompaniesAsync();
    Task<List<LookupDto>> GetCountriesAsync();
    Task<List<LookupDto>> GetStatesAsync();
    Task<List<LookupDto>> GetDistrictsAsync(int stateId);
    Task<EqZoneDto> GetEqZoneAsync(int countryId, int stateId, int districtId, DateTime? asOn);
    Task<PeeiRatesDto> GetRatesAsync(DateTime? asOn);
    Task<decimal> GetFireBaseRateAsync(string occupancy);
    Task<List<PeeiAddonDto>> GetAddonsAsync();
    Task<List<PeeiClauseDto>> GetClausesAsync();

    // quotation (header + locations + claims + add-ons are saved together)
    Task<PeeiResponse> SaveQuotationAsync(PeeiQuotationRequest request, PeeiCaller caller);
    Task<PeeiResponse> GetSlipUrlAsync(int quotationId, PeeiCaller caller);

    // read back
    Task<List<PeeiLocationDto>> GetLocationsAsync(int quotationId);
    Task<List<PeeiClaimDto>> GetClaimsAsync(int quotationId);

    // view page (quotation list)
    Task<List<PeeiQuoteListDto>> GetQuoteListAsync(long loginId);
    Task<long> GetQuotationIdAsync(long quoteId);
    Task<PeeiResponse> DeleteQuoteAsync(long quoteId);

    // generate slip page
    Task<PeeiSlipDto> GetSlipAsync(long quoteId, long quotationId);
    Task<List<PeeiEmailRecipientDto>> SearchEmailRecipientsAsync(string searchTerm);   // Send Mail popup

    // add to compare page
    Task<List<PeeiRfqComparisonCompanyDto>> GetRfqComparisonAsync(long quoteId, long quotationId);
}