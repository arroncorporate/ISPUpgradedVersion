using ArronInsurance.Api.Peei.DTOs;

namespace ArronInsurance.Api.Peei.Services;

public interface IPEEI_Risk_Calc_Service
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
    Task<PeeiResponse> GetCompareUrlAsync(int quotationId, PeeiCaller caller);   // "Add To Compare" button

    // read back
    Task<List<PeeiLocationDto>> GetLocationsAsync(int quotationId);
    Task<List<PeeiClaimDto>> GetClaimsAsync(int quotationId);
    Task<PeeiQuotationLoadDto> GetQuotationAsync(int quotationId);    // saved quotation for edit mode
}