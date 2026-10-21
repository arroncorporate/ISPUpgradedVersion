using IAR.MVC10.Models.Engineering;
using IAR.MVC10.Repositories.Engineering;

namespace IAR.MVC10.Services.Engineering;

public sealed class EngineeringAboveRiskService : IEngineeringAboveRiskService
{
    private readonly IEngineeringAboveRiskQuotationRepository _quotationRepository;
    private readonly IEngineeringAboveRiskRepository _repository;
    private readonly ILogger<EngineeringAboveRiskService> _logger;

    public EngineeringAboveRiskService(
        IEngineeringAboveRiskQuotationRepository quotationRepository,
        IEngineeringAboveRiskRepository repository,
        ILogger<EngineeringAboveRiskService> logger)
    {
        _quotationRepository = quotationRepository;
        _repository = repository;
        _logger = logger;
    }

    // =====================================================
    // LOAD EAR QUOTATION
    // =====================================================

    public async Task<EngineeringAboveRiskViewModel> LoadAsync(
        long quoteId,
        long quotationId,
        int productId,
        CancellationToken ct)
    {
        var model = await _repository.LoadAsync(
            quoteId,
            quotationId,
            productId,
            ct);

        model ??= new EngineeringAboveRiskViewModel
        {
            QuoteId = quoteId,
            QuotationId = quotationId,
            ProductId = productId
        };

        // =================================================
        // ENTITY
        // =================================================

        model.Entities = (await _repository.GetEntitiesAsync(ct))
            .Select(x =>
                new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
                {
                    Text = x.Text,
                    Value = x.Value,
                    Selected = x.Value == model.EntityId.ToString()
                })
            .ToList();

        // =================================================
        // STATE
        // =================================================

        model.States = (await _repository.GetStatesAsync(ct))
            .Select(x =>
                new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
                {
                    Text = x.Text,
                    Value = x.Value
                })
            .ToList();

        // =================================================
        // COMPANY CODE
        // =================================================

        if (model.EntityId > 0)
        {
            model.CompanyCodes =
                (await _repository.GetCompanyCodesAsync(
                    model.EntityId,
                    ct))
                .Select(x =>
                    new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
                    {
                        Text = x.Text,
                        Value = x.Value,
                        Selected = model.SelectedCompanyCodes.Contains(
                            x.Value,
                            StringComparer.OrdinalIgnoreCase)
                    })
                .ToList();
        }

        // =================================================
        // CALCULATE EXISTING LOCATIONS
        // =================================================

        if (model.Locations != null &&
            model.Locations.Count > 0)
        {
            foreach (var location in model.Locations)
            {
                CalculateLocation(location);
            }
        }

        return model;
    }




    public Task<EngineeringAboveRiskViewModel> LoadFormLookupsAsync(
        CancellationToken ct)
    {
        return _repository.LoadFormLookupsAsync(ct);
    }

    public Task<IReadOnlyList<LookupItem>> GetStatesAsync(
        CancellationToken ct)
    {
        return _repository.GetStatesAsync(ct);
    }


    // =====================================================
    // COMPANY CODES
    // =====================================================

    public async Task<IReadOnlyList<LookupItem>> GetCompanyCodesAsync(
        int entityId,
        CancellationToken ct)
    {
        if (entityId <= 0)
            return Array.Empty<LookupItem>();

        return await _repository.GetCompanyCodesAsync(
            entityId,
            ct);
    }

    // =====================================================
    // DISTRICTS
    // =====================================================

    public async Task<IReadOnlyList<LookupItem>> GetDistrictsAsync(
        int stateId,
        CancellationToken ct)
    {
        if (stateId <= 0)
            return Array.Empty<LookupItem>();

        return await _repository.GetDistrictsAsync(
            stateId,
            ct);
    }

    public async Task<EARLocationRateResult> GetLocationRatesAsync(
        string occupancy, int stateId, int districtId, string? inceptionDate, int policyMonths, CancellationToken ct)
    {
        return await _repository.GetLocationRatesAsync(occupancy, stateId, districtId, inceptionDate, policyMonths, ct);
    }

    // =====================================================
    // LOCATION PREMIUM CALCULATION
    // =====================================================

