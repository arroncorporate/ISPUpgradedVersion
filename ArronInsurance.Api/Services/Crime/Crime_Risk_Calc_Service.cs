using System.Globalization;
using ArronInsurance.Api.Crime.DTOs;
using ArronInsurance.Api.Crime.Repositories;

namespace ArronInsurance.Api.Services.Crime;

/// <summary>
/// Validation + rules for the Crime Master page. All SQL lives in ICrime_Risk_Calc_Repository.
/// There is NO premium / rate / discount / GST logic - the Crime RFQ has none.
/// </summary>
public class Crime_Risk_Calc_Service : ICrime_Risk_Calc_Service
{
    private const int MaxLocations = 25;
    private readonly ICrime_Risk_Calc_Repository _repo;

    public Crime_Risk_Calc_Service(ICrime_Risk_Calc_Repository repo) => _repo = repo;

    // ---------------- lookups (pass-through) ----------------
    public Task<List<CrimeListedEntityDto>> GetListedEntitiesAsync() => _repo.GetListedEntitiesAsync();
    public Task<List<CrimeCompanyCodeDto>> GetCompanyCodesAsync(int entityId) => _repo.GetCompanyCodesAsync(entityId);
    public Task<List<CrimeCoverageMasterDto>> GetCoverageMasterAsync() => _repo.GetCoverageMasterAsync();

    // ---------------- read back ----------------
    public async Task<CrimeQuotationLoadDto> GetQuotationAsync(long quotationId)
    {
        var q = await _repo.GetQuotationAsync(quotationId)
            ?? throw new InvalidOperationException("Quotation " + quotationId + " was not found.");

        // The master row stores "CODE - Company name, CODE - Company name". Work out which company codes of the entity were ticked.
        if (q.ListedEntityId > 0 && !string.IsNullOrWhiteSpace(q.CompanyCodeNames))
        {
            var master = await _repo.GetCompanyCodesAsync(q.ListedEntityId);
            var saved = q.CompanyCodeNames.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            q.CompanyCodes = master
                .Where(m => saved.Any(sv => sv.StartsWith(m.Id + " - ", StringComparison.OrdinalIgnoreCase) || string.Equals(sv, m.Id, StringComparison.OrdinalIgnoreCase)))
                .Select(m => m.Id).ToList();
        }
        return q;
    }

    public Task<List<CrimeLocationDto>> GetLocationsAsync(long quotationId) => _repo.GetLocationsAsync(quotationId);

