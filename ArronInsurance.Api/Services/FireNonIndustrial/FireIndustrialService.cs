using System.Globalization; using IAR.MVC10.Models.FireNonIndustrial; using IAR.MVC10.Repositories.FireNonIndustrial;
namespace IAR.MVC10.Services.FireNonIndustrial;
public interface IFireNonIndustrialService { Task<long> SaveAsync(FireNonIndustrialQuotationViewModel m,int loginId,int locationId,CancellationToken ct); Task UpdateAsync(FireNonIndustrialQuotationViewModel m,int loginId,int locationId,CancellationToken ct); Task<FireNonIndustrialQuotationViewModel?> GetAsync(long q,long qn,CancellationToken ct); Task<FireNonIndustrialQuotationViewModel> GetNewAsync(CancellationToken ct); Task<IReadOnlyList<dynamic>> ListAsync(CancellationToken ct);
 // Generate Slip (page data + Excel / Word / PDF / Send Mail all use this one model)
 Task<FireNonIndustrialSlipViewModel?> GetSlipAsync(long quoteId,long quotationId,int productId,CancellationToken ct); }
public sealed class FireNonIndustrialService : IFireNonIndustrialService { readonly IFireNonIndustrialRepository _r; public FireNonIndustrialService(IFireNonIndustrialRepository r)=>_r=r;
 public Task<long> SaveAsync(FireNonIndustrialQuotationViewModel m,int l,int loc,CancellationToken ct){Normalize(m);Calculate(m);return _r.SaveAsync(m,l,loc,ct);} public Task UpdateAsync(FireNonIndustrialQuotationViewModel m,int l,int loc,CancellationToken ct){Normalize(m);Calculate(m);return _r.UpdateAsync(m,l,loc,ct);} public Task<FireNonIndustrialQuotationViewModel?> GetAsync(long q,long qn,CancellationToken ct)=>_r.GetAsync(q,qn,ct); public Task<FireNonIndustrialQuotationViewModel> GetNewAsync(CancellationToken ct)=>_r.GetNewAsync(ct); public Task<IReadOnlyList<dynamic>> ListAsync(CancellationToken ct)=>_r.ListAsync(ct);

 // ------------------------------------------------------------------
 // GENERATE SLIP model builder (page + Excel / Word / PDF / Send Mail)
 // ------------------------------------------------------------------
 public async Task<FireNonIndustrialSlipViewModel?> GetSlipAsync(long quoteId,long quotationId,int productId,CancellationToken ct)
 {
     var m=await _r.GetAsync(quoteId,quotationId,ct);
     if(m==null)return null;
     var lookups=await _r.GetSlipLookupsAsync(ct);
     return BuildSlip(m,lookups,productId);
 }

