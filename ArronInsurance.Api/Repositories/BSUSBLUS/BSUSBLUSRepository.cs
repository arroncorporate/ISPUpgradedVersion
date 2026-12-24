using System.Data;
using System.Globalization;
using Dapper;
using Microsoft.Data.SqlClient;
using IAR.MVC10.Models.BSUSBLUS;
namespace IAR.MVC10.Repositories.BSUSBLUS;

public interface IBsusBlusRepository
{
    Task<long> SaveAsync(BsusBlusQuotationViewModel m,int loginId,int locationId,CancellationToken ct);
    Task UpdateAsync(BsusBlusQuotationViewModel m,int loginId,int locationId,CancellationToken ct);
    Task<BsusBlusQuotationViewModel?> GetAsync(long quoteId,long quotationId,string policyType,CancellationToken ct);
    Task<IReadOnlyList<dynamic>> ListAsync(string policyType,long loginId,int loginType,int locationId,CancellationToken ct);
    Task DeleteChildrenAsync(long quoteId,long quotationId,CancellationToken ct);
    Task<IReadOnlyList<dynamic>> SearchAsync(int flag,int month,int year,string name,DateTime fromDate,DateTime toDate,string policyType,long loginId,int loginType,int locationId,CancellationToken ct);
    Task<IReadOnlyList<dynamic>> DetailsAsync(long quoteId,string policyType,int loginType,CancellationToken ct);
    Task DeleteQuoteAsync(long quoteId,string policyType,CancellationToken ct);
    Task<bool> DeleteDetailAsync(long quotationId,long quoteId,string policyType,int loginType,CancellationToken ct);
    Task<IReadOnlyList<dynamic>> LocationsAsync(CancellationToken ct);
    Task LoadSlipDetailsAsync(BsusBlusQuotationViewModel m,CancellationToken ct);
    // ---- SME lookups (Fire_SME_PremiumCalc.aspx.cs) ----
    Task<BsusBlusSmeLookups> GetSmeLookupsAsync(CancellationToken ct);
    Task<IReadOnlyList<BsusBlusLookupItem>> GetOccupanciesAsync(long categoryId,CancellationToken ct);
    Task<BsusBlusRateResult> GetRateAsync(long categoryId,long occupancyId,string? storageType,CancellationToken ct);
}
public sealed class BsusBlusRepository : IBsusBlusRepository
{
    private readonly IConfiguration _cfg; private const string S="C358413_imguru";
    public BsusBlusRepository(IConfiguration c)=>_cfg=c;
    private SqlConnection Conn()=>new(_cfg.GetConnectionString("InsuranceDb")??_cfg.GetConnectionString("DefaultConnection")??throw new InvalidOperationException("Missing SQL connection string."));
    private static string Policy(string p)=>string.Equals(p,"BLUS",StringComparison.OrdinalIgnoreCase)?"BLUS":"BSUS";
    private static DateTime? Dt(string? s)=>DateTime.TryParse(s,out var d)?d:null;