    public EARLocationViewModel CalculateLocation(
        EARLocationViewModel l)
    {
        if (l == null)
            throw new ArgumentNullException(nameof(l));

        // -------------------------------------------------
        // BASIC RATE
        // -------------------------------------------------

        var periodRate =
            (l.RateFMonth * l.Pc10Months)
            +
            (l.RateTenMonth * l.Pc10Months)
            +
            (l.Rate24Month * l.Pc24Months);

        var basicRate = periodRate;

        // -------------------------------------------------
        // DISCOUNT
        // -------------------------------------------------

        var discountAmount =
            basicRate * l.Discount / 100m;

        var rateAfterDiscount =
            basicRate - discountAmount;

        // -------------------------------------------------
        // BASIC PREMIUM
        // -------------------------------------------------

        var basicPremium =
            l.TotalSI * rateAfterDiscount / 100m;

        // -------------------------------------------------
        // STFI
        // -------------------------------------------------

        var stfi = l.StfiChecked
            ? l.TotalSI * l.StfiRate / 100m
            : 0m;

        // -------------------------------------------------
        // EARTHQUAKE
        // -------------------------------------------------

        var eq = l.EqChecked
            ? l.TotalSI * l.EqRate / 100m
            : 0m;

        // -------------------------------------------------
        // NATCAT
        // -------------------------------------------------

        var natcatTotal =
            basicPremium +
            stfi +
            eq;

        var natcatDiscount =
            natcatTotal *
            l.NatcatDiscount /
            100m;

        var afterNatcat =
            natcatTotal -
            natcatDiscount;

        // -------------------------------------------------
        // ESCALATION
        // -------------------------------------------------

        var escalationAmount =
            l.TotalSI *
            l.Escalation /
            100m;

        var escalationTotal =
            l.TotalSI +
            escalationAmount;

        // -------------------------------------------------
        // TERRORISM
        // -------------------------------------------------

        var terrorism = l.Terrorism500
            ? escalationTotal * 0.05m / 100m
            : 0m;

        // -------------------------------------------------
        // LONG TERM DISCOUNT
        // -------------------------------------------------

        var longTerm =
            afterNatcat *
            l.LongTermDiscount /
            100m;

        // -------------------------------------------------
        // TOTAL PREMIUM
        // -------------------------------------------------

        var totalPremium =
            afterNatcat +
            escalationAmount +
            terrorism -
            longTerm;

        totalPremium = Math.Max(
            0m,
            totalPremium);

        // -------------------------------------------------
        // GST
        // -------------------------------------------------

        var gst =
            totalPremium *
            18m /
            100m;

        gst = Math.Max(
            0m,
            gst);

        // -------------------------------------------------
        // FINAL PREMIUM
        // -------------------------------------------------

        var finalPremium =
            totalPremium +
            gst;

        finalPremium = Math.Max(
            0m,
            finalPremium);

        // =================================================
        // MAP RESULT
        // =================================================

        l.BasicRate = basicRate;
        l.RateAfterDiscount = rateAfterDiscount;
        l.BasicPremium = basicPremium;
        l.TotalEARPremium = basicPremium;

        l.StfiAmt = stfi;
        l.EqAmt = eq;

        l.NatcatTotal = natcatTotal;
        l.NatcatDiscountAmt = natcatDiscount;
        l.AfterNatcat = afterNatcat;

        l.EscalationAmt = escalationAmount;
        l.EscalationTotal = escalationTotal;

        l.TerrorismAmt = terrorism;

        l.LongTermAmt = longTerm;

        l.TotalPremium = totalPremium;
        l.GstAmt = gst;
        l.FinalPremium = finalPremium;

        return l;
    }

    // =====================================================
    // CALCULATE ALL LOCATIONS
    // =====================================================

    public EARCalculationResult Calculate(
        EARCalculationRequest request)
    {
        if (request == null)
            throw new ArgumentNullException(nameof(request));

        var locations =
            (request.Locations ??
             new List<EARLocationViewModel>())
            .Select(CalculateLocation)
            .ToList();

        return new EARCalculationResult
        {
            Locations = locations,

            TotalSumInsured =
                locations.Sum(x => x.TotalSI),

            BasicPremium =
                locations.Sum(x => x.BasicPremium),

            STFIPremium =
                locations.Sum(x => x.StfiAmt),

            EQPremium =
                locations.Sum(x => x.EqAmt),

            TerrorismPremium =
                locations.Sum(x => x.TerrorismAmt),

            PremiumBeforeGST =
                locations.Sum(x => x.TotalPremium),

            GstAmount =
                locations.Sum(x => x.GstAmt),

            FinalPremium =
                locations.Sum(x => x.FinalPremium)
        };
    }

    // =====================================================
    // SAVE QUOTATION
    // =====================================================

    //public async Task<SaveResult> SaveAsync(
    //    EngineeringAboveRiskViewModel model,
    //    int loginId,
    //    int locationId,
    //    CancellationToken ct)
    //{
    //    return await _repository.SaveAsync(
    //        model,
    //        loginId,
    //        locationId,
    //        ct);
    //}

    //// =====================================================
    //// UPDATE QUOTATION
    //// =====================================================

    //public async Task<SaveResult> UpdateAsync(
    //    EngineeringAboveRiskViewModel model,
    //    int loginId,
    //    int locationId,
    //    CancellationToken ct)
    //{
    //    return await _repository.UpdateAsync(
    //        model,
    //        loginId,
    //        locationId,
    //        ct);
    //}


    public async Task<SaveResult> SaveAsync(
        EngineeringAboveRiskViewModel model,
        int loginId,
        int locationId,
        CancellationToken ct)
    {
        // Delegate actual save work to the repository which executes the DB SPs and
        // returns the generated QuoteId / QuotationId inside a SaveResult.
        try
        {
            var repoResult = await _repository.SaveAsync(model, loginId, locationId, ct);
            // Ensure product id is preserved on the result
            repoResult.ProductId = repoResult.ProductId == 0 ? model.ProductId : repoResult.ProductId;
            return repoResult;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error saving EngineeringAboveRisk");
            return new SaveResult
            {
                Success = false,
                Message = "Save failed: " + ex.Message,
                ProductId = model.ProductId
            };
        }
    }

    public async Task<SaveResult> UpdateAsync(
        EngineeringAboveRiskViewModel model,
        int loginId,
        int locationId,
        CancellationToken ct)
    {
        try
        {
            var repoResult = await _repository.UpdateAsync(model, loginId, locationId, ct);
            repoResult.ProductId = repoResult.ProductId == 0 ? model.ProductId : repoResult.ProductId;
            return repoResult;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating EngineeringAboveRisk");
            return new SaveResult
            {
                Success = false,
                Message = "Update failed: " + ex.Message,
                ProductId = model.ProductId
            };
        }
    }
}
