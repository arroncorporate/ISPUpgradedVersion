using ArronInsurance.Api.Peei.DTOs;

namespace ArronInsurance.Api.Peei.Repositories;

/// <summary>Data access only (existing stored procedures / tables). No business rules here.</summary>
public interface IPEEI_Risk_Calc_Repository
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

    // quotation (header + master + locations + claims + addons in ONE transaction)
    Task<(int QuotationId, long QuoteId)> SaveQuotationAsync(PeeiSavePackage pkg, PeeiCaller caller);
    Task<long> GetQuoteIdAsync(int quotationId);
    Task<string> GetQuoteNumberAsync(long quoteId);              // PEEI_QuotationHeader_Master.QuoteNumber
    Task MarkSlipGeneratedAsync(long quoteId, int quotationId);  // Generate_Slip_Status = 1

    // read back
    Task<List<PeeiLocationDto>> GetLocationsAsync(int quotationId);
    Task<List<PeeiClaimDto>> GetClaimsAsync(int quotationId);
    Task<PeeiQuotationLoadDto?> GetQuotationAsync(int quotationId);   // header + master + add-ons of a saved quotation (edit mode)
}