using System.Data;
using System.Globalization;
using Dapper;
using Microsoft.Data.SqlClient;
using IAR.MVC10.Models.FireNonIndustrial;

namespace IAR.MVC10.Repositories.FireNonIndustrial;

public interface IFireNonIndustrialRepository
{
    Task<long> SaveAsync(FireNonIndustrialQuotationViewModel m, int loginId, int locationId, CancellationToken ct);
    Task UpdateAsync(FireNonIndustrialQuotationViewModel m, int loginId, int locationId, CancellationToken ct);
    Task<FireNonIndustrialQuotationViewModel?> GetAsync(long quoteId, long quotationId, CancellationToken ct);
    Task<FireNonIndustrialQuotationViewModel> GetNewAsync(CancellationToken ct);
    Task<IReadOnlyList<dynamic>> ListAsync(CancellationToken ct);
    Task<FireNonIndustrialSlipLookups> GetSlipLookupsAsync(CancellationToken ct);
}

public sealed class FireNonIndustrialRepository : IFireNonIndustrialRepository
{
    private const string S = "C358413_imguru";
    private const string HeaderTable = "Fire_NonIndustrial_PremiumCalc_Master";
    private const string MasterTable = "Fire_NonIndustrial_PremiumCalc_Detail";
    private static readonly DateTime NoDate = new(1800, 1, 1);
    private readonly IConfiguration _cfg;
    public FireNonIndustrialRepository(IConfiguration c) => _cfg = c;

    private SqlConnection Conn() => new(_cfg.GetConnectionString("InsuranceDb") ?? _cfg.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("Missing InsuranceDb connection string"));
    private static DateTime? Dt(string? s) => DateTime.TryParse(s, out var d) ? d : null;
    private static string Nz(string? v) => v ?? "";

    // =====================================================================================================
    //  SAVE / UPDATE
    // =====================================================================================================
    public async Task<long> SaveAsync(FireNonIndustrialQuotationViewModel m, int loginId, int locationId, CancellationToken ct)
    {
        await using var db = Conn(); await db.OpenAsync(ct); await using var tx = await db.BeginTransactionAsync(ct);
        try
        {
            // Header row is written with plain SQL against [Fire_NonIndustrial_PremiumCalc_Master]; every nullable column accepts NULL.
            m.QuoteId = await db.ExecuteScalarAsync<long>(new CommandDefinition(HeaderInsertSql, HeaderValues(m, loginId, locationId), tx, cancellationToken: ct));
            await SaveUniqueNumberAsync(db, tx, m, ct);

            // Detail row: plain SQL on [Fire_NonIndustrial_PremiumCalc_Detail] (FK_Fire_PreCalcID = header QuoteId)
            var (insSql, insPrm) = BuildDetailInsert(m, locationId);
            m.QuotationId = await db.ExecuteScalarAsync<long>(new CommandDefinition(insSql, insPrm, tx, cancellationToken: ct));

            await SaveChildrenAsync(db, tx, m, locationId, ct);
            await tx.CommitAsync(ct);
            return m.QuotationId;
        }
        catch { await tx.RollbackAsync(ct); throw; }
    }

    public async Task UpdateAsync(FireNonIndustrialQuotationViewModel m, int loginId, int locationId, CancellationToken ct)
    {
        await using var db = Conn(); await db.OpenAsync(ct); await using var tx = await db.BeginTransactionAsync(ct);
        try
        {
            // The header update SP overwrites UniqueNumber / Entity: keep the saved values when the page did not send them.
            if (string.IsNullOrWhiteSpace(m.UniqueNumber) || string.IsNullOrWhiteSpace(m.EntityName))
            {
                var saved = (await db.QueryFirstOrDefaultAsync($"SELECT * FROM [{S}].[{HeaderTable}] WHERE PK_Fire_PreCalcID=@q", new { q = m.QuoteId }, tx)) as IDictionary<string, object>;
                if (saved != null)
                {
                    if (string.IsNullOrWhiteSpace(m.UniqueNumber)) m.UniqueNumber = Str(saved, "UniqueNumber");
                    if (string.IsNullOrWhiteSpace(m.EntityName)) m.EntityName = Str(saved, "Fire_Entity");
                }
            }

            var hp = HeaderValues(m, loginId, locationId); hp.Add("q", m.QuoteId);
            await db.ExecuteAsync(new CommandDefinition(HeaderUpdateSql, hp, tx, cancellationToken: ct));
            await SaveUniqueNumberAsync(db, tx, m, ct);

            var (updSql, updPrm) = BuildDetailUpdate(m, locationId);
            var rows = await db.ExecuteAsync(new CommandDefinition(updSql, updPrm, tx, cancellationToken: ct));
            if (rows == 0) throw new InvalidOperationException("Quotation detail row was not found for update.");

            await SaveChildrenAsync(db, tx, m, locationId, ct);
            await tx.CommitAsync(ct);
        }
        catch { await tx.RollbackAsync(ct); throw; }
    }

    private static string? NullIfEmpty(string? v) => string.IsNullOrWhiteSpace(v) ? null : v;
    private static object? IdOrNull(long v) => v > 0 ? v : (object?)null;

    private const string HeaderInsertSql = $@"INSERT INTO [{S}].[{HeaderTable}]
 (Fire_CDate,Fire_InsuredName,Fire_Intermediatry,Fire_DOB,Fire_CheckAdd,Fire_LocationAdd,Fire_InsuredAdd,fk_LoginId,fire_ModifiedDate,Fire_PreStatus,Fire_ClientType,Fire_Mobile,Fire_EmailID,FK_ClientID,FK_GroupID,FK_PlantID,ProductID,OtherDetail,FK_LocationID,Fire_Entity,UniqueNumber)
 OUTPUT INSERTED.PK_Fire_PreCalcID
 VALUES (@Fire_CDate,@Fire_InsuredName,@Fire_Intermediatry,@Fire_DOB,@Fire_CheckAdd,@Fire_LocationAdd,@Fire_InsuredAdd,@fk_LoginId,@fire_ModifiedDate,@Fire_PreStatus,@Fire_ClientType,@Fire_Mobile,@Fire_EmailID,@FK_ClientID,@FK_GroupID,@FK_PlantID,@ProductID,@OtherDetail,@FK_LocationID,@Fire_Entity,@UniqueNumber)";

    private const string HeaderUpdateSql = $@"UPDATE [{S}].[{HeaderTable}] SET
 Fire_InsuredName=@Fire_InsuredName,Fire_Intermediatry=@Fire_Intermediatry,Fire_DOB=@Fire_DOB,Fire_CheckAdd=@Fire_CheckAdd,Fire_LocationAdd=@Fire_LocationAdd,Fire_InsuredAdd=@Fire_InsuredAdd,
 fk_LoginId=@fk_LoginId,fire_ModifiedDate=@fire_ModifiedDate,Fire_PreStatus=@Fire_PreStatus,Fire_ClientType=@Fire_ClientType,Fire_Mobile=@Fire_Mobile,Fire_EmailID=@Fire_EmailID,
 FK_ClientID=@FK_ClientID,FK_GroupID=@FK_GroupID,FK_PlantID=@FK_PlantID,ProductID=@ProductID,OtherDetail=@OtherDetail,FK_LocationID=@FK_LocationID,Fire_Entity=@Fire_Entity,UniqueNumber=@UniqueNumber
 WHERE PK_Fire_PreCalcID=@q";

