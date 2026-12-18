using System.Globalization;
using ArronInsurance.Api.DTOs.Boiler;
using ArronInsurance.Api.Repositories.Boiler;

namespace ArronInsurance.Api.Services.Boiler;

/// <summary>
/// Boiler &amp; Pressure Plant business logic. Premium formulas are ported 1:1 from the old
/// Boiler/Boiler_Risk_Calc_Master.aspx.cs (NOT the CPM / MBD formulas):
///   • category row  : Boiler premium = Round(Boiler SI × Basic rate / 1000, 2)        (CalculateBoilerSumInsured)
///                     Surr. premium  = Round(Surr. SI × Stipulated rate / 1000, 2)    (CalculateSurrSumInsured)
///   • Boiler rate   : highest Basic rate in the category list                        (ViewState["BoilerRate"])
///   • add-on rate   : getAddonRates() — Percentage / Per mille / "Boiler Rate" factor
///   • add-on premium: Round(Amount × Rate / 100, 2), or Round(Rate / 1000, 2) when Amount = 0
///   • TPL premium   : Round(Σ add-on premiums, 2)                                    (calculateAddonNetPremium)
///   • totals        : PremiumCalculation() — see CalculatePremium below.
/// Math.Round on decimal is banker's rounding, exactly like the old page; values the old page
/// only formatted with ToString("n2") are rounded half away from zero (how .NET formats decimals).
/// </summary>
public sealed class BoilerService : IBoilerService
{
    private readonly IBoilerRepository _repo;
    public BoilerService(IBoilerRepository repo) => _repo = repo;

    // ── Lookups ──────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<BoilerDescriptionDto>> GetDescriptionsAsync()
        => (await _repo.GetDescriptionsAsync()).Select(N2Rates).ToList();

    public async Task<BoilerDescriptionDto?> GetDescriptionRatesAsync(string description)
    {
        if (string.IsNullOrWhiteSpace(description)) return null;
        var d = await _repo.GetDescriptionRatesAsync(description);
        return d is null ? null : N2Rates(d);
    }

    /// <summary>Old page: LblBasicRate.Text = BasicRate.ToString("n2") (same for the stipulated rate).</summary>
    private static BoilerDescriptionDto N2Rates(BoilerDescriptionDto d)
        => d with { BasicRate = N2(d.BasicRate), StipulatedRate = N2(d.StipulatedRate) };

    public Task<IReadOnlyList<BoilerAddonDto>> GetAddonsAsync() => _repo.GetAddonsAsync();

    public async Task<BoilerServiceTaxDto> GetServiceTaxAsync(DateTime inceptionDate)
        => new(await _repo.GetServiceTaxRateAsync(inceptionDate));

    // ── Premium ──────────────────────────────────────────────────────────

    /// <summary>Old CalculateBoilerSumInsured / CalculateSurrSumInsured: (SI × rate) / 1000, Round 2; SI "0" → 0.</summary>
    public static decimal CategoryPremium(decimal sumInsured, decimal rate)
        => sumInsured == 0 ? 0 : Math.Round(sumInsured * rate / 1000, 2);

    /// <summary>Old getAddonRates(addonId), with higerRate = ViewState["BoilerRate"].</summary>
    public static decimal AddonRate(BoilerAddonDto a, decimal boilerRate)
    {
        decimal rate = 0;
        if (a.Boiler_Percentage > 0)
        {
            rate = a.Boiler_Percentage / 100;
            if (a.Boiler_SumInsured)
                rate = a.Boiler_Percentage;
        }
        else if (a.Boiler_PerMille > 0)
        {
            rate = boilerRate;
            if (a.Boiler_PerMile_Percent > 0)
                rate = rate * a.Boiler_PerMile_Percent / 1000;
        }
        else if (!string.IsNullOrEmpty(a.Boiler_Factors))
        {
            if (a.Boiler_Factors.Split(',').Any(f => f == "Boiler Rate"))
                rate = boilerRate;
        }
        return rate;
    }