    // ---------------- save ----------------
    public async Task<CrimeResponse> SaveQuotationAsync(CrimeQuotationRequest request, CrimeCaller caller)
    {
        if (request == null) return Fail("Request is empty.");

        // ---- client information : Entity + Company code / Company Name ----
        if (request.ListedEntityId <= 0) return Fail("Entity is required.");
        var codes = request.CompanyCodes.Select(Clean).Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (codes.Count == 0) return Fail("Select at least one Company Code.");

        var entityName = (await _repo.GetListedEntitiesAsync()).FirstOrDefault(e => e.Id == request.ListedEntityId)?.ListedEntity ?? "";
        var master = await _repo.GetCompanyCodesAsync(request.ListedEntityId);
        var selected = codes.Select(code => master.FirstOrDefault(m => string.Equals(m.Id, code, StringComparison.OrdinalIgnoreCase))
                                            ?? new CrimeCompanyCodeDto { Id = code, CompanyName = code }).ToList();
        var codeNames = string.Join(", ", selected.Select(x => x.Id + " - " + x.CompanyName));   // Crime_Cocode_CoName
        var companyNames = string.Join(", ", selected.Select(x => x.CompanyName));               // Crime_CompanyName

        // registered client of the entity (optional): 0 / 0 when the entity is not a registered client, same as PEEI
        var client = await _repo.FindClientAsync(caller.LocationId, entityName)
                     ?? new CrimeClientDto { ClientId = 0, GroupId = 0, ClientName = entityName };

        // ---- policy details ----
        var insured = Clean(request.InsuredName);
        var policyType = Clean(request.PolicyType);
        if (insured.Length == 0) return Fail("Insured Name is mandatory.");
        if (policyType.Length == 0) return Fail("Policy Type is mandatory.");
        if (request.PolicyFrom == null || request.PolicyTo == null) return Fail("Policy Period (From / To) is mandatory.");
        if (request.PolicyTo.Value.Date < request.PolicyFrom.Value.Date) return Fail("Policy Period 'To' date cannot be before 'From' date.");

        // ---- coverage ----
        var coverage = request.Coverage
            .Where(c => !string.IsNullOrWhiteSpace(c.Text))
            .Select((c, i) => new CrimeCoverageLineDto
            {
                CoverageId = c.CoverageId > 0 ? c.CoverageId : null,
                ParentId = c.ParentId > 0 ? c.ParentId : null,
                Text = Clean(c.Text),
                SortOrder = c.SortOrder > 0 ? c.SortOrder : i + 1
            }).ToList();
        if (coverage.Count == 0) return Fail("Select at least one Coverage.");

        // ---- locations ----
        if (request.Locations.Count == 0) return Fail("Add at least one location before saving.");
        if (request.Locations.Count > MaxLocations) return Fail("Maximum " + MaxLocations + " locations allowed.");

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var locations = new List<CrimeLocationDto>();
        foreach (var l in request.Locations)
        {
            var no = Clean(l.LocationNo);
            if (no.Length == 0) return Fail("Location No. is mandatory.");
            if (!seen.Add(no)) return Fail("Location No. " + no + " is entered more than once.");

            var company = Clean(l.CompanyName);
            if (company.Length == 0) return Fail($"Location {no}: Company Name is mandatory.");
            var name = Clean(l.InsuredName); var biz = Clean(l.BusinessDescription);
            var addr = Clean(l.Address); var terr = Clean(l.Territory);
            if (name.Length == 0) return Fail($"Location {no}: Insured Name is mandatory.");
            if (biz.Length == 0) return Fail($"Location {no}: Business Description is mandatory.");
            if (addr.Length == 0) return Fail($"Location {no}: Address is mandatory.");
            if (terr.Length == 0) return Fail($"Location {no}: Territory is mandatory.");
            if (l.LimitOfIndemnity <= 0) return Fail($"Location {no}: Limit of Indemnity must be greater than zero.");

            var basis = Clean(l.LimitBasis);
            locations.Add(new CrimeLocationDto
            {
                Id = l.Id,
                LocationNo = no,
                CompanyName = company,
                InsuredName = name,
                BusinessDescription = biz,
                Address = addr,
                Territory = terr,
                LimitOfIndemnity = Math.Round(l.LimitOfIndemnity, 2),
                LimitBasis = basis,
                LimitText = FormatLoi(l.LimitOfIndemnity, basis),   // always rebuilt on the server
                Note = Clean(l.Note),
                Annexure = l.Annexure
                    .Where(a => !string.IsNullOrWhiteSpace(a.Description) || !string.IsNullOrWhiteSpace(a.Remarks))
                    .Select(a => new CrimeAnnexureRowDto
                    {
                        Description = string.IsNullOrWhiteSpace(a.Description) ? "-" : Clean(a.Description),
                        Remarks = Clean(a.Remarks)
                    }).ToList()
            });
        }
        locations = locations.OrderBy(l => int.TryParse(l.LocationNo, out var n) ? n : int.MaxValue).ThenBy(l => l.LocationNo).ToList();

        var pkg = new CrimeSavePackage
        {
            QuotationId = request.Id,
            QuoteId = request.QuoteId,
            EntityId = request.ListedEntityId,
            EntityName = entityName,
            CompanyCodeNames = codeNames,
            CompanyNames = companyNames,
            FirstCompanyCode = codes[0],
            Client = client,
            InsuredName = insured,
            Address = locations[0].Address,
            PolicyType = policyType,
            PolicyFrom = request.PolicyFrom.Value.Date,
            PolicyTo = request.PolicyTo.Value.Date,
            Coverage = coverage,
            Notes = request.Notes.Select(Clean).Where(n => n.Length > 0).ToList(),
            Locations = locations
        };

        try
        {
            bool isNew = request.Id <= 0;
            var (quotationId, quoteId) = await _repo.SaveQuotationAsync(pkg, caller);
            var quoteNumber = await _repo.GetQuoteNumberAsync(quoteId);
            return new CrimeResponse
            {
                Success = true,
                Id = quotationId,
                QuoteId = quoteId,
                QuoteNumber = quoteNumber,
                Message = isNew ? "Quotation saved successfully." : "Quotation updated successfully."
            };
        }
        catch (Exception ex) { return Fail("Unable to save quotation: " + ex.Message); }
    }

    // ---------------- generate slip (opens the slip page) ----------------
    public async Task<CrimeResponse> GetSlipUrlAsync(long quotationId, CrimeCaller caller)
    {
        if (quotationId <= 0) return Fail("Please save the quotation first.");
        try
        {
            var quoteId = await _repo.GetQuoteIdAsync(quotationId);
            if (quoteId <= 0) return Fail("Quotation not found.");

            // remember that the slip was generated, so the View page shows "Generated"
            try { await _repo.MarkSlipGeneratedAsync(quoteId, quotationId); }
            catch { /* never block opening the slip because of this */ }

            return new CrimeResponse
            {
                Success = true,
                Id = quotationId,
                QuoteId = quoteId,
                Message = "Opening slip...",
                Url = $"/Crime/Crime_GenerateSlip.html?quoteId={quoteId}&quotationId={quotationId}&Info={caller.ProductId}"
            };
        }
        catch (Exception ex) { return Fail("Unable to open slip: " + ex.Message); }
    }

    // ---------------- helpers ----------------
    private static CrimeResponse Fail(string message) => new() { Success = false, Message = message };

    private static string Clean(string? s) => (s ?? "").Trim();

    /// <summary>"LOI :INR 25 Cr per claims &amp; in aggregate" - display text only (no calculation). Same rule as the Master page.</summary>
    public static string FormatLoi(decimal amount, string? basis)
    {
        if (amount <= 0) return "";
        var amt = amount >= 10000000m
            ? Math.Round(amount / 10000000m, 2).ToString("0.##", CultureInfo.InvariantCulture) + " Cr"
            : amount.ToString("N0", new CultureInfo("en-IN"));
        return ("LOI :INR " + amt + " " + (basis ?? "")).Trim();
    }
}