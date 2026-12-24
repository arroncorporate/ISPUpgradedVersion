using IAR.MVC10.Models.BSUSBLUS;
using IAR.MVC10.Repositories.BSUSBLUS;
namespace IAR.MVC10.Services.BSUSBLUS;

public interface IBsusBlusService
{
    Task<long> SaveAsync(BsusBlusQuotationViewModel model,int loginId,int locationId,CancellationToken ct);
    Task UpdateAsync(BsusBlusQuotationViewModel model,int loginId,int locationId,CancellationToken ct);
    Task<BsusBlusQuotationViewModel?> GetAsync(long quoteId,long quotationId,string policyType,CancellationToken ct);
    Task<BsusBlusQuotationViewModel?> GetSlipAsync(long quoteId,long quotationId,string policyType,CancellationToken ct);
    Task<IReadOnlyList<dynamic>> ListAsync(string policyType,long loginId,int loginType,int locationId,CancellationToken ct);
    Task<IReadOnlyList<dynamic>> SearchAsync(int flag,int month,int year,string name,DateTime fromDate,DateTime toDate,string policyType,long loginId,int loginType,int locationId,CancellationToken ct);
    Task<IReadOnlyList<dynamic>> DetailsAsync(long quoteId,string policyType,int loginType,CancellationToken ct);
    Task DeleteQuoteAsync(long quoteId,string policyType,CancellationToken ct);
    Task<bool> DeleteDetailAsync(long quotationId,long quoteId,string policyType,int loginType,CancellationToken ct);
    Task<IReadOnlyList<dynamic>> LocationsAsync(CancellationToken ct);
    Task DeleteChildrenAsync(long quoteId,long quotationId,CancellationToken ct);
    Task<BsusBlusSmeLookups> GetSmeLookupsAsync(CancellationToken ct);
    Task<IReadOnlyList<BsusBlusLookupItem>> GetOccupanciesAsync(long categoryId,CancellationToken ct);
    Task<BsusBlusRateResult> GetRateAsync(long categoryId,long occupancyId,string? storageType,CancellationToken ct);
}
public sealed class BsusBlusService : IBsusBlusService
{
    private readonly IBsusBlusRepository _repo;
    public BsusBlusService(IBsusBlusRepository repo)=>_repo=repo;
    public Task<long> SaveAsync(BsusBlusQuotationViewModel m,int l,int loc,CancellationToken ct){Normalize(m);Calculate(m);return _repo.SaveAsync(m,l,loc,ct);}
    public Task UpdateAsync(BsusBlusQuotationViewModel m,int l,int loc,CancellationToken ct){Normalize(m);Calculate(m);return _repo.UpdateAsync(m,l,loc,ct);}
    public Task<BsusBlusQuotationViewModel?> GetAsync(long q,long qn,string p,CancellationToken ct)=>_repo.GetAsync(q,qn,p,ct);
    // Used by both the Generate Slip page and the Excel / Word / PDF export, so they always match
    public async Task<BsusBlusQuotationViewModel?> GetSlipAsync(long q,long qn,string p,CancellationToken ct)
    {
        var m=await _repo.GetAsync(q,qn,p,ct);
        if(m is null)return null;
        await _repo.LoadSlipDetailsAsync(m,ct);
        var blus=m.PolicyType=="BLUS";
        if(string.IsNullOrWhiteSpace(m.Coverage))
            m.Coverage=blus?"As per Bharat Laghu Udyam Suraksha Policy (BLUS)":"As per Bharat Sookshma Udyam Suraksha Policy (BSUS)";
        m.ExcessDeductible=blus?"5% of claim amount subject to minimum of Rs. 10000 for each and every loss.":"Rs. 5000/- for each claim";
        // Condition / Warranty / Exclusion is stored "|" separated in bsus_SumInsuredSlab
        m.SlipConditions=(m.SumInsuredSlab??"").Split('|',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).ToList();
        return m;
    }
    public Task<IReadOnlyList<dynamic>> ListAsync(string p,long loginId,int loginType,int locationId,CancellationToken ct)=>_repo.ListAsync(p,loginId,loginType,locationId,ct);
    public Task<IReadOnlyList<dynamic>> SearchAsync(int flag,int month,int year,string name,DateTime fromDate,DateTime toDate,string p,long loginId,int loginType,int locationId,CancellationToken ct)=>_repo.SearchAsync(flag,month,year,name,fromDate,toDate,p,loginId,loginType,locationId,ct);
    public Task<IReadOnlyList<dynamic>> DetailsAsync(long quoteId,string p,int loginType,CancellationToken ct)=>_repo.DetailsAsync(quoteId,p,loginType,ct);
    public Task DeleteQuoteAsync(long quoteId,string p,CancellationToken ct)=>_repo.DeleteQuoteAsync(quoteId,p,ct);
    public Task<bool> DeleteDetailAsync(long quotationId,long quoteId,string p,int loginType,CancellationToken ct)=>_repo.DeleteDetailAsync(quotationId,quoteId,p,loginType,ct);
    public Task<IReadOnlyList<dynamic>> LocationsAsync(CancellationToken ct)=>_repo.LocationsAsync(ct);
    public Task DeleteChildrenAsync(long q,long qn,CancellationToken ct)=>_repo.DeleteChildrenAsync(q,qn,ct);
    public Task<BsusBlusSmeLookups> GetSmeLookupsAsync(CancellationToken ct)=>_repo.GetSmeLookupsAsync(ct);
    public Task<IReadOnlyList<BsusBlusLookupItem>> GetOccupanciesAsync(long categoryId,CancellationToken ct)=>_repo.GetOccupanciesAsync(categoryId,ct);
    public Task<BsusBlusRateResult> GetRateAsync(long categoryId,long occupancyId,string? storageType,CancellationToken ct)=>_repo.GetRateAsync(categoryId,occupancyId,storageType,ct);
    private static void Normalize(BsusBlusQuotationViewModel m)
    {
        m.PolicyType=(m.PolicyType??"BSUS").Trim().ToUpperInvariant();
        if(m.PolicyType is not ("BLUS" or "BSUS")) throw new ArgumentException("PolicyType must be BLUS or BSUS.");
        m.ProductId=m.PolicyType=="BLUS"?64:65;
        m.Mobile=new string((m.Mobile??"").Where(char.IsDigit).ToArray());
        m.Addons??=[];m.ExtraDescriptions??=[];m.Locations??=[];
        // Legacy page keeps the category (fk_FireProductId / fire_StorageType) at quotation level; here it is chosen per location,
        // so the quotation row takes the first location's category.
        var firstLocation=m.Locations.FirstOrDefault();
        m.FireProductId??=firstLocation?.FireProductId;
        if(string.IsNullOrWhiteSpace(m.StorageType))m.StorageType=firstLocation?.StorageType;
        if(m.FireProductId is null or <=0){m.FireProductId=null;m.StorageType=null;}
        // Only add-ons that are ticked are stored (legacy: if chk.Checked -> sp_insert_Fire_BSUS_Quotation_Addon_master)
        m.Addons=m.Addons.Where(x=>x.AddonId>0&&x.Selected).GroupBy(x=>x.AddonId).Select(g=>g.First()).ToList();
        // Legacy clause format: "12,15,31," (every id followed by a comma; the old loader skips the last token)
        m.ClausesCsv=LegacyClauseCsv(m.ClausesCsv);
        m.BuildingDescription=Default(m.BuildingDescription,"Building including Plinth & Foundation, Compound Wall, Gate, Internal Roads, Drainage System etc and such other civil work including underground tanks in the premises and all other civil structures situated under the premises etc.");
        m.PlantAndMachineryDescription=Default(m.PlantAndMachineryDescription,"Plant & Machinery including Solar Panels, Electrical Installations, Pipes and cables and the Pipes/Cables outside the Premises connected to the Premises. Including P&M at underground tanks.");
        m.StockAndProcessDescription=Default(m.StockAndProcessDescription,"Stock of Every Description including Stock & Stock in Process, FG, WIP, RM, PM, Spares, Stores, Consumables, Conventional and Non conventional Fuels etc.");
        m.FurnitureDescription=Default(m.FurnitureDescription,"Furniture and Fixtures, Electrical/Electronic Equipments, Office Equipments including computers and all other miscellaneous contents etc.");
        m.OtherContentsDescription=Default(m.OtherContentsDescription,"Other Contents (Pipes and cables and the Pipes/Cables outside the Premises connected to the Premises etc)");
        foreach(var location in m.Locations ?? [])
        {
            location.ClausesCsv=LegacyClauseCsv(string.IsNullOrWhiteSpace(location.ClausesCsv)?m.ClausesCsv:location.ClausesCsv);
            if(location.FireProductId is null or <=0){location.FireProductId=null;location.StorageType=null;}
            location.BuildingDescription=Default(location.BuildingDescription,m.BuildingDescription);
            location.PlantAndMachineryDescription=Default(location.PlantAndMachineryDescription,m.PlantAndMachineryDescription);
            location.StockAndProcessDescription=Default(location.StockAndProcessDescription,m.StockAndProcessDescription);
            location.FurnitureDescription=Default(location.FurnitureDescription,m.FurnitureDescription);
            location.OtherContentsDescription=Default(location.OtherContentsDescription,m.OtherContentsDescription);
            location.OtherContents??=[]; location.Conditions??=[];
            location.TotalSumInsured=(location.BuildingSelected is false?0:location.BuildingAmount)+(location.PlantAndMachinerySelected is false?0:location.PlantAndMachineryAmount)+(location.StockAndProcessSelected is false?0:location.StockAndProcessAmount)+(location.FurnitureSelected is false?0:location.FurnitureAmount)+(location.OtherContentsSelected is false?0:location.OtherContentsAmount)+location.OtherContents.Sum(x=>x.Amount);
        }
    }
    private static string LegacyClauseCsv(string? csv)
    {
        var ids=(csv??"").Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).Where(x=>long.TryParse(x,out var id)&&id>0).Distinct();
        return string.Concat(ids.Select(x=>x+","));
    }
    private static string Default(string? value,string fallback)=>string.IsNullOrWhiteSpace(value)?fallback:value;
    private static void Calculate(BsusBlusQuotationViewModel m)
    {
        m.TotalSumInsured=m.BuildingAmount+m.PlantAndMachineryAmount+m.StockAndProcessAmount+m.FurnitureAmount+m.OtherContentsAmount+m.ExtraDescriptions.Sum(x=>x.Amount);
        m.RiskPremium=m.TotalSumInsured*m.RiskRate/100m;
        m.DiscountPremium=m.RiskPremium*m.Discount/100m;
        m.AfterDiscountRate=m.RiskRate*(1-m.Discount/100m);
        m.AfterDiscountPremium=m.RiskPremium-m.DiscountPremium;
        m.EarthquakeAmount=m.Earthquake?m.TotalSumInsured:0;
        m.EarthquakePremium=m.EarthquakeAmount*m.EarthquakeRate/100m*(1-m.EarthquakeDiscount/100m);
        m.StfiAmount=m.Stfi?m.TotalSumInsured:0;
        m.StfiPremium=m.StfiAmount*m.StfiRate/100m*(1-m.StfiDiscount/100m);
        m.SfspAmount=m.Sfsp?m.TotalSumInsured:0;
        m.SfspPremium=m.SfspAmount*m.SfspRate/100m;
        m.NetPremium=m.AfterDiscountPremium+m.EarthquakePremium+m.StfiPremium+m.SfspPremium+m.FlopPremium;
        m.FloterPremium=m.TotalSumInsured*m.FloterRate/100m;
        m.KcLoadPremium=m.NetPremium*m.KcLoadRate/100m;
        m.GrossPremium=m.NetPremium+m.FloterPremium+m.KcLoadPremium;
        m.ServiceTax=m.GrossPremium*m.ServiceTaxRate/100m;
        // Location-based quotations already carry the aggregated payable premium from the location calculator.
        if(m.Locations.Count==0)m.PayablePremium=m.GrossPremium+m.ServiceTax;
    }
}
