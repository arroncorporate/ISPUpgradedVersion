using System.Globalization;
using ArronInsurance.Api.Peei.DTOs;
using ArronInsurance.Api.Peei.Repositories;

namespace ArronInsurance.Api.Peei.Services;

/// <summary>Validation + premium rules. All SQL lives in IPEEI_Risk_Calc_Repository.</summary>
public class PEEIGenerateSlip_Service : IPEEIGenerateSlip_Service
{
    private const int MaxLocations = 25;
    private readonly IPEEIGenerateSlip_Repository _repo;

    public PEEIGenerateSlip_Service(IPEEIGenerateSlip_Repository repo) => _repo = repo;

    // ---------------- lookups (pass-through) ----------------
    public Task<List<ListedEntityDto>> GetListedEntitiesAsync() => _repo.GetListedEntitiesAsync();
    public Task<List<CompanyCodeDto>> GetCompanyCodesAsync(int entityId) => _repo.GetCompanyCodesAsync(entityId);
    public Task<List<LookupDto>> GetInsuranceCompaniesAsync() => _repo.GetInsuranceCompaniesAsync();
    public Task<List<LookupDto>> GetCountriesAsync() => _repo.GetCountriesAsync();
    public Task<List<LookupDto>> GetStatesAsync() => _repo.GetStatesAsync();
    public Task<List<LookupDto>> GetDistrictsAsync(int stateId) => _repo.GetDistrictsAsync(stateId);
    public Task<List<PeeiAddonDto>> GetAddonsAsync() => _repo.GetAddonsAsync();

