using IAR.MVC10.Models.Utilities;
using IAR.MVC10.Repositories.Utilities;

namespace IAR.MVC10.Services.Utilities;

public interface IUtilitiesIndustrialService
{
    Task PrepareAsync(UtilitiesIndustrialPremiumCalcViewModel model, CancellationToken ct);
    void Recalculate(UtilitiesIndustrialPremiumCalcViewModel model);
    Task<long> SaveAsync(UtilitiesIndustrialPremiumCalcViewModel model, int loginId, int locationId, CancellationToken ct);
    Task UpdateAsync(UtilitiesIndustrialPremiumCalcViewModel model, int loginId, int locationId, CancellationToken ct);
}

public sealed class UtilitiesIndustrialService : IUtilitiesIndustrialService
{
    private readonly IUtilitiesIndustrialRepository _repository;
    public UtilitiesIndustrialService(IUtilitiesIndustrialRepository repository) => _repository = repository;

    private static decimal R(decimal v) => decimal.Round(v, 2, MidpointRounding.AwayFromZero);

    public async Task PrepareAsync(UtilitiesIndustrialPremiumCalcViewModel model, CancellationToken ct)
    {
        await _repository.BindLookupsAsync(model, ct);
        var year = DateTime.Today.Year;
        model.ClaimYears = Enumerable.Range(0, 5).Select(i => $"{year - 5 + i}-{year - 4 + i}").ToList();
        Recalculate(model);
    }

    /// <summary>Premium for one location. Header-level floter / Kachcha loading / GST rates apply to every location.</summary>
    private static void CalculateLocation(UtilitiesInsuredLocationViewModel l, UtilitiesIndustrialPremiumCalcViewModel m)
    {
        var si = Math.Max(0, l.BuildingAmount) + Math.Max(0, l.OtherContentsAmount);
        var afterRate = Math.Max(0, l.RiskRate) * (1 - Clamp(l.Discount) / 100m);

        l.TotalSumInsured = R(si);
        l.RiskPremium = R(si * Math.Max(0, l.RiskRate) / 100m);
        l.AfterDiscountRate = decimal.Round(afterRate, 3);
        l.AfterDiscountPremium = R(si * afterRate / 100m);
        l.DiscountPremium = R(l.RiskPremium - l.AfterDiscountPremium);

        l.EarthquakeAmount = l.Earthquake ? R(si) : 0;
        l.EarthquakePremium = l.Earthquake
            ? R(si * Math.Max(0, l.EarthquakeRate) / 100m * (1 - Clamp(l.EarthquakeDiscount) / 100m)) : 0;
        l.StfiAmount = l.Stfi ? R(si) : 0;
        l.StfiPremium = l.Stfi
            ? R(si * Math.Max(0, l.StfiRate) / 100m * (1 - Clamp(l.StfiDiscount) / 100m)) : 0;

        // Keep FLOP (AGP) rate synchronized with the IAR formula at the server too.
        l.FlopRate = Math.Max(0, l.RiskRate) + Math.Max(0, l.EarthquakeRate) + Math.Max(0, l.StfiRate);
        l.FlopPremium = l.Flop ? R(Math.Max(0, l.Agp) * Math.Max(0, l.FlopRate) / 100m) : 0;
        l.FlopServiceTax = R(l.FlopPremium * m.ServiceTaxRate / 100m);
        l.FlopGrossPremium = l.FlopPremium + l.FlopServiceTax;

        l.NetPremium = R(l.AfterDiscountPremium + l.EarthquakePremium + l.StfiPremium + l.FlopPremium);
        l.FloterRate = m.IsFloterPremium ? m.FloterRate : 0;
        l.FloterPremium = m.IsFloterPremium ? R(si * m.FloterRate / 100m) : 0;
        l.KcLoadRate = m.KcLoadRate;
        l.KcLoadPremium = R(l.NetPremium * m.KcLoadRate / 100m);
        l.GrossPremium = l.NetPremium + l.FloterPremium + l.KcLoadPremium;
        l.ServiceTaxRate = m.ServiceTaxRate;
        l.ServiceTax = R(l.GrossPremium * m.ServiceTaxRate / 100m);
        l.PayablePremium = l.GrossPremium + l.ServiceTax;
    }

    private static decimal Clamp(decimal pct) => Math.Min(100m, Math.Max(0m, pct));