    // Parameter names = column names of [Fire_NonIndustrial_PremiumCalc_Master]. Optional values are sent as NULL when empty.
    private static DynamicParameters HeaderValues(FireNonIndustrialQuotationViewModel m, int loginId, int locationId)
    {
        var p = new DynamicParameters();
        p.Add("Fire_CDate", DateTime.Now); p.Add("Fire_InsuredName", NullIfEmpty(m.InsuredName)); p.Add("Fire_Intermediatry", NullIfEmpty(m.Intermediary));
        p.Add("Fire_DOB", Dt(m.ClientDob)); p.Add("Fire_CheckAdd", false);
        p.Add("Fire_LocationAdd", NullIfEmpty(m.InsuredAddress)); p.Add("Fire_InsuredAdd", NullIfEmpty(m.InsuredAddress));
        p.Add("fk_LoginId", loginId > 0 ? loginId : (object?)null); p.Add("fire_ModifiedDate", DateTime.Now); p.Add("Fire_PreStatus", true);
        p.Add("Fire_ClientType", NullIfEmpty(m.ClientType)); p.Add("Fire_Mobile", NullIfEmpty(m.Mobile)); p.Add("Fire_EmailID", NullIfEmpty(m.Email));
        p.Add("FK_ClientID", IdOrNull(m.ClientId)); p.Add("FK_GroupID", IdOrNull(m.GroupId)); p.Add("FK_PlantID", IdOrNull(m.PlantId));
        p.Add("ProductID", m.ProductId > 0 ? m.ProductId : (object?)null); p.Add("OtherDetail", NullIfEmpty(m.OtherDetail));
        p.Add("FK_LocationID", locationId > 0 ? locationId : (object?)null);
        p.Add("Fire_Entity", NullIfEmpty(m.EntityName)); p.Add("UniqueNumber", NullIfEmpty(m.UniqueNumber));
        return p;
    }

    // =====================================================================================================
    //  DETAIL ROW  ->  [Fire_NonIndustrial_PremiumCalc_Detail]   (PK_Fire_CalsDetailID = QuotationId, FK_Fire_PreCalcID = QuoteId)
    //  Every NOT NULL column gets a value; every nullable column is written as NULL when there is nothing to store.
    // =====================================================================================================
    private static object? NullIfZero(decimal v) => v == 0m ? null : v;

    private static List<(string Col, object? Val)> DetailColumns(FireNonIndustrialQuotationViewModel m, int loc)
    {
        var locs = (m.Locations ?? []).OrderBy(l => l.LocationNo).ToList();
        var first = locs.FirstOrDefault();
        // Fire_Occupancy = the occupancy of every location, comma separated in location order (Location 1, Location 2 ...)
        var occupancy = string.Join(",", locs.Select(l => (l.Occupancy ?? "").Trim()).Where(t => t.Length > 0));
        if (occupancy.Length == 0) occupancy = Nz(m.Occupancy);
        var occupancyId = locs.Where(l => l.OccupancyId > 0).Select(l => l.OccupancyId).LastOrDefault();
        if (occupancyId == 0) occupancyId = m.OccupancyId;
        var extras = (m.ExtraDescriptions ?? []).Where(x => !string.IsNullOrWhiteSpace(x.Description) && x.Amount > 0).Sum(x => x.Amount);
        var flopLoc = locs.FirstOrDefault(l => l.Flop);
        var eq = m.Earthquake || m.EarthquakeAmount > 0 || locs.Any(l => l.Earthquake);
        var st = m.Stfi || m.StfiAmount > 0 || locs.Any(l => l.Stfi);
        var flop = m.Flop || m.FlopPremium > 0 || locs.Any(l => l.Flop);
        var rate = Cap(m.RiskRate, 999m);
        var si = R2(m.TotalSumInsured);
        var buildingAmt = R2(m.BuildingAmount);
        var contentAmt = R2(m.OtherContentsAmount + extras);
        // previous policy: only the expiry date is stored; the inception date is expiry - 364 days when read back
        var prevExp = Dt(m.PreviousPolicyExpiryDate) ?? Dt(m.PreviousPolicyDate)?.AddDays(364) ?? NoDate;

        return new List<(string, object?)>
        {
            ("Fire_CreDate", DateTime.Now),
            ("Fire_PrevPolicy", Nz(m.PreviousPolicyNumber)), ("Fire_PrevPolicyExpDate", prevExp), ("Fire_Hypothication", Nz(m.Hypothecation)),
            ("Fire_InceptionDate", Dt(m.InceptionDate) ?? DateTime.Today), ("Fire_ExpiryDate", Dt(m.ExpiryDate) ?? DateTime.Today.AddDays(364)),
            ("FK_StateID", first?.StateId ?? m.StateId), ("FK_DistrictID", first?.DistrictId ?? m.DistrictId), ("Fire_Zone", Nz(first?.Zone ?? m.Zone)),
            ("FK_Ins_companyId", m.InsuranceCompanyId),
            ("Fire_DiscriptionId", occupancyId), ("Fire_Occupancy", occupancy), ("Fire_Risk_desc", NullIfEmpty(occupancy)),
            ("Fire_Risk_Amount", si), ("Fire_Risk_Rate", rate), ("Fire_Risk_Premium", R2(m.RiskPremium)),
            ("Fire_Building_desc", NullIfEmpty(first?.BuildingDescription ?? m.BuildingDescription)), ("Fire_Building_Amount", buildingAmt), ("Fire_Building_Rate", rate), ("Fire_Building_Premium", R2(buildingAmt * rate / 100m)),
            ("Fire_Content_desc", Nz(first?.OtherContentsDescription ?? m.OtherContentsDescription)), ("Fire_Content_Amount", contentAmt), ("Fire_Content_Rate", rate), ("Fire_Content_Premium", R2(contentAmt * rate / 100m)),
            ("Fire_HazardousGoods", ""),
            ("Fire_Total_Amount", si), ("Fire_Total_Premium", R2(m.RiskPremium)),
            ("Fire_Discount_Rate", Cap(m.Discount, 9999m)), ("Fire_Discount_Premium", R2(m.DiscountPremium)), ("Fire_AfterDisRate", Cap(m.AfterDiscountRate, 9999m)), ("Fire_AfterDis_Premium", R2(m.AfterDiscountPremium)),
            ("Fire_EarthQuake", eq), ("Fire_EarthQuake_Rate", Cap(m.EarthquakeRate, 9999m)), ("Fire_EarthQuake_Premium", R2(m.EarthquakePremium)),
            ("Fire_Terrorism", false), ("Fire_Terrorism_Rate", 0m), ("Fire_Terrorism_premium", 0m), ("Fire_ResidencialPro", false),
            ("Fire_stfi", st), ("Fire_Stfi_Rate", Cap(m.StfiRate, 999m)), ("Fire_Stfi_Premium", R2(m.StfiPremium)),
            ("fire_flop_isDisc", flop), ("fire_flop_agp", R2(m.Agp)), ("fire_flop_process", Nz(string.IsNullOrWhiteSpace(flopLoc?.Process) ? m.Process : flopLoc!.Process)), ("fire_flop_period", flopLoc?.Period ?? m.Period),
            ("fire_flop_rate", Cap(m.FlopRate, 999m)), ("fire_flop_premium", R2(m.FlopPremium)), ("fire_flop_serviceTax", R2(m.FlopServiceTax)), ("fire_flop_GrossPremium", R2(m.FlopGrossPremium)),
            ("Fire_Premium", R2(m.AfterDiscountPremium)), ("Fire_NetPremium", R2(m.NetPremium)),
            ("fire_Floter_rate", Cap(m.FloterRate, 999m)), ("fire_Floter_Premium", R2(m.FloterPremium)),
            ("Fire_KC_LoadRate", Cap(m.KcLoadRate, 999m)), ("Fire_KC_LoadPrem", R2(m.KcLoadPremium)),
            ("fire_GrossPremium", R2(m.GrossPremium)), ("Fire_ServiceTax", R2(m.ServiceTax)), ("Fire_ServiceTaxPer", m.ServiceTaxRate), ("Fire_PremiumPay", R2(m.PayablePremium)),
            ("fire_Clauses", Nz(m.ClausesCsv)), ("Fire_ModifiedDate", DateTime.Now), ("Fire_PreDStatus", true),
            ("Fire_ShortPeriodInsurance", m.ShortPeriodInsurance > 0 ? m.ShortPeriodInsurance : (object?)null),
            ("Fire_Short_Rate_Premium", NullIfZero(R2(m.ShortRatePremium))), ("Fire_Short_Rate_GST_Premium", NullIfZero(R2(m.ShortGstPremium))), ("Fire_SortPeriodPremium", NullIfZero(R2(m.ShortPremium))),
            ("Fire_LocationFile", NullIfEmpty(m.LocationFileName)), ("Renew_Status", false), ("Renew_Date", null),
            ("FK_LocationID", loc > 0 ? loc : (object?)null),
            ("Fire_SumInsuredSlab", NullIfEmpty(m.SumInsuredSlab)), ("Fire_CoverageDetails", NullIfEmpty(m.CoverageDetails)),
            ("Fire_PlantMachineryAmount", R2(m.PlantAndMachineryAmount)), ("Fire_PnMAmount", R2(m.PlantAndMachineryAmount)), ("Fire_FurnitureFFAmount", R2(m.FurnitureAmount)),
            ("Fire_Eq_Discount", R2(m.EarthquakeDiscount)), ("Fire_Stfi_Discount", R2(m.StfiDiscount)),
            ("Fire_PlantAndMachinery_Desc", NullIfEmpty(first?.PlantAndMachineryDescription ?? m.PlantAndMachineryDescription)),
            ("Fire_StockAndPocess_Desc", NullIfEmpty(first?.StockAndProcessDescription ?? m.StockAndProcessDescription)),
            ("Fire_Furniture_Desc", NullIfEmpty(first?.FurnitureDescription ?? m.FurnitureDescription)),
            ("Fire_StockAmount", R2(m.StockAndProcessAmount)),
            ("PropPol_InceptionDate", Dt(m.ProposalPolicyInceptionDate)), ("PropPol_ExpiryDate", Dt(m.ProposalPolicyExpiryDate)),
            ("Subject_Matter_Insured", NullIfEmpty(m.SubjectMatterInsured)), ("Coverage", NullIfEmpty(m.Coverage)),
            ("SpecialConditions", NullIfEmpty(m.SpecialConditions)), ("Notes", NullIfEmpty(m.Notes)),
        };
    }