    /// <summary>Send Mail popup search: same rules as the CGL module (2..400 characters).</summary>
    public Task<List<PeeiEmailRecipientDto>> SearchEmailRecipientsAsync(string searchTerm)
    {
        if (string.IsNullOrWhiteSpace(searchTerm))
            throw new ArgumentException("Search term is required.");

        var term = searchTerm.Trim();
        if (term.Length > 400)
            throw new ArgumentException("Search term cannot exceed 400 characters.");

        return term.Length < 2
            ? Task.FromResult(new List<PeeiEmailRecipientDto>())
            : _repo.SearchEmailRecipientsAsync(term);
    }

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
            return new PeeiResponse
            {
                Success = true,
                Id = quotationId,
                QuoteId = quoteId,
                Message = "Opening slip...",
                Url = $"/PEEIGenerateSlip.html?quoteId={quoteId}&quotationId={quotationId}&productId={caller.ProductId}"
            };
        }
        catch (Exception ex) { return Fail("Unable to open slip: " + ex.Message); }
    }

    // ---------------- add to compare ----------------
    public Task<List<PeeiRfqComparisonCompanyDto>> GetRfqComparisonAsync(long quoteId, long quotationId)
    {
        if (quoteId <= 0 || quotationId <= 0)
            throw new ArgumentException("Quote id / quotation id is missing.");
        return _repo.GetRfqComparisonAsync(quoteId, quotationId);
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
            return new PeeiResponse
            {
                Success = true,
                Id = quotationId,
                QuoteId = quoteId,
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

    // =====================================================================
    //  VIEW PAGE
    // =====================================================================
    public async Task<List<PeeiQuoteListDto>> GetQuoteListAsync(long loginId)
    {
        var list = await _repo.GetQuoteListAsync(loginId);
        var numbers = await _repo.GetQuoteNumbersAsync();
        foreach (var x in list)
            x.QuoteNumber = numbers.TryGetValue(x.QuoteId, out var n) ? n : "";
        return list;
    }
    public Task<long> GetQuotationIdAsync(long quoteId) => _repo.GetQuotationIdByQuoteAsync(quoteId);

    public async Task<PeeiResponse> DeleteQuoteAsync(long quoteId)
    {
        if (quoteId <= 0) return Fail("Invalid quotation.");
        try
        {
            await _repo.DeleteQuoteAsync(quoteId);
            return new PeeiResponse { Success = true, Message = "Quotation deleted successfully." };
        }
        catch (Exception ex) { return Fail("Unable to delete quotation: " + ex.Message); }
    }

    // =====================================================================
    //  GENERATE SLIP PAGE  (LoadSlipData + the Build...Section methods of the old aspx.cs)
    // =====================================================================
    private static readonly CultureInfo SlipIndia = new("en-IN");
    private static readonly CultureInfo SlipInv = CultureInfo.InvariantCulture;
    private const string DefaultTheft = "10% of Claim amount subject to minimum of Rs 50,000/- for each and every claim.";
    private const string DefaultOther = "5% of Claims Amount subject to a minimum of Rs. 10,000/- for each and every claim.";

    public async Task<PeeiSlipDto> GetSlipAsync(long quoteId, long quotationId)
    {
        var h = await _repo.GetSlipHeaderAsync(quoteId, quotationId)
                ?? throw new InvalidOperationException("No quotation record found.");
        var locs = await _repo.GetSlipLocationsAsync(quotationId);

        var slip = new PeeiSlipDto
        {
            QuoteId = quoteId,
            QuoteNumber = await _repo.GetQuoteNumberAsync(quoteId),
            QuotationId = quotationId,
            InsuredName = h.InsuredName,
            Address = locs.Count > 0 ? locs[0].Address : "",
            PolicyType = string.IsNullOrWhiteSpace(h.PolicyType) ? "PEEI" : h.PolicyType,
            SubjectMatter = h.SubjectMatter,
            Coverage = h.Coverage,
            SumInsured = Money(h.TotalSumInsured),
            PolicyPeriod = h.Inception == DateTime.MinValue || h.Expiry == DateTime.MinValue ? ""
                : $"{h.Inception:dd-MMM-yyyy} to {h.Expiry:dd-MMM-yyyy} (Both Days Inclusive)",
            TheftDeductible = string.IsNullOrWhiteSpace(h.TheftDeductible) ? DefaultTheft : h.TheftDeductible.Trim(),
            OtherClaimsDeductible = string.IsNullOrWhiteSpace(h.OtherDeductible) ? DefaultOther : h.OtherDeductible.Trim()
        };

        // occupancy: distinct values of all locations, else the header value
        slip.Occupancy = locs.Select(l => l.Occupancy).Where(o => !string.IsNullOrEmpty(o)).Distinct().ToList();
        if (slip.Occupancy.Count == 0 && !string.IsNullOrEmpty(h.Occupancy)) slip.Occupancy.Add(h.Occupancy);

        // annexure A (rows live in PEEI_AnnexureRowsJson of every location)
        decimal total = 0; var sr = 1;
        foreach (var loc in locs)
            foreach (var row in ParseJsonRows(loc.AnnexureJson))
            {
                var place = CleanText(Pick(row, "location", "currentlocation", "currentassetlocation", "assetlocation", "sitelocation", "locationname", "site"));
                var siText = Pick(row, "suminsured", "sum_insured", "si");
                if (place == "" && siText == "") continue;       // stray blank row in the saved JSON
                decimal.TryParse(siText.Replace(",", ""), NumberStyles.Any, SlipInv, out var si);
                total += si;
                slip.Annexure.Add(new PeeiSlipAnnexRowDto
                {
                    SrNo = sr++,
                    CompanyName = loc.InsuredName,
                    Address = loc.Address,
                    CurrentAssetLocation = place,
                    SumInsured = Money(si),
                    UnitDetails = Pick(row, "unitdetails", "unit_details", "po"),
                    InstallationDate = Pick(row, "installdate", "installationdate", "installation_date"),
                    SerialNumber = Pick(row, "serialno", "serialnumber", "assetid"),
                    ManufacturingYear = Pick(row, "manufyear", "manufacturingyear", "manufacturing_year")
                });
            }
        slip.AnnexureTotal = Money(total);

        slip.ClaimCards = BuildClaimCards(await _repo.GetClaimsAsync((int)quotationId));

        // add-ons: saved rows joined to the master for the name
        var master = await _repo.GetAddonsAsync();
        slip.Addons = (from a in await _repo.GetQuotationAddonsAsync(quotationId)
                       join m in master on a.AddonId equals m.Id
                       select new PeeiSlipAddonDto { AddonName = m.Name, AddonValue = a.Text }).ToList();

        // clauses: only the ids saved on the quotation ("1,2,5,")
        var ids = new HashSet<string>((h.Clauses ?? "").Split(',').Select(x => x.Trim()).Where(x => x != ""));
        slip.Clauses = (await _repo.GetClausesAsync()).Where(c => ids.Contains(c.Id.ToString(SlipInv))).Select(c => c.Name).ToList();

        // special conditions / note are comma separated in the DB
        slip.SpecialConditions = SplitDb(h.SpecialConditions).Select(CleanText).Where(x => x != "").ToList();
        slip.Notes = SplitDb(h.Note).Select(CleanText).Where(x => x != "").ToList();
        if (slip.Notes.Count == 0 && !string.IsNullOrWhiteSpace(h.Note)) slip.Notes.Add(CleanText(h.Note));
        return slip;
    }

    private static List<PeeiSlipClaimCardDto> BuildClaimCards(List<PeeiClaimDto> rows)
    {
        var cards = new List<PeeiSlipClaimCardDto>();
        if (rows.Count == 0) return cards;

        PeeiSlipClaimRowDto Total(IEnumerable<PeeiClaimDto> g)
        {
            var p = g.Sum(x => x.Premium); var c = g.Sum(x => x.Claim);
            return new PeeiSlipClaimRowDto { Year = "TOTAL", Premium = Dec3(p), Incurred = Dec3(c), Ratio = Ratio(p, c), IsTotal = true };
        }

        foreach (var g in rows.GroupBy(x => x.CompanyName).OrderBy(g => g.Key))
        {
            var card = new PeeiSlipClaimCardDto { CompanyName = g.Key };
            card.Rows.AddRange(g.Select(x => new PeeiSlipClaimRowDto
            { Year = x.Year, Premium = Dec3(x.Premium), Incurred = Dec3(x.Claim), Ratio = Ratio(x.Premium, x.Claim), Remark = x.Incident }));
            card.Rows.Add(Total(g));
            cards.Add(card);
        }

        var all = new PeeiSlipClaimCardDto { CompanyName = "TOTAL (Consolidated)" };
        foreach (var g in rows.GroupBy(x => x.Year).OrderBy(g => g.Key))
        {
            var p = g.Sum(x => x.Premium); var c = g.Sum(x => x.Claim);
            var remarks = g.Select(x => (x.Incident ?? "").Trim()).Where(x => x.Length > 0).Distinct();
            all.Rows.Add(new PeeiSlipClaimRowDto { Year = g.Key, Premium = Dec3(p), Incurred = Dec3(c), Ratio = Ratio(p, c), Remark = string.Join("; ", remarks) });
        }
        all.Rows.Add(Total(rows));
        cards.Add(all);
        return cards;
    }

    private static string Money(decimal v) => Math.Round(v, 0).ToString("N0", SlipIndia);
    private static string Dec3(decimal v) => v == 0 ? "0" : v.ToString("N3", SlipInv);
    private static string Ratio(decimal prem, decimal claim) =>
        (prem == 0 ? 0m : Math.Round(claim / prem * 100m, 2)).ToString("N2", SlipInv) + "%";

    private static string Norm(string s) => new string((s ?? "").Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    /// <summary>JSON array of objects -> list of (normalised key -> text). Bad JSON never blocks the slip.</summary>
    private static List<Dictionary<string, string>> ParseJsonRows(string json)
    {
        var list = new List<Dictionary<string, string>>();
        if (string.IsNullOrWhiteSpace(json)) return list;
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != System.Text.Json.JsonValueKind.Array) return list;
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                if (el.ValueKind != System.Text.Json.JsonValueKind.Object) continue;
                var d = new Dictionary<string, string>();
                foreach (var p in el.EnumerateObject())
                    d[Norm(p.Name)] = (p.Value.ValueKind == System.Text.Json.JsonValueKind.String ? p.Value.GetString() : p.Value.ToString())?.Trim() ?? "";
                list.Add(d);
            }
        }
        catch { }
        return list;
    }

    /// <summary>Case / underscore insensitive key lookup (same idea as GetJsonValue in the old page).</summary>
    private static string Pick(Dictionary<string, string> row, params string[] keys)
    {
        foreach (var k in keys) if (row.TryGetValue(Norm(k), out var v) && v != "") return v;
        return "";
    }

    private static IEnumerable<string> SplitDb(string v) =>
        (v ?? "").Replace("\r\n", ",").Replace("\n", ",").Replace("\r", ",")
                 .Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x != "");

    /// <summary>Removes corrupted bullet characters that were already saved in the DB.</summary>
    private static string CleanText(string v)
    {
        var s = (v ?? "").Trim();
        s = s.Replace("\u00E2\u20AC\u201C", "-").Replace("\u00E2\u20AC\u201D", "-");
        foreach (var bad in new[] { "\u00E2\u20AC\u00A2", "\u00E2\u20AC\u02DC", "\u00E2\u20AC" }) s = s.Replace(bad, "");
        s = s.Trim();
        while (s.StartsWith("\u2022") || s.StartsWith("&#8226;", StringComparison.OrdinalIgnoreCase))
            s = (s.StartsWith("\u2022") ? s[1..] : s[7..]).TrimStart();
        return s;
    }

    private static PeeiResponse Fail(string m) => new() { Success = false, Message = m };
}