    // nullable column -> NULL when empty
    private static string? Nul(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    // NOT NULL column -> "" when empty
    private static string Req(string? s) => string.IsNullOrWhiteSpace(s) ? "" : s.Trim();
    // nullable FK -> NULL when 0 or empty
    private static long? Fk(long? v) => v is null or <= 0 ? null : v;
    // bsus_Dob is NOT NULL: use the SQL datetime minimum (your DateText already shows <1900 as blank)
    private static readonly DateTime BlankDate = new(1753, 1, 1);
    public async Task<long> SaveAsync(BsusBlusQuotationViewModel m,int loginId,int locationId,CancellationToken ct)
    {
        await using var db=Conn(); await db.OpenAsync(ct); await using var tx=await db.BeginTransactionAsync(ct);
        try
        {
            var h = new DynamicParameters();
            h.Add("@bsus_Cdate", DateTime.Now);
            h.Add("@bsus_clientType", Nul(m.ClientType));
            h.Add("@bsus_InsuredName", Req(m.InsuredName));
            h.Add("@bsus_Dob", Dt(m.ClientDob) ?? BlankDate);
            h.Add("@bsus_Address", Req(m.InsuredAddress));
            h.Add("@bsus_IntermediatryName", Req(m.Intermediary));
            h.Add("@bsus_locationAddress", Req(m.InsuredAddress));
            h.Add("@BSUS_InsurerBusiness", "");
            h.Add("@bsus_ModifiedDate", DateTime.Now);
            h.Add("@fk_LoginId", loginId);
            h.Add("@bsus_Status", true);
            h.Add("@bsus_Mobile", Nul(m.Mobile));
            h.Add("@bsus_EmailID", Nul(m.Email));
            h.Add("@FK_ClientID", Fk(m.ClientId));
            h.Add("@FK_GroupID", Fk(m.GroupId));
            h.Add("@FK_PlantID", Fk(m.PlantId));
            h.Add("@ProductID", m.ProductId);
            h.Add("@OtherDetail", Nul(m.OtherDetail));
            h.Add("@FK_LocationID", locationId > 0 ? locationId : (int?)null);
            //h.Add("@PolicyType", Policy(m.PolicyType));
            h.Add("@Fire_Entity", Nul(m.EntityName));
            h.Add("@UniqueNumber", Nul(m.UniqueNumber));
            var quoteId = await db.ExecuteScalarAsync<long?>($"[dbo].[sp_insert_BSUS_QuotationHeader_master]", h, tx, commandType: CommandType.StoredProcedure) ?? 0;
            if (quoteId <= 0)
                quoteId = await db.ExecuteScalarAsync<long>(
                    "SELECT ISNULL(MAX(bsus_QuoteId),0) FROM [dbo].[Fire_BSUS_QuotationHeader_Master] WHERE fk_LoginId=@LoginId",
                    new { LoginId = loginId }, tx);
            m.QuoteId=quoteId;
            // sp_insert_BSUS_QuotationHeader_master has no policy type parameter, so the table default 'BSUS' was used for BLUS too.
            // sp_getAll_Fire_BSUS_QuotationHeader filters on policy_type, so set it (and the location) here.
            await FixHeaderAsync(db,tx,quoteId,m.PolicyType,locationId,ct);
            var detail=DetailParams(m,quoteId,locationId);
            var quotationId = await db.ExecuteScalarAsync<long?>($"[C358413_imguru].[sp_insert_Fire_BSUS_Quotation_master]", detail, tx, commandType: CommandType.StoredProcedure) ?? 0;
            if (quotationId <= 0)
                quotationId = await db.ExecuteScalarAsync<long>(
                    "SELECT ISNULL(MAX(bsus_QuotationId),0) FROM [C358413_imguru].[Fire_BSUS_Quotation_Master] WHERE fk_bsus_QuoteId=@QuoteId",
                    new { QuoteId = quoteId }, tx);
            if (quotationId <= 0)
                throw new InvalidOperationException("Quotation insert did not return an id.");
            m.QuotationId=quotationId;
            await SaveChildren(db,tx,m,quotationId,locationId,ct);
            await tx.CommitAsync(ct);return quotationId;
        }
        catch{await tx.RollbackAsync(ct);throw;}
    }

    public async Task UpdateAsync(BsusBlusQuotationViewModel m,int loginId,int locationId,CancellationToken ct)
    {
        await using var db=Conn();await db.OpenAsync(ct);await using var tx=await db.BeginTransactionAsync(ct);
        try
        {
            var h = new DynamicParameters();
            h.Add("@bsus_clientType", Nul(m.ClientType));
            h.Add("@bsus_InsuredName", Req(m.InsuredName));
            h.Add("@bsus_Dob", Dt(m.ClientDob) ?? BlankDate);
            h.Add("@bsus_Address", Req(m.InsuredAddress));
            h.Add("@bsus_IntermediatryName", Req(m.Intermediary));
            h.Add("@bsus_locationAddress", Req(m.InsuredAddress));
            h.Add("@BSUS_InsurerBusiness", "");
            h.Add("@bsus_ModifiedDate", DateTime.Now);
            h.Add("@fk_LoginId", loginId);
            h.Add("@bsus_Status", true);
            h.Add("@bsus_Mobile", Nul(m.Mobile));
            h.Add("@bsus_EmailID", Nul(m.Email));
            h.Add("@FK_ClientID", Fk(m.ClientId));
            h.Add("@FK_GroupID", Fk(m.GroupId));
            h.Add("@FK_PlantID", Fk(m.PlantId));
            h.Add("@ProductID", m.ProductId);
            h.Add("@OtherDetail", Nul(m.OtherDetail));
            h.Add("@policy_type", Policy(m.PolicyType));
            h.Add("@Fire_Entity", Nul(m.EntityName));
            h.Add("@UniqueNumber", Nul(m.UniqueNumber));
            h.Add("@quoteid", m.QuoteId);

            await db.ExecuteAsync($"[C358413_imguru].[sp_update_BSUS_QuotationHeader_master]",h,tx,commandType:CommandType.StoredProcedure);
            await FixHeaderAsync(db,tx,m.QuoteId,m.PolicyType,locationId,ct);
            var p=DetailParams(m,m.QuoteId,locationId);
            p.Add("@QuotationId",m.QuotationId);
            p.Add("@bsus_QuotationId",m.QuotationId);
            var (fittedParams,droppedParams)=await FitToProcAsync(db,tx,"sp_update_Fire_BSUS_Quotation_master",p);
            await db.ExecuteAsync($"[{S}].[sp_update_Fire_BSUS_Quotation_master]",fittedParams,tx,commandType:CommandType.StoredProcedure);
            await WriteDroppedColumnsAsync(db,tx,"Fire_BSUS_Quotation_Master","bsus_QuotationId",m.QuotationId,droppedParams);
            await db.ExecuteAsync($"[C358413_imguru].[sp_delete_Fire_BSUS_Extra_Desc_Master]",new{bsus_Quotationid=m.QuotationId},tx,commandType:CommandType.StoredProcedure);
            await db.ExecuteAsync($"[C358413_imguru].[sp_delete_Fire_BSUS_Quotation_Addon_byQuotationId]",new{QuotationId=m.QuotationId},tx,commandType:CommandType.StoredProcedure);
            // Remove old location-wise and claim rows first, otherwise every update inserts them again (duplicates)
            await DeleteChildrenAsync(db,tx,m.QuoteId,m.QuotationId,ct);
            await SaveChildren(db,tx,m,m.QuotationId,locationId,ct);
            await tx.CommitAsync(ct);
        }
        catch{await tx.RollbackAsync(ct);throw;}
    }

    private static Task FixHeaderAsync(SqlConnection db,IDbTransaction tx,long quoteId,string? policyType,int locationId,CancellationToken ct)
        =>db.ExecuteAsync(new CommandDefinition(
            "UPDATE [dbo].[Fire_BSUS_QuotationHeader_Master] SET policy_type=@PolicyType,FK_LocationID=COALESCE(@LocationId,FK_LocationID) WHERE bsus_QuoteId=@QuoteId",
            new{PolicyType=Policy(policyType??""),LocationId=locationId>0?locationId:(int?)null,QuoteId=quoteId},tx,cancellationToken:ct));

    private static int? IdN(int v) => v <= 0 ? null : v;
    private static DynamicParameters DetailParams(BsusBlusQuotationViewModel m, long q, int loc)
    {
        var p = new DynamicParameters();
        var locations = m.Locations ?? [];
        var locationOccupancies = locations.Where(x => !string.IsNullOrWhiteSpace(x.Occupancy)).Select(x => x.Occupancy.Trim()).ToArray();
        var firstLocationOccupancyId = locations.Select(x => x.OccupancyId).FirstOrDefault(x => x > 0);

        // Header / general
        p.Add("@fk_bsus_QuoteId", q);
        p.Add("@bsus_Cdate", DateTime.Now);
        p.Add("@bsus_Occupancy", locationOccupancies.Length > 0 ? string.Join(", ", locationOccupancies) : Nul(m.Occupancy));
        p.Add("@bsus_OccupancyId", Fk(firstLocationOccupancyId > 0 ? firstLocationOccupancyId : m.OccupancyId));
        p.Add("@bsus_ExpiringInsurer_Details", Nul(m.ExpiringInsurerDetails));
        p.Add("@bsus_Financier_Details", Nul(m.FinancierDetails));
        p.Add("@bsus_previous_policy", Nul(m.PreviousPolicyNumber));
        p.Add("@bsus_previous_policy_Date", Dt(m.PreviousPolicyDate));
        p.Add("@bsus_Hypotication", Nul(m.Hypothecation));
        p.Add("@bsus_InceptionDate", Dt(m.InceptionDate));
        p.Add("@bsus_ExpirtyDate", Dt(m.ExpiryDate));
        p.Add("@bsus_ShortPeriodInsurance", m.ShortPeriodInsurance);
        p.Add("@bsus_Country", IdN(m.CountryId));
        p.Add("@bsus_State", IdN(m.StateId));
        p.Add("@bsus_City", IdN(m.DistrictId));
        p.Add("@bsus_Zone", Nul(m.Zone));
        p.Add("@bsus_InsuranceCompany", Fk(m.InsuranceCompanyId));

        // Sum insured
        p.Add("@bsus_Building_desc", Nul(m.BuildingDescription));
        p.Add("@bsus_Building_amount", m.BuildingAmount);
        p.Add("@bsus_PlantAndMachinery_desc", Nul(m.PlantAndMachineryDescription));
        p.Add("@bsus_PlantAndMachinery_amount", m.PlantAndMachineryAmount);
        p.Add("@bsus_StockAndPocess_desc", Nul(m.StockAndProcessDescription));
        p.Add("@bsus_StockAndPocess_amount", m.StockAndProcessAmount);
        p.Add("@bsus_Furniture_desc", Nul(m.FurnitureDescription));
        p.Add("@bsus_Furniture_amount", m.FurnitureAmount);
        p.Add("@bsus_OtherContents", Nul(m.OtherContentsDescription));
        p.Add("@bsus_OtherContents_amount", m.OtherContentsAmount);
        p.Add("@bsus_TotalSumInsured", m.TotalSumInsured);

        // Rates / premiums
        p.Add("@bsus_Risk_rate", m.RiskRate);
        p.Add("@bsus_Risk_premium", m.RiskPremium);
        p.Add("@bsus_Discount", m.Discount);
        p.Add("@bsus_Discount_premium", m.DiscountPremium);
        p.Add("@bsus_AfterDiscount_rate", m.AfterDiscountRate);
        p.Add("@bsus_AfterDiscount_premium", m.AfterDiscountPremium);

        // Earthquake
        p.Add("@bsus_Earthquake_isDisc", m.Earthquake);
        p.Add("@bsus_Earthquake_amount", m.EarthquakeAmount);
        p.Add("@bsus_Earthquake_rate", m.EarthquakeRate);
        p.Add("@bsus_Earthquake_Premium", m.EarthquakePremium);
        p.Add("@bsus_Eq_Discount", m.EarthquakeDiscount);

        // STFI
        p.Add("@bsus_Stfi_isDisc", m.Stfi);
        p.Add("@bsus_Stfi_Amount", m.StfiAmount);
        p.Add("@bsus_Stfi_rate", m.StfiRate);
        p.Add("@bsus_Stfi_premium", m.StfiPremium);
        p.Add("@bsus_Stfi_Discount", m.StfiDiscount);

        // SFSP
        p.Add("@bsus_Sfsp_isDisc", m.Sfsp);
        p.Add("@bsus_Sfsp_Amount", m.SfspAmount);
        p.Add("@bsus_Sfsp_rate", m.SfspRate);
        p.Add("@bsus_Sfsp_premium", m.SfspPremium);

        // FLOP
        p.Add("@bsus_flop_isDisc", m.Flop);
        p.Add("@bsus_flop_agp", m.Agp);
        p.Add("@bsus_flop_process", Nul(m.Process));
        p.Add("@bsus_flop_period", m.Period);
        p.Add("@bsus_flop_rate", m.FlopRate);
        p.Add("@bsus_flop_premium", m.FlopPremium);
        p.Add("@bsus_flop_serviceTax", m.FlopServiceTax);
        p.Add("@bsus_flop_GrossPremium", m.FlopGrossPremium);

        // Totals
        p.Add("@bsus_NetPremium", m.NetPremium);
        p.Add("@bsus_Floter_rate", m.FloterRate);
        p.Add("@bsus_Floter_Premium", m.FloterPremium);
        p.Add("@bsus_KC_LoadRate", m.KcLoadRate);
        p.Add("@bsus_KC_LoadPrem", m.KcLoadPremium);
        p.Add("@bsus_GrossPremium", m.GrossPremium);
        p.Add("@bsus_ServiceTax_rate", m.ServiceTaxRate);
        p.Add("@bsus_ServiceTax", m.ServiceTax);
        p.Add("@bsus_PayablePremium", m.PayablePremium);
        p.Add("@bsus_Short_Rate_Premium", m.ShortRatePremium);
        p.Add("@bsus_Short_Rate_GST_Premium", m.ShortGstPremium);
        p.Add("@bsus_sortPeriodPremium", m.ShortPremium);

        // Other
        p.Add("@bsus_Clauses", Nul(m.ClausesCsv));
        p.Add("@bsus_Status", true);
        p.Add("@bsus_LocationFile", Nul(m.LocationFileName));
        p.Add("@Renew_Status", false);
        p.Add("@Renew_Date", null, DbType.DateTime);
        p.Add("@FK_LocationID", IdN(loc));
        p.Add("@bsus_SumInsuredSlab", Nul(m.SumInsuredSlab));
        p.Add("@bsus_CoverageDetails", Nul(m.CoverageDetails));
        p.Add("@fk_FireProductId", Fk(m.FireProductId));   // FK: must be NULL, never 0
        p.Add("@fire_StorageType", Nul(m.StorageType));

        // Columns not sent before (keep only if the SP declares them)
        p.Add("@PropPol_InceptionDate", Dt(m.ProposalPolicyInceptionDate));
        p.Add("@PropPol_ExpiryDate", Dt(m.ProposalPolicyExpiryDate));
        p.Add("@Subject_Matter_Insured", Nul(m.SubjectMatterInsured));
        p.Add("@Coverage", Nul(m.Coverage));
        p.Add("@Notes", Nul(m.Notes));

        // No policy-type column in this table: uncomment only if the SP has @PolicyType
        // p.Add("@PolicyType",Policy(m.PolicyType));

        return p;
    }

    private static async Task<(DynamicParameters Fitted, Dictionary<string, object?> Dropped)> FitToProcAsync(
        SqlConnection db, IDbTransaction tx, string procedureName, DynamicParameters source)
    {
        var declared = (await db.QueryAsync<string>(
            "SELECT REPLACE(name, '@', '') FROM sys.parameters WHERE object_id = OBJECT_ID(@name) AND parameter_id > 0",
            new { name = $"[{S}].[{procedureName}]" }, tx))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (declared.Count == 0)
            throw new InvalidOperationException($"Could not read the parameter definition for [{S}].[{procedureName}].");

        var fitted = new DynamicParameters();
        var dropped = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in source.ParameterNames)
        {
            var value = source.Get<object?>(name);
            if (declared.Contains(name)) fitted.Add("@" + name, value);
            else dropped[name] = value;
        }
        return (fitted, dropped);
    }

