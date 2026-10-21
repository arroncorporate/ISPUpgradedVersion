using System.Globalization;
using IAR.MVC10.Models.IAR;

namespace IAR.MVC10.Services.IAR;

public sealed class IARPremiumService : IIARPremiumService
{
    public void Recalculate(IarPremiumCalcViewModel model)
    {
        foreach (var location in model.Locations)
            RecalculateLocation(model, location);

        model.TotalSumInsured = model.Locations.Sum(x =>
            x.BuildingAmount + x.PnMAmount + x.FFFAmount +
            x.StockAmount + x.OtherAmount);

        model.EqAmount = model.TotalSumInsured;
        model.StfiAmount = model.TotalSumInsured;
        model.MbAmount = model.Locations.Sum(x => x.PnMAmount);
        model.MbdAmount = model.Locations.Sum(x => x.MBDAmount);
        model.FlopAmount = model.Locations.Sum(x => x.FLOPAmount);
        model.MlopAmount = model.Locations.Sum(x => x.MLOPAmount);

        model.TotalFirePremium = model.TotalSumInsured * model.FireRate / 1000m;

        model.DiscountPremium = model.TotalFirePremium * model.OdDiscount / 100m;
        model.RateAfterDiscount = model.FireRate * (1m - model.OdDiscount / 100m);
        model.PremiumAfterDiscount = model.TotalFirePremium - model.DiscountPremium;

        model.EqRate = model.Earthquake
            ? model.EqRate * 1m
            : model.EqRate;

        model.EqPremium = model.Earthquake
            ? model.EqAmount * model.EqRate * (1m - model.EqDiscount / 100m) / 1000m
            : 0m;

        model.StfiPremium = model.Stfi
            ? model.StfiAmount * model.StfiRate * (1m - model.StfiDiscount / 100m) / 1000m
            : 0m;

        model.MbdPremium = model.Mbd
            ? model.MbdAmount * model.MbdRate * (1m - model.MbdDiscount / 100m) / 1000m
            : 0m;

        model.MlopPremium = model.Mlop
            ? model.MlopAmount * model.MlopRate * (1m - model.MlopDiscount / 100m) / 1000m
            : 0m;

        // Matches the current legacy code: FLOP is tracked but its premium is 0
        // because no active BaseFLOPRate calculation exists in the supplied code.
        model.FlopPremium = 0m;

        model.TotalAddons = model.Addons
            .Where(x => x.Selected)
            .Sum(x => x.Premium);

        model.NetPremium = model.PremiumAfterDiscount
                         + model.EqPremium
                         + model.StfiPremium
                         + model.MbdPremium
                         + model.FlopPremium
                         + model.MlopPremium
                         + model.TotalAddons;

        var netBeforeKc = model.NetPremium;

        model.KCLoadAmount = model.KCLoadPremium
            ? Math.Round(netBeforeKc * 4m / 100m, 0)
            : 0m;

        var taxable = netBeforeKc + model.KCLoadAmount;
        model.ServiceTax = Math.Round(taxable * model.ServiceTaxRate / 100m, 2);
        model.PremiumPayable = Math.Round(taxable + model.ServiceTax, 2);
    }

    public void RecalculateLocation(IarPremiumCalcViewModel model, IarLocationViewModel location)
    {
        var sumInsured = location.BuildingAmount +
                         location.PnMAmount +
                         location.FFFAmount +
                         location.StockAmount +
                         location.OtherAmount;

        location.FireRate = model.FireRate * (1m - location.OdDiscount / 100m);
        location.FirePremium = sumInsured * location.FireRate / 1000m;

        location.EqRate = model.EqRate * (1m - location.EqDiscount / 100m);
        location.EqPremium = location.EqChecked
            ? sumInsured * location.EqRate / 1000m
            : 0m;

        location.StfiRate = model.StfiRate * (1m - location.StfiDiscount / 100m);
        location.StfiPremium = location.StfiChecked
            ? sumInsured * location.StfiRate / 1000m
            : 0m;

        location.MbdRate = model.MbdRate * (1m - location.MbdDiscount / 100m);
        location.MbdPremium = location.MbdChecked
            ? location.MBDAmount * location.MbdRate / 1000m
            : 0m;

        location.MlopRate = model.MlopRate * (1m - location.MlopDiscount / 100m);
        location.MlopPremium = location.MlopChecked
            ? location.MLOPAmount * location.MlopRate / 1000m
            : 0m;

        location.FlopPremium = 0m;

        location.NetPremium = location.FirePremium +
                              location.EqPremium +
                              location.StfiPremium +
                              location.MbdPremium +
                              location.MlopPremium +
                              location.FlopPremium;
    }
}
