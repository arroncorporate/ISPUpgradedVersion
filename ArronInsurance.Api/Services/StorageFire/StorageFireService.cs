using System.Globalization;
using IAR.MVC10.Models.StorageFire;
using IAR.MVC10.Repositories.StorageFire;

namespace IAR.MVC10.Services.StorageFire;

public interface IStorageFireService
{
    Task<long> SaveAsync(StorageFireQuotationViewModel m, int loginId, int locationId, CancellationToken ct);
    Task UpdateAsync(StorageFireQuotationViewModel m, int loginId, int locationId, CancellationToken ct);
    Task<StorageFireQuotationViewModel?> GetAsync(long quoteId, long quotationId, CancellationToken ct);
    Task<IReadOnlyList<dynamic>> ListAsync(long loginId, int loginType, bool status, int locationId, CancellationToken ct);
    Task<IReadOnlyList<dynamic>> SearchAsync(StorageFireListSearchModel model, long loginId, int loginType, bool status, CancellationToken ct);
    // Generate Slip (page data + Excel / Word / PDF / Send Mail all use this one model)
    Task<StorageFireSlipViewModel?> GetSlipAsync(long quoteId, long quotationId, int productId, CancellationToken ct);
}

public sealed class StorageFireService : IStorageFireService
{
    private readonly IStorageFireRepository _repository;
    public StorageFireService(IStorageFireRepository repository) => _repository = repository;

    public Task<long> SaveAsync(StorageFireQuotationViewModel m, int loginId, int locationId, CancellationToken ct)
    {
        Normalize(m); Calculate(m);
        return _repository.SaveAsync(m, loginId, locationId, ct);
    }
    public Task UpdateAsync(StorageFireQuotationViewModel m, int loginId, int locationId, CancellationToken ct)
    {
        Normalize(m); Calculate(m);
        return _repository.UpdateAsync(m, loginId, locationId, ct);
    }
    public Task<StorageFireQuotationViewModel?> GetAsync(long q, long qn, CancellationToken ct) => _repository.GetAsync(q, qn, ct);
    public Task<IReadOnlyList<dynamic>> ListAsync(long loginId, int loginType, bool status, int locationId, CancellationToken ct) => _repository.ListAsync(loginId, loginType, status, locationId, ct);
    public Task<IReadOnlyList<dynamic>> SearchAsync(StorageFireListSearchModel model, long loginId, int loginType, bool status, CancellationToken ct) => _repository.SearchAsync(model, loginId, loginType, status, ct);

    public async Task<StorageFireSlipViewModel?> GetSlipAsync(long quoteId, long quotationId, int productId, CancellationToken ct)
    {
        var m = await _repository.GetAsync(quoteId, quotationId, ct);
        if (m == null) return null;
        var lookups = await _repository.GetSlipLookupsAsync(ct);
        return BuildSlip(m, lookups, productId);
    }

    // ------------------------------------------------------------------
    // Generate Slip model builder (mirrors IAR GenerateSlipRepository.GetAsync)
    // ------------------------------------------------------------------
    private static StorageFireSlipViewModel BuildSlip(StorageFireQuotationViewModel m, StorageFireSlipLookups lookups, int productId)
    {
        var locations = m.Locations ?? [];
        var slip = new StorageFireSlipViewModel
        {
            QuoteId = m.QuoteId,
            QuotationId = m.QuotationId,
            ProductId = productId > 0 ? productId : m.ProductId,
            UniqueNumber = m.UniqueNumber ?? "",
            InsuredName = m.InsuredName ?? "",
            Address = FirstText(m.InsuredAddress, locations.Select(x => x.Address).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))),
            SubjectMatter = m.SubjectMatterInsured ?? "",
            Coverage = m.Coverage ?? "",
            SpecialConditions = m.SpecialConditions ?? "",
            Notes = m.Notes ?? "",
            Deductibles = (m.Deductibles ?? [])
                .Select(x => new StorageFireSlipDeductible
                {
                    Deductible = (x.Deductible ?? "").Trim(),
                    DeductibleValue = (x.DeductibleValue ?? "").Trim()
                })
                .Where(x => x.Deductible.Length > 0 || x.DeductibleValue.Length > 0)
                .ToList(),
            PolicyPeriod = FormatDateRange(
                FirstText(m.InceptionDate, m.ProposalPolicyInceptionDate),
                FirstText(m.ExpiryDate, m.ProposalPolicyExpiryDate))
        };

        // Occupancy: distinct location occupancies (same as IAR), else the quotation occupancy.
        var occupancies = locations.Select(x => (x.Occupancy ?? "").Trim())
            .Where(x => x != "").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        slip.Occupancy = occupancies.Count > 0 ? string.Join(Environment.NewLine, occupancies) : (m.Occupancy ?? "");

        // ANNEXURE A - one row per saved location; quotations saved without locations fall back to the header values.
        var sr = 1;
        if (locations.Count > 0)
        {
            foreach (var l in locations)
                slip.Locations.Add(LocationRow(sr++, l, FirstText(l.InsuredName, l.ListedEntity, m.InsuredName)));
        }
        else if (m.TotalSumInsured > 0 || m.PayablePremium > 0)
        {
            slip.Locations.Add(LocationRow(sr++, m, FirstText(m.InsuredName, m.EntityName)));
        }
        slip.TotalBuilding = slip.Locations.Sum(x => x.Building);
        slip.TotalPlantAndMachinery = slip.Locations.Sum(x => x.PlantAndMachinery);
        slip.TotalStock = slip.Locations.Sum(x => x.Stock);
        slip.TotalFurniture = slip.Locations.Sum(x => x.Furniture);
        slip.TotalOtherContents = slip.Locations.Sum(x => x.OtherContents);
        slip.TotalSumInsured = slip.Locations.Sum(x => x.TotalSumInsured);
        slip.TotalPremiumPayable = slip.Locations.Sum(x => x.PremiumPayable);

        BuildClaims(slip, m.Claims ?? []);

        // ADD ON COVERS - resolve the name from the add-on master by id (never show a blank / id).
        foreach (var a in m.Addons ?? [])
        {
            if (!a.Selected) continue;
            var name = lookups.AddonNames.TryGetValue(a.AddonId.ToString(CultureInfo.InvariantCulture), out var n) ? n : (a.AddonName ?? "").Trim();
            if (string.IsNullOrWhiteSpace(name)) continue;
            slip.Addons.Add(new StorageFireSlipAddon { AddonName = name, AddonValue = (a.Value ?? "").Trim() });
        }

        // CLAUSES - saved as comma separated ids; show the clause name only.
        var clauseIds = (m.Clauses ?? []).ToList();
        if (clauseIds.Count == 0)
            clauseIds = (locations.Select(x => x.ClausesCsv).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in clauseIds)
        {
            var id = (raw ?? "").Trim();
            if (id == "" || !seen.Add(id)) continue;
            if (lookups.ClauseNames.TryGetValue(id, out var clauseName)) slip.Clauses.Add(clauseName);
            else if (!long.TryParse(id, out _)) slip.Clauses.Add(id);   // already a name, never a bare id
        }
        return slip;
    }

    private static StorageFireSlipLocationRow LocationRow(int sr, StorageFireQuotationViewModel x, string company)
    {
        var otherContents = x.OtherContentsAmount + (x.ExtraContents ?? []).Sum(item => item.Amount);
        var parts = x.BuildingAmount + x.PlantAndMachineryAmount + x.StockAndProcessAmount + x.FurnitureAmount + otherContents;
        var total = parts > 0 ? parts : x.TotalSumInsured;
        return new StorageFireSlipLocationRow
        {
            SrNo = sr,
            CompanyName = company,
            Address = x.InsuredAddress ?? "",
            Building = x.BuildingAmount,
            PlantAndMachinery = x.PlantAndMachineryAmount,
            Stock = x.StockAndProcessAmount,
            Furniture = x.FurnitureAmount,
            OtherContents = otherContents,
            TotalSumInsured = total,
            PremiumPayable = x.PayablePremium
        };
    }

    private static void BuildClaims(StorageFireSlipViewModel slip, IReadOnlyCollection<StorageFireClaimViewModel> claims)
    {
        if (claims.Count == 0) return;
        static decimal Incurred(StorageFireClaimViewModel c) => c.IncurredClaims != 0 ? c.IncurredClaims : c.ClaimPaid + c.ClaimOutstanding;
        static decimal Ratio(decimal incurred, decimal premium) => premium > 0 ? Math.Round(incurred / premium * 100m, 2) : 0m;

        foreach (var g in claims.GroupBy(c => string.Concat(
                     string.IsNullOrWhiteSpace(c.CompanyName) ? "Claim Experience" : c.CompanyName.Trim(),
                     string.IsNullOrWhiteSpace(c.LineOfBusiness) ? "" : " - " + c.LineOfBusiness.Trim()), StringComparer.OrdinalIgnoreCase))
        {
            var company = new StorageFireSlipClaimCompany { CompanyName = g.Key };
            foreach (var c in g.OrderBy(x => x.Year, StringComparer.Ordinal))
                company.Rows.Add(new StorageFireSlipClaimRow { Year = c.Year ?? "", Premium = c.PremiumBeforeGst, Incurred = Incurred(c), Ratio = Ratio(Incurred(c), c.PremiumBeforeGst) });
            var tp = g.Sum(x => x.PremiumBeforeGst); var ti = g.Sum(x => Incurred(x));
            company.Rows.Add(new StorageFireSlipClaimRow { Year = "TOTAL", Premium = tp, Incurred = ti, Ratio = Ratio(ti, tp), IsTotal = true });
            slip.ClaimCompanies.Add(company);
        }

        // Consolidated (year-wise) block, as in IAR - only meaningful when more than one company reported.
        if (slip.ClaimCompanies.Count > 1)
        {
            var all = new StorageFireSlipClaimCompany { CompanyName = "TOTAL (Consolidated)" };
            foreach (var y in claims.GroupBy(c => c.Year ?? "").OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                var p = y.Sum(x => x.PremiumBeforeGst); var i = y.Sum(x => Incurred(x));
                all.Rows.Add(new StorageFireSlipClaimRow { Year = y.Key, Premium = p, Incurred = i, Ratio = Ratio(i, p) });
            }
            var tp = claims.Sum(x => x.PremiumBeforeGst); var ti = claims.Sum(x => Incurred(x));
            all.Rows.Add(new StorageFireSlipClaimRow { Year = "TOTAL", Premium = tp, Incurred = ti, Ratio = Ratio(ti, tp), IsTotal = true });
            slip.ClaimCompanies.Add(all);
        }
    }

    private static string FirstText(params string?[] values) => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim() ?? "";

    private static string FormatDateRange(string from, string to)
    {
        if (!DateTime.TryParse(from, CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) ||
            !DateTime.TryParse(to, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)) return "";
        return $"{f:dd-MMM-yyyy} to {t:dd-MMM-yyyy} (Both Days Inclusive)";
    }

    private static void Normalize(StorageFireQuotationViewModel m)
    {
        m.Locations ??= []; m.Claims ??= []; m.Addons ??= []; m.Clauses ??= [];
        m.Mobile = new string((m.Mobile ?? "").Where(char.IsDigit).ToArray());
        foreach (var l in m.Locations)
        {
            l.BuildingDescription ??= ""; l.PlantAndMachineryDescription ??= "";
            l.StockAndProcessDescription ??= ""; l.FurnitureDescription ??= "";
            l.OtherContentsDescription ??= ""; l.SpecialConditions ??= ""; l.Notes ??= "";
            l.ExtraContents ??= [];
        }
    }

    private static void Calculate(StorageFireQuotationViewModel m)
    {
        if (m.Locations.Count > 0)
        {
            foreach (var l in m.Locations) CalculateLocation(l);
            m.TotalSumInsured = m.Locations.Sum(x => x.TotalSumInsured);
            m.RiskPremium = m.Locations.Sum(x => x.RiskPremium);
            m.DiscountPremium = m.Locations.Sum(x => x.DiscountPremium);
            m.AfterDiscountPremium = m.Locations.Sum(x => x.AfterDiscountPremium);
            m.EarthquakeAmount = m.Locations.Sum(x => x.EarthquakeAmount);
            m.EarthquakePremium = m.Locations.Sum(x => x.EarthquakePremium);
            m.StfiAmount = m.Locations.Sum(x => x.StfiAmount);
            m.StfiPremium = m.Locations.Sum(x => x.StfiPremium);
            m.FlopPremium = m.Locations.Sum(x => x.FlopPremium);
            m.NetPremium = m.Locations.Sum(x => x.NetPremium);
            m.FloterPremium = m.Locations.Sum(x => x.FloterPremium);
            m.KcLoadPremium = m.Locations.Sum(x => x.KcLoadPremium);
            m.GrossPremium = m.Locations.Sum(x => x.GrossPremium);
            m.ServiceTax = m.Locations.Sum(x => x.ServiceTax);
            m.PayablePremium = m.Locations.Sum(x => x.PayablePremium);
            if (m.TotalSumInsured > 0) m.RiskRate = m.RiskPremium / m.TotalSumInsured * 100m;
        }
        else CalculateLocation(m);
    }

    private static void CalculateLocation(StorageFireQuotationViewModel m)
    {
        m.TotalSumInsured = m.BuildingAmount + m.PlantAndMachineryAmount + m.StockAndProcessAmount + m.FurnitureAmount + m.OtherContentsAmount
            + (m.ExtraContents ?? []).Sum(x => x.Amount);
        m.RiskPremium = m.TotalSumInsured * m.RiskRate / 100m;
        m.DiscountPremium = m.RiskPremium * m.Discount / 100m;
        m.AfterDiscountRate = m.RiskRate * (1m - m.Discount / 100m);
        m.AfterDiscountPremium = m.RiskPremium - m.DiscountPremium;
        m.EarthquakeAmount = m.Earthquake ? m.TotalSumInsured : 0m;
        m.EarthquakePremium = m.EarthquakeAmount * m.EarthquakeRate / 100m * (1m - m.EarthquakeDiscount / 100m);
        m.StfiAmount = m.Stfi ? m.TotalSumInsured : 0m;
        m.StfiPremium = m.StfiAmount * m.StfiRate / 100m * (1m - m.StfiDiscount / 100m);
        m.FlopPremium = m.Flop ? m.Agp * m.FlopRate / 100m : 0m;
        m.FlopServiceTax = m.FlopPremium * m.ServiceTaxRate / 100m;
        m.FlopGrossPremium = m.FlopPremium + m.FlopServiceTax;
        m.NetPremium = m.AfterDiscountPremium + m.EarthquakePremium + m.StfiPremium + m.SfspPremium + m.FlopPremium;
        m.FloterPremium = m.TotalSumInsured * m.FloterRate / 100m;
        m.KcLoadPremium = m.NetPremium * m.KcLoadRate / 100m;
        m.GrossPremium = m.NetPremium + m.FloterPremium + m.KcLoadPremium;
        m.ServiceTax = m.GrossPremium * m.ServiceTaxRate / 100m;
        m.PayablePremium = m.GrossPremium + m.ServiceTax;
    }
}