    private static (string Sql, DynamicParameters P) BuildDetailInsert(FireNonIndustrialQuotationViewModel m, int loc)
    {
        var c = DetailColumns(m, loc); c.Insert(0, ("FK_Fire_PreCalcID", m.QuoteId));
        var p = new DynamicParameters(); for (var i = 0; i < c.Count; i++) p.Add($"p{i}", c[i].Val);
        return ($"INSERT INTO [{S}].[{MasterTable}] ({string.Join(",", c.Select(k => $"[{k.Col}]"))}) OUTPUT INSERTED.PK_Fire_CalsDetailID VALUES ({string.Join(",", c.Select((_, i) => $"@p{i}"))})", p);
    }

    private static (string Sql, DynamicParameters P) BuildDetailUpdate(FireNonIndustrialQuotationViewModel m, int loc)
    {
        var c = DetailColumns(m, loc).Where(k => k.Col != "Fire_CreDate" && k.Col != "Renew_Status" && k.Col != "Renew_Date").ToList();
        var p = new DynamicParameters(); for (var i = 0; i < c.Count; i++) p.Add($"p{i}", c[i].Val);
        p.Add("id", m.QuotationId); p.Add("qid", m.QuoteId);
        return ($"UPDATE [{S}].[{MasterTable}] SET {string.Join(",", c.Select((k, i) => $"[{k.Col}]=@p{i}"))} WHERE PK_Fire_CalsDetailID=@id AND FK_Fire_PreCalcID=@qid", p);
    }

    // ------------------------------------------------------------------ unique number (header table needs a UniqueNumber column)
    private static async Task<bool> HasColumnAsync(SqlConnection db, IDbTransaction? tx, string table, string column) =>
        await db.ExecuteScalarAsync<int>("SELECT COUNT(1) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA=@s AND TABLE_NAME=@t AND COLUMN_NAME=@c",
            new { s = S, t = table, c = column }, tx) > 0;