    private static async Task WriteDroppedColumnsAsync(
        SqlConnection db, IDbTransaction tx, string table, string keyColumn, long key, Dictionary<string, object?> dropped)
    {
        if (dropped.Count == 0) return;

        var columns = (await db.QueryAsync<string>(
            "SELECT COLUMN_NAME FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = @schema AND TABLE_NAME = @table",
            new { schema = S, table }, tx))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var updates = new List<string>();
        var parameters = new DynamicParameters();
        foreach (var (name, value) in dropped)
        {
            var column = name.TrimStart('@');
            if (!columns.Contains(column) || column.Equals(keyColumn, StringComparison.OrdinalIgnoreCase) ||
                column.Equals("fk_bsus_QuoteId", StringComparison.OrdinalIgnoreCase) ||
                column.Equals("bsus_Cdate", StringComparison.OrdinalIgnoreCase))
                continue;

            var parameterName = "p" + updates.Count;
            updates.Add($"[{column}] = @{parameterName}");
            parameters.Add("@" + parameterName, value);
        }

        if (updates.Count == 0) return;
        parameters.Add("@key", key);
        await db.ExecuteAsync(
            $"UPDATE [{S}].[{table}] SET {string.Join(", ", updates)} WHERE [{keyColumn}] = @key",
            parameters, tx);
    }

    private static async Task SaveChildren(SqlConnection db,IDbTransaction tx,BsusBlusQuotationViewModel m,long id,int locationId,CancellationToken ct)
    {
        foreach(var x in m.ExtraDescriptions.Where(x=>x.Amount>0))
            await db.ExecuteAsync($"[{S}].[sp_insert_Fire_BSUS_Extra_Desc_Master]",new{QuotationId=id,Cdate=DateTime.Now,ExtraDesc=x.Description,ExtraAmount=x.Amount},tx,commandType:CommandType.StoredProcedure);
        foreach (var a in m.Addons)
        {
            var ap = new DynamicParameters();
            ap.Add("@bsus_Quotationid", id);
            ap.Add("@bsus_AddonId", a.AddonId);
            ap.Add("@bsus_Addon_type", a.AddonType);
            ap.Add("@bsus_Cdate", DateTime.Now);
            ap.Add("@bsus_Addon_Amount", 0m);
            ap.Add("@bsus_Addon_rate", 0m);
            ap.Add("@bsus_Addon_premium", 0m);
            ap.Add("@bsus_Addon_Value", Nul(a.Value));
            await db.ExecuteAsync($"[{S}].[sp_insert_Fire_BSUS_Quotation_Addon_master]", ap, tx, commandType: CommandType.StoredProcedure);
        }
        foreach (var location in m.Locations ?? [])
            await InsertLocationAsync(db,tx,m,location,id,locationId,ct);
        foreach(var claim in m.Claims ?? [])
            await InsertClaimAsync(db,tx,m,claim,id,ct);
    }

