using IAR.MVC10.Models.Engineering;
using IAR.MVC10.Repositories.Engineering;


namespace IAR.MVC10.Services.Engineering;

public interface IEngineeringAboveRiskService
{
    Task<EngineeringAboveRiskViewModel> LoadAsync(long quoteId, long quotationId, int productId, CancellationToken ct);
    Task<IReadOnlyList<LookupItem>> GetCompanyCodesAsync(int entityId, CancellationToken ct);
    Task<IReadOnlyList<LookupItem>> GetDistrictsAsync(int stateId, CancellationToken ct);
    Task<EARLocationRateResult> GetLocationRatesAsync(string occupancy, int stateId, int districtId, string? inceptionDate, int policyMonths, CancellationToken ct);
    EARLocationViewModel CalculateLocation(EARLocationViewModel location);
    EARCalculationResult Calculate(EARCalculationRequest request);
    Task<SaveResult> SaveAsync(EngineeringAboveRiskViewModel model, int loginId, int locationId, CancellationToken ct);
    Task<SaveResult> UpdateAsync(EngineeringAboveRiskViewModel model, int loginId, int locationId, CancellationToken ct);

    Task<EngineeringAboveRiskViewModel> LoadFormLookupsAsync(
    CancellationToken ct);

    Task<IReadOnlyList<LookupItem>> GetStatesAsync(
        CancellationToken ct);
}

public sealed record LookupItem(string Value, string Text);

public class SaveResult
{
    public bool Success { get; set; }
    public string Message { get; set; } = "";
    public long QuoteId { get; set; }
    public long QuotationId { get; set; }
    public string UniqueNumber { get; set; } = "";
    public int ProductId { get; set; }
}

public sealed class EARCalculationResult
{
    public decimal TotalSumInsured { get; init; }
    public decimal BasicPremium { get; init; }
    public decimal STFIPremium { get; init; }
    public decimal EQPremium { get; init; }
    public decimal TerrorismPremium { get; init; }
    public decimal PremiumBeforeGST { get; init; }
    public decimal GstAmount { get; init; }
    public decimal FinalPremium { get; init; }
    public List<EARLocationViewModel> Locations { get; init; } = new();
}

public sealed class EARLocationRateResult
{
    public string Occupancy { get; init; } = "";
    public string RiskCode { get; init; } = "";
    public string Zone { get; init; } = "";
    public decimal EqAnnualRate { get; init; }
    public decimal EqRate { get; init; }
    public decimal RateFMonth { get; init; }
    public decimal Pc10Months { get; init; }
    public decimal RateTenMonth { get; init; }
    public decimal Pc24Months { get; init; }
    public decimal Rate24Month { get; init; }
    /// <summary>STFI annual rate from the master (aspx: cs.GetSTFIRate("EAR", date)).</summary>
    public decimal StfiAnnualRate { get; init; }
    /// <summary>STFI rate for the project period = annual / 12 x period (aspx PolicyPeriodEvent, 3 decimals).</summary>
    public decimal StfiRate { get; init; }
}