    public void Recalculate(UtilitiesIndustrialPremiumCalcViewModel m)
    {
        m.ExtraDescriptions ??= [];
        m.Addons ??= [];
        m.Claims ??= [];
        m.Locations ??= [];

        foreach (var addon in m.Addons)
            addon.Premium = addon.Selected ? R(addon.Amount * addon.Rate / 100m) : 0;
        var addonsPremium = m.Addons.Where(x => x.Selected).Sum(x => x.Premium);
        var extras = m.ExtraDescriptions.Sum(x => Math.Max(0, x.Amount));

        if (m.Locations.Count > 0)
        {
            for (var i = 0; i < m.Locations.Count; i++) m.Locations[i].LocationNo = i + 1;
            foreach (var l in m.Locations) CalculateLocation(l, m);
            AggregateFromLocations(m, extras, addonsPremium);
        }
        else
        {
            // No location rows yet: header fields stay as supplied; only totals are rebuilt.
            m.TotalSumInsured = Math.Max(0, m.BuildingAmount) + Math.Max(0, m.OtherContentsAmount) + extras;
            m.DiscountAmount = decimal.Round(m.BuildingRate * m.OdDiscount / 100m, 3);
            m.RateAfterDiscount = Math.Max(0, m.BuildingRate - m.DiscountAmount);
            m.PremiumAfterDiscount = R(m.TotalSumInsured * m.RateAfterDiscount / 100m);
            m.TotalFirePremium = m.PremiumAfterDiscount;
            m.EarthquakeAmount = m.Earthquake ? m.TotalSumInsured : 0;
            m.EarthquakePremium = m.Earthquake
                ? R(m.EarthquakeAmount * Math.Max(0, m.EarthquakeRate) / 100m * (1 - Clamp(m.EarthquakeDiscount) / 100m)) : 0;
            m.StfiAmount = m.Stfi ? m.TotalSumInsured : 0;
            m.StfiPremium = m.Stfi
                ? R(m.StfiAmount * Math.Max(0, m.StfiRate) / 100m * (1 - Clamp(m.StfiDiscount) / 100m)) : 0;
            m.FlopRate = Math.Max(0, m.BuildingRate) + Math.Max(0, m.EarthquakeRate) + Math.Max(0, m.StfiRate);
            m.FlopPremium = m.Flop ? R(Math.Max(0, m.Agp) * Math.Max(0, m.FlopRate) / 100m) : 0;
            FinishHeader(m, addonsPremium);
        }

        m.FlopServiceTax = R(m.FlopPremium * m.ServiceTaxRate / 100m);
        m.FlopGrossPremium = m.FlopPremium + m.FlopServiceTax;
        m.ShortRatePremium = 0;
        m.ShortGstPremium = 0;
        m.ShortPremium = 0;

        foreach (var claim in m.Claims)
        {
            claim.IncurredClaims = claim.ClaimPaid + claim.ClaimOutstanding;
            claim.ClaimsRatio = claim.PremiumBeforeGst > 0
                ? decimal.Round(claim.IncurredClaims / claim.PremiumBeforeGst * 100m, 2) : 0;
        }
    }