    private static async Task SaveUniqueNumberAsync(SqlConnection db, IDbTransaction tx, FireNonIndustrialQuotationViewModel m, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(m.UniqueNumber) || m.QuoteId <= 0) return;
        if (!await HasColumnAsync(db, tx, HeaderTable, "UniqueNumber")) return;
        await db.ExecuteAsync(new CommandDefinition(
            $"UPDATE [{S}].[{HeaderTable}] SET UniqueNumber=@u WHERE PK_Fire_PreCalcID=@q AND (UniqueNumber IS NULL OR UniqueNumber='')",
            new { u = m.UniqueNumber, q = m.QuoteId }, tx, cancellationToken: ct));
    }

    // =====================================================================================================
    //  CHILD ROWS: add-ons, locations, claims
    // =====================================================================================================
    private async Task SaveChildrenAsync(SqlConnection db, IDbTransaction tx, FireNonIndustrialQuotationViewModel m, int loc, CancellationToken ct)
    {
        // ADD ON COVERS (same SPs as the ASPX page)
        await db.ExecuteAsync(new CommandDefinition($"EXEC [{S}].[sp_delete_Fire_NonIndustrial_PremiumCalc_Addon_byQuotationId] @p0", new { p0 = m.QuotationId }, tx, cancellationToken: ct));
        foreach (var addon in (m.Addons ?? []).Where(x => x.Selected))
            await db.ExecuteAsync(new CommandDefinition($"EXEC [{S}].[sp_insert_Fire_NonIndustrial_PremiumCalc_Addon] @p1,@p2,@p3,@p4,@p5,@p6,@p7",
                new { p1 = m.QuotationId, p2 = addon.AddonId, p3 = DateTime.Now, p4 = addon.Amount, p5 = addon.Rate, p6 = 0m, p7 = addon.Value ?? "" }, tx, cancellationToken: ct));

        await EnsureTablesAsync(db, tx, ct);
        await SaveExtrasAsync(db, tx, m, ct);
        await SaveLocationsAsync(db, tx, m, loc, ct);
        await SaveClaimsAsync(db, tx, m, ct);
        await SaveDeductiblesAsync(db, tx, m, ct);
    }

    // =====================================================================================================
    //  LOCATION-WISE ROWS  ->  [Fire_NonIndustrial_PremiumCalc_Detail_Locationwise]
    //  Fire_QuoteId / Fire_QuotationId / FK_Fire_PreCalcID = header QuoteId / detail QuotationId / detail QuotationId
    // =====================================================================================================
    private const string LocTable = "Fire_NonIndustrial_PremiumCalc_Detail_Locationwise";
    private const string ClaimTable = "Fire_NonIndustrial_Claim_Exp";
    private const string ExtraTable = "Fire_NonIndustrial_Extra_Description_master";
    private const string DeductibleTable = "Fire_Deductible_Data";
    private const string DeductibleModuleName = "Fire_NonIndustrial";   // Module_Name stored for this page

    // decimal(6,3) / decimal(6,2) columns would throw an arithmetic-overflow error on a silly rate: clamp instead
    private static decimal Cap(decimal v, decimal max) => Math.Max(-max, Math.Min(max, v));
    private static decimal R2(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);
    private static decimal SiOf(FireNonIndustrialLocationViewModel x) => x.BuildingAmount + x.PlantAndMachineryAmount + x.StockAndProcessAmount + x.FurnitureAmount + x.OtherContentsAmount;

    // Creates the extra-description table (and, if it is missing, the claim table) so a save never fails on a missing table.
    private static async Task EnsureTablesAsync(SqlConnection db, IDbTransaction? tx, CancellationToken ct)
    {
        await db.ExecuteAsync(new CommandDefinition($@"
IF OBJECT_ID(N'[{S}].[{ExtraTable}]') IS NULL
CREATE TABLE [{S}].[{ExtraTable}](
    [Fire_NonIndustrial_Extra_Id] BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    [QuotationId] BIGINT NOT NULL,
    [CDate] DATETIME NOT NULL DEFAULT(GETDATE()),
    [ExtraDesc] NVARCHAR(MAX) NOT NULL,
    [ExtraAmount] DECIMAL(18,2) NOT NULL DEFAULT(0));", transaction: tx, cancellationToken: ct));
        await db.ExecuteAsync(new CommandDefinition($@"
IF OBJECT_ID(N'[{S}].[{ClaimTable}]') IS NULL
CREATE TABLE [{S}].[{ClaimTable}](
    [Fire_NonIndustrial_Claim_Exp_Id] [bigint] IDENTITY(1,1) NOT NULL PRIMARY KEY,
    [QuotationId] [bigint] NULL, [QuoteId] [bigint] NULL, [Company_Name] [nvarchar](500) NULL, [Year] [nvarchar](200) NULL,
    [Line_of_Business] [nvarchar](max) NULL, [Premium_bef_GST] [decimal](18,6) NULL, [Claim_Paid] [decimal](18,6) NULL,
    [Claim_Outstanding] [decimal](18,6) NULL, [Incurred_Claims] [decimal](18,6) NULL, [Claims_Ratio] [decimal](18,6) NULL, [Remarks] [nvarchar](max) NULL);", transaction: tx, cancellationToken: ct));
    }

    private async Task SaveLocationsAsync(SqlConnection db, IDbTransaction tx, FireNonIndustrialQuotationViewModel m, int loc, CancellationToken ct)
    {
        await db.ExecuteAsync(new CommandDefinition($"DELETE FROM [{S}].[{LocTable}] WHERE Fire_QuotationId=@q", new { q = m.QuotationId }, tx, cancellationToken: ct));
        var no = 0;
        foreach (var x in (m.Locations ?? []).OrderBy(l => l.LocationNo))
        {
            no++;
            var si = R2(SiOf(x));
            var rate = Cap(x.RiskRate, 999m);
            var addr = string.IsNullOrWhiteSpace(x.Address) ? m.InsuredAddress : x.Address;
            // column -> value (every NOT NULL column of the table is supplied)
            var c = new List<(string Col, object? Val)>
            {
                ("Fire_QuotationId", m.QuotationId), ("Fire_QuoteId", m.QuoteId), ("FK_Fire_PreCalcID", m.QuoteId),
                ("Fire_Location", no.ToString()),
                ("Fire_Listed_Entity", Nz(string.IsNullOrWhiteSpace(x.ListedEntity) ? m.EntityName : x.ListedEntity)),
                ("Fire_Co_Code", Nz(string.IsNullOrWhiteSpace(x.CompanyCode) ? m.SelectedCompanyCodes : x.CompanyCode)),
                ("Fire_Insured_Name", Nz(string.IsNullOrWhiteSpace(x.InsuredName) ? m.InsuredName : x.InsuredName)),
                ("FK_Ins_companyId", m.InsuranceCompanyId),
                ("Fire_Address", Nz(addr)), ("Fire_Mobile", Nz(m.Mobile)), ("Fire_EmailID", Nz(m.Email)),
                ("Fire_CreDate", DateTime.Now),
                ("Fire_PrevPolicy", Nz(m.PreviousPolicyNumber)), ("Fire_PrevPolicyExpDate", Dt(m.PreviousPolicyExpiryDate) ?? NoDate),
                ("Fire_Hypothication", Nz(m.Hypothecation)),
                ("Fire_InceptionDate", Dt(m.InceptionDate) ?? DateTime.Today), ("Fire_ExpiryDate", Dt(m.ExpiryDate) ?? DateTime.Today.AddDays(364)),
                ("PropPol_InceptionDate", Dt(m.ProposalPolicyInceptionDate)), ("PropPol_ExpiryDate", Dt(m.ProposalPolicyExpiryDate)),
                ("FK_CountryID", x.CountryId > 0 ? x.CountryId : 1), ("FK_StateID", x.StateId), ("FK_DistrictID", x.DistrictId),
                ("Fire_Zone", Nz(x.Zone)), ("FK_LocationID", loc),
                // occupancy / risk
                ("Fire_DiscriptionId", x.OccupancyId), ("Fire_Occupancy", Nz(x.Occupancy)), ("Fire_Risk_desc", Nz(x.Occupancy)),
                ("Fire_Risk_Amount", si), ("Fire_Risk_Rate", rate), ("Fire_Risk_Premium", R2(x.RiskPremium)),
                // building
                ("Fire_Building_desc", Nz(x.BuildingDescription)), ("Fire_Building_Amount", R2(x.BuildingAmount)), ("Fire_Building_Rate", rate), ("Fire_Building_Premium", R2(x.BuildingAmount * rate / 100m)),
                // contents (= "All Other Content")
                ("Fire_Content_desc", Nz(x.OtherContentsDescription)), ("Fire_Content_Amount", R2(x.OtherContentsAmount)), ("Fire_Content_Rate", rate), ("Fire_Content_Premium", R2(x.OtherContentsAmount * rate / 100m)),
                ("Fire_HazardousGoods", ""),
                // plant & machinery / stock / furniture
                ("Fire_PlantMachineryAmount", R2(x.PlantAndMachineryAmount)), ("Fire_PnMAmount", R2(x.PlantAndMachineryAmount)), ("Fire_FurnitureFFAmount", R2(x.FurnitureAmount)),
                ("Fire_PlantAndMachinery_Desc", Nz(x.PlantAndMachineryDescription)), ("Fire_StockAndPocess_Desc", Nz(x.StockAndProcessDescription)), ("Fire_Furniture_Desc", Nz(x.FurnitureDescription)),
                ("Fire_StockAmount", R2(x.StockAndProcessAmount)),
                ("Fire_Total_Amount", si), ("Fire_Total_Premium", R2(x.RiskPremium)),
                // discount
                ("Fire_Discount_Rate", Cap(x.Discount, 9999m)), ("Fire_Discount_Premium", R2(x.DiscountPremium)), ("Fire_AfterDisRate", Cap(x.AfterDiscountRate, 9999m)), ("Fire_AfterDis_Premium", R2(x.AfterDiscountPremium)),
                // earthquake / terrorism / stfi
                ("Fire_EarthQuake", x.Earthquake), ("Fire_EarthQuake_Rate", Cap(x.EarthquakeRate, 9999m)), ("Fire_EarthQuake_Premium", R2(x.EarthquakePremium)), ("Fire_Eq_Discount", R2(x.EarthquakeDiscount)),
                ("Fire_Terrorism", false), ("Fire_Terrorism_Rate", 0m), ("Fire_Terrorism_premium", 0m),
                ("Fire_ResidencialPro", false),
                ("Fire_stfi", x.Stfi), ("Fire_Stfi_Rate", Cap(x.StfiRate, 999m)), ("Fire_Stfi_Premium", R2(x.StfiPremium)), ("Fire_Stfi_Discount", R2(x.StfiDiscount)),
                // flop
                ("fire_flop_isDisc", x.Flop), ("fire_flop_agp", R2(x.Agp)), ("fire_flop_process", Nz(x.Process)), ("fire_flop_period", x.Period),
                ("fire_flop_rate", Cap(x.FlopRate, 999m)), ("fire_flop_premium", R2(x.FlopPremium)), ("fire_flop_serviceTax", R2(x.FlopServiceTax)), ("fire_flop_GrossPremium", R2(x.FlopGrossPremium)),
                // premium
                ("Fire_Premium", R2(x.AfterDiscountPremium)), ("Fire_NetPremium", R2(x.NetPremium)),
                ("fire_Floter_rate", Cap(x.FloterRate, 999m)), ("fire_Floter_Premium", R2(x.FloterPremium)),
                ("Fire_KC_LoadRate", Cap(x.KcLoadRate, 999m)), ("Fire_KC_LoadPrem", R2(x.KcLoadPremium)),
                ("fire_GrossPremium", R2(x.GrossPremium)), ("Fire_ServiceTaxPer", x.ServiceTaxRate), ("Fire_ServiceTax", R2(x.ServiceTax)), ("Fire_PremiumPay", R2(x.PayablePremium)),
                // clauses / proposal text
                ("fire_Clauses", Nz(m.ClausesCsv)), ("Fire_SumInsuredSlab", Nz(m.SumInsuredSlab)), ("Fire_CoverageDetails", Nz(m.CoverageDetails)),
                ("Subject_Matter_Insured", Nz(m.SubjectMatterInsured)), ("Coverage", Nz(m.Coverage)), ("SpecialConditions", Nz(m.SpecialConditions)), ("Notes", Nz(m.Notes)),
                ("Fire_ShortPeriodInsurance", m.ShortPeriodInsurance), ("Fire_Short_Rate_Premium", R2(m.ShortRatePremium)), ("Fire_Short_Rate_GST_Premium", R2(m.ShortGstPremium)), ("Fire_SortPeriodPremium", R2(m.ShortPremium)),
                ("Fire_LocationFile", Nz(m.LocationFileName)), ("Fire_PreDStatus", true),
                ("Renew_Status", false), ("Renew_Date", null),
                ("Fire_ModifiedDate", DateTime.Now),
            };
            var dp = new DynamicParameters();
            for (var i = 0; i < c.Count; i++) dp.Add($"p{i}", c[i].Val);
            var sql = $"INSERT INTO [{S}].[{LocTable}] ({string.Join(",", c.Select(k => $"[{k.Col}]"))}) VALUES ({string.Join(",", c.Select((_, i) => $"@p{i}"))})";
            await db.ExecuteAsync(new CommandDefinition(sql, dp, tx, commandTimeout: 90, cancellationToken: ct));
        }
    }

    // "+" Other Contents rows (quotation level, same as the Tanks page)
    private static async Task SaveExtrasAsync(SqlConnection db, IDbTransaction tx, FireNonIndustrialQuotationViewModel m, CancellationToken ct)
    {
        await db.ExecuteAsync(new CommandDefinition($"DELETE FROM [{S}].[{ExtraTable}] WHERE QuotationId=@q", new { q = m.QuotationId }, tx, cancellationToken: ct));
        foreach (var e in (m.ExtraDescriptions ?? []).Where(x => !string.IsNullOrWhiteSpace(x.Description) && x.Amount > 0))
            await db.ExecuteAsync(new CommandDefinition($"INSERT INTO [{S}].[{ExtraTable}](QuotationId,CDate,ExtraDesc,ExtraAmount) VALUES(@q,@d,@desc,@amt)",
                new { q = m.QuotationId, d = DateTime.Now, desc = e.Description.Trim(), amt = e.Amount }, tx, cancellationToken: ct));
    }

    // DEDUCTIBLES -> [Fire_Deductible_Data] (QuoteID = header QuoteId, QuotationID = detail QuotationId, Module_Name = Fire_NonIndustrial).
    // Inserts new rows, updates existing rows (matched by DeductibleID) and deletes rows the user removed.
    // Skipped when the request carried no deductibles (null), so nothing is wiped by mistake.
    private static async Task SaveDeductiblesAsync(SqlConnection db, IDbTransaction tx, FireNonIndustrialQuotationViewModel m, CancellationToken ct)
    {
        if (m.Deductibles is null) return;
        var posted = m.Deductibles
            .Select(x => new FireNonIndustrialDeductibleViewModel { DeductibleId = x.DeductibleId, Deductible = (x.Deductible ?? "").Trim(), DeductibleValue = (x.DeductibleValue ?? "").Trim() })
            .Where(x => x.Deductible.Length > 0 || x.DeductibleValue.Length > 0).ToList();

        var existing = (await db.QueryAsync<long>(new CommandDefinition(
            $"SELECT DeductibleID FROM [{S}].[{DeductibleTable}] WHERE QuoteID=@quoteId AND QuotationID=@quotationId AND Module_Name=@module",
            new { quoteId = m.QuoteId, quotationId = m.QuotationId, module = DeductibleModuleName }, tx, cancellationToken: ct))).ToHashSet();
        var keep = new HashSet<long>();

        foreach (var d in posted)
        {
            if (d.DeductibleId > 0 && existing.Contains(d.DeductibleId) && keep.Add(d.DeductibleId))
                await db.ExecuteAsync(new CommandDefinition(
                    $@"UPDATE [{S}].[{DeductibleTable}] SET Deductible=@Deductible, Deductible_Value=@DeductibleValue
                       WHERE DeductibleID=@DeductibleId AND QuoteID=@quoteId AND QuotationID=@quotationId AND Module_Name=@module",
                    new { d.Deductible, d.DeductibleValue, d.DeductibleId, quoteId = m.QuoteId, quotationId = m.QuotationId, module = DeductibleModuleName }, tx, cancellationToken: ct));
            else
            {
                d.DeductibleId = await db.ExecuteScalarAsync<long>(new CommandDefinition(
                    $@"INSERT INTO [{S}].[{DeductibleTable}](QuoteID,QuotationID,Deductible,Deductible_Value,Module_Name)
                       VALUES(@quoteId,@quotationId,@Deductible,@DeductibleValue,@module);
                       SELECT CAST(SCOPE_IDENTITY() AS BIGINT);",
                    new { quoteId = m.QuoteId, quotationId = m.QuotationId, d.Deductible, d.DeductibleValue, module = DeductibleModuleName }, tx, cancellationToken: ct));
                keep.Add(d.DeductibleId);
            }
        }
        foreach (var stale in existing.Where(id => !keep.Contains(id)))
            await db.ExecuteAsync(new CommandDefinition(
                $"DELETE FROM [{S}].[{DeductibleTable}] WHERE DeductibleID=@stale AND QuoteID=@quoteId AND QuotationID=@quotationId AND Module_Name=@module",
                new { stale, quoteId = m.QuoteId, quotationId = m.QuotationId, module = DeductibleModuleName }, tx, cancellationToken: ct));
        m.Deductibles = posted;
    }

    // CLAIM DETAILS -> [Fire_NonIndustrial_Claim_Exp] (one row per company / line of business / year)
    private static async Task SaveClaimsAsync(SqlConnection db, IDbTransaction tx, FireNonIndustrialQuotationViewModel m, CancellationToken ct)
    {
        await db.ExecuteAsync(new CommandDefinition($"DELETE FROM [{S}].[{ClaimTable}] WHERE QuotationId=@q", new { q = m.QuotationId }, tx, cancellationToken: ct));
        foreach (var c in m.Claims ?? [])
        {
            if (c.PremiumBeforeGst == 0 && c.ClaimPaid == 0 && c.ClaimOutstanding == 0 && string.IsNullOrWhiteSpace(c.Remarks)) continue;
            var incurred = c.ClaimPaid + c.ClaimOutstanding;                                   // always derived, never trusted from the browser
            var ratio = c.PremiumBeforeGst > 0 ? Math.Round(incurred / c.PremiumBeforeGst * 100m, 2) : 0m;
            await db.ExecuteAsync(new CommandDefinition($@"INSERT INTO [{S}].[{ClaimTable}](QuotationId,QuoteId,Company_Name,[Year],Line_of_Business,Premium_bef_GST,Claim_Paid,Claim_Outstanding,Incurred_Claims,Claims_Ratio,Remarks)
VALUES(@QuotationId,@QuoteId,@Company_Name,@Year,@Line_of_Business,@Premium_bef_GST,@Claim_Paid,@Claim_Outstanding,@Incurred_Claims,@Claims_Ratio,@Remarks)",
                new { m.QuotationId, m.QuoteId, Company_Name = Nz(c.CompanyName), Year = Nz(c.Year), Line_of_Business = Nz(c.LineOfBusiness), Premium_bef_GST = c.PremiumBeforeGst, Claim_Paid = c.ClaimPaid,
                      Claim_Outstanding = c.ClaimOutstanding, Incurred_Claims = incurred, Claims_Ratio = ratio, Remarks = Nz(c.Remarks) }, tx, cancellationToken: ct));
        }
    }

    // =====================================================================================================
    //  READ
    // =====================================================================================================
    private static object? Pick(IDictionary<string, object>? r, params string[] names)
    {
        if (r == null) return null;
        foreach (var n in names)
        {
            var key = r.Keys.FirstOrDefault(k => string.Equals(k, n, StringComparison.OrdinalIgnoreCase));
            if (key != null && r[key] != null && r[key] is not DBNull) return r[key];
        }
        return null;
    }
    private static string Str(IDictionary<string, object>? r, params string[] n) => Convert.ToString(Pick(r, n), CultureInfo.InvariantCulture) ?? "";
    private static decimal Dec(IDictionary<string, object>? r, params string[] n) => decimal.TryParse(Convert.ToString(Pick(r, n), CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out var d) ? d : 0m;
    private static long Lng(IDictionary<string, object>? r, params string[] n) => long.TryParse(Convert.ToString(Pick(r, n), CultureInfo.InvariantCulture), out var d) ? d : 0L;
    private static int Int(IDictionary<string, object>? r, params string[] n) => (int)Lng(r, n);
    private static bool Bool(IDictionary<string, object>? r, params string[] n)
    {
        var o = Pick(r, n);
        return o is bool b ? b : o != null && (Convert.ToString(o) == "1" || bool.TryParse(Convert.ToString(o), out var x) && x);
    }
    private static string DateValue(object? value)
    {
        if (value == null || value == DBNull.Value) return "";
        return DateTime.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d.Year > 1800 ? d.ToString("yyyy-MM-dd") : "";
    }
    private static async Task<List<IDictionary<string, object>>> RowsAsync(SqlConnection db, string sql, object? param, CancellationToken ct) =>
        (await db.QueryAsync(new CommandDefinition(sql, param, cancellationToken: ct))).Cast<IDictionary<string, object>>().ToList();

    public async Task<FireNonIndustrialQuotationViewModel?> GetAsync(long quoteId, long quotationId, CancellationToken ct)
    {
        await using var db = Conn();
        var d = (await db.QueryFirstOrDefaultAsync(new CommandDefinition($"SELECT * FROM [{S}].[{MasterTable}] WHERE PK_Fire_CalsDetailID=@quotationId AND FK_Fire_PreCalcID=@quoteId", new { quotationId, quoteId }, cancellationToken: ct))) as IDictionary<string, object>;
        if (d == null) return null;
        var h = (await db.QueryFirstOrDefaultAsync(new CommandDefinition($"SELECT * FROM [{S}].[{HeaderTable}] WHERE PK_Fire_PreCalcID=@quoteId", new { quoteId }, cancellationToken: ct))) as IDictionary<string, object>;
        var eq = Bool(d, "Fire_EarthQuake"); var st = Bool(d, "Fire_stfi"); var total = Dec(d, "Fire_Total_Amount", "Fire_Risk_Amount");
        var prevExp = Pick(d, "Fire_PrevPolicyExpDate");

        var m = new FireNonIndustrialQuotationViewModel
        {
            QuoteId = quoteId, QuotationId = quotationId,
            // header  [Fire_NonIndustrial_PremiumCalc_Master]
            InsuredName = Str(h, "Fire_InsuredName"), UniqueNumber = Str(h, "UniqueNumber"), ClientType = Str(h, "Fire_ClientType") is var ct0 && ct0 != "" ? ct0 : "Corporate",
            Email = Str(h, "Fire_EmailID"), Mobile = Str(h, "Fire_Mobile"), InsuredAddress = Str(h, "Fire_InsuredAdd", "Fire_LocationAdd"), Intermediary = Str(h, "Fire_Intermediatry"),
            ClientDob = DateValue(Pick(h, "Fire_DOB")), ClientId = Lng(h, "FK_ClientID"), GroupId = Lng(h, "FK_GroupID"), PlantId = Lng(h, "FK_PlantID"),
            ProductId = Int(h, "ProductID"), OtherDetail = Str(h, "OtherDetail"), EntityName = Str(h, "Fire_Entity"),
            // detail  [Fire_NonIndustrial_PremiumCalc_Detail]
            Occupancy = Str(d, "Fire_Occupancy"), OccupancyId = Lng(d, "Fire_DiscriptionId"),
            PreviousPolicyNumber = Str(d, "Fire_PrevPolicy"),
            PreviousPolicyExpiryDate = DateValue(prevExp),
            PreviousPolicyDate = DateValue(prevExp) is var pe && pe != "" && DateTime.TryParse(pe, out var pd) ? pd.AddDays(-364).ToString("yyyy-MM-dd") : "",
            InceptionDate = DateValue(Pick(d, "Fire_InceptionDate", "PropPol_InceptionDate")), ExpiryDate = DateValue(Pick(d, "Fire_ExpiryDate", "PropPol_ExpiryDate")),
            ProposalPolicyInceptionDate = DateValue(Pick(d, "PropPol_InceptionDate", "Fire_InceptionDate")), ProposalPolicyExpiryDate = DateValue(Pick(d, "PropPol_ExpiryDate", "Fire_ExpiryDate")),
            ShortPeriodInsurance = Int(d, "Fire_ShortPeriodInsurance") is var sp && sp > 0 ? sp : 1,
            CountryId = 1, StateId = Int(d, "FK_StateID"), DistrictId = Int(d, "FK_DistrictID"), Zone = Str(d, "Fire_Zone"),
            InsuranceCompanyId = Lng(d, "FK_Ins_companyId"), Hypothecation = Str(d, "Fire_Hypothication"),
            BuildingDescription = Str(d, "Fire_Building_desc"), BuildingAmount = Dec(d, "Fire_Building_Amount"),
            PlantAndMachineryDescription = Str(d, "Fire_PlantAndMachinery_Desc"), PlantAndMachineryAmount = Dec(d, "Fire_PlantMachineryAmount", "Fire_PnMAmount"),
            StockAndProcessDescription = Str(d, "Fire_StockAndPocess_Desc"), StockAndProcessAmount = Dec(d, "Fire_StockAmount"),
            FurnitureDescription = Str(d, "Fire_Furniture_Desc"), FurnitureAmount = Dec(d, "Fire_FurnitureFFAmount"),
            OtherContentsDescription = Str(d, "Fire_Content_desc"), OtherContentsAmount = Dec(d, "Fire_Content_Amount"),
            TotalSumInsured = total, RiskRate = Dec(d, "Fire_Risk_Rate"), RiskPremium = Dec(d, "Fire_Risk_Premium"),
            Discount = Dec(d, "Fire_Discount_Rate"), DiscountPremium = Dec(d, "Fire_Discount_Premium"), AfterDiscountRate = Dec(d, "Fire_AfterDisRate"), AfterDiscountPremium = Dec(d, "Fire_AfterDis_Premium"),
            Earthquake = eq, EarthquakeAmount = eq ? total : 0m, EarthquakeRate = Dec(d, "Fire_EarthQuake_Rate"), EarthquakePremium = Dec(d, "Fire_EarthQuake_Premium"), EarthquakeDiscount = Dec(d, "Fire_Eq_Discount"),
            Stfi = st, StfiAmount = st ? total : 0m, StfiRate = Dec(d, "Fire_Stfi_Rate"), StfiPremium = Dec(d, "Fire_Stfi_Premium"), StfiDiscount = Dec(d, "Fire_Stfi_Discount"),
            Flop = Bool(d, "fire_flop_isDisc"), Agp = Dec(d, "fire_flop_agp"), Process = Str(d, "fire_flop_process") is var pr && pr != "" ? pr : "0", Period = Int(d, "fire_flop_period"),
            FlopRate = Dec(d, "fire_flop_rate"), FlopPremium = Dec(d, "fire_flop_premium"), FlopServiceTax = Dec(d, "fire_flop_serviceTax"), FlopGrossPremium = Dec(d, "fire_flop_GrossPremium"),
            NetPremium = Dec(d, "Fire_NetPremium"), FloterRate = Dec(d, "fire_Floter_rate"), FloterPremium = Dec(d, "fire_Floter_Premium"), KcLoadRate = Dec(d, "Fire_KC_LoadRate"), KcLoadPremium = Dec(d, "Fire_KC_LoadPrem"),
            GrossPremium = Dec(d, "fire_GrossPremium"), ServiceTaxRate = Dec(d, "Fire_ServiceTaxPer") is var gr && gr > 0 ? gr : 18m, ServiceTax = Dec(d, "Fire_ServiceTax"), PayablePremium = Dec(d, "Fire_PremiumPay"),
            ShortRatePremium = Dec(d, "Fire_Short_Rate_Premium"), ShortGstPremium = Dec(d, "Fire_Short_Rate_GST_Premium"), ShortPremium = Dec(d, "Fire_SortPeriodPremium"),
            ClausesCsv = Str(d, "fire_Clauses"), LocationFileName = Str(d, "Fire_LocationFile"), SumInsuredSlab = Str(d, "Fire_SumInsuredSlab"),
            SubjectMatterInsured = Str(d, "Subject_Matter_Insured"), Coverage = Str(d, "Coverage"),
            CoverageDetails = Str(d, "Fire_CoverageDetails", "Coverage"),
            SpecialConditions = Str(d, "SpecialConditions"), Notes = Str(d, "Notes")
        };
        await LoadLookupsAsync(db, m, ct);
        await LoadSavedChildrenAsync(db, m, ct);
        return m;
    }

    public async Task<FireNonIndustrialQuotationViewModel> GetNewAsync(CancellationToken ct)
    {
        await using var db = Conn();
        var m = new FireNonIndustrialQuotationViewModel();
        await LoadLookupsAsync(db, m, ct);
        return m;
    }

    // Reads (id, text) from a lookup row; when the SP uses other column names the first column is the id and the first non-numeric string column is the text.
    private static FireNonIndustrialLookupItem IdText(IDictionary<string, object> r, string[] idNames, string[] textNames)
    {
        var id = Str(r, idNames).Trim(); var text = Str(r, textNames).Trim();
        if (id == "" && r.Count > 0) id = Convert.ToString(r.Values.First(), CultureInfo.InvariantCulture)?.Trim() ?? "";
        if (text == "") text = r.Values.OfType<string>().FirstOrDefault(v => !string.IsNullOrWhiteSpace(v) && !decimal.TryParse(v, out _))?.Trim() ?? "";
        return new FireNonIndustrialLookupItem { Value = id, Text = text };
    }

    // Insurance Company, Occupancy, State, Add-on covers and Standard clauses (same stored procedures as the ASPX page)
    private static async Task LoadLookupsAsync(SqlConnection db, FireNonIndustrialQuotationViewModel m, CancellationToken ct)
    {
        m.InsuranceCompanies = (await RowsAsync(db, $"EXEC [{S}].[SP_Get_Insurance_Company_New]", null, ct))
            .Select(x => new FireNonIndustrialLookupItem { Value = Str(x, "PK_CompanyID"), Text = Str(x, "CompanyName") })
            .Where(x => x.Value != "" && x.Text != "").OrderBy(x => x.Text).ToList();

        m.Occupancies = (await RowsAsync(db, $"EXEC [{S}].[sp_get_all_fireNi_RiskDescription]", null, ct))
            .Select(x => IdText(x, new[] { "fire_descriptionId", "fire_DescriptionId", "fire_RiskDescriptionId", "PK_RiskDescriptionId", "Id" }, new[] { "fire_description", "fire_Description", "fire_RiskDescription", "Description", "Name" }))
            .Where(x => x.Value != "" && x.Text != "").OrderBy(x => x.Text).ToList();

        m.States = (await RowsAsync(db, "EXEC [dbo].[SelectState]", null, ct))
            .Select(x => IdText(x, new[] { "PK_StateID", "PK_StateId", "StateId", "Id" }, new[] { "Statename", "StateName", "Name" }))
            .Where(x => x.Value != "" && x.Text != "").ToList();

        var addonMaster = await RowsAsync(db, $"EXEC [{S}].[sp_getAll_Fire_Addon_Master]", null, ct);
        var saved = m.QuotationId > 0
            ? await RowsAsync(db, $"EXEC [{S}].[sp_get_Fire_NonIndustrial_PremiumCalc_Addon_byQuotationId] @p0", new { p0 = m.QuotationId }, ct)
            : new List<IDictionary<string, object>>();
        m.Addons = addonMaster.Select(a =>
        {
            var id = Int(a, "fire_AddonId");
            var match = saved.FirstOrDefault(x => Int(x, "fire_AddonId") == id);
            return new FireNonIndustrialAddonViewModel
            {
                AddonId = id, AddonName = Str(a, "fire_AddonName"),
                Selected = match != null,
                // saved value when there is one, otherwise the default value from the add-on master (fire_Addon_Value)
                Value = !string.IsNullOrWhiteSpace(match == null ? "" : Str(match, "fire_Addon_Value")) ? Str(match, "fire_Addon_Value") : Str(a, "fire_Addon_Value", "fire_AddonValue", "Fire_Addon_Value"),
                Rate = match == null ? 0m : Dec(match, "fire_Addon_rate"), Amount = match == null ? 0m : Dec(match, "fire_Addon_Amount")
            };
        }).Where(a => a.AddonId > 0 && a.AddonName != "").ToList();

        m.StandardClauses = (await RowsAsync(db, $"EXEC [{S}].[sp_getAll_fire_Clauses_master]", null, ct))
            .Where(x => Int(x, "fire_AddonId") == 0)
            .Select(x => new FireNonIndustrialLookupItem { Value = Str(x, "fire_ClauseId"), Text = Str(x, "fire_ClauseName") })
            .Where(x => x.Value != "" && x.Text != "").ToList();
    }

    private static async Task LoadSavedChildrenAsync(SqlConnection db, FireNonIndustrialQuotationViewModel m, CancellationToken ct)
    {
        var locs = await RowsAsync(db, $"SELECT * FROM [{S}].[{LocTable}] WHERE Fire_QuotationId=@q ORDER BY Fire_Location_Wise_ID", new { q = m.QuotationId }, ct);
        var i = 0;
        m.Locations = locs.Select(r =>
        {
            i++;
            return new FireNonIndustrialLocationViewModel
            {
                LocationWiseId = Lng(r, "Fire_Location_Wise_ID"),
                LocationNo = int.TryParse(Str(r, "Fire_Location"), out var no) ? no : i,
                ListedEntity = Str(r, "Fire_Listed_Entity"), CompanyCode = Str(r, "Fire_Co_Code"), InsuredName = Str(r, "Fire_Insured_Name"), Address = Str(r, "Fire_Address"),
                Occupancy = Str(r, "Fire_Occupancy"), OccupancyId = Lng(r, "Fire_DiscriptionId"),
                CountryId = Int(r, "FK_CountryID") is var cn && cn > 0 ? cn : 1, StateId = Int(r, "FK_StateID"), DistrictId = Int(r, "FK_DistrictID"), Zone = Str(r, "Fire_Zone"),
                BuildingDescription = Str(r, "Fire_Building_desc"), BuildingAmount = Dec(r, "Fire_Building_Amount"),
                PlantAndMachineryDescription = Str(r, "Fire_PlantAndMachinery_Desc"), PlantAndMachineryAmount = Dec(r, "Fire_PlantMachineryAmount", "Fire_PnMAmount"),
                StockAndProcessDescription = Str(r, "Fire_StockAndPocess_Desc"), StockAndProcessAmount = Dec(r, "Fire_StockAmount"),
                FurnitureDescription = Str(r, "Fire_Furniture_Desc"), FurnitureAmount = Dec(r, "Fire_FurnitureFFAmount"),
                OtherContentsDescription = Str(r, "Fire_Content_desc"), OtherContentsAmount = Dec(r, "Fire_Content_Amount"),
                TotalSumInsured = Dec(r, "Fire_Total_Amount", "Fire_Risk_Amount"),
                RiskRate = Dec(r, "Fire_Risk_Rate"), RiskPremium = Dec(r, "Fire_Risk_Premium"), Discount = Dec(r, "Fire_Discount_Rate"), DiscountPremium = Dec(r, "Fire_Discount_Premium"),
                AfterDiscountRate = Dec(r, "Fire_AfterDisRate"), AfterDiscountPremium = Dec(r, "Fire_AfterDis_Premium"),
                Earthquake = Bool(r, "Fire_EarthQuake"), EarthquakeAmount = Bool(r, "Fire_EarthQuake") ? Dec(r, "Fire_Total_Amount", "Fire_Risk_Amount") : 0m, EarthquakeRate = Dec(r, "Fire_EarthQuake_Rate"), EarthquakePremium = Dec(r, "Fire_EarthQuake_Premium"), EarthquakeDiscount = Dec(r, "Fire_Eq_Discount"),
                Stfi = Bool(r, "Fire_stfi"), StfiAmount = Bool(r, "Fire_stfi") ? Dec(r, "Fire_Total_Amount", "Fire_Risk_Amount") : 0m, StfiRate = Dec(r, "Fire_Stfi_Rate"), StfiPremium = Dec(r, "Fire_Stfi_Premium"), StfiDiscount = Dec(r, "Fire_Stfi_Discount"),
                Flop = Bool(r, "fire_flop_isDisc"), Agp = Dec(r, "fire_flop_agp"), Process = Str(r, "fire_flop_process") is var pr && pr != "" ? pr : "0", Period = Int(r, "fire_flop_period"),
                FlopRate = Dec(r, "fire_flop_rate"), FlopPremium = Dec(r, "fire_flop_premium"), FlopServiceTax = Dec(r, "fire_flop_serviceTax"), FlopGrossPremium = Dec(r, "fire_flop_GrossPremium"),
                NetPremium = Dec(r, "Fire_NetPremium"), FloterRate = Dec(r, "fire_Floter_rate"), FloterPremium = Dec(r, "fire_Floter_Premium"), KcLoadRate = Dec(r, "Fire_KC_LoadRate"), KcLoadPremium = Dec(r, "Fire_KC_LoadPrem"),
                GrossPremium = Dec(r, "fire_GrossPremium"), ServiceTaxRate = Dec(r, "Fire_ServiceTaxPer") is var gr && gr > 0 ? gr : 18m, ServiceTax = Dec(r, "Fire_ServiceTax"), PayablePremium = Dec(r, "Fire_PremiumPay")
            };
        }).Cast<FireNonIndustrialLocationViewModel>().ToList();
        if (m.Locations.Count > 0)
        {
            if (string.IsNullOrWhiteSpace(m.EntityName)) m.EntityName = m.Locations[0].ListedEntity;
            m.SelectedCompanyCodes = string.Join(",", m.Locations.Select(l => l.CompanyCode).Where(c => c != "").Distinct());
        }

        var hasExtra = await db.ExecuteScalarAsync<int>(new CommandDefinition($"SELECT CASE WHEN OBJECT_ID(N'[{S}].[{ExtraTable}]') IS NULL THEN 0 ELSE 1 END", cancellationToken: ct)) == 1;
        m.ExtraDescriptions = hasExtra
            ? (await RowsAsync(db, $"SELECT * FROM [{S}].[{ExtraTable}] WHERE QuotationId=@q ORDER BY 1", new { q = m.QuotationId }, ct))
                .Select(x => new FireNonIndustrialExtraDescriptionViewModel { Description = Str(x, "ExtraDesc"), Amount = Dec(x, "ExtraAmount") }).ToList()
            : new List<FireNonIndustrialExtraDescriptionViewModel>();

        m.Deductibles = (await RowsAsync(db,
            $"SELECT DeductibleID, ISNULL(Deductible,'') AS Deductible, ISNULL(Deductible_Value,'') AS Deductible_Value FROM [{S}].[{DeductibleTable}] WHERE QuoteID=@quoteId AND QuotationID=@quotationId AND Module_Name=@module ORDER BY DeductibleID",
            new { quoteId = m.QuoteId, quotationId = m.QuotationId, module = DeductibleModuleName }, ct))
            .Select(x => new FireNonIndustrialDeductibleViewModel { DeductibleId = Lng(x, "DeductibleID"), Deductible = Str(x, "Deductible"), DeductibleValue = Str(x, "Deductible_Value") }).ToList();

        var hasClaim = await db.ExecuteScalarAsync<int>(new CommandDefinition($"SELECT CASE WHEN OBJECT_ID(N'[{S}].[{ClaimTable}]') IS NULL THEN 0 ELSE 1 END", cancellationToken: ct)) == 1;
        var claimRows = hasClaim
            ? await RowsAsync(db, $"SELECT * FROM [{S}].[{ClaimTable}] WHERE QuotationId=@q ORDER BY Fire_NonIndustrial_Claim_Exp_Id", new { q = m.QuotationId }, ct)
            : new List<IDictionary<string, object>>();
        m.Claims = claimRows.Select(x => new FireNonIndustrialClaimViewModel
        {
            ClaimId = Lng(x, "Fire_NonIndustrial_Claim_Exp_Id"), CompanyName = Str(x, "Company_Name"), Year = Str(x, "Year"), LineOfBusiness = Str(x, "Line_of_Business"),
            PremiumBeforeGst = Dec(x, "Premium_bef_GST"), ClaimPaid = Dec(x, "Claim_Paid"), ClaimOutstanding = Dec(x, "Claim_Outstanding"),
            IncurredClaims = Dec(x, "Incurred_Claims"), ClaimsRatio = Dec(x, "Claims_Ratio"), Remarks = Str(x, "Remarks")
        }).ToList();
    }

    // Generate Slip: id -> name maps for the FULL add-on and clause masters, so saved ids always show as names.
    public async Task<FireNonIndustrialSlipLookups> GetSlipLookupsAsync(CancellationToken ct)
    {
        var result = new FireNonIndustrialSlipLookups();
        await using var db = Conn();
        foreach (var a in await RowsAsync(db, $"EXEC [{S}].[sp_getAll_Fire_Addon_Master]", null, ct))
        {
            var id = Str(a, "fire_AddonId").Trim(); var name = Str(a, "fire_AddonName").Trim();
            if (id != "" && name != "") result.AddonNames[id] = name;
        }
        foreach (var c in await RowsAsync(db, $"EXEC [{S}].[sp_getAll_fire_Clauses_master]", null, ct))
        {
            var id = Str(c, "fire_ClauseId").Trim(); var name = Str(c, "fire_ClauseName").Trim();
            if (id != "" && name != "") result.ClauseNames[id] = name;
        }
        return result;
    }

    public async Task<IReadOnlyList<dynamic>> ListAsync(CancellationToken ct)
    {
        await using var db = Conn();
        return (await db.QueryAsync($"SELECT h.PK_Fire_PreCalcID AS QuoteId,h.Fire_CDate AS fire_Cdate,h.fire_InsuredName,h.fire_Mobile,h.fire_EmailID,h.UniqueNumber,d.PK_Fire_CalsDetailID AS QuotationId,d.Fire_Occupancy,d.Fire_PremiumPay AS fire_PayablePremium FROM [{S}].{HeaderTable} h LEFT JOIN [{S}].{MasterTable} d ON d.FK_Fire_PreCalcID=h.PK_Fire_PreCalcID WHERE h.Fire_PreStatus=1 ORDER BY h.PK_Fire_PreCalcID DESC")).ToList();
    }
}