    public async Task DeleteChildrenAsync(long quoteId,long quotationId,CancellationToken ct)
    {
        await using var db=Conn();
        await db.OpenAsync(ct);
        await using var tx=await db.BeginTransactionAsync(ct);
        try
        {
            await DeleteChildrenAsync(db,tx,quoteId,quotationId,ct);
            await tx.CommitAsync(ct);
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    private static async Task DeleteChildrenAsync(SqlConnection db,IDbTransaction tx,long quoteId,long quotationId,CancellationToken ct)
    {
        const string deleteLocations="DELETE FROM [dbo].[Fire_BSUS_Quotation_Master_Location_Wise] WHERE bsus_QuoteId=@QuoteId AND bsus_QuotationId=@QuotationId;";
        const string deleteClaims="DELETE FROM [dbo].[Fire_BSUS_Claim_Exp] WHERE bsus_QuoteId=@QuoteId AND bsus_QuotationId=@QuotationId;";
        var args=new{QuoteId=quoteId,QuotationId=quotationId};
        await db.ExecuteAsync(new CommandDefinition(deleteLocations,args,tx,cancellationToken:ct));
        await db.ExecuteAsync(new CommandDefinition(deleteClaims,args,tx,cancellationToken:ct));
    }

    private static async Task InsertLocationAsync(SqlConnection db,IDbTransaction tx,BsusBlusQuotationViewModel parent,BsusBlusLocationViewModel x,long quotationId,int locationId,CancellationToken ct)
    {
        const string sql=@"
INSERT INTO [dbo].[Fire_BSUS_Quotation_Master_Location_Wise]
(
 bsus_QuotationId,bsus_QuoteId,bsus_Location,bsus_Listed_Entity,bsus_Co_Code,bsus_Insured_Name,bsus_InsuranceCompany,Address,bsus_Mobile,bsus_EmailID,
 bsus_Cdate,fire_StorageType,bsus_Occupancy,bsus_OccupancyId,bsus_previous_policy,bsus_previous_policy_Date,bsus_Hypotication,bsus_InceptionDate,bsus_ExpirtyDate,bsus_ShortPeriodInsurance,
 bsus_Country,bsus_State,bsus_City,bsus_Zone,FK_LocationID,
 bsus_Building_desc,bsus_Building_amount,bsus_PlantAndMachinery_desc,bsus_PlantAndMachinery_amount,bsus_StockAndPocess_desc,bsus_StockAndPocess_amount,bsus_Furniture_desc,bsus_Furniture_amount,bsus_OtherContents,bsus_OtherContents_amount,bsus_TotalSumInsured,
 bsus_Risk_rate,bsus_Risk_premium,bsus_Discount,bsus_Discount_premium,bsus_AfterDiscount_rate,bsus_AfterDiscount_premium,
 bsus_Earthquake_isDisc,bsus_Earthquake_amount,bsus_Earthquake_rate,bsus_Earthquake_Premium,bsus_Eq_Discount,
 bsus_Stfi_isDisc,bsus_Stfi_Amount,bsus_Stfi_rate,bsus_Stfi_premium,bsus_Stfi_Discount,
 bsus_flop_isDisc,bsus_flop_agp,bsus_flop_process,bsus_flop_period,bsus_flop_rate,bsus_flop_premium,bsus_flop_serviceTax,bsus_flop_GrossPremium,
 bsus_Sfsp_isDisc,bsus_Sfsp_Amount,bsus_Sfsp_rate,bsus_Sfsp_premium,bsus_NetPremium,bsus_Floter_rate,bsus_Floter_Premium,bsus_KC_LoadRate,bsus_KC_LoadPrem,bsus_GrossPremium,bsus_ServiceTax_rate,bsus_ServiceTax,bsus_PayablePremium,
 bsus_Clauses,bsus_Status,bsus_LocationFile,bsus_SumInsuredSlab,bsus_CoverageDetails,fk_FireProductId,PropPol_InceptionDate,PropPol_ExpiryDate,bsus_Financier_Details,bsus_Coverage,bsus_ExpiringInsurer_Details,Subject_Matter_Insured,Coverage,SpecialConditions,Notes
)
VALUES
(
 @QuotationId,@QuoteId,@Location,@ListedEntity,@CompanyCode,@InsuredName,@InsuranceCompany,@Address,@Mobile,@Email,
 @Cdate,@StorageType,@Occupancy,@OccupancyId,@PreviousPolicy,@PreviousPolicyDate,@Hypothecation,@InceptionDate,@ExpiryDate,@ShortPeriodInsurance,
 @Country,@State,@City,@Zone,@LocationId,
 @BuildingDescription,@BuildingAmount,@PlantDescription,@PlantAmount,@StockDescription,@StockAmount,@FurnitureDescription,@FurnitureAmount,@OtherDescription,@OtherAmount,@TotalSumInsured,
 @RiskRate,@RiskPremium,@Discount,@DiscountPremium,@AfterDiscountRate,@AfterDiscountPremium,
 @Earthquake,@EarthquakeAmount,@EarthquakeRate,@EarthquakePremium,@EarthquakeDiscount,
 @Stfi,@StfiAmount,@StfiRate,@StfiPremium,@StfiDiscount,
 @Flop,@Agp,@Process,@Period,@FlopRate,@FlopPremium,@FlopServiceTax,@FlopGrossPremium,
 @Sfsp,@SfspAmount,@SfspRate,@SfspPremium,@NetPremium,@FloterRate,@FloterPremium,@KcLoadRate,@KcLoadPremium,@GrossPremium,@ServiceTaxRate,@ServiceTax,@PayablePremium,
 @Clauses,@Status,@LocationFile,@SumInsuredSlab,@CoverageDetails,@FireProductId,@ProposalInceptionDate,@ProposalExpiryDate,@FinancierDetails,@Coverage,@ExpiringInsurerDetails,@SubjectMatterInsured,@Coverage,@SpecialConditions,@Notes
);
";
        var p=new DynamicParameters();
        p.Add("@QuotationId",quotationId);p.Add("@QuoteId",parent.QuoteId);p.Add("@Location",x.LocationNo.ToString());p.Add("@ListedEntity",x.ListedEntity);p.Add("@CompanyCode",x.CompanyCode);p.Add("@InsuredName",x.InsuredName);p.Add("@InsuranceCompany",x.InsuranceCompanyId);p.Add("@Address",x.Address);p.Add("@Mobile",x.Mobile);p.Add("@Email",x.Email);
        p.Add("@Cdate",DateTime.Now);p.Add("@StorageType",x.StorageType);p.Add("@Occupancy",x.Occupancy);p.Add("@OccupancyId",x.OccupancyId);p.Add("@PreviousPolicy",x.PreviousPolicyNumber);p.Add("@PreviousPolicyDate",Dt(x.PreviousPolicyDate));p.Add("@Hypothecation",x.Hypothecation);p.Add("@InceptionDate",Dt(x.InceptionDate));p.Add("@ExpiryDate",Dt(x.ExpiryDate));p.Add("@ShortPeriodInsurance",x.ShortPeriodInsurance);
         p.Add("@Country",x.CountryId);p.Add("@State",x.StateId);p.Add("@City",x.DistrictId);p.Add("@Zone",x.Zone);p.Add("@LocationId",locationId > 0 ? locationId : (int?)null);
        p.Add("@BuildingDescription",x.BuildingDescription);p.Add("@BuildingAmount",x.BuildingAmount);p.Add("@PlantDescription",x.PlantAndMachineryDescription);p.Add("@PlantAmount",x.PlantAndMachineryAmount);p.Add("@StockDescription",x.StockAndProcessDescription);p.Add("@StockAmount",x.StockAndProcessAmount);p.Add("@FurnitureDescription",x.FurnitureDescription);p.Add("@FurnitureAmount",x.FurnitureAmount);p.Add("@OtherDescription",x.OtherContentsDescription);p.Add("@OtherAmount",x.OtherContentsAmount);p.Add("@TotalSumInsured",x.TotalSumInsured);
        p.Add("@RiskRate",x.RiskRate);p.Add("@RiskPremium",x.RiskPremium);p.Add("@Discount",x.Discount);p.Add("@DiscountPremium",x.DiscountPremium);p.Add("@AfterDiscountRate",x.AfterDiscountRate);p.Add("@AfterDiscountPremium",x.AfterDiscountPremium);
        p.Add("@Earthquake",x.Earthquake);p.Add("@EarthquakeAmount",x.EarthquakeAmount);p.Add("@EarthquakeRate",x.EarthquakeRate);p.Add("@EarthquakePremium",x.EarthquakePremium);p.Add("@EarthquakeDiscount",x.EarthquakeDiscount);
        p.Add("@Stfi",x.Stfi);p.Add("@StfiAmount",x.StfiAmount);p.Add("@StfiRate",x.StfiRate);p.Add("@StfiPremium",x.StfiPremium);p.Add("@StfiDiscount",x.StfiDiscount);
        p.Add("@Flop",x.Flop);p.Add("@Agp",x.Agp);p.Add("@Process",x.Process);p.Add("@Period",x.Period);p.Add("@FlopRate",x.FlopRate);p.Add("@FlopPremium",x.FlopPremium);p.Add("@FlopServiceTax",x.FlopServiceTax);p.Add("@FlopGrossPremium",x.FlopGrossPremium);
        p.Add("@Sfsp",x.Sfsp);p.Add("@SfspAmount",x.SfspAmount);p.Add("@SfspRate",x.SfspRate);p.Add("@SfspPremium",x.SfspPremium);p.Add("@NetPremium",x.NetPremium);p.Add("@FloterRate",x.FloterRate);p.Add("@FloterPremium",x.FloterPremium);p.Add("@KcLoadRate",x.KcLoadRate);p.Add("@KcLoadPremium",x.KcLoadPremium);p.Add("@GrossPremium",x.GrossPremium);p.Add("@ServiceTaxRate",x.ServiceTaxRate);p.Add("@ServiceTax",x.ServiceTax);p.Add("@PayablePremium",x.PayablePremium);
        p.Add("@Clauses",x.ClausesCsv);p.Add("@Status",true);p.Add("@LocationFile",parent.LocationFileName);p.Add("@SumInsuredSlab",parent.SumInsuredSlab);p.Add("@CoverageDetails",parent.CoverageDetails);p.Add("@FireProductId",x.FireProductId);p.Add("@ProposalInceptionDate",Dt(parent.ProposalPolicyInceptionDate));p.Add("@ProposalExpiryDate",Dt(parent.ProposalPolicyExpiryDate));p.Add("@FinancierDetails",x.FinancierDetails);p.Add("@Coverage",parent.Coverage);p.Add("@ExpiringInsurerDetails",x.ExpiringInsurerDetails);p.Add("@SubjectMatterInsured",parent.SubjectMatterInsured);p.Add("@SpecialConditions",parent.SpecialConditions);p.Add("@Notes",parent.Notes);
        await db.ExecuteAsync(new CommandDefinition(sql,p,tx,cancellationToken:ct));
    }

    private static async Task InsertClaimAsync(SqlConnection db,IDbTransaction tx,BsusBlusQuotationViewModel parent,BsusBlusClaimViewModel x,long quotationId,CancellationToken ct)
    {
        const string sql="INSERT INTO [dbo].[Fire_BSUS_Claim_Exp] (bsus_QuotationId,bsus_QuoteId,bsus_Company_Name,bsus_Year,bsus_Line_of_Business,bsus_Premium_bef_GST,bsus_Claim_Paid,bsus_Claim_Outstanding,bsus_Incurred_Claims,bsus_Claims_Ratio,bsus_Remarks) VALUES (@QuotationId,@QuoteId,@CompanyName,@Year,@LineOfBusiness,@PremiumBeforeGst,@ClaimPaid,@ClaimOutstanding,@IncurredClaims,@ClaimsRatio,@Remarks);";
        await db.ExecuteAsync(new CommandDefinition(sql,new { QuotationId=quotationId, parent.QuoteId, CompanyName=x.CompanyName, x.Year, LineOfBusiness=x.LineOfBusiness, x.PremiumBeforeGst, x.ClaimPaid, x.ClaimOutstanding, x.IncurredClaims, x.ClaimsRatio, x.Remarks },tx,cancellationToken:ct));
    }

    public async Task<BsusBlusQuotationViewModel?> GetAsync(long q,long qn,string policyType,CancellationToken ct)
    {
        await using var db=Conn();
        await db.OpenAsync(ct);
        // The quotation-by-id procedure can omit saved records; the details procedure used by the list page
        // returns the complete header/detail row and is the authoritative source for editing.
        var row=(await DetailsAsync(db,null,q,true,policyType,ct))
            .FirstOrDefault(x=>Long(x,"bsus_QuotationId")==qn);
        if(row is null)
            row=await db.QueryFirstOrDefaultAsync(
                new CommandDefinition(
                    $"[{S}].[sp_get_Fire_BSUS_Quotation_byQuotationId]",
                    new { quoteId=q, quotationId=qn },
                    commandType:CommandType.StoredProcedure,
                    cancellationToken:ct));
        if(row is null)return null;
        var policy=Policy(policyType);

        // Location-wise rows and claim rows are loaded first: several page-level fields (Subject Matter, Notes, Special
        // Conditions, Coverage, Entity / Company codes, proposal dates) are only stored on the location rows.
        var locationRows=(await db.QueryAsync(new CommandDefinition("SELECT * FROM [dbo].[Fire_BSUS_Quotation_Master_Location_Wise] WHERE bsus_QuoteId=@QuoteId AND bsus_QuotationId=@QuotationId ORDER BY bsus_Location_Wise_ID",new{QuoteId=q,QuotationId=qn},cancellationToken:ct))).ToList();
        var first=locationRows.FirstOrDefault();
        string Pick(string name)=>First(Text(row,name),Text(first,name));

        var model=new BsusBlusQuotationViewModel
        {
            QuoteId=q,QuotationId=qn,PolicyType=policy,ProductId=policy=="BLUS"?64:65,UniqueNumber=First(Text(row,"UniqueNumber"),Text(row,"bsus_UniqueNumber")),
            ClientType=Text(row,"bsus_clientType"),InsuredName=Text(row,"bsus_InsuredName"),InsuredAddress=Text(row,"bsus_Address"),
            Mobile=Text(row,"bsus_Mobile"),Email=Text(row,"bsus_EmailID"),ClientDob=DateText(row,"bsus_Dob"),
            ClientId=Long(row,"FK_ClientID"),GroupId=Long(row,"FK_GroupID"),PlantId=Long(row,"FK_PlantID"),
            Intermediary=Text(row,"bsus_IntermediatryName"),OtherDetail=Text(row,"OtherDetail"),
            Occupancy=Text(row,"bsus_Occupancy"),OccupancyId=Long(row,"bsus_OccupancyId"),
            ExpiringInsurerDetails=Pick("bsus_ExpiringInsurer_Details"),FinancierDetails=Pick("bsus_Financier_Details"),Hypothecation=Text(row,"bsus_Hypotication"),
            PreviousPolicyNumber=Text(row,"bsus_previous_policy"),PreviousPolicyDate=DateText(row,"bsus_previous_policy_Date"),
            InceptionDate=DateText(row,"bsus_InceptionDate"),ExpiryDate=DateText(row,"bsus_ExpirtyDate"),
            ShortPeriodInsurance=Int(row,"bsus_ShortPeriodInsurance"),CountryId=Int(row,"bsus_Country"),StateId=Int(row,"bsus_State"),DistrictId=Int(row,"bsus_City"),
            Zone=Text(row,"bsus_Zone"),InsuranceCompanyId=Long(row,"bsus_InsuranceCompany"),
            FireProductId=NullableLong(row,"fk_FireProductId")??NullableLong(first,"fk_FireProductId"),StorageType=First(Text(row,"fire_StorageType"),Text(first,"fire_StorageType")),
            BuildingDescription=Text(row,"bsus_Building_desc"),BuildingAmount=Money(row,"bsus_Building_amount"),
            PlantAndMachineryDescription=Text(row,"bsus_PlantAndMachinery_desc"),PlantAndMachineryAmount=Money(row,"bsus_PlantAndMachinery_amount"),
            StockAndProcessDescription=Text(row,"bsus_StockAndPocess_desc"),StockAndProcessAmount=Money(row,"bsus_StockAndPocess_amount"),
            FurnitureDescription=Text(row,"bsus_Furniture_desc"),FurnitureAmount=Money(row,"bsus_Furniture_amount"),
            OtherContentsDescription=Text(row,"bsus_OtherContents"),OtherContentsAmount=Money(row,"bsus_OtherContents_amount"),
            TotalSumInsured=Money(row,"bsus_TotalSumInsured"),RiskRate=Money(row,"bsus_Risk_rate"),RiskPremium=Money(row,"bsus_Risk_premium"),
            Discount=Money(row,"bsus_Discount"),DiscountPremium=Money(row,"bsus_Discount_premium"),AfterDiscountRate=Money(row,"bsus_AfterDiscount_rate"),AfterDiscountPremium=Money(row,"bsus_AfterDiscount_premium"),
            Earthquake=Flag(row,"bsus_Earthquake_isDisc"),EarthquakeAmount=Money(row,"bsus_Earthquake_amount"),EarthquakeRate=Money(row,"bsus_Earthquake_rate"),EarthquakePremium=Money(row,"bsus_Earthquake_Premium"),EarthquakeDiscount=Money(row,"bsus_Eq_Discount"),
            Stfi=Flag(row,"bsus_Stfi_isDisc"),StfiAmount=Money(row,"bsus_Stfi_Amount"),StfiRate=Money(row,"bsus_Stfi_rate"),StfiPremium=Money(row,"bsus_Stfi_premium"),StfiDiscount=Money(row,"bsus_Stfi_Discount"),
            Flop=Flag(row,"bsus_flop_isDisc"),Agp=Money(row,"bsus_flop_agp"),Process=First(Text(row,"bsus_flop_process"),"0"),Period=Int(row,"bsus_flop_period"),
            FlopRate=Money(row,"bsus_flop_rate"),FlopPremium=Money(row,"bsus_flop_premium"),FlopServiceTax=Money(row,"bsus_flop_serviceTax"),FlopGrossPremium=Money(row,"bsus_flop_GrossPremium"),
            NetPremium=Money(row,"bsus_NetPremium"),FloterRate=Money(row,"bsus_Floter_rate"),FloterPremium=Money(row,"bsus_Floter_Premium"),KcLoadRate=Money(row,"bsus_KC_LoadRate"),KcLoadPremium=Money(row,"bsus_KC_LoadPrem"),
            GrossPremium=Money(row,"bsus_GrossPremium"),ServiceTaxRate=Money(row,"bsus_ServiceTax_rate"),ServiceTax=Money(row,"bsus_ServiceTax"),PayablePremium=Money(row,"bsus_PayablePremium"),
            ShortRatePremium=Money(row,"bsus_Short_Rate_Premium"),ShortGstPremium=Money(row,"bsus_Short_Rate_GST_Premium"),ShortPremium=Money(row,"bsus_sortPeriodPremium"),
            ClausesCsv=Pick("bsus_Clauses"),LocationFileName=Pick("bsus_LocationFile"),SumInsuredSlab=Pick("bsus_SumInsuredSlab"),CoverageDetails=Pick("bsus_CoverageDetails"),
            SubjectMatterInsured=First(Text(row,"Subject_Matter_Insured"),Text(first,"Subject_Matter_Insured")),
            Coverage=First(Text(row,"Coverage"),Text(first,"Coverage")),SpecialConditions=First(Text(row,"SpecialConditions"),Text(first,"SpecialConditions")),Notes=First(Text(row,"Notes"),Text(first,"Notes")),
            ProposalPolicyInceptionDate=DateText(first,"PropPol_InceptionDate"),ProposalPolicyExpiryDate=DateText(first,"PropPol_ExpiryDate"),
            // Entity / company codes are only persisted on the location rows (bsus_Listed_Entity / bsus_Co_Code)
            EntityName=Text(first,"bsus_Listed_Entity"),SelectedCompanyCodes=Text(first,"bsus_Co_Code")
        };
        if(string.IsNullOrWhiteSpace(model.InceptionDate))model.InceptionDate=First(model.ProposalPolicyInceptionDate,DateText(first,"bsus_InceptionDate"));
        if(string.IsNullOrWhiteSpace(model.ExpiryDate))model.ExpiryDate=First(model.ProposalPolicyExpiryDate,DateText(first,"bsus_ExpirtyDate"));
        if(string.IsNullOrWhiteSpace(model.InsuredName))model.InsuredName=Text(first,"bsus_Insured_Name");

        model.Locations=locationRows.Select(x=>new BsusBlusLocationViewModel
        {
            LocationWiseId=Long(x,"bsus_Location_Wise_ID"),LocationNo=Int(x,"bsus_Location"),ListedEntity=Text(x,"bsus_Listed_Entity"),CompanyCode=Text(x,"bsus_Co_Code"),InsuredName=Text(x,"bsus_Insured_Name"),InsuranceCompanyId=Long(x,"bsus_InsuranceCompany"),Address=Text(x,"Address"),Mobile=Text(x,"bsus_Mobile"),Email=Text(x,"bsus_EmailID"),
            StorageType=Text(x,"fire_StorageType"),Occupancy=Text(x,"bsus_Occupancy"),OccupancyId=Long(x,"bsus_OccupancyId"),PreviousPolicyNumber=Text(x,"bsus_previous_policy"),PreviousPolicyDate=DateText(x,"bsus_previous_policy_Date"),Hypothecation=Text(x,"bsus_Hypotication"),InceptionDate=DateText(x,"bsus_InceptionDate"),ExpiryDate=DateText(x,"bsus_ExpirtyDate"),ShortPeriodInsurance=Int(x,"bsus_ShortPeriodInsurance"),CountryId=Int(x,"bsus_Country"),StateId=Int(x,"bsus_State"),DistrictId=Int(x,"bsus_City"),Zone=Text(x,"bsus_Zone"),
            BuildingDescription=Text(x,"bsus_Building_desc"),BuildingAmount=Money(x,"bsus_Building_amount"),PlantAndMachineryDescription=Text(x,"bsus_PlantAndMachinery_desc"),PlantAndMachineryAmount=Money(x,"bsus_PlantAndMachinery_amount"),StockAndProcessDescription=Text(x,"bsus_StockAndPocess_desc"),StockAndProcessAmount=Money(x,"bsus_StockAndPocess_amount"),FurnitureDescription=Text(x,"bsus_Furniture_desc"),FurnitureAmount=Money(x,"bsus_Furniture_amount"),OtherContentsDescription=Text(x,"bsus_OtherContents"),OtherContentsAmount=Money(x,"bsus_OtherContents_amount"),TotalSumInsured=Money(x,"bsus_TotalSumInsured"),
            RiskRate=Money(x,"bsus_Risk_rate"),RiskPremium=Money(x,"bsus_Risk_premium"),Discount=Money(x,"bsus_Discount"),DiscountPremium=Money(x,"bsus_Discount_premium"),AfterDiscountRate=Money(x,"bsus_AfterDiscount_rate"),AfterDiscountPremium=Money(x,"bsus_AfterDiscount_premium"),Earthquake=Flag(x,"bsus_Earthquake_isDisc"),EarthquakeAmount=Money(x,"bsus_Earthquake_amount"),EarthquakeRate=Money(x,"bsus_Earthquake_rate"),EarthquakePremium=Money(x,"bsus_Earthquake_Premium"),EarthquakeDiscount=Money(x,"bsus_Eq_Discount"),Stfi=Flag(x,"bsus_Stfi_isDisc"),StfiAmount=Money(x,"bsus_Stfi_Amount"),StfiRate=Money(x,"bsus_Stfi_rate"),StfiPremium=Money(x,"bsus_Stfi_premium"),StfiDiscount=Money(x,"bsus_Stfi_Discount"),Flop=Flag(x,"bsus_flop_isDisc"),Agp=Money(x,"bsus_flop_agp"),Process=First(Text(x,"bsus_flop_process"),"0"),Period=Int(x,"bsus_flop_period"),FlopRate=Money(x,"bsus_flop_rate"),FlopPremium=Money(x,"bsus_flop_premium"),FlopServiceTax=Money(x,"bsus_flop_serviceTax"),FlopGrossPremium=Money(x,"bsus_flop_GrossPremium"),Sfsp=Flag(x,"bsus_Sfsp_isDisc"),SfspAmount=Money(x,"bsus_Sfsp_Amount"),SfspRate=Money(x,"bsus_Sfsp_rate"),SfspPremium=Money(x,"bsus_Sfsp_premium"),NetPremium=Money(x,"bsus_NetPremium"),FloterRate=Money(x,"bsus_Floter_rate"),FloterPremium=Money(x,"bsus_Floter_Premium"),KcLoadRate=Money(x,"bsus_KC_LoadRate"),KcLoadPremium=Money(x,"bsus_KC_LoadPrem"),GrossPremium=Money(x,"bsus_GrossPremium"),ServiceTaxRate=Money(x,"bsus_ServiceTax_rate"),ServiceTax=Money(x,"bsus_ServiceTax"),PayablePremium=Money(x,"bsus_PayablePremium"),ClausesCsv=Text(x,"bsus_Clauses"),FireProductId=NullableLong(x,"fk_FireProductId")
        }).ToList();

        // Old saves inserted the same location rows again on every update: show each identical row only once
        model.Locations=model.Locations
            .GroupBy(l=>(l.ListedEntity,l.CompanyCode,l.InsuredName,l.Address,l.BuildingAmount,l.PlantAndMachineryAmount,l.StockAndProcessAmount,l.FurnitureAmount,l.OtherContentsAmount,l.TotalSumInsured,l.PayablePremium))
            .Select(g=>g.First()).ToList();
        for(var i=0;i<model.Locations.Count;i++)model.Locations[i].LocationNo=i+1;

        var claims=await db.QueryAsync(new CommandDefinition("SELECT * FROM [dbo].[Fire_BSUS_Claim_Exp] WHERE bsus_QuoteId=@QuoteId AND bsus_QuotationId=@QuotationId ORDER BY bsus_Claim_Exp_Id",new{QuoteId=q,QuotationId=qn},cancellationToken:ct));
        model.Claims=claims.Select(x=>new BsusBlusClaimViewModel{ClaimId=Long(x,"bsus_Claim_Exp_Id"),CompanyName=Text(x,"bsus_Company_Name"),Year=Text(x,"bsus_Year"),LineOfBusiness=Text(x,"bsus_Line_of_Business"),PremiumBeforeGst=Money(x,"bsus_Premium_bef_GST"),ClaimPaid=Money(x,"bsus_Claim_Paid"),ClaimOutstanding=Money(x,"bsus_Claim_Outstanding"),IncurredClaims=Money(x,"bsus_Incurred_Claims"),ClaimsRatio=Money(x,"bsus_Claims_Ratio"),Remarks=Text(x,"bsus_Remarks")}).ToList();
        // Same clean-up for claim rows duplicated by old updates
        model.Claims=model.Claims
            .GroupBy(c=>(c.CompanyName,c.Year,c.LineOfBusiness,c.PremiumBeforeGst,c.ClaimPaid,c.ClaimOutstanding,c.IncurredClaims,c.Remarks))
            .Select(g=>g.First()).ToList();

        // Selected Standard / Additional coverages (legacy: sp_get_Fire_BSUS_Quotation_Addons_byQuotationId -> bsus_AddonId, bsus_Addon_Value)
        try
        {
            var addonRows=await db.QueryAsync(new CommandDefinition($"EXEC [C358413_imguru].[sp_get_Fire_BSUS_Quotation_Addons_byQuotationId] @p0",new{p0=qn},cancellationToken:ct));
            model.Addons=addonRows.Select(x=>new BsusBlusAddonViewModel{AddonId=Long(x,"bsus_AddonId"),AddonType=Long(x,"bsus_Addon_Type"),Value=Text(x,"bsus_Addon_Value"),Selected=true}).Where(x=>x.AddonId>0).ToList();
        }
        catch(SqlException){model.Addons=[];}
        return model;
    }

    // ------------------------------------------------------------------ Generate Slip
    // Same procedures and rules as Fire_SME_print_policy.aspx.cs (fillQuatationForm)
    public async Task LoadSlipDetailsAsync(BsusBlusQuotationViewModel m,CancellationToken ct)
    {
        await using var db=Conn();

        // bsus_Addon_Type 1 = Standard Coverages, 2 = Additional Coverages (with value)
        var addons=(await db.QueryAsync(new CommandDefinition($"EXEC [dbo].[sp_get_Fire_BSUS_Quotation_Addons_forPrint] @p0",new{p0=m.QuotationId},commandTimeout:60,cancellationToken:ct))).Cast<object>().ToList();
        List<BsusBlusSlipCoverage> OfType(long type)=>addons.Where(x=>Long(x,"bsus_Addon_Type")==type)
            .Select(x=>new BsusBlusSlipCoverage(Text(x,"bsus_AddonName").Trim(),Text(x,"bsus_Addon_Value").Trim()))
            .Where(x=>x.Name!="").ToList();
        m.SlipStandardCoverages=OfType(1);
        m.SlipAdditionalCoverages=OfType(2);

        // bsus_Clauses is "12,15,31,"; fall back to the location rows when the quotation row is empty
        var csv=string.IsNullOrWhiteSpace(m.ClausesCsv)?string.Join(",",m.Locations.Select(x=>x.ClausesCsv)):m.ClausesCsv;
        var ids=csv.Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)
            .Select(x=>long.TryParse(x,out var id)?id:0).Where(x=>x>0).Distinct().ToList();
        if(ids.Count==0)return;
        var all=(await db.QueryAsync(new CommandDefinition($"EXEC [C358413_imguru].[sp_getAll_fire_Clauses_master]",commandTimeout:60,cancellationToken:ct)))
            .Cast<object>().GroupBy(x=>Long(x,"fire_ClauseId")).ToDictionary(g=>g.Key,g=>Text(g.First(),"fire_ClauseName").Trim());
        m.Clauses=ids.Where(all.ContainsKey).Select(id=>all[id]).Where(x=>x!="").ToList();
    }

    // ------------------------------------------------------------------ SME lookups
    // Mirrors Fire_SME_PremiumCalc.aspx.cs: BindFireProductDropdown, fillAddons, GetStandard, FillOccupancy, getBasicRate.
    private const string StorageCategory="Storage Risks Outside the Compound of Industrial / Manufacturing Risks";

    public async Task<BsusBlusSmeLookups> GetSmeLookupsAsync(CancellationToken ct)
    {
        await using var db=Conn();
        var result=new BsusBlusSmeLookups();
        var products=await db.QueryAsync(new CommandDefinition($"EXEC [C358413_imguru].[sp_get_Fire_Department_Product_List]",commandTimeout:60,cancellationToken:ct));
        result.Categories=products.Select(x=>new BsusBlusLookupItem(Text(x,"img_ProductID"),Text(x,"img_ProductName"))).Where(x=>x.Value!=""&&x.Text!="").ToList();

        // fillAddons(): isOptional=false -> Standard Coverages (always ticked), isOptional=true -> Additional Coverages
        var addons=await db.QueryAsync(new CommandDefinition($"EXEC [dbo].[sp_getAll_BSUS_Addon_Master]", commandTimeout:60,cancellationToken:ct));
        var items=addons.Select(x=>new BsusBlusCoverageItem(Text(x,"bsus_AddonId"),Text(x,"bsus_AddonName"),Long(x,"bsus_Addon_Type"),Flag(x,"bsus_IsOptional"))).Where(x=>x.Value!=""&&x.Text!="").ToList();
        result.StandardCoverages=items.Where(x=>!x.IsOptional).ToList();
        result.AdditionalCoverages=items.Where(x=>x.IsOptional).ToList();

        // GetStandard(): clauses with fire_AddonId = 0 are the standard clauses; the others hang off an add-on
        var clauses=await db.QueryAsync(new CommandDefinition($"EXEC [C358413_imguru].[sp_getAll_fire_Clauses_master]",commandTimeout:60,cancellationToken:ct));
        var clauseItems=clauses.Select(x=>new BsusBlusClauseItem(Text(x,"fire_ClauseId"),Text(x,"fire_ClauseName"),Long(x,"fire_AddonId"))).Where(x=>x.Value!=""&&x.Text!="").ToList();
        result.StandardClauses=clauseItems.Where(x=>x.AddonId==0).ToList();
        result.AddonClauses=clauseItems.Where(x=>x.AddonId!=0).ToList();
        return result;
    }

    private async Task<string> CategoryNameAsync(SqlConnection db,long categoryId,CancellationToken ct)
    {
        if(categoryId<=0)return "";
        var products=await db.QueryAsync(new CommandDefinition($"EXEC [{S}].[sp_get_Fire_Department_Product_List]",commandTimeout:60,cancellationToken:ct));
        var match=products.FirstOrDefault(x=>Long(x,"img_ProductID")==categoryId);
        return match is null?"":Text(match,"img_ProductName").Trim();
    }

    public async Task<IReadOnlyList<BsusBlusLookupItem>> GetOccupanciesAsync(long categoryId,CancellationToken ct)
    {
        await using var db=Conn();
        var name=await CategoryNameAsync(db,categoryId,ct);
        (string Sp,string Id,string Text) map=name switch
        {
            "Non- Industrial"=>("sp_get_all_fireNi_RiskDescription","fire_descriptionId","fire_description"),
            "Utilities Located Outside the Compounds of Industrial / Manufacturing Risks"=>("sp_get_All_Utilities_Industrial_RiskDiscription_Autocomplete","util_descriptionId","util_description"),
            StorageCategory=>("sp_get_All_Storage_RiskDiscription_Autocomplete","st_descriptionId","st_description"),
            "Tankfarm / Gas Holders Outside the Compounds of Indusrial / Manufacturing Risks"=>("sp_get_All_Tanks_Industrial_RiskDiscription_Autocomplete","tanks_descriptionId","tanks_description"),
            // Industrial / Manufacturing, Industrial / Mega All Risk and BSUS share this one occupancy list
            _=>("sp_get_All_IAR_RiskDiscription_Master","fire_descriptionId","fire_description")
        };
        var rows=await db.QueryAsync(new CommandDefinition($"EXEC [{S}].[{map.Sp}]",commandTimeout:60,cancellationToken:ct));
        return rows.Select(x=>new BsusBlusLookupItem(Text(x,map.Id),Text(x,map.Text))).Where(x=>x.Value!=""&&x.Text!="").OrderBy(x=>x.Text,StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task<BsusBlusRateResult> GetRateAsync(long categoryId,long occupancyId,string? storageType,CancellationToken ct)
    {
        await using var db=Conn();
        var name=await CategoryNameAsync(db,categoryId,ct);
        var result=new BsusBlusRateResult();
        async Task<object?> One(string sp,object id){var found=await db.QueryAsync(new CommandDefinition($"EXEC [{S}].[{sp}] @p0",new{p0=id},cancellationToken:ct));return found.FirstOrDefault();}

        switch(name)
        {
            case "Non- Industrial":
            {
                var r=await One("sp_get_fireNi_RiskDescription_byDescription",occupancyId.ToString(CultureInfo.InvariantCulture));
                if(r is null)break;
                result.Found=true;result.Rate=Money(r,"fire_BuildingRate");result.StfiRate=Money(r,"fire_StfiRate");result.RiskCode=Text(r,"fire_riskCode");result.RateCode=Text(r,"fire_rateCode");
                break;
            }
            case "Utilities Located Outside the Compounds of Industrial / Manufacturing Risks":
            {
                var r=await One("sp_get_Utilities_Industrial_Risk_ById",occupancyId);
                if(r is null)break;
                // STFI for Utilities is date based (cs.GetSTFIRate) - left null so the page keeps the date-based IAR STFI rate
                result.Found=true;result.Rate=Money(r,"util_BuildingRate");result.RiskCode=Text(r,"util_riskCode");result.RateCode=Text(r,"util_rateCode");
                break;
            }
            case StorageCategory:
            {
                if(string.IsNullOrWhiteSpace(storageType))throw new ArgumentException("Please select Materials Stored In (Storage Type).");
                var r=await One("sp_get_Storage_Industrial_RiskDiscription_byId",occupancyId);
                if(r is null)break;
                if(string.Equals(storageType,"Godowns",StringComparison.OrdinalIgnoreCase)){result.Found=true;result.Rate=Money(r,"st_GsBuildingRate");result.RiskCode=Text(r,"st_GsriskCode");result.RateCode=Text(r,"st_GsRateCode");}
                else if(string.Equals(storageType,"Open",StringComparison.OrdinalIgnoreCase)){result.Found=true;result.Rate=Money(r,"st_OpenBuildingRate");result.RiskCode=Text(r,"st_OpenRiskCode");result.RateCode=Text(r,"st_OpenRateCode");}
                break;
            }
            case "Tankfarm / Gas Holders Outside the Compounds of Indusrial / Manufacturing Risks":
            {
                var r=await One("sp_get_Tanks_Industrial_Risk_ById",occupancyId);
                if(r is null)break;
                result.Found=true;result.Rate=Money(r,"tanks_BuildingRate");result.RiskCode=Text(r,"tanks_riskCode");result.RateCode=Text(r,"tanks_rateCode");
                break;
            }
            default:
            {
                var r=await One("sp_get_Fire_Industrial_RiskDiscription_byId",occupancyId);
                if(r is null)break;
                result.Found=true;result.Rate=Money(r,"fire_BuildingRate");result.StfiRate=Money(r,"fire_StfiRate");result.RiskCode=Text(r,"fire_riskCode");result.RateCode=Text(r,"fire_rateCode");
                break;
            }
        }
        return result;
    }
    // ------------------------------------------------------------------ View_SME_Details.aspx.cs
    // Status: false for marketing users (loginType 6), true for everyone else (same as Page_Load)
    private static bool ViewStatus(int loginType)=>loginType!=6;

    // GetAllDetail(): sp_getAll_Fire_BSUS_QuotationHeader(loginId, LoginType, Status, start, end, LocationID, PolicyType)
    public async Task<IReadOnlyList<dynamic>> ListAsync(string policyType,long loginId,int loginType,int locationId,CancellationToken ct)
    {
        await using var db=Conn();
        var rows=(await db.QueryAsync(new CommandDefinition(
            $"EXEC [C358413_imguru].[sp_getAll_Fire_BSUS_QuotationHeader] @p0,@p1,@p2,@p3,@p4,@p5,@p6",
            new{p0=loginId,p1=loginType,p2=ViewStatus(loginType),p3=1,p4=100000,p5=locationId,p6=Policy(policyType)},
            commandTimeout:60,cancellationToken:ct))).ToList();
        await AddStatusesAsync(db,rows,policyType,ct);
        return rows;
    }

    // GetFilteredData(): sp_get_Filtered_Fire_BSUS(flag, month, year, name, from, to, loginId, LoginType, Status, start, end, LocationID, PolicyType)
    public async Task<IReadOnlyList<dynamic>> SearchAsync(int flag,int month,int year,string name,DateTime fromDate,DateTime toDate,string policyType,long loginId,int loginType,int locationId,CancellationToken ct)
    {
        await using var db=Conn();
        var rows=(await db.QueryAsync(new CommandDefinition(
            $"EXEC [C358413_imguru].[sp_get_Filtered_Fire_BSUS] @p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9,@p10,@p11,@p12",
            new{p0=flag,p1=month,p2=year,p3=name,p4=fromDate,p5=toDate,p6=loginId,p7=loginType,p8=ViewStatus(loginType),p9=1,p10=100000,p11=locationId,p12=Policy(policyType)},
            commandTimeout:60,cancellationToken:ct))).ToList();
        await AddStatusesAsync(db,rows,policyType,ct);
        return rows;
    }

    // btnEdit_Click(): sp_get_Fire_BSUS_Quotation_master_byQuoteId(quoteId, Status, PolicyType)
    public async Task<IReadOnlyList<dynamic>> DetailsAsync(long quoteId,string policyType,int loginType,CancellationToken ct)
    {
        await using var db=Conn();
        return await DetailsAsync(db,null,quoteId,ViewStatus(loginType),policyType,ct);
    }
    private static async Task<List<dynamic>> DetailsAsync(SqlConnection db,IDbTransaction? tx,long quoteId,bool status,string policyType,CancellationToken ct)
        =>(await db.QueryAsync(new CommandDefinition(
            $"EXEC [C358413_imguru].[sp_get_Fire_BSUS_Quotation_master_byQuoteId] @p0,@p1,@p2",
            new{p0=quoteId,p1=status,p2=Policy(policyType)},tx,commandTimeout:60,cancellationToken:ct))).ToList();

    // btnDelete_Click(): soft delete every quotation of the quote, then the header
    public async Task DeleteQuoteAsync(long quoteId,string policyType,CancellationToken ct)
    {
        await using var db=Conn();await db.OpenAsync(ct);await using var tx=await db.BeginTransactionAsync(ct);
        try
        {
            foreach(var row in await DetailsAsync(db,tx,quoteId,true,policyType,ct))
                await DeleteQuotationAsync(db,tx,Long(row,"bsus_QuotationId"),ct);
            await DeleteHeaderAsync(db,tx,quoteId,ct);
            await tx.CommitAsync(ct);
        }
        catch{await tx.RollbackAsync(ct);throw;}
    }

    // btnDeleteDetail_Click(): soft delete one quotation; when none are left the header is deleted too. Returns true if the header was deleted.
    public async Task<bool> DeleteDetailAsync(long quotationId,long quoteId,string policyType,int loginType,CancellationToken ct)
    {
        await using var db=Conn();await db.OpenAsync(ct);await using var tx=await db.BeginTransactionAsync(ct);
        try
        {
            await DeleteQuotationAsync(db,tx,quotationId,ct);
            var headerDeleted=false;
            if(quoteId>0&&(await DetailsAsync(db,tx,quoteId,ViewStatus(loginType),policyType,ct)).Count==0)
            {
                await DeleteHeaderAsync(db,tx,quoteId,ct);headerDeleted=true;
            }
            await tx.CommitAsync(ct);
            return headerDeleted;
        }
        catch{await tx.RollbackAsync(ct);throw;}
    }
    private static Task DeleteQuotationAsync(SqlConnection db,IDbTransaction tx,long quotationId,CancellationToken ct)
        =>db.ExecuteAsync(new CommandDefinition($"EXEC [C358413_imguru].[sp_delete_Fire_BSUS_Quotation_master] @p0,@p1",new{p0=quotationId,p1=false},tx,cancellationToken:ct));
    private static Task DeleteHeaderAsync(SqlConnection db,IDbTransaction tx,long quoteId,CancellationToken ct)
        =>db.ExecuteAsync(new CommandDefinition($"EXEC [C358413_imguru].[sp_delete_Fire_BSUS_QuotationHeader_Master] @p0,@p1",new{p0=quoteId,p1=false},tx,cancellationToken:ct));

    // GetLocationData(): SP_Get_Location_Master -> PK_LocatioID, Location_Name
    public async Task<IReadOnlyList<dynamic>> LocationsAsync(CancellationToken ct)
    {
        await using var db=Conn();
        return (await db.QueryAsync(new CommandDefinition("EXEC [C358413_imguru].[SP_Get_Location_Master]", commandTimeout:60,cancellationToken:ct))).ToList();
    }

    // LoadStatuses(): Generate_Slip_Status + PlacementSlip_master, plus the header's UniqueNumber
    private static async Task AddStatusesAsync(SqlConnection db,List<dynamic> rows,string policyType,CancellationToken ct)
    {
        var ids=rows.Select(r=>Long(r,"fire_QuoteId")).Where(x=>x>0).Distinct().ToArray();
        if(ids.Length==0)return;
        var unique=(await db.QueryAsync(new CommandDefinition(
            "SELECT bsus_QuoteId,UniqueNumber FROM [dbo].[Fire_BSUS_QuotationHeader_Master] WHERE bsus_QuoteId IN @Ids",
            new{Ids=ids},cancellationToken:ct))).ToDictionary(x=>Long(x,"bsus_QuoteId"),x=>Text(x,"UniqueNumber"));
        var generated=(await db.QueryAsync<long>(new CommandDefinition(
            "SELECT DISTINCT fk_bsus_QuoteId FROM [C358413_imguru].[Fire_BSUS_Quotation_Master] WHERE Generate_Slip_Status=1 AND fk_bsus_QuoteId IN @Ids",
            new{Ids=ids},cancellationToken:ct))).ToHashSet();
        var productId=Policy(policyType)=="BLUS"?64:65;
        var placement=(await db.QueryAsync(new CommandDefinition(
            "SELECT fk_quotationId,ps_isTransfer,ps_status,ps_Cdate FROM [C358413_imguru].[PlacementSlip_master]  WHERE fk_ProductID=@ProductId AND fk_quotationId IN @Ids",
            new{ProductId=productId,Ids=ids},cancellationToken:ct)))
            .GroupBy(x=>Long(x,"fk_quotationId"))
            .ToDictionary(g=>g.Key,g=>g.OrderByDescending(x=>DateText(x,"ps_Cdate")).First());
        foreach(IDictionary<string,object> r in rows)
        {
            var id=Long(r,"fire_QuoteId");
            placement.TryGetValue(id,out var ps);
            r["UniqueNumber"]=unique.TryGetValue(id,out var u)?u:"";
            r["GenerateStatus"]=generated.Contains(id)?"Generated":"Pending";
            r["PlacementStatus"]=ps is null?"Pending":Flag(ps,"ps_isTransfer")?"Transferred":Flag(ps,"ps_status")?"Generated":"Pending";
        }
    }

    private static object? Read(object? row,string name)
    {
        if(row is IDictionary<string,object> dictionary)
        {
            var key=dictionary.Keys.FirstOrDefault(x=>string.Equals(x,name,StringComparison.OrdinalIgnoreCase));
            return key==null?null:dictionary[key];
        }
        return row?.GetType().GetProperties().FirstOrDefault(x=>string.Equals(x.Name,name,StringComparison.OrdinalIgnoreCase))?.GetValue(row);
    }
    private static string Text(object? row,string name)
    {
        var v=Read(row,name);
        return v is null||v==DBNull.Value?"":Convert.ToString(v,CultureInfo.InvariantCulture)??"";
    }
    private static string First(params string?[] values)=>values.FirstOrDefault(x=>!string.IsNullOrWhiteSpace(x))??"";
    private static int Int(object? row,string name)=>int.TryParse(Text(row,name),NumberStyles.Any,CultureInfo.InvariantCulture,out var value)?value:0;
    private static long Long(object? row,string name)=>long.TryParse(Text(row,name),NumberStyles.Any,CultureInfo.InvariantCulture,out var value)?value:0;
    private static long? NullableLong(object? row,string name)=>long.TryParse(Text(row,name),NumberStyles.Any,CultureInfo.InvariantCulture,out var value)?value:null;
    private static decimal Money(object? row,string name)=>decimal.TryParse(Text(row,name),NumberStyles.Any,CultureInfo.InvariantCulture,out var value)?value:0m;
    private static bool Flag(object? row,string name)
    {
        var t=Text(row,name).Trim();
        return t=="1"||t.Equals("true",StringComparison.OrdinalIgnoreCase);
    }
    // yyyy-MM-dd for <input type="date">; legacy "blank" dates (before 1900) become an empty string
    private static string DateText(object? row,string name)
    {
        var v=Read(row,name);
        if(v is null||v==DBNull.Value)return "";
        DateTime d;
        if(v is DateTime direct)d=direct;
        else if(!DateTime.TryParse(Convert.ToString(v,CultureInfo.InvariantCulture),CultureInfo.InvariantCulture,DateTimeStyles.None,out d))d=DateTime.MinValue;
        return d.Year<1900?"":d.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
    }
}
