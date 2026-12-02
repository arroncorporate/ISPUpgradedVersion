using ArronInsurance.Api.Crime.DTOs;

namespace ArronInsurance.Api.Crime.Repositories;

/// <summary>Data access only (the new Crime_* tables / stored procedures). No business rules here.</summary>
public interface ICrime_Risk_Calc_Repository
{
    // lookups
    Task<List<CrimeListedEntityDto>> GetListedEntitiesAsync();               // Client Information : Entity
    Task<List<CrimeCompanyCodeDto>> GetCompanyCodesAsync(int entityId);      // Client Information : Company code / name
    Task<CrimeClientDto?> FindClientAsync(int locationId, string clientName); // registered client of the entity (optional)
    Task<List<CrimeCoverageMasterDto>> GetCoverageMasterAsync();

    // quotation (header + policy + coverage + notes + locations + annexure in ONE transaction)
    Task<(long QuotationId, long QuoteId)> SaveQuotationAsync(CrimeSavePackage pkg, CrimeCaller caller);
    Task<long> GetQuoteIdAsync(long quotationId);
    Task<string> GetQuoteNumberAsync(long quoteId);                 // Crime_QuotationHeader_Master.QuoteNumber
    Task MarkSlipGeneratedAsync(long quoteId, long quotationId);    // Generate_Slip_Status = 1

    // read back
    Task<CrimeQuotationLoadDto?> GetQuotationAsync(long quotationId);   // header + policy + coverage + notes (edit mode)
    Task<List<CrimeLocationDto>> GetLocationsAsync(long quotationId);   // locations with annexure rows + note
}