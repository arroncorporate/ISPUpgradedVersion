using System.Globalization;
using ArronInsurance.Api.Peei.DTOs;
using ArronInsurance.Api.Peei.Repositories;

namespace ArronInsurance.Api.Peei.Services;

/// <summary>Validation + premium rules. All SQL lives in IPEEI_Risk_Calc_Repository.</summary>
public class PEEI_Risk_Calc_Service : IPEEI_Risk_Calc_Service
{
    private const int MaxLocations = 25;
    private readonly IPEEI_Risk_Calc_Repository _repo;

    public PEEI_Risk_Calc_Service(IPEEI_Risk_Calc_Repository repo) => _repo = repo;

    // ---------------- lookups (pass-through) ----------------
    public Task<List<ListedEntityDto>> GetListedEntitiesAsync() => _repo.GetListedEntitiesAsync();
    public Task<List<CompanyCodeDto>> GetCompanyCodesAsync(int entityId) => _repo.GetCompanyCodesAsync(entityId);
    public Task<List<LookupDto>> GetInsuranceCompaniesAsync() => _repo.GetInsuranceCompaniesAsync();
    public Task<List<LookupDto>> GetCountriesAsync() => _repo.GetCountriesAsync();
    public Task<List<LookupDto>> GetStatesAsync() => _repo.GetStatesAsync();
    public Task<List<LookupDto>> GetDistrictsAsync(int stateId) => _repo.GetDistrictsAsync(stateId);
    public Task<List<PeeiAddonDto>> GetAddonsAsync() => _repo.GetAddonsAsync();

    /// <summary>Standard clauses only (AddonId == 0), like GetStandard() in the aspx.cs.</summary>
    public async Task<List<PeeiClauseDto>> GetClausesAsync() =>
        (await _repo.GetClausesAsync()).Where(c => c.AddonId == 0).ToList();

    public async Task<EqZoneDto> GetEqZoneAsync(int countryId, int stateId, int districtId, DateTime? asOn)
    {
        var zone = await _repo.GetFireZoneAsync(countryId, stateId, districtId);
        var rate = await _repo.GetEqRateAsync(zone, asOn ?? DateTime.Today);
        return new EqZoneDto { Zone = zone, Rate = rate };
    }

    public Task<decimal> GetFireBaseRateAsync(string occupancy) => _repo.GetFireBaseRateAsync(occupancy);

    public Task<PeeiRatesDto> GetRatesAsync(DateTime? asOn) => _repo.GetRatesAsync(asOn ?? DateTime.Today);

    // ---------------- saved quotation (edit mode) ----------------
    public async Task<PeeiQuotationLoadDto> GetQuotationAsync(int quotationId)
    {
        var q = await _repo.GetQuotationAsync(quotationId)
                ?? throw new InvalidOperationException("Quotation " + quotationId + " was not found.");

        // The master row stores "CODE - Company name, CODE - Company name". Work out which company codes of the entity were ticked.
        if (q.ListedEntityId > 0 && !string.IsNullOrWhiteSpace(q.CompanyCodeNames))
        {
            var master = await _repo.GetCompanyCodesAsync(q.ListedEntityId);
            q.CompanyCodes = master
                .Where(m => !string.IsNullOrWhiteSpace(m.Id) &&
                            System.Text.RegularExpressions.Regex.IsMatch(q.CompanyCodeNames,
                                @"(^|,)\s*" + System.Text.RegularExpressions.Regex.Escape(m.Id.Trim()) + @"\s*-",
                                System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                .Select(m => m.Id).ToList();
        }
        return q;
    }

    // ---------------- read back ----------------
    public async Task<List<PeeiLocationDto>> GetLocationsAsync(int quotationId)
    {
        var list = await _repo.GetLocationsAsync(quotationId);
        if (list.Count == 0) return list;

        var states = await _repo.GetStatesAsync();
        var districts = new Dictionary<int, List<LookupDto>>();
        var zoneRates = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);

        foreach (var l in list)
        {
            l.StateName = states.FirstOrDefault(s => s.Id == l.StateId)?.Name ?? "";

            if (l.StateId > 0 && !districts.ContainsKey(l.StateId))
                districts[l.StateId] = await _repo.GetDistrictsAsync(l.StateId);
            l.DistrictName = districts.TryGetValue(l.StateId, out var d) ? d.FirstOrDefault(x => x.Id == l.DistrictId)?.Name ?? "" : "";

            if (!string.IsNullOrWhiteSpace(l.EqZone) && !zoneRates.ContainsKey(l.EqZone))
                zoneRates[l.EqZone] = await _repo.GetEqRateAsync(l.EqZone, DateTime.Today);
            l.EqRate = string.IsNullOrWhiteSpace(l.EqZone) ? 0m : zoneRates[l.EqZone];
        }
        return list;
    }

    public Task<List<PeeiClaimDto>> GetClaimsAsync(int quotationId) => _repo.GetClaimsAsync(quotationId);

    public async Task<PeeiResponse> GetSlipUrlAsync(int quotationId, PeeiCaller caller)
    {
        if (quotationId <= 0) return Fail("Please save the quotation first.");
        try
        {
            var quoteId = await _repo.GetQuoteIdAsync(quotationId);
            if (quoteId <= 0) return Fail("Quotation not found.");

            // remember that the slip was generated, so the View page shows "Generated"
            try { await _repo.MarkSlipGeneratedAsync(quoteId, quotationId); }
            catch { /* never block opening the slip because of this */ }

            return new PeeiResponse
            {
                Success = true,
                Id = quotationId,
                QuoteId = quoteId,
                Message = "Opening slip...",
                Url = $"/EEI/PEEIGenerateSlip.html?quoteId={quoteId}&quotationId={quotationId}&productId={caller.ProductId}"
            };
        }
        catch (Exception ex) { return Fail("Unable to open slip: " + ex.Message); }
    }

    /// <summary>"Add To Compare": returns the URL of the comparison page (insurer responses side by side).</summary>
    public async Task<PeeiResponse> GetCompareUrlAsync(int quotationId, PeeiCaller caller)
    {
        if (quotationId <= 0) return Fail("Please save the quotation first.");
        try
        {
            var quoteId = await _repo.GetQuoteIdAsync(quotationId);
            if (quoteId <= 0) return Fail("Quotation not found.");
            return new PeeiResponse
            {
                Success = true,
                Id = quotationId,
                QuoteId = quoteId,
                Message = "Opening comparison...",
                Url = $"/EEI/AddToCompare.html?quoteId={quoteId}&quotationId={quotationId}&productId={caller.ProductId}"
            };
        }
        catch (Exception ex) { return Fail("Unable to open comparison: " + ex.Message); }
    }

    // ---------------- quotation ----------------
    public async Task<PeeiResponse> SaveQuotationAsync(PeeiQuotationRequest r, PeeiCaller caller)
    {
        var error = ValidateQuotation(r, out var inception, out var expiry, out var entityId, out var insuranceCompanyId);
        if (error != null) return Fail(error);

        try
        {
            // ---- Company codes -> "CODE - Name" (what PEEI_Cocode_CoName holds) ----
            var codes = r.CompanyCodes.Select(c => (c ?? "").Trim()).Where(c => c.Length > 0)
                         .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (codes.Count == 0) return Fail("Select at least one Company Code before saving.");

            var master = await _repo.GetCompanyCodesAsync(entityId);
            var selected = codes.Select(code =>
                master.FirstOrDefault(x => string.Equals(x.Id, code, StringComparison.OrdinalIgnoreCase))
                ?? new CompanyCodeDto { Id = code, CompanyName = code }).ToList();
            var codeNames = string.Join(", ", selected.Select(x => x.Id + " - " + x.CompanyName));
            var insuredNames = string.Join(", ", selected.Select(x => x.CompanyName));

            var entityName = (await _repo.GetListedEntitiesAsync()).FirstOrDefault(x => x.Id == entityId)?.ListedEntity ?? "";
            var insuranceName = (await _repo.GetInsuranceCompaniesAsync()).FirstOrDefault(x => x.Id == insuranceCompanyId)?.Name ?? "";

            // ---- Insured: the aspx keeps HFClientID / HFGroupID = 0 when no client record is linked, so do the same
            //      instead of failing when the Entity name (e.g. "AGEL") is not a registered client ----
            var client = await _repo.FindClientAsync(caller.LocationId, r.ClientName.Trim())
                         ?? new PeeiClientDto { ClientId = 0, GroupId = 0, ClientName = r.ClientName.Trim() };

            // ---- Locations ----
            if (r.Locations.Count == 0) return Fail("Add at least one location before saving.");
            if (r.Locations.Count > MaxLocations) return Fail($"Maximum {MaxLocations} locations allowed.");

            var rates = await _repo.GetRatesAsync(inception);
            var zoneRate = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
            var fireRate = FireRateByTerm(inception, expiry);
            var seen = new HashSet<int>();
            var locations = new List<PeeiLocationDto>();

            foreach (var l in r.Locations)
            {
                if (!int.TryParse(l.LocationNo, out var no) || no < 1 || no > MaxLocations)
                    return Fail($"Location No. must be between 1 and {MaxLocations}.");
                if (!seen.Add(no)) return Fail($"Location No. {no} is used more than once.");
                if (string.IsNullOrWhiteSpace(l.Address)) return Fail($"Address is required for location {no}.");
                if (string.IsNullOrWhiteSpace(l.Occupancy)) return Fail($"Occupancy is required for location {no}.");
                if (l.StateId <= 0 || l.DistrictId <= 0) return Fail($"State and District are required for location {no}.");
                if (l.Annexure.Any(a => a.SumInsured < 0)) return Fail($"Sum insured cannot be negative (location {no}).");

                var annexure = l.Annexure.Where(a => !string.IsNullOrWhiteSpace(a.AssetLocation) || a.SumInsured != 0).ToList();
                var countryId = l.CountryId > 0 ? l.CountryId : 1;

                // never trust the client's zone / total
                var zone = await _repo.GetFireZoneAsync(countryId, l.StateId, l.DistrictId);
                if (string.IsNullOrWhiteSpace(zone))
                    return Fail($"EQ Zone could not be determined for location {no}. Please re-select the District.");
                if (!zoneRate.ContainsKey(zone)) zoneRate[zone] = await _repo.GetEqRateAsync(zone, inception);

                var si = annexure.Sum(a => a.SumInsured);
                locations.Add(new PeeiLocationDto
                {
                    Id = l.Id,
                    LocationNo = no.ToString(CultureInfo.InvariantCulture),
                    CompanyName = string.IsNullOrWhiteSpace(l.CompanyName) ? selected[0].CompanyName : l.CompanyName.Trim(),
                    InsuredName = insuredNames,
                    Address = l.Address.Trim(),
                    Occupancy = l.Occupancy.Trim(),
                    CountryId = countryId,
                    StateId = l.StateId,
                    DistrictId = l.DistrictId,
                    EqZone = zone,
                    EqRate = zoneRate[zone],
                    Annexure = annexure,
                    TotalSumInsured = si,
                    Premium = LocPremium(si, fireRate, zoneRate[zone], rates, r)
                });
            }
            locations = locations.OrderBy(x => int.Parse(x.LocationNo, CultureInfo.InvariantCulture)).ToList();

            // ---- Claims ----
            var claims = new List<PeeiClaimDto>();
            foreach (var c in r.Claims)
            {
                if (c.Premium < 0 || c.Claim < 0) return Fail("Premium and claim cannot be negative.");
                if (c.Premium == 0 && c.Claim == 0) continue;                     // empty year rows are skipped, as in the aspx
                if (string.IsNullOrWhiteSpace(c.CompanyName)) return Fail("Company name is required for claim details.");
                if (string.IsNullOrWhiteSpace(c.Year)) continue;
                claims.Add(new PeeiClaimDto
                {
                    CompanyName = c.CompanyName.Trim(),
                    Year = c.Year.Trim(),
                    LineOfBusiness = (c.LineOfBusiness ?? "").Trim(),
                    Premium = c.Premium,
                    Claim = c.Claim,
                    Incident = (c.Incident ?? "").Trim(),
                    ClaimRatio = c.Premium > 0 ? Math.Round(c.Claim / c.Premium * 100m, 2) : 0m   // claim / premium x 100
                });
            }

            // ---- Add-ons + clauses ----
            var addonMaster = await _repo.GetAddonsAsync();
            var addons = new List<PeeiAddonSave>();
            foreach (var a in r.Addons.GroupBy(x => x.Id).Select(g => g.First()))
            {
                var m = addonMaster.FirstOrDefault(x => x.Id == a.Id);
                if (m == null) continue;
                if (a.Amount < 0) return Fail("Add-on amount cannot be negative.");
                addons.Add(new PeeiAddonSave { AddonId = m.Id, AddonType = m.Type, Amount = a.Amount, Rate = m.Rate, Premium = R2(a.Amount * m.Rate / 100m), Text = (a.Text ?? "").Trim() });
            }

            var clauseMaster = await _repo.GetClausesAsync();
            var clauseIds = new List<int>();
            clauseIds.AddRange(r.ClauseIds.Where(id => clauseMaster.Any(c => c.Id == id && c.AddonId == 0)));      // ticked standard clauses
            clauseIds.AddRange(clauseMaster.Where(c => c.AddonId != 0 && addons.Any(a => a.AddonId == c.AddonId)).Select(c => c.Id)); // clauses of ticked add-ons
            var clauseText = string.Concat(clauseIds.Distinct().Select(id => id.ToString(CultureInfo.InvariantCulture) + ","));

            // ---- Totals ----
            var totals = CalculateTotals(r, locations, fireRate, rates);

            var pkg = new PeeiSavePackage
            {
                Request = r,
                Totals = totals,
                Inception = inception,
                Expiry = expiry,
                EntityId = entityId,
                EntityName = entityName,
                InsuranceCompanyName = insuranceName,
                CompanyCodeNames = codeNames,
                Clauses = clauseText,
                Client = client,
                Locations = locations,
                Claims = claims,
                Addons = addons
            };

            var (quotationId, quoteId) = await _repo.SaveQuotationAsync(pkg, caller);
            string quoteNumber;
            try { quoteNumber = await _repo.GetQuoteNumberAsync(quoteId); }
            catch { quoteNumber = ""; }                  // the quotation is already saved - never fail the save because of this
            return new PeeiResponse
            {
                Success = true,
                Id = quotationId,
                QuoteId = quoteId,
                QuoteNumber = quoteNumber,
                Totals = totals,
                Message = r.Id > 0 ? "Quotation updated successfully." : "Quotation saved successfully."
            };
        }
        catch (Exception ex) { return Fail("Unable to save quotation: " + ex.Message); }
    }

    private static string? ValidateQuotation(PeeiQuotationRequest r, out DateTime inception, out DateTime expiry, out int entityId, out long insuranceCompanyId)
    {
        inception = expiry = default; entityId = 0; insuranceCompanyId = 0;
        if (!int.TryParse(r.ListedEntityId, out entityId) || entityId <= 0) return "Entity is required.";
        if (string.IsNullOrWhiteSpace(r.ClientName)) return "Insured name is required.";
        if (!DateTime.TryParse(r.InceptionDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out inception)) return "Inception date is required.";
        if (!DateTime.TryParse(r.ExpiryDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out expiry)) return "Expiry date is required.";
        if (expiry < inception) return "Expiry date cannot be before inception date.";
        if (!long.TryParse(r.InsuranceCompanyId, out insuranceCompanyId) || insuranceCompanyId <= 0) return "Insurance company is required.";
        if (!string.IsNullOrWhiteSpace(r.Mobile) && (r.Mobile.Length != 10 || !r.Mobile.All(char.IsDigit))) return "Mobile number must be 10 digits.";
        if (new[] { r.DiscFire, r.DiscEq, r.DiscStfi, r.DiscTerror }.Any(d => d < 0 || d > 100)) return "Discount must be between 0 and 100.";
        return null;
    }

    // <=2y 1.75 | >2y 2.00 | >5y 2.25 | >10y 2.50  (full completed years) - ApplyEquipmentAgeLoading() in the aspx.cs
    private static decimal FireRateByTerm(DateTime inception, DateTime expiry)
    {
        var years = expiry.Year - inception.Year;
        if (expiry < inception.AddYears(years)) years--;
        return years > 10 ? 2.50m : years > 5 ? 2.25m : years > 2 ? 2.00m : 1.75m;
    }

    private static decimal R2(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    // Fire / EQ / STFI: SI x rate x (1 - disc) / 1000.   Terror: Round(SI x rate x (1 - disc), 0) / 100  (EEI's own formula, kept as in the aspx.cs)
    private static decimal PerMille(decimal si, decimal rate, decimal disc) => R2(si * rate * (1 - disc / 100m) / 1000m);
    private static decimal TerrorPrem(decimal si, decimal rate, decimal disc) =>
        R2(Math.Round(si * rate * (1 - disc / 100m), 0, MidpointRounding.AwayFromZero) / 100m);

    /// <summary>Quotation-level premium (SAVED into PEEI_Quotation_master).</summary>
    private static PeeiTotalsDto CalculateTotals(PeeiQuotationRequest r, List<PeeiLocationDto> locations, decimal fireRate, PeeiRatesDto rates)
    {
        var si = locations.Sum(l => l.TotalSumInsured);
        // EQ base rate = highest zone rate among the locations (conservative), applied to total SI
        var eqRate = locations.Count == 0 ? 0m : locations.Max(l => l.EqRate);

        var t = new PeeiTotalsDto
        {
            SumInsured = si,
            FireRate = fireRate,
            EqRate = eqRate,
            StfiRate = rates.Stfi,
            TerrorRate = rates.Terror,
            GstPer = rates.Gst
        };
        t.FireGross = R2(si * fireRate / 1000m);
        t.FireDiscount = R2(t.FireGross * r.DiscFire / 100m);
        t.Fire = t.FireGross - t.FireDiscount;
        t.Eq = r.Eq ? PerMille(si, eqRate, r.DiscEq) : 0m;
        t.Stfi = r.Stfi ? PerMille(si, rates.Stfi, r.DiscStfi) : 0m;
        t.Terror = r.Terror ? TerrorPrem(si, rates.Terror, r.DiscTerror) : 0m;
        t.Addons = t.Eq + t.Stfi + t.Terror;
        t.Net = t.Fire + t.Addons;
        t.Gst = R2(t.Net * t.GstPer / 100m);
        t.Payable = t.Net + t.Gst;
        return t;
    }

    /// <summary>Per-location premium (stored in PEEI_PremiumDetailsJson) - CalculateLocationPremium() in the aspx.cs.</summary>
    private static PeeiLocPremiumDto LocPremium(decimal si, decimal fireRate, decimal eqBase, PeeiRatesDto rates, PeeiQuotationRequest r)
    {
        var p = new PeeiLocPremiumDto
        {
            FireRate = Math.Round(fireRate * (1 - r.DiscFire / 100m), 6),
            EqRate = Math.Round(eqBase * (1 - r.DiscEq / 100m), 6),
            StfiRate = Math.Round(rates.Stfi * (1 - r.DiscStfi / 100m), 6),
            TerrorRate = Math.Round(rates.Terror * (1 - r.DiscTerror / 100m), 6)
        };
        p.FirePremium = R2(si * p.FireRate / 1000m);
        p.EqPremium = r.Eq ? R2(si * p.EqRate / 1000m) : 0m;
        p.StfiPremium = r.Stfi ? R2(si * p.StfiRate / 1000m) : 0m;
        p.TerrorPremium = r.Terror ? R2(Math.Round(si * p.TerrorRate, 0, MidpointRounding.AwayFromZero) / 100m) : 0m;
        p.NetPremium = p.FirePremium + p.EqPremium + p.StfiPremium + p.TerrorPremium;
        return p;
    }

    private static PeeiResponse Fail(string m) => new() { Success = false, Message = m };
}