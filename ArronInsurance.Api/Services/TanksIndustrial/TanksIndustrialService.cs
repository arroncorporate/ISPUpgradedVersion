using IAR.MVC10.Models.TanksIndustrial; using IAR.MVC10.Repositories.TanksIndustrial;
namespace IAR.MVC10.Services.TanksIndustrial;
public interface ITanksIndustrialService { Task<long> SaveAsync(TanksIndustrialQuotationViewModel m,int loginId,int locationId,CancellationToken ct); Task UpdateAsync(TanksIndustrialQuotationViewModel m,int loginId,int locationId,CancellationToken ct); Task<TanksIndustrialQuotationViewModel?> GetAsync(long q,long qn,CancellationToken ct); Task<TanksIndustrialQuotationViewModel> GetNewAsync(CancellationToken ct); Task<IReadOnlyList<dynamic>> ListAsync(CancellationToken ct);
 Task<IReadOnlyList<Dictionary<string, object?>>> GetQuotationListAsync(long loginId,int loginType,bool status,int locationId,CancellationToken ct);
 Task<IReadOnlyList<Dictionary<string, object?>>> SearchQuotationListAsync(TanksIndustrialListSearchModel m,long loginId,int loginType,bool status,CancellationToken ct);
 Task<IReadOnlyList<Dictionary<string, object?>>> GetLocationsAsync(CancellationToken ct);
 Task<IReadOnlyList<Dictionary<string, object?>>> GetQuotationDetailsAsync(long quoteId,bool status,CancellationToken ct);
 Task<long?> GetLatestQuotationIdAsync(long quoteId,bool status,CancellationToken ct);
 Task DeleteQuoteAsync(long quoteId,CancellationToken ct);
 Task DeleteQuotationDetailAsync(long quotationId,long quoteId,bool status,CancellationToken ct); }
public sealed class TanksIndustrialService : ITanksIndustrialService { readonly ITanksIndustrialRepository _r; public TanksIndustrialService(ITanksIndustrialRepository r)=>_r=r;
 public Task<IReadOnlyList<Dictionary<string, object?>>> GetQuotationListAsync(long loginId,int loginType,bool status,int locationId,CancellationToken ct)=>_r.GetQuotationListAsync(loginId,loginType,status,locationId,ct);
 public Task<IReadOnlyList<Dictionary<string, object?>>> SearchQuotationListAsync(TanksIndustrialListSearchModel m,long loginId,int loginType,bool status,CancellationToken ct)=>_r.SearchQuotationListAsync(m,loginId,loginType,status,ct);
 public Task<IReadOnlyList<Dictionary<string, object?>>> GetLocationsAsync(CancellationToken ct)=>_r.GetLocationsAsync(ct);
 public Task<IReadOnlyList<Dictionary<string, object?>>> GetQuotationDetailsAsync(long quoteId,bool status,CancellationToken ct)=>_r.GetQuotationDetailsAsync(quoteId,status,ct);
 public async Task<long?> GetLatestQuotationIdAsync(long quoteId,bool status,CancellationToken ct){var d=await _r.GetQuotationDetailsAsync(quoteId,status,ct);return d.Select(x=>(long?)Convert.ToInt64(x["QuotationId"])).FirstOrDefault(x=>x.HasValue&&x.Value>0);}
 public Task DeleteQuoteAsync(long quoteId,CancellationToken ct)=>_r.DeleteQuoteAsync(quoteId,ct);
 // same as the ASPX: delete the detail, and when it was the last one delete the whole quote
 public async Task DeleteQuotationDetailAsync(long quotationId,long quoteId,bool status,CancellationToken ct){await _r.DeleteQuotationDetailAsync(quotationId,ct);if(quoteId>0&&(await _r.GetQuotationDetailsAsync(quoteId,status,ct)).Count==0)await _r.DeleteQuoteAsync(quoteId,ct);}
 public Task<long> SaveAsync(TanksIndustrialQuotationViewModel m,int l,int loc,CancellationToken ct){Normalize(m);Calculate(m);return _r.SaveAsync(m,l,loc,ct);} public Task UpdateAsync(TanksIndustrialQuotationViewModel m,int l,int loc,CancellationToken ct){Normalize(m);Calculate(m);return _r.UpdateAsync(m,l,loc,ct);} public Task<TanksIndustrialQuotationViewModel?> GetAsync(long q,long qn,CancellationToken ct)=>_r.GetAsync(q,qn,ct); public Task<TanksIndustrialQuotationViewModel> GetNewAsync(CancellationToken ct)=>_r.GetNewAsync(ct); public Task<IReadOnlyList<dynamic>> ListAsync(CancellationToken ct)=>_r.ListAsync(ct);
 static void Normalize(TanksIndustrialQuotationViewModel m){m.Locations??=[];m.Claims??=[];m.ExtraDescriptions??=[];m.Addons??=[];m.Mobile=new string((m.Mobile??"").Where(char.IsDigit).ToArray());}
 static void Calculate(TanksIndustrialQuotationViewModel m){
 if (m.Locations != null && m.Locations.Count > 0) {
   m.BuildingAmount = m.Locations.Sum(x => x.BuildingAmount);
   m.PlantAndMachineryAmount = m.Locations.Sum(x => x.PlantAndMachineryAmount);
   m.OtherContentsAmount = m.Locations.Sum(x => x.OtherContentsAmount);
 }
 var extrasTotal = (m.ExtraDescriptions ?? []).Where(e => !string.IsNullOrWhiteSpace(e.Description) && e.Amount > 0).Sum(e => e.Amount);
 // The page already aggregates every location + the Other Contents "+" rows into the header totals/premiums: keep them.
 if (m.Locations != null && m.Locations.Count > 0 && m.TotalSumInsured > 0 && m.PayablePremium > 0) return;
 m.TotalSumInsured=m.BuildingAmount+m.PlantAndMachineryAmount+m.StockAndProcessAmount+m.FurnitureAmount+m.OtherContentsAmount+extrasTotal;m.RiskPremium=m.TotalSumInsured*m.RiskRate/100m;m.DiscountPremium=m.RiskPremium*m.Discount/100m;m.AfterDiscountPremium=m.RiskPremium-m.DiscountPremium;m.EarthquakeAmount=m.Earthquake?m.TotalSumInsured:0;m.EarthquakePremium=m.EarthquakeAmount*m.EarthquakeRate/100m*(1-m.EarthquakeDiscount/100m);m.StfiAmount=m.Stfi?m.TotalSumInsured:0;m.StfiPremium=m.StfiAmount*m.StfiRate/100m*(1-m.StfiDiscount/100m);m.SfspAmount=m.Sfsp?m.TotalSumInsured:0;m.SfspPremium=m.SfspAmount*m.SfspRate/100m;m.NetPremium=m.AfterDiscountPremium+m.EarthquakePremium+m.StfiPremium+m.SfspPremium+m.FlopPremium;m.FloterPremium=m.TotalSumInsured*m.FloterRate/100m;m.KcLoadPremium=m.NetPremium*m.KcLoadRate/100m;m.GrossPremium=m.NetPremium+m.FloterPremium+m.KcLoadPremium;m.ServiceTax=m.GrossPremium*m.ServiceTaxRate/100m;m.PayablePremium=m.GrossPremium+m.ServiceTax;}
}
