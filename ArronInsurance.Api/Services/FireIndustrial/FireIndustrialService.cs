using IAR.MVC10.Models.FireIndustrial; using IAR.MVC10.Repositories.FireIndustrial;
namespace IAR.MVC10.Services.FireIndustrial;
public interface IFireIndustrialService { Task<long> SaveAsync(FireIndustrialQuotationViewModel m,int loginId,int locationId,CancellationToken ct); Task UpdateAsync(FireIndustrialQuotationViewModel m,int loginId,int locationId,CancellationToken ct); Task<FireIndustrialQuotationViewModel?> GetAsync(long q,long qn,CancellationToken ct); Task<IReadOnlyList<dynamic>> ListAsync(CancellationToken ct); }
public sealed class FireIndustrialService : IFireIndustrialService { readonly IFireIndustrialRepository _r; public FireIndustrialService(IFireIndustrialRepository r)=>_r=r;
 public Task<long> SaveAsync(FireIndustrialQuotationViewModel m,int l,int loc,CancellationToken ct){Normalize(m);Calculate(m);return _r.SaveAsync(m,l,loc,ct);} public Task UpdateAsync(FireIndustrialQuotationViewModel m,int l,int loc,CancellationToken ct){Normalize(m);Calculate(m);return _r.UpdateAsync(m,l,loc,ct);} public Task<FireIndustrialQuotationViewModel?> GetAsync(long q,long qn,CancellationToken ct)=>_r.GetAsync(q,qn,ct); public Task<IReadOnlyList<dynamic>> ListAsync(CancellationToken ct)=>_r.ListAsync(ct);
 static void Normalize(FireIndustrialQuotationViewModel m)
 {
     m.Locations ??= []; m.Claims ??= []; m.ExtraContents ??= [];
     m.Mobile = new string((m.Mobile ?? "").Where(char.IsDigit).ToArray());
     foreach (var location in m.Locations)
     {
         location.ExtraContents ??= [];
         location.BuildingDescription ??= "";
         location.PlantAndMachineryDescription ??= "";
         location.StockAndProcessDescription ??= "";
         location.FurnitureDescription ??= "";
         location.OtherContentsDescription ??= "";
         location.ExtraContents = location.ExtraContents
             .Where(x => x != null && (!string.IsNullOrWhiteSpace(x.Description) || x.Amount > 0))
             .ToList();
     }
 }
 static void Calculate(FireIndustrialQuotationViewModel m){m.ExtraContents ??= [];
 m.Locations ??= [];
 m.TotalSumInsured = m.Locations.Count > 0
     ? m.Locations.Sum(x => x.BuildingAmount + x.PlantAndMachineryAmount + x.StockAndProcessAmount + x.FurnitureAmount + x.OtherContentsAmount + (x.ExtraContents ?? []).Sum(e => e.Amount))
     : m.BuildingAmount + m.PlantAndMachineryAmount + m.StockAndProcessAmount + m.FurnitureAmount + m.OtherContentsAmount + m.ExtraContents.Sum(e => e.Amount);m.RiskPremium=m.TotalSumInsured*m.RiskRate/100m;m.DiscountPremium=m.RiskPremium*m.Discount/100m;m.AfterDiscountPremium=m.RiskPremium-m.DiscountPremium;m.EarthquakeAmount=m.Earthquake?m.TotalSumInsured:0;m.EarthquakePremium=m.EarthquakeAmount*m.EarthquakeRate/100m*(1-m.EarthquakeDiscount/100m);m.StfiAmount=m.Stfi?m.TotalSumInsured:0;m.StfiPremium=m.StfiAmount*m.StfiRate/100m*(1-m.StfiDiscount/100m);m.SfspAmount=m.Sfsp?m.TotalSumInsured:0;m.SfspPremium=m.SfspAmount*m.SfspRate/100m;m.NetPremium=m.AfterDiscountPremium+m.EarthquakePremium+m.StfiPremium+m.SfspPremium+m.FlopPremium;m.FloterPremium=m.TotalSumInsured*m.FloterRate/100m;m.KcLoadPremium=m.NetPremium*m.KcLoadRate/100m;m.GrossPremium=m.NetPremium+m.FloterPremium+m.KcLoadPremium;m.ServiceTax=m.GrossPremium*m.ServiceTaxRate/100m;m.PayablePremium=m.GrossPremium+m.ServiceTax;}
}
