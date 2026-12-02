using ArronInsurance.Api.Crime.DTOs;

namespace ArronInsurance.Api.Services.Crime;

public interface ICrime_Risk_Calc_Service
{
    // lookups
    Task<List<CrimeListedEntityDto>> GetListedEntitiesAsync();               // Client Information : Entity
    Task<List<CrimeCompanyCodeDto>> GetCompanyCodesAsync(int entityId);      // Client Information : Company code / name
    Task<List<CrimeCoverageMasterDto>> GetCoverageMasterAsync();

    // quotation (header + policy + coverage + notes + locations + annexure are saved together)
    Task<CrimeResponse> SaveQuotationAsync(CrimeQuotationRequest request, CrimeCaller caller);
    Task<CrimeResponse> GetSlipUrlAsync(long quotationId, CrimeCaller caller);

    // read back
    Task<CrimeQuotationLoadDto> GetQuotationAsync(long quotationId);     // saved quotation for edit mode
    Task<List<CrimeLocationDto>> GetLocationsAsync(long quotationId);
}