    /// <summary>Quotation header = sum of the locations (+ unallocated "extra description" amounts priced at the blended rates).</summary>
    private static void AggregateFromLocations(UtilitiesIndustrialPremiumCalcViewModel m, decimal extras, decimal addonsPremium)
    {
        var ls = m.Locations;
        var locSi = ls.Sum(x => x.TotalSumInsured);
        var totalSi = locSi + extras;
        var riskPrem = ls.Sum(x => x.RiskPremium);
        var afterPrem = ls.Sum(x => x.AfterDiscountPremium);
        var extraShare = locSi > 0 ? extras / locSi : 0;

        var fire = R(afterPrem * (1 + extraShare));
        var effRisk = totalSi > 0 ? riskPrem * (1 + extraShare) / totalSi * 100m : 0;
        var effAfter = totalSi > 0 ? fire / totalSi * 100m : 0;

        m.BuildingAmount = ls.Sum(x => x.BuildingAmount);
        m.OtherContentsAmount = ls.Sum(x => x.OtherContentsAmount);
        m.TotalSumInsured = R(totalSi);
        m.BuildingRate = decimal.Round(effRisk, 3);
        m.RateAfterDiscount = decimal.Round(effAfter, 3);
        m.DiscountAmount = decimal.Round(effRisk - effAfter, 3);
        m.OdDiscount = effRisk > 0 ? decimal.Round((effRisk - effAfter) / effRisk * 100m, 3) : 0;
        m.PremiumAfterDiscount = fire;
        m.TotalFirePremium = fire;

        // Earthquake / STFI: location premiums + extras priced at the blended rate of the locations that carry the cover
        (decimal amount, decimal premium, decimal rate, decimal disc) Cover(
            Func<UtilitiesInsuredLocationViewModel, decimal> amt, Func<UtilitiesInsuredLocationViewModel, decimal> prem,
            Func<UtilitiesInsuredLocationViewModel, decimal> rate)
        {
            var a = ls.Sum(amt);
            if (a <= 0) return (0, 0, 0, 0);
            var p = ls.Sum(prem);
            var gross = ls.Sum(x => amt(x) * rate(x) / 100m);
            return (a + extras, R(p + extras * p / a), decimal.Round(p / a * 100m, 3), gross > 0 ? decimal.Round((1 - p / gross) * 100m, 3) : 0);
        }
        var eq = Cover(x => x.EarthquakeAmount, x => x.EarthquakePremium, x => x.EarthquakeRate);
        var st = Cover(x => x.StfiAmount, x => x.StfiPremium, x => x.StfiRate);
        m.Earthquake = eq.amount > 0; m.EarthquakeAmount = eq.amount; m.EarthquakePremium = eq.premium;
        m.EarthquakeRate = eq.rate; m.EarthquakeDiscount = eq.disc;
        m.Stfi = st.amount > 0; m.StfiAmount = st.amount; m.StfiPremium = st.premium;
        m.StfiRate = st.rate; m.StfiDiscount = st.disc;

        var flopLocs = ls.Where(x => x.Flop).ToList();
        m.Flop = flopLocs.Count > 0;
        m.Agp = flopLocs.Sum(x => x.Agp);
        m.FlopPremium = flopLocs.Sum(x => x.FlopPremium);
        m.FlopRate = m.Agp > 0 ? decimal.Round(m.FlopPremium / m.Agp * 100m, 3) : 0;
        m.Process = flopLocs.FirstOrDefault()?.Process ?? "0";
        m.Period = flopLocs.Count > 0 ? flopLocs.Max(x => x.Period) : 0;

        // Fields the quotation-master SP needs: take them from the first location
        var first = ls[0];
        // util_Occupancy keeps every location's occupancy (distinct, comma separated); util_OccupancyId stays numeric (first location).
        m.Occupancy = string.Join(",", ls.Select(x => (x.Occupancy ?? "").Trim())
            .Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase));
        m.BuildingTypeId = first.OccupancyId;
        m.CountryId = first.CountryId <= 0 ? 1 : first.CountryId;
        m.StateId = first.StateId;
        m.DistrictId = first.DistrictId;
        m.Zone = first.Zone;
        m.BuildingDescription = first.BuildingDescription;
        m.OtherContentsDescription = first.OtherContentsDescription;

        FinishHeader(m, addonsPremium);
    }

    private static void FinishHeader(UtilitiesIndustrialPremiumCalcViewModel m, decimal addonsPremium)
    {
        m.NetPremium = R(m.PremiumAfterDiscount + m.EarthquakePremium + m.StfiPremium + m.FlopPremium + addonsPremium);
        m.FloterPremium = m.IsFloterPremium ? R(m.TotalSumInsured * m.FloterRate / 100m) : 0;
        m.KcLoadPremium = R(m.NetPremium * m.KcLoadRate / 100m);
        m.GrossNetPremium = m.NetPremium + m.FloterPremium + m.KcLoadPremium;
        m.ServiceTax = R(m.GrossNetPremium * m.ServiceTaxRate / 100m);
        m.PremiumPayable = m.GrossNetPremium + m.ServiceTax;
    }

    public Task<long> SaveAsync(UtilitiesIndustrialPremiumCalcViewModel model, int loginId, int locationId, CancellationToken ct)
        => _repository.SaveAsync(model, loginId, locationId, ct);

    public Task UpdateAsync(UtilitiesIndustrialPremiumCalcViewModel model, int loginId, int locationId, CancellationToken ct)
        => _repository.UpdateAsync(model, loginId, locationId, ct);
}