 static FireNonIndustrialSlipViewModel BuildSlip(FireNonIndustrialQuotationViewModel m,FireNonIndustrialSlipLookups lookups,int productId)
 {
     var locations=m.Locations??[];
     var slip=new FireNonIndustrialSlipViewModel
     {
         QuoteId=m.QuoteId,QuotationId=m.QuotationId,ProductId=productId>0?productId:m.ProductId,
         UniqueNumber=m.UniqueNumber??"",InsuredName=m.InsuredName??"",
         Address=FirstText(m.InsuredAddress,locations.Select(x=>x.Address).FirstOrDefault(x=>!string.IsNullOrWhiteSpace(x))),
         PreviousPolicyNumber=(m.PreviousPolicyNumber??"").Trim(),
         PreviousPolicyDate=FormatDateRange(m.PreviousPolicyDate,m.PreviousPolicyExpiryDate,true),
         SubjectMatter=m.SubjectMatterInsured??"",Coverage=m.Coverage??"",SpecialConditions=m.SpecialConditions??"",Notes=m.Notes??"",
         PolicyPeriod=FormatDateRange(FirstText(m.InceptionDate,m.ProposalPolicyInceptionDate),FirstText(m.ExpiryDate,m.ProposalPolicyExpiryDate),false)
     };

     // Occupancy: distinct location occupancies, else the quotation occupancy.
     var occupancies=locations.Select(x=>(x.Occupancy??"").Trim()).Where(x=>x!="").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
     slip.Occupancy=occupancies.Count>0?string.Join(Environment.NewLine,occupancies):(m.Occupancy??"");

     // ANNEXURE A - one row per saved location; quotations saved without locations fall back to the header values.
     var sr=1;
     if(locations.Count>0){foreach(var l in locations)slip.Locations.Add(LocationRow(sr++,l,FirstText(l.InsuredName,l.ListedEntity,m.InsuredName)));}
     else if(m.TotalSumInsured>0||m.PayablePremium>0)slip.Locations.Add(LocationRow(sr++,m,FirstText(m.InsuredName,m.EntityName)));
     slip.TotalBuilding=slip.Locations.Sum(x=>x.Building);
     slip.TotalPlantAndMachinery=slip.Locations.Sum(x=>x.PlantAndMachinery);
     slip.TotalStock=slip.Locations.Sum(x=>x.Stock);
     slip.TotalFurniture=slip.Locations.Sum(x=>x.Furniture);
     slip.TotalOtherContents=slip.Locations.Sum(x=>x.OtherContents);
     slip.TotalSumInsured=slip.Locations.Sum(x=>x.TotalSumInsured);
     slip.TotalPremiumPayable=slip.Locations.Sum(x=>x.PremiumPayable);

     BuildClaims(slip,m.Claims??[]);

     // ADD ON COVERS - only the selected ones; name resolved from the add-on master by id (never blank / id).
     foreach(var a in m.Addons??[])
     {
         if(!a.Selected)continue;
         var name=lookups.AddonNames.TryGetValue(a.AddonId.ToString(CultureInfo.InvariantCulture),out var n)?n:(a.AddonName??"").Trim();
         if(string.IsNullOrWhiteSpace(name))continue;
         slip.Addons.Add(new FireNonIndustrialSlipAddon{AddonName=name,AddonValue=(a.Value??"").Trim()});
     }

     // CLAUSES - saved as comma separated ids (fire_Clauses); show the clause name only.
     var clauseIds=(m.ClausesCsv??"").Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).ToList();
     if(clauseIds.Count==0)
         clauseIds=(locations.Select(x=>x.ClausesCsv).FirstOrDefault(x=>!string.IsNullOrWhiteSpace(x))??"").Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).ToList();
     var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
     foreach(var raw in clauseIds)
     {
         var id=(raw??"").Trim();
         if(id==""||!seen.Add(id))continue;
         if(lookups.ClauseNames.TryGetValue(id,out var clauseName))slip.Clauses.Add(clauseName);
         else if(!long.TryParse(id,out _))slip.Clauses.Add(id);   // already a name, never a bare id
     }

     foreach(var d in m.Deductibles??[])
     {
         var dn=(d.Deductible??"").Trim(); var dv=(d.DeductibleValue??"").Trim();
         if(dn==""&&dv=="")continue;
         slip.Deductibles.Add(new FireNonIndustrialSlipDeductible{Deductible=dn,DeductibleValue=dv});
     }

     foreach(var e in m.ExtraDescriptions??[])
     {
         if(string.IsNullOrWhiteSpace(e.Description))continue;
         slip.ExtraDescriptions.Add(e.Amount>0?$"{e.Description.Trim()} - {e.Amount.ToString("N2",new CultureInfo("hi-IN"))}":e.Description.Trim());
     }
     return slip;
 }

 static FireNonIndustrialSlipLocationRow LocationRow(int sr,FireNonIndustrialQuotationViewModel x,string company)
 {
     var parts=x.BuildingAmount+x.PlantAndMachineryAmount+x.StockAndProcessAmount+x.FurnitureAmount+x.OtherContentsAmount;
     return new FireNonIndustrialSlipLocationRow
     {
         SrNo=sr,CompanyName=company,Address=x.InsuredAddress??"",
         Building=x.BuildingAmount,PlantAndMachinery=x.PlantAndMachineryAmount,Stock=x.StockAndProcessAmount,Furniture=x.FurnitureAmount,OtherContents=x.OtherContentsAmount,
         TotalSumInsured=x.TotalSumInsured>0?x.TotalSumInsured:parts,
         PremiumPayable=x.PayablePremium
     };
 }

 static void BuildClaims(FireNonIndustrialSlipViewModel slip,IReadOnlyCollection<FireNonIndustrialClaimViewModel> claims)
 {
     if(claims.Count==0)return;
     static decimal Incurred(FireNonIndustrialClaimViewModel c)=>c.IncurredClaims!=0?c.IncurredClaims:c.ClaimPaid+c.ClaimOutstanding;
     static decimal Ratio(decimal incurred,decimal premium)=>premium>0?Math.Round(incurred/premium*100m,2):0m;

     foreach(var g in claims.GroupBy(c=>string.Concat(
                  string.IsNullOrWhiteSpace(c.CompanyName)?"Claim Experience":c.CompanyName.Trim(),
                  string.IsNullOrWhiteSpace(c.LineOfBusiness)?"":" - "+c.LineOfBusiness.Trim()),StringComparer.OrdinalIgnoreCase))
     {
         var company=new FireNonIndustrialSlipClaimCompany{CompanyName=g.Key};
         foreach(var c in g.OrderBy(x=>x.Year,StringComparer.Ordinal))
             company.Rows.Add(new FireNonIndustrialSlipClaimRow{Year=c.Year??"",Premium=c.PremiumBeforeGst,Incurred=Incurred(c),Ratio=Ratio(Incurred(c),c.PremiumBeforeGst)});
         var tp=g.Sum(x=>x.PremiumBeforeGst);var ti=g.Sum(x=>Incurred(x));
         company.Rows.Add(new FireNonIndustrialSlipClaimRow{Year="TOTAL",Premium=tp,Incurred=ti,Ratio=Ratio(ti,tp),IsTotal=true});
         slip.ClaimCompanies.Add(company);
     }

     // Consolidated (year-wise) block - only meaningful when more than one company reported.
     if(slip.ClaimCompanies.Count>1)
     {
         var all=new FireNonIndustrialSlipClaimCompany{CompanyName="TOTAL (Consolidated)"};
         foreach(var y in claims.GroupBy(c=>c.Year??"").OrderBy(g=>g.Key,StringComparer.Ordinal))
         {
             var p=y.Sum(x=>x.PremiumBeforeGst);var i=y.Sum(x=>Incurred(x));
             all.Rows.Add(new FireNonIndustrialSlipClaimRow{Year=y.Key,Premium=p,Incurred=i,Ratio=Ratio(i,p)});
         }
         var tp=claims.Sum(x=>x.PremiumBeforeGst);var ti=claims.Sum(x=>Incurred(x));
         all.Rows.Add(new FireNonIndustrialSlipClaimRow{Year="TOTAL",Premium=tp,Incurred=ti,Ratio=Ratio(ti,tp),IsTotal=true});
         slip.ClaimCompanies.Add(all);
     }
 }

 static string FirstText(params string?[] values)=>values.FirstOrDefault(v=>!string.IsNullOrWhiteSpace(v))?.Trim()??"";

 // "01-Jan-2026 to 31-Dec-2026 (Both Days Inclusive)"; for the previous policy the suffix is dropped and a single date is accepted.
 static string FormatDateRange(string? from,string? to,bool previous)
 {
     var okF=DateTime.TryParse(from,CultureInfo.InvariantCulture,DateTimeStyles.None,out var f);
     var okT=DateTime.TryParse(to,CultureInfo.InvariantCulture,DateTimeStyles.None,out var t);
     if(okF&&okT)return previous?$"{f:dd-MMM-yyyy} to {t:dd-MMM-yyyy}":$"{f:dd-MMM-yyyy} to {t:dd-MMM-yyyy} (Both Days Inclusive)";
     if(previous&&okT)return $"{t:dd-MMM-yyyy}";
     if(previous&&okF)return $"{f:dd-MMM-yyyy}";
     return "";
 }
 static void Normalize(FireNonIndustrialQuotationViewModel m){m.Locations??=[];m.Claims??=[];m.Addons??=[];m.ExtraDescriptions??=[];m.Mobile=new string((m.Mobile??"").Where(char.IsDigit).ToArray());}
 static void Calculate(FireNonIndustrialQuotationViewModel m){
 // header sum insured = total of all saved locations
 if(m.Locations.Count>0){m.BuildingAmount=m.Locations.Sum(x=>x.BuildingAmount);m.PlantAndMachineryAmount=m.Locations.Sum(x=>x.PlantAndMachineryAmount);m.StockAndProcessAmount=m.Locations.Sum(x=>x.StockAndProcessAmount);m.FurnitureAmount=m.Locations.Sum(x=>x.FurnitureAmount);m.OtherContentsAmount=m.Locations.Sum(x=>x.OtherContentsAmount);}
 // The page already aggregates every location into the header totals/premiums: keep them (same as the Tanks service).
 if(m.Locations.Count>0&&m.TotalSumInsured>0&&m.PayablePremium>0)return;
 m.TotalSumInsured=m.BuildingAmount+m.PlantAndMachineryAmount+m.StockAndProcessAmount+m.FurnitureAmount+m.OtherContentsAmount+m.ExtraDescriptions.Where(e=>!string.IsNullOrWhiteSpace(e.Description)&&e.Amount>0).Sum(e=>e.Amount);m.RiskPremium=m.TotalSumInsured*m.RiskRate/100m;m.DiscountPremium=m.RiskPremium*m.Discount/100m;m.AfterDiscountPremium=m.RiskPremium-m.DiscountPremium;m.EarthquakeAmount=m.Earthquake?m.TotalSumInsured:0;m.EarthquakePremium=m.EarthquakeAmount*m.EarthquakeRate/100m*(1-m.EarthquakeDiscount/100m);m.StfiAmount=m.Stfi?m.TotalSumInsured:0;m.StfiPremium=m.StfiAmount*m.StfiRate/100m*(1-m.StfiDiscount/100m);m.SfspAmount=m.Sfsp?m.TotalSumInsured:0;m.SfspPremium=m.SfspAmount*m.SfspRate/100m;m.NetPremium=m.AfterDiscountPremium+m.EarthquakePremium+m.StfiPremium+m.SfspPremium+m.FlopPremium;m.FloterPremium=m.TotalSumInsured*m.FloterRate/100m;m.KcLoadPremium=m.NetPremium*m.KcLoadRate/100m;m.GrossPremium=m.NetPremium+m.FloterPremium+m.KcLoadPremium;m.ServiceTax=m.GrossPremium*m.ServiceTaxRate/100m;m.PayablePremium=m.GrossPremium+m.ServiceTax;}
}