    /// <summary>Old calculateAddonPremium() for one checked add-on.</summary>
    public static (decimal DisplayRate, decimal Premium) AddonPremium(decimal amount, decimal rate)
    {
        var displayRate = Math.Round(rate, 6);                       // lblRate.Text = Math.Round(rates, 6).ToString("n6")
        var premium = amount != 0
            ? amount * rate / 100
            : displayRate / 1000;
        return (displayRate, Math.Round(premium, 2));                // lblPremium.Text = Math.Round(premium, 2)
    }

    public async Task<BoilerPremiumSummaryDto> CalculateAsync(
        List<BoilerCategoryRowDto> categories, List<BoilerAddonSaveDto> addons,
        decimal discountPercent, decimal serviceTaxRate)
    {
        var masters = await _repo.GetAddonsAsync();
        return CalculatePremium(categories, addons, masters, discountPercent, serviceTaxRate);
    }

    /// <summary>Category rows → add-ons → old PremiumCalculation().</summary>
    public static BoilerPremiumSummaryDto CalculatePremium(
        List<BoilerCategoryRowDto> categories, List<BoilerAddonSaveDto> addons,
        IReadOnlyList<BoilerAddonDto> addonMasters, decimal discountPercent, decimal serviceTaxRate)
    {
        // Category premiums, Index renumbered 1..n (old LnkDelete_Click / btnAddCategory_Click).
        int index = 1;
        foreach (var c in categories)
        {
            c.Index = index++;
            c.BoilerPremium = CategoryPremium(c.BoilerSumInsured, c.BoilerRate);
            c.SurrPremium = CategoryPremium(c.SurrSumInsured, c.SurrRate);
        }

        // ViewState["BoilerRate"]: highest Boiler (basic) rate among the category rows.
        decimal boilerRate = categories.Count == 0 ? 0 : categories.Max(c => c.BoilerRate);

        // Add-on rates and premiums (only checked add-ons are sent / saved, as in the old SaveData).
        var byId = addonMasters.ToDictionary(a => a.Boiler_AddonId);
        addons.RemoveAll(a => !byId.ContainsKey(a.AddonId));
        foreach (var a in addons)
        {
            var (displayRate, premium) = AddonPremium(a.Amount, AddonRate(byId[a.AddonId], boilerRate));
            a.Rate = displayRate;
            a.Premium = premium;
        }

        var t = new BoilerPremiumSummaryDto
        {
            TotalBoilerSumInsured = categories.Sum(c => c.BoilerSumInsured),
            TotalSurrSumInsured = categories.Sum(c => c.SurrSumInsured),
            BoilerRate = boilerRate,
            DiscountPercent = discountPercent,
            ServiceTaxRate = serviceTaxRate,
        };

        // calculateAddonNetPremium(): LblTPLPre = Math.Round(Σ add-on premiums, 2)
        t.TplPremium = Math.Round(addons.Sum(a => a.Premium), 2);

        // PremiumCalculation()
        t.BoilerPremium = Math.Round(categories.Sum(c => c.BoilerPremium), 2);
        t.SurrPremium = Math.Round(categories.Sum(c => c.SurrPremium), 2);
        t.Total = Math.Round(t.BoilerPremium + t.SurrPremium + t.TplPremium, 2);

        // LblDisTotal = ((Disc × Total) / 100).ToString("n2")
        t.DiscountAmount = N2(discountPercent * t.Total / 100);
        // LblAftrDiscount = Total − DisTotal, or Total when TxtDiscount is "0"
        t.AfterDiscount = discountPercent != 0 ? t.Total - t.DiscountAmount : t.Total;

        // LblSTaxPremium = Math.Round(TotalPremium × STax / 100, 2)
        t.ServiceTax = Math.Round(t.AfterDiscount * serviceTaxRate / 100, 2);
        // LblPremiumPayable = Math.Round(STaxPremium + TotalPremium, 2)
        t.PayablePremium = Math.Round(t.ServiceTax + t.AfterDiscount, 2);
        return t;
    }

    /// <summary>decimal.ToString("n2") then parsed back — .NET formats half away from zero.</summary>
    private static decimal N2(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    // ── Validation / normalisation (server is the source of truth) ───────

    private async Task<(string? Error, BoilerPremiumSummaryDto? Totals)> NormaliseAsync(SaveBoilerQuotationRequest req)
    {
        // Old checkMinimumRequirement(): client name, inception, expiry, insurance company.
        // (Its "Discount must not be 0" rule is not enforced — 0% discount is a valid quote.)
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(req.ClientName)) errors.Add("Insured Name is required (select company codes).");
        if (string.IsNullOrWhiteSpace(req.InceptionDate)) errors.Add("Inception Date is required.");
        if (string.IsNullOrWhiteSpace(req.ExpiryDate)) errors.Add("Expiry Date is required.");
        if (req.InsuranceCompanyId <= 0) errors.Add("Please select an Insurance Company.");
        if (req.DiscountPercent < 0 || req.DiscountPercent > 100) errors.Add("Discount must be between 0 and 100.");

        req.Categories ??= [];
        req.Addons ??= [];
        foreach (var c in req.Categories)
        {
            // Old checkMinimumCategoryRequirement(): Description and Reg No. are required.
            if (string.IsNullOrWhiteSpace(c.Description) || string.IsNullOrWhiteSpace(c.RegNo))
                errors.Add("Every boiler in the category list needs a Description and a Reg No.");
            if (c.BoilerSumInsured < 0 || c.SurrSumInsured < 0)
                errors.Add("Sum Insured cannot be negative.");
            if (errors.Count > 0) break;
        }
        if (req.Addons.Any(a => a.Amount < 0)) errors.Add("Add-on Sum Insured cannot be negative.");

        // Claims Details (same checks as MBD / CPM). Incurred = Claims Paid + Outstanding.
        req.ClaimRecords ??= [];
        foreach (var rec in req.ClaimRecords)
        {
            rec.Rows ??= [];
            if (string.IsNullOrWhiteSpace(rec.CompanyName) && rec.Rows.Any(r => r.PremBefGst != 0 || r.ClaimsPaid != 0))
                errors.Add("Please select the Company Name for every claim record.");
            foreach (var r in rec.Rows)
            {
                if (r.PremBefGst < 0 || r.ClaimsPaid < 0 || r.Outstanding < 0)
                    errors.Add("Claim amounts cannot be negative.");
                r.Incurred = r.ClaimsPaid + r.Outstanding;
            }
        }
        if (errors.Count > 0) return (string.Join("\n", errors.Distinct()), null);

        // GST % is taken from the master for the inception date (old GetServiceTax).
        if (DateTime.TryParseExact(req.InceptionDate, ["yyyy-MM-dd", "dd/MM/yyyy"], CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var inc))
            req.ServiceTaxRate = await _repo.GetServiceTaxRateAsync(inc);

        var totals = await CalculateAsync(req.Categories, req.Addons, req.DiscountPercent, req.ServiceTaxRate);
        return (null, totals);
    }

    // ── Duplicate check ──────────────────────────────────────────────────

    public async Task<IReadOnlyList<BoilerDuplicateRowDto>> CheckDuplicationAsync(BoilerDuplicateCheckRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.ClientName) || req.InsuranceCompanyId <= 0) return [];
        if (!DateTime.TryParseExact(req.InceptionDate, ["yyyy-MM-dd", "dd/MM/yyyy"], CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var inc)) return [];

        return await _repo.CheckDuplicationAsync(
            string.IsNullOrWhiteSpace(req.ClientType) ? "Corporate" : req.ClientType,
            req.ClientName.Trim(), req.InsuranceCompanyId, (req.PreviousPolicyNo ?? "").Trim(),
            inc.AddDays(-30), inc.AddDays(30));
    }

    // ── CRUD ─────────────────────────────────────────────────────────────

    public Task<BoilerQuotationDetailDto?> GetQuotationAsync(long quotationId) => _repo.GetQuotationAsync(quotationId);

    /// <summary>Old page: quotations created by a marketing user (loginType 6) are saved with Status = false.</summary>
    private static bool StatusFor(int loginType) => loginType != 6;

    public async Task<BoilerSaveResult> SaveQuotationAsync(SaveBoilerQuotationRequest req, int locationId, long loginId, int loginType)
    {
        try
        {
            var (error, totals) = await NormaliseAsync(req);
            if (error is not null) return new BoilerSaveResult(false, error, 0, 0);

            bool status = StatusFor(loginType);
            long quoteId;
            string quoteNumber = "";
            if (req.QuoteId > 0)
            {
                // New quotation (another insurer / revision) under an existing header.
                quoteId = req.QuoteId;
                await _repo.UpdateQuoteHeaderAsync(quoteId, req, loginId, status);
            }
            else
            {
                quoteNumber = await _repo.GenerateUniqueQuoteNumberAsync(req.EntityName, req.EntityCode);
                req.QuoteNumber = quoteNumber;
                quoteId = await _repo.InsertQuoteHeaderAsync(req, locationId, loginId, status);
                if (quoteId <= 0)
                    throw new InvalidOperationException("SP_Insert_Boiler_Risk_Desc_Header_Master did not return the new quote id.");
            }

            long quotationId = await _repo.InsertQuotationAsync(quoteId, req, totals!, locationId, status);
            if (quotationId <= 0)
                throw new InvalidOperationException("SP_Insert_Boiler_Risk_Desc_Calc_Master did not return the new quotation id.");

            await _repo.ReplaceCategoriesAsync(quoteId, quotationId, req.Categories);
            await _repo.ReplaceAddonsAsync(quoteId, quotationId, req.Addons);
            await _repo.ReplaceClaimRecordsAsync(quoteId, quotationId, req.ClaimRecords);

            return new BoilerSaveResult(true, "Quotation saved successfully.", quoteId, quotationId, quoteNumber);
        }
        catch (Exception ex)
        {
            return new BoilerSaveResult(false, ex.Message, 0, 0);
        }
    }

    public async Task<BoilerSaveResult> UpdateQuotationAsync(SaveBoilerQuotationRequest req, long loginId, int loginType)
    {
        try
        {
            if (req.QuotationId <= 0 || req.QuoteId <= 0)
                return new BoilerSaveResult(false, "Valid QuoteId and QuotationId required.", 0, 0);

            var (error, totals) = await NormaliseAsync(req);
            if (error is not null) return new BoilerSaveResult(false, error, 0, 0);

            bool status = StatusFor(loginType);
            await _repo.UpdateQuoteHeaderAsync(req.QuoteId, req, loginId, status);
            await _repo.UpdateQuotationAsync(req.QuotationId, req.QuoteId, req, totals!, status);
            // Old UpdateData(): SP_Delete_Boiler_Risk_Desc_Category_Master / SP_Delete_Boiler_Risk_Addon_Calc_Master, then re-insert.
            await _repo.ReplaceCategoriesAsync(req.QuoteId, req.QuotationId, req.Categories);
            await _repo.ReplaceAddonsAsync(req.QuoteId, req.QuotationId, req.Addons);
            await _repo.ReplaceClaimRecordsAsync(req.QuoteId, req.QuotationId, req.ClaimRecords);

            return new BoilerSaveResult(true, "Quotation updated successfully.", req.QuoteId, req.QuotationId);
        }
        catch (Exception ex)
        {
            return new BoilerSaveResult(false, ex.Message, 0, 0);
        }
    }

    public Task MarkSlipGeneratedAsync(long quotationId) => _repo.MarkSlipGeneratedAsync(quotationId);
}
