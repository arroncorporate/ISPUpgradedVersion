using System.Linq;
using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using Dapper;
using IAR.MVC10.Models.IAR;
using IAR.MVC10.Services.IAR;
using Microsoft.Data.SqlClient;

namespace IAR.MVC10.Data;

public sealed class IARRepository : IIARRepository
{
    private readonly IConfiguration _configuration;

    public IARRepository(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    //private SqlConnection Connection =>
    //    new(_configuration.GetConnectionString("DefaultConnection"));

    private SqlConnection Connection =>
        new(
            _configuration.GetConnectionString("InsuranceDb")
            ?? _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "Connection string 'InsuranceDb' or 'DefaultConnection' is required."));

    public async Task BindLookupsAsync(IarPremiumCalcViewModel model, CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);

        //var entities = await db.QueryAsync<dynamic>(
        //    "SELECT ID, ListedEntity FROM  dbo.ListedEntityMaster ORDER BY ListedEntity");

        // Load all ListedEntityMaster rows, matching the legacy
        // FillListedEntityMaster() behavior. Do not filter Status.


        var entities = await db.QueryAsync<dynamic>(
            @"SELECT ID, ListedEntity
              FROM [C358413_imguru].[ListedEntityMaster]
              ORDER BY ListedEntity");

        model.Entities = new[]
        {
            new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
            {
                Value = "0",
                Text = "Select"
            }
        }
        .Concat(
            entities.Select(x => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
            {
                Value = Convert.ToString(x.ID) ?? "",
                Text = Convert.ToString(x.ListedEntity) ?? ""
            })
        )
        .ToList();

        // If the saved model contains an EntityName but not a numeric EntityId,
        // attempt to resolve the name to the correct ListedEntity ID so subsequent
        // company-code lookups can run normally (this mirrors legacy behaviour
        // where the migration dropdown could be used to restore by text).
        if ((string.IsNullOrWhiteSpace(model.EntityId) || model.EntityId == "0") &&
            !string.IsNullOrWhiteSpace(model.EntityName))
        {
            var found = model.Entities.FirstOrDefault(e =>
                string.Equals(e.Text?.Trim(), model.EntityName.Trim(), StringComparison.OrdinalIgnoreCase));
            if (found != null)
            {
                model.EntityId = found.Value ?? "0";
            }
        }

        // Also handle cases where model.EntityId contains a non-numeric value
        // (legacy stored the Entity text). Try to find by text and convert.
        if (!int.TryParse(model.EntityId, out var parsedEntity) && !string.IsNullOrWhiteSpace(model.EntityId))
        {
            var foundByValText = model.Entities.FirstOrDefault(e => string.Equals(e.Text?.Trim(), model.EntityId.Trim(), StringComparison.OrdinalIgnoreCase));
            if (foundByValText != null)
            {
                model.EntityId = foundByValText.Value ?? "0";
            }
        }

        // Match legacy FillInsuraceComapny(): same stored procedure,
        // sorted by CompanyName, with an explicit Select item.
        var companies = await db.QueryAsync<dynamic>(
            "EXEC [C358413_imguru].[SP_Get_Insurance_Company_New]");

        model.InsuranceCompanies = new[]
        {
            new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
            {
                Value = "0",
                Text = "Select"
            }
        }
        .Concat(companies.Select(x => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
        {
            Value = Convert.ToString(x.PK_CompanyID),
            Text = Convert.ToString(x.CompanyName)
        }).OrderBy(x => x.Text))
        .ToList();

        if (!int.TryParse(model.EntityId, out var selectedEntityId) || selectedEntityId <= 0)
        {
            // EntityId is the persisted ListedEntityMaster.ID.
            // Do not treat the lookup list itself as a string.
            selectedEntityId = 0;
        }

        if (selectedEntityId > 0)
        {
            var selectedEntity = model.Entities
                .FirstOrDefault(x => x.Value == selectedEntityId.ToString());

            var options = (await GetCompanyCodesAsync(selectedEntityId, ct)).ToList();

            // Restore selected company codes exactly like the legacy
            // RestoreCompanyCodesFromInsuredName() method.
            var savedNames = (model.InsuredName ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var postedCodes = (model.CompanyCodes ?? [])
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var item in options)
            {
                var companyName = System.Text.RegularExpressions.Regex
                    .Replace(item.Text ?? "", @"\s*\([^)]*\)\s*$", "")
                    .Trim();

                item.Selected =
                    savedNames.Contains(companyName) ||
                    postedCodes.Contains(item.Value);
            }

            model.CompanyCodes = options
                .Where(x => x.Selected)
                .Select(x => x.Value)
                .ToList();

            model.CompanyCodesOptions = options;
        }
        else
        {
            // If EntityId is not selected, still attempt to restore company codes
            // from the persisted Model.CompanyCodes (these may be values saved
            // as company codes strings or names). Populate CompanyCodesOptions
            // with the union of persisted codes and an empty Select option so
            // the client has items to display.
            var persisted = model.CompanyCodes ?? new List<string>();
            model.CompanyCodesOptions = new List<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem>();
            model.CompanyCodesOptions.Add(new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem { Value = "", Text = "Select" });
            foreach (var code in persisted)
            {
                model.CompanyCodesOptions.Add(new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem { Value = code, Text = code, Selected = true });
            }
        }

        var occupancies = await db.QueryAsync<dynamic>(
            "EXEC [C358413_imguru].[sp_get_All_IAR_RiskDiscription_Master]");

        model.Occupancies = occupancies
            .OrderBy(x => Convert.ToString(x.fire_description))
            .Select(x => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
            {
                Value = Convert.ToString(x.fire_descriptionId),
                Text = Convert.ToString(x.fire_description)
            }).ToList();

        var countries = await db.QueryAsync<dynamic>(
            "EXEC [dbo].[SelectCountry]");

        model.Countries = countries.Select(x => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
        {
            Value = Convert.ToString(x.PK_CountryID),
            Text = Convert.ToString(x.CountryName)
        }).ToList();

        var states = await db.QueryAsync<dynamic>(
            "EXEC [dbo].[SelectState]");

        model.States = states.Select(x => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
        {
            Value = Convert.ToString(x.PK_StateID),
            Text = Convert.ToString(x.Statename)
        }).ToList();

        if (int.TryParse(model.Locations.FirstOrDefault()?.State, out var stateId) && stateId > 0)
        {
            await LoadDistrictsAsync(model, stateId, ct);
        }

        // Preserve any addons the client posted before rebuilding the lookup list.
        var postedAddons = model.Addons ?? new List<IarAddonViewModel>();

        var addons = await db.QueryAsync<dynamic>(
            "EXEC [C358413_imguru].[sp_getAll_Fire_Addon_Master]");

        //model.Addons = addons.Select(x => new IarAddonViewModel
        //{
        //    AddonId = Convert.ToInt64(x.fire_AddonId),
        //    AddonName = Convert.ToString(x.fire_AddonName) ?? "",
        //    AddonType = Convert.ToInt64(x.fire_Addon_Type),
        //    Rate = 0,
        //    Sign = "%",
        //    Premium = 0,
        //    Amount = null,
        //    Selected = false
        //}).ToList();  HZ

        model.Addons = addons.Select(x => new IarAddonViewModel
        {
            AddonId = Convert.ToInt64(x.fire_AddonId),
            AddonName = Convert.ToString(x.fire_AddonName) ?? "",
            AddonType = Convert.ToInt64(x.fire_Addon_Type),
            Rate = 0,
            Sign = "%",
            Premium = 0,

            // Default value from Add-On Master
            Amount = Convert.ToString(x.fire_Addon_Value),

            // All Add-Ons checked by default
            Selected = true
        }).ToList();

        // If loading an existing quotation, mark addons saved in DB as selected and restore amounts.
        if (model.QuotationId > 0)
        {
            var savedAddons = await db.QueryAsync<dynamic>(
                new CommandDefinition(
                    "[C358413_imguru].[sp_get_IAR_Quotation_Addons_byQuotationId]",
                    new { quotationId = model.QuotationId },
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: ct));

            //var savedMap = savedAddons
            //    .Select(x => new { Id = Convert.ToInt64(x.IAR_AddonId), Value = Convert.ToString(x.IAR_Addon_Value) })
            //    .ToDictionary(x => x.Id, x => x.Value);

            var savedMap = savedAddons
                .Select(x => new
                {
                    Id = Convert.ToInt64(x.IAR_AddonId),
                    Value = Convert.ToString(x.IAR_Addon_Value)
                })
                .GroupBy(x => x.Id)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(x => x.Value)
                          .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))
                );


            foreach (var a in model.Addons)
            {
                if (savedMap.TryGetValue(a.AddonId, out var val))
                {
                    a.Selected = true;
                    a.Amount = string.IsNullOrWhiteSpace(val) ? null : val;
                }
                else
                {
                    // Existing quotation: an add-on that was NOT saved stays unselected.
                    // (The default "all selected" applies to a NEW quotation only.)
                    a.Selected = false;
                }
            }
        }
        //else
        //{
        //    // New quotation: reapply any posted addon values so the client UI shows amounts.
        //    //var postedMap = postedAddons
        //    //    .Where(x => x.AddonId != 0)
        //    //    .ToDictionary(x => x.AddonId, x => x);

        //    var postedMap = postedAddons
        //        .Where(x => x.AddonId != 0)
        //        .GroupBy(x => x.AddonId)
        //        .ToDictionary(
        //            g => g.Key,
        //            g => g.Last()
        //        );

        //    foreach (var a in model.Addons)
        //    {
        //        if (postedMap.TryGetValue(a.AddonId, out var posted) &&
        //            !string.IsNullOrWhiteSpace(posted.Amount))
        //        {
        //            a.Selected = true;
        //            a.Amount = posted.Amount;
        //            a.Rate = posted.Rate;
        //            a.Premium = posted.Premium;
        //        }
        //    }
        //}  HZ

        else
        {
            // New quotation: all Add-Ons are selected by default.
            // Apply posted values if available.

            var postedMap = postedAddons
                .Where(x => x.AddonId != 0)
                .GroupBy(x => x.AddonId)
                .ToDictionary(
                    g => g.Key,
                    g => g.Last()
                );

            foreach (var a in model.Addons)
            {
                a.Selected = true;

                if (postedMap.TryGetValue(a.AddonId, out var posted))
                {
                    if (!string.IsNullOrWhiteSpace(posted.Amount))
                    {
                        a.Amount = posted.Amount;
                    }

                    a.Rate = posted.Rate;
                    a.Premium = posted.Premium;
                }
            }
        }

        var clauses = await db.QueryAsync<dynamic>(
            "EXEC [C358413_imguru].[sp_getAll_fire_Clauses_master]");

        // Build clause lists and also set Selected when clause ids were saved
        model.StandardClauses = clauses
            .Where(x => Convert.ToInt64(x.fire_AddonId) == 0)
            .Select(x => new IarClauseViewModel
            {
                ClauseId = Convert.ToInt64(x.fire_ClauseId),
                ClauseName = Convert.ToString(x.fire_ClauseName) ?? "",
                AddonId = Convert.ToInt64(x.fire_AddonId)
            }).ToList();

        model.AdditionalClauses = clauses
            .Where(x => Convert.ToInt64(x.fire_AddonId) != 0)
            .Select(x => new IarClauseViewModel
            {
                ClauseId = Convert.ToInt64(x.fire_ClauseId),
                ClauseName = Convert.ToString(x.fire_ClauseName) ?? "",
                AddonId = Convert.ToInt64(x.fire_AddonId)
            }).ToList();

        // If we had saved clause ids in model.SelectedClauseIds, mark the clause Selected flags.
        if (model.SelectedClauseIds != null && model.SelectedClauseIds.Count > 0)
        {
            var set = new HashSet<string>(model.SelectedClauseIds, StringComparer.OrdinalIgnoreCase);
            foreach (var c in model.StandardClauses)
                c.Selected = set.Contains(c.ClauseId.ToString());
            foreach (var c in model.AdditionalClauses)
                c.Selected = set.Contains(c.ClauseId.ToString());
        }
    }

    public async Task<IarPremiumCalcViewModel> LoadAsync(long quotationId, long quoteId, CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);

        var q = await db.QueryFirstOrDefaultAsync<dynamic>(
            new CommandDefinition(
                "[C358413_imguru].[sp_get_IAR_Quotation_byQuotationId]",
                new { quoteId, quotationId },
                commandType: CommandType.StoredProcedure,
                cancellationToken: ct));

        var model = new IarPremiumCalcViewModel
        {
            QuotationId = quotationId,
            QuoteId = quoteId
        };

        if (q is null)
            return model;

        model.ProductId = Convert.ToInt32(q.ProductID ?? 0);
        model.UniqueNumber = Convert.ToString(q.UniqueNumber) ?? "";
        if (string.IsNullOrWhiteSpace(model.UniqueNumber))
            model.UniqueNumber = await GetExistingUniqueNumberAsync(db, quoteId, ct);
        model.EntityId = Convert.ToString(q.IAR_Entity) ?? "0";
        model.InsuredName = Convert.ToString(q.IAR_InsuredName) ?? "";
        model.InsuredAddress = Convert.ToString(q.IAR_Address) ?? "";
        model.Email = Convert.ToString(q.IAR_EmailID) ?? "";
        model.Mobile = Convert.ToString(q.IAR_Mobile) ?? "";
        model.PolicyNumber = Convert.ToString(q.IAR_previous_policy) ?? "";
        model.PolicyType = Convert.ToString(q.IAR_PolicyType) ?? "IAR/ Mega policy";
        model.InsuranceCompanyId = Convert.ToString(q.IAR_InsuranceCompany) ?? "0";
        model.InceptionDate = FormatDate(q.IAR_InceptionDate);
        model.ExpiryDate = FormatDate(q.IAR_ExpirtyDate);
        model.ProposalInception = FormatDate(q.PropPol_InceptionDate);
        model.ProposalExpiry = FormatDate(q.PropPol_ExpiryDate);
        model.SubjectMatter = Convert.ToString(q.Subject_Matter_Insured) ?? "";
        model.Coverage = Convert.ToString(q.Coverage) ?? "";
        model.SpecialConditions = Convert.ToString(q.SpecialConditions ?? q.IAR_Notes) ?? "";
        model.Notes = Convert.ToString(q.IAR_Notes) ?? "";



        var savedClauses = Convert.ToString(q.IAR_Clauses) ?? "";

        var selectedClauseIds = new List<string>();

        foreach (string clauseId in savedClauses.Split(
            new[] { ',' },
            StringSplitOptions.RemoveEmptyEntries))
        {
            string trimmedId = clauseId.Trim();

            if (!string.IsNullOrWhiteSpace(trimmedId) &&
                !selectedClauseIds.Contains(
                    trimmedId,
                    StringComparer.OrdinalIgnoreCase))
            {
                selectedClauseIds.Add(trimmedId);
            }
        }

        model.SelectedClauseIds = selectedClauseIds;

        model.Deductibles = (await db.QueryAsync<IarDeductibleViewModel>(
            new CommandDefinition(
                @"SELECT DeductibleID AS DeductibleId,
                         ISNULL(Deductible, '') AS Deductible,
                         ISNULL(Deductible_Value, '') AS DeductibleValue
                  FROM [C358413_imguru].[Fire_Deductible_Data]
                  WHERE QuoteID = @quoteId
                    AND QuotationID = @quotationId
                    AND Module_Name = @module
                  ORDER BY DeductibleID;",
                new { quoteId, quotationId, module = DeductibleModuleName },
                cancellationToken: ct))).ToList();



        model.FireRate = ToDecimal(q.IAR_Risk_rate);
        model.TotalSumInsured = ToDecimal(q.IAR_TotalSumInsured);
        model.TotalFirePremium = ToDecimal(q.IAR_Risk_premium);
        model.OdDiscount = ToDecimal(q.IAR_Discount);
        model.DiscountPremium = ToDecimal(q.IAR_Discount_premium);
        model.RateAfterDiscount = ToDecimal(q.IAR_AfterDiscount_rate);
        model.PremiumAfterDiscount = ToDecimal(q.IAR_AfterDiscount_premium);

        model.Earthquake = ToBool(q.IAR_Earthquake_isDisc, true);
        model.EqAmount = ToDecimal(q.IAR_Earthquake_amount);
        model.EqRate = ToDecimal(q.IAR_Earthquake_rate);
        model.EqPremium = ToDecimal(q.IAR_Earthquake_Premium);
        model.EqDiscount = ToDecimal(q.IAR_EQ_Discount);

        model.Stfi = ToBool(q.IAR_Stfi_isDisc, true);
        model.StfiAmount = ToDecimal(q.IAR_Stfi_Amount);
        model.StfiRate = ToDecimal(q.IAR_Stfi_rate);
        model.StfiPremium = ToDecimal(q.IAR_Stfi_premium);
        model.StfiDiscount = ToDecimal(q.IAR_Stfi_Discount);

        model.Mbp = ToBool(q.IAR_MB_isDisc, true);
        model.MbAmount = ToDecimal(q.IAR_MB_Amount);
        model.MbRate = ToDecimal(q.IAR_MB_rate);
        model.MbPremium = ToDecimal(q.IAR_MB_premium);

        model.Mbd = ToBool(q.IAR_MBD_isDisc, true);
        model.MbdAmount = ToDecimal(q.IAR_MBD_amount);
        model.MbdRate = ToDecimal(q.IAR_MBD_rate);
        model.MbdPremium = ToDecimal(q.IAR_MBD_Premium);
        model.MbdDiscount = ToDecimal(q.IAR_MBD_Discount);

        model.Flop = ToBool(q.IAR_flop_isDisc, true);
        model.FlopAmount = ToDecimal(q.IAR_flop_agp);
        model.FlopRate = ToDecimal(q.IAR_flop_rate);
        model.FlopPremium = ToDecimal(q.IAR_flop_premium);

        model.Mlop = ToBool(q.IAR_MLOP_isdisc, true);
        model.MlopAmount = ToDecimal(q.IAR_MLOP_amount);
        model.MlopRate = ToDecimal(q.IAR_MLOP_rate);
        model.MlopPremium = ToDecimal(q.IAR_MLOP_Premium);
        model.MlopDiscount = ToDecimal(q.IAR_MLOP_Discount);

        model.NetPremium = ToDecimal(q.IAR_NetPremium);
        model.ServiceTaxRate = ToDecimal(q.IAR_ServiceTax_rate);
        model.ServiceTax = ToDecimal(q.IAR_ServiceTax);
        model.KCLoadAmount = ToDecimal(q.IAR_KC_LoadPrem);
        model.PremiumPayable = ToDecimal(q.IAR_PayablePremium);

        var rows = await db.QueryAsync<IarLocationViewModel>(
            new CommandDefinition(
                @"SELECT
                    IAR_Location_Wise_ID AS LocationNo,
                    IAR_Listed_Entity AS LocationName,
                    IAR_Insured_Name AS InsuredName,
                    Address,
                    IAR_OccupancyId AS OccupancyId,
                    IAR_Occupancy AS Occupancy,
                    IAR_Country AS Country,
                    IAR_State AS State,
                    IAR_City AS District,
                    IAR_Zone AS EQZone,
                    IAR_Building_desc AS BuildingDescription,
                    ISNULL(IAR_Building_amount,0) AS BuildingAmount,
                    IAR_PlantAndMachinery_desc AS PnMDescription,
                    ISNULL(IAR_PlantAndMachinery_amount,0) AS PnMAmount,
                    IAR_Furniture_desc AS FFFDescription,
                    ISNULL(IAR_Furniture_amount,0) AS FFFAmount,
                    IAR_StockAndPocess_desc AS StockDescription,
                    ISNULL(IAR_StockAndPocess_amount,0) AS StockAmount,
                    IAR_OtherContents AS OtherDescription,
                    ISNULL(IAR_OtherContents_amount,0) AS OtherAmount,
                    IAR_MBD_desc AS MBDDescription,
                    ISNULL(IAR_MBD_amount,0) AS MBDAmount,
                    IAR_FLOP_Desc AS FLOPDescription,
                    ISNULL(IAR_flOP_amount,0) AS FLOPAmount,
                    IAR_MLOP_desc AS MLOPDescription,
                    ISNULL(IAR_MLOP_amount,0) AS MLOPAmount,
                    ISNULL(IAR_Risk_rate,0) AS FireRate,
                    ISNULL(IAR_Risk_premium,0) AS FirePremium,
                    ISNULL(IAR_Earthquake_rate,0) AS EqRate,
                    ISNULL(IAR_Earthquake_Premium,0) AS EqPremium,
                    ISNULL(IAR_Stfi_rate,0) AS StfiRate,
                    ISNULL(IAR_Stfi_premium,0) AS StfiPremium,
                    ISNULL(IAR_MBD_rate,0) AS MbdRate,
                    ISNULL(IAR_MBD_Premium,0) AS MbdPremium,
                    ISNULL(IAR_MLOP_rate,0) AS MlopRate,
                    ISNULL(IAR_MLOP_Premium,0) AS MlopPremium,
                    ISNULL(IAR_NetPremium,0) AS NetPremium
                  FROM [C358413_imguru].[IAR_Insured_Details_Location_Wise]
                  WHERE IAR_QuotationId = @quotationId
                  ORDER BY IAR_Location_Wise_ID",
                new { quotationId },
                cancellationToken: ct));

        model.Locations = rows.ToList();

        // Claim experience is part of the same legacy quotation workflow.
        var claimRows = await db.QueryAsync<IARClaimExp>(
            new CommandDefinition(
                @"SELECT
                    IAR_Claim_Exp_Id,
                    QuotationId,
                    QuoteId,
                    Company_Name,
                    Year,
                    Line_of_Business,
                    ISNULL(Premium_bef_GST,0) AS Premium_bef_GST,
                    ISNULL(Claim_Paid,0) AS Claim_Paid,
                    ISNULL(Claim_Outstanding,0) AS Claim_Outstanding,
                    ISNULL(Incurred_Claims,0) AS Incurred_Claims,
                    ISNULL(Claims_Ratio,0) AS Claims_Ratio,
                    ISNULL(Remarks,'') AS Remarks
                  FROM [C358413_imguru].[IAR_Claim_Exp]
                  WHERE QuotationId = @quotationId
                    AND QuoteId = @quoteId
                  ORDER BY Company_Name, Year",
                new { quotationId, quoteId },
                cancellationToken: ct));

        model.Claims = claimRows
            .Select(x => new IarClaimExperienceViewModel
            {
                IAR_Claim_Exp_Id = x.IAR_Claim_Exp_Id,
                CompanyName = x.Company_Name ?? "",
                Year = x.Year ?? "",
                LineOfBusiness = x.Line_of_Business ?? "",
                Premium_bef_GST = x.Premium_bef_GST ?? 0m,
                ClaimPaid = x.Claim_Paid ?? 0m,
                ClaimOutstanding = x.Claim_Outstanding ?? 0m,
                Incurred_Claims = x.Incurred_Claims ?? 0m,
                Claims_Ratio = x.Claims_Ratio ?? 0m,
                Remarks = x.Remarks ?? ""
            })
            .ToList();

        return model;
    }

    private static string GetCompanyCode(IarPremiumCalcViewModel model)
    {
        var code = model.CompanyCodes?.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))?.Trim();
        if (string.IsNullOrWhiteSpace(code)) code = model.EntityId?.Trim();
        if (string.IsNullOrWhiteSpace(code)) code = "0";
        return code.Length > 35 ? code[..35] : code;
    }

    private static async Task<string> GenerateUniqueQuoteNumberAsync(
        SqlConnection db, SqlTransaction tx, string companyCode, CancellationToken ct)
    {
        companyCode = (companyCode ?? string.Empty).Trim();
        for (var attempt = 0; attempt < 10000; attempt++)
        {
            var suffix = RandomNumberGenerator.GetInt32(0, 10000)
                .ToString("D4", CultureInfo.InvariantCulture);
            var uniqueNumber = string.Concat(
                DateTime.Now.Year.ToString(CultureInfo.InvariantCulture),
                "RE", companyCode, "IAR", suffix);

            const string tableSql = @"
SELECT TOP (1) QUOTENAME(s.name) + '.' + QUOTENAME(t.name)
FROM sys.tables t
INNER JOIN sys.schemas s ON s.schema_id = t.schema_id
INNER JOIN sys.columns u ON u.object_id = t.object_id
WHERE u.name = 'UniqueNumber'
  AND t.name LIKE '%IAR%QuotationHeader%'
ORDER BY CASE WHEN t.name = 'IAR_QuotationHeader_Master' THEN 0 ELSE 1 END, t.name;";

            var tableName = await db.ExecuteScalarAsync<string?>(
                new CommandDefinition(tableSql, transaction: tx, cancellationToken: ct));
            if (string.IsNullOrWhiteSpace(tableName))
                throw new InvalidOperationException("IAR quotation header table containing the UniqueNumber column was not found.");

            var exists = await db.ExecuteScalarAsync<int?>(new CommandDefinition(
                $"SELECT TOP (1) 1 FROM {tableName} WITH (UPDLOCK, HOLDLOCK) WHERE UniqueNumber = @UniqueNumber;",
                new { UniqueNumber = uniqueNumber }, transaction: tx, cancellationToken: ct));
            if (!exists.HasValue) return uniqueNumber;
        }
        throw new InvalidOperationException("Unable to generate an unused IAR UniqueNumber after repeated attempts.");
    }

    private static async Task<string> GetExistingUniqueNumberAsync(
        SqlConnection db, long quoteId, CancellationToken ct, SqlTransaction? tx = null)
    {
        if (quoteId <= 0) return string.Empty;
        const string metadataSql = @"
SELECT TOP (1)
       QUOTENAME(s.name) + '.' + QUOTENAME(t.name) AS TableName,
       QUOTENAME(c.name) AS QuoteColumn
FROM sys.tables t
INNER JOIN sys.schemas s ON s.schema_id = t.schema_id
INNER JOIN sys.columns u ON u.object_id = t.object_id AND u.name = 'UniqueNumber'
INNER JOIN sys.columns c ON c.object_id = t.object_id
WHERE t.name LIKE '%IAR%QuotationHeader%'
  AND c.name IN ('PK_QuoteID','PK_QuoteId','QuoteID','QuoteId')
ORDER BY CASE WHEN t.name = 'IAR_QuotationHeader_Master' THEN 0 ELSE 1 END, t.name;";
        var metadata = await db.QueryFirstOrDefaultAsync<dynamic>(
            new CommandDefinition(metadataSql, transaction: tx, cancellationToken: ct));
        if (metadata == null) return string.Empty;
        var values = (IDictionary<string, object>)metadata;
        var tableName = Convert.ToString(values["TableName"]) ?? string.Empty;
        var quoteColumn = Convert.ToString(values["QuoteColumn"]) ?? string.Empty;
        if (string.IsNullOrWhiteSpace(tableName) || string.IsNullOrWhiteSpace(quoteColumn)) return string.Empty;
        return await db.ExecuteScalarAsync<string?>(new CommandDefinition(
            $"SELECT TOP (1) UniqueNumber FROM {tableName} WHERE {quoteColumn} = @QuoteId;",
            new { QuoteId = quoteId }, transaction: tx, cancellationToken: ct)) ?? string.Empty;
    }

    public async Task<long> SaveAsync(IarPremiumCalcViewModel model, long loginId, int locationId, CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);
        var entityName = await GetEntityNameAsync(db, model.EntityId, ct);
        await using SqlTransaction tx = (SqlTransaction)await db.BeginTransactionAsync(ct);

        try
        {
            // The legacy LINQ-to-SQL call is positional. To avoid inventing
            // parameter names that are hidden by the generated DBML method,
            // execute the stored procedure positionally and capture its RETURN value.
            model.UniqueNumber = await GenerateUniqueQuoteNumberAsync(
                db, tx, GetCompanyCode(model), ct);

            var headerSql = @"
            DECLARE @ReturnValue BIGINT;
            EXEC @ReturnValue = [C358413_imguru].[sp_insert_IAR_QuotationHeader_Master]
                @p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9,@p10,
                @p11,@p12,@p13,@p14,@p15,@p16,@p17,@p18,@p19,@p20,@p21;
            SELECT @ReturnValue;";

            var headerParams = new DynamicParameters();
            headerParams.Add("@p1", DateTime.Now);
            headerParams.Add("@p2", "Corporate");
            headerParams.Add("@p3", entityName);
            headerParams.Add("@p4", model.InsuredName);
            headerParams.Add("@p5", DateTime.Now);
            headerParams.Add("@p6", model.InsuredAddress);
            headerParams.Add("@p7", "ARRON INSURANCE");
            headerParams.Add("@p8", "Select Plant");
            headerParams.Add("@p9", "");
            headerParams.Add("@p10", DateTime.Now);
            headerParams.Add("@p11", loginId);
            headerParams.Add("@p12", true);
            headerParams.Add("@p13", model.Mobile);
            headerParams.Add("@p14", model.Email);
            headerParams.Add("@p15", 0L);
            headerParams.Add("@p16", 0L);
            headerParams.Add("@p17", 0);
            headerParams.Add("@p18", model.ProductId);
            headerParams.Add("@p19", "");
            headerParams.Add("@p20", locationId);
            headerParams.Add("@p21", model.UniqueNumber);

            var quoteId = await db.ExecuteScalarAsync<long>(
                new CommandDefinition(
                    headerSql,
                    headerParams,
                    transaction: tx,
                    cancellationToken: ct));

            var quotationId = await InsertQuotationMasterAsync(
                db, tx, model, quoteId, locationId, ct);

            await ReplaceLocationsAsync(db, tx, model, quotationId, quoteId, ct);
            await ReplaceAddonsAsync(db, tx, model, quotationId, ct);
            await ReplaceClaimsAsync(db, tx, model, quotationId, quoteId, ct);
            await SaveDeductiblesAsync(db, tx, model, quoteId, quotationId, ct);

            await tx.CommitAsync(ct);
            model.QuoteId = quoteId;
            model.QuotationId = quotationId;
            return quotationId;
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    public async Task<long> UpdateAsync(IarPremiumCalcViewModel model, long quoteId, long quotationId, long loginId, int locationId, CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);

        // Resolve the selected ListedEntityMaster name before opening the
        // transaction. This avoids executing a non-transactional command
        // on a connection that already has an active local transaction.
        var entityName = await GetEntityNameAsync(db, model.EntityId, ct);

        await using SqlTransaction tx = (SqlTransaction)await db.BeginTransactionAsync(ct);

        try
        {
            //if (string.IsNullOrWhiteSpace(model.UniqueNumber))
            //    model.UniqueNumber = await GetExistingUniqueNumberAsync(db, quoteId, ct, tx);


            if (string.IsNullOrWhiteSpace(model.UniqueNumber))
            {
                model.UniqueNumber = await GetExistingUniqueNumberAsync(
                    db, quoteId, ct, tx);
            }

            // Existing quotation mein bhi UniqueNumber missing ho,
            // toh fresh unique number generate karein.
            if (string.IsNullOrWhiteSpace(model.UniqueNumber))
            {
                model.UniqueNumber = await GenerateUniqueQuoteNumberAsync(
                    db, tx, GetCompanyCode(model), ct);
            }


            // Same positional order as the legacy generated DBML call, with
            // UniqueNumber appended as the new final SP parameter.
            var headerUpdateSql = @"
EXEC [C358413_imguru].[sp_update_IAR_QuotationHeader_Master]
    @p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9,@p10,
    @p11,@p12,@p13,@p14,@p15,@p16,@p17,@p18,@p19,@p20;";

            var updateParams = new DynamicParameters();
            updateParams.Add("@p1", quoteId);
            updateParams.Add("@p2", "Corporate");
            updateParams.Add("@p3", entityName);
            updateParams.Add("@p4", model.InsuredName);
            updateParams.Add("@p5", DateTime.Now);
            updateParams.Add("@p6", model.InsuredAddress);
            updateParams.Add("@p7", "ARRON INSURANCE");
            updateParams.Add("@p8", "Select Plant");
            updateParams.Add("@p9", "");
            updateParams.Add("@p10", DateTime.Now);
            updateParams.Add("@p11", loginId);
            updateParams.Add("@p12", true);
            updateParams.Add("@p13", model.Mobile);
            updateParams.Add("@p14", model.Email);
            updateParams.Add("@p15", 0L);
            updateParams.Add("@p16", 0L);
            updateParams.Add("@p17", 0);
            updateParams.Add("@p18", model.ProductId);
            updateParams.Add("@p19", "");
            updateParams.Add("@p20", model.UniqueNumber ?? string.Empty);
            await db.ExecuteAsync(new CommandDefinition(
                headerUpdateSql, updateParams, transaction: tx, cancellationToken: ct));

            await db.ExecuteAsync(
                new CommandDefinition(
                    "[C358413_imguru].[sp_delete_IAR_Quotation_Addon_byQuotationId]",
                    new { quotationId },
                    transaction: tx,
                    commandType: CommandType.StoredProcedure,
                    cancellationToken: ct));

            await ReplaceQuotationMasterAsync(db, tx, model, quotationId, quoteId, ct);
            await ReplaceLocationsAsync(db, tx, model, quotationId, quoteId, ct);
            await ReplaceAddonsAsync(db, tx, model, quotationId, ct);
            await ReplaceClaimsAsync(db, tx, model, quotationId, quoteId, ct);
            await SaveDeductiblesAsync(db, tx, model, quoteId, quotationId, ct);

            await tx.CommitAsync(ct);
            return quotationId;
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    private static async Task<long> InsertQuotationMasterAsync(
        SqlConnection db, SqlTransaction tx, IarPremiumCalcViewModel m,
        long quoteId, int locationId, CancellationToken ct)
    {
        var p = BuildQuotationParameters(m, quoteId, locationId, quotationId: null);
        //p.Add("@ReturnVal", dbType: DbType.Int64, direction: ParameterDirection.ReturnValue);
        p.Add("@ReturnVal", dbType: DbType.Int32, direction: ParameterDirection.ReturnValue);

        await db.ExecuteAsync(new CommandDefinition(
            "[C358413_imguru].[sp_insert_IAR_Quotation_master]",
            p, transaction: tx, commandType: CommandType.StoredProcedure,
            cancellationToken: ct));

        //  return p.Get<long>("@ReturnVal");
        return p.Get<int>("@ReturnVal");
    }

    private static async Task ReplaceQuotationMasterAsync(
        SqlConnection db, SqlTransaction tx, IarPremiumCalcViewModel m,
        long quotationId, long quoteId, CancellationToken ct)
    {
        var p = BuildQuotationParameters(m, quoteId, 0, quotationId);
        await db.ExecuteAsync(new CommandDefinition(
            "[C358413_imguru].[sp_update_IAR_Quotation_master]",
            p, transaction: tx, commandType: CommandType.StoredProcedure,
            cancellationToken: ct));
    }

    private static DynamicParameters BuildQuotationParameters(
        IarPremiumCalcViewModel m, long quoteId, int locationId, long? quotationId)
    {
        var last = m.Locations.LastOrDefault();

        var p = new DynamicParameters();
        if (quotationId.HasValue) p.Add("@quotationId", quotationId.Value);
        p.Add("@IAR_QuoteId", quoteId);
        p.Add("@IAR_Cdate", DateTime.Now);
        p.Add("@IAR_PolicyType", m.PolicyType);
        p.Add("@IAR_Occupancy", last?.Occupancy);
        p.Add("@IAR_ExpiringInsurer_Details", "test");
        p.Add("@IAR_Financier_Details", "test");
        p.Add("@IAR_OccupancyId", long.TryParse(last?.OccupancyId, out var occ) ? occ : 0);
        p.Add("@IAR_previous_policy", m.PolicyNumber);
        p.Add("@IAR_previous_policy_Date", DateTime.Now);
        p.Add("@IAR_Hypotication", "");
        p.Add("@IAR_InceptionDate", ParseDate(m.InceptionDate));
        p.Add("@IAR_ExpirtyDate", ParseDate(m.ExpiryDate));
        p.Add("@IAR_ShortPeriodInsurance", 0);
        p.Add("@IAR_Country", 1);
        p.Add("@IAR_State", int.TryParse(last?.State, out var state) ? state : 0);
        p.Add("@IAR_City", int.TryParse(last?.District, out var city) ? city : 0);
        p.Add("@IAR_Zone", last?.EQZone);
        p.Add("@IAR_InsuranceCompany", long.TryParse(m.InsuranceCompanyId, out var ins) ? ins : 0);

        p.Add("@IAR_Building_desc", last?.BuildingDescription ?? "");
        p.Add("@IAR_Building_amount", last?.BuildingAmount ?? 0);
        p.Add("@IAR_PlantAndMachinery_desc", last?.PnMDescription ?? "");
        p.Add("@IAR_PlantAndMachinery_amount", last?.PnMAmount ?? 0);
        p.Add("@IAR_StockAndPocess_desc", last?.StockDescription ?? "");
        p.Add("@IAR_StockAndPocess_amount", last?.StockAmount ?? 0);
        p.Add("@IAR_Furniture_desc", last?.FFFDescription ?? "");
        p.Add("@IAR_Furniture_amount", last?.FFFAmount ?? 0);
        p.Add("@IAR_OtherContents", last?.OtherDescription ?? "");
        p.Add("@IAR_OtherContents_amount", last?.OtherAmount ?? 0);
        p.Add("@IAR_MBD_desc", last?.MBDDescription ?? "");
        p.Add("@IAR_MBD_amount", last?.MBDAmount ?? 0);
        p.Add("@IAR_MLOP_desc", last?.MLOPDescription ?? "");
        p.Add("@IAR_MLOP_amount", last?.MLOPAmount ?? 0);

        p.Add("@IAR_TotalSumInsured", m.TotalSumInsured);
        p.Add("@IAR_Risk_rate", m.FireRate);
        p.Add("@IAR_Risk_premium", m.TotalFirePremium);
        p.Add("@IAR_Discount", m.OdDiscount);
        p.Add("@IAR_Discount_premium", m.DiscountPremium);
        p.Add("@IAR_AfterDiscount_rate", m.RateAfterDiscount);
        p.Add("@IAR_AfterDiscount_premium", m.PremiumAfterDiscount);

        p.Add("@IAR_Earthquake_isDisc", m.Earthquake);
        p.Add("@IAR_Earthquake_amount", m.EqAmount);
        p.Add("@IAR_Earthquake_rate", m.EqRate);
        p.Add("@IAR_Earthquake_Premium", m.EqPremium);

        p.Add("@IAR_Stfi_isDisc", m.Stfi);
        p.Add("@IAR_Stfi_Amount", m.StfiAmount);
        p.Add("@IAR_Stfi_rate", m.StfiRate);
        p.Add("@IAR_Stfi_premium", m.StfiPremium);

        p.Add("@IAR_MB_isDisc", m.Mbp);
        p.Add("@IAR_MB_Amount", m.MbAmount);
        p.Add("@IAR_MB_rate", m.MbRate);
        p.Add("@IAR_MB_premium", m.MbPremium);

        p.Add("@IAR_MBD_isDisc", m.Mbd);
        p.Add("@IAR_MBD_rate", m.MbdRate);
        p.Add("@IAR_MBD_premium", m.MbdPremium);

        p.Add("@IAR_MLOP_isdisc", m.Mlop);
        p.Add("@IAR_MLOP_rate", m.MlopRate);
        p.Add("@IAR_MLOP_premium", m.MlopPremium);

        p.Add("@IAR_flop_isDisc", m.Flop);
        p.Add("@IAR_flop_agp", m.FlopAmount);
        p.Add("@IAR_flop_process", null, DbType.String, size: 20);
        p.Add("@IAR_flop_period", null, DbType.Int32);
        p.Add("@IAR_flop_serviceTax", null, DbType.Decimal);
        p.Add("@IAR_flop_GrossPremium", null, DbType.Decimal);
        p.Add("@IAR_flop_rate", m.FlopRate);
        p.Add("@IAR_flop_premium", m.FlopPremium);

        p.Add("@IAR_NetPremium", m.NetPremium);
        p.Add("@IAR_ServiceTax_rate", m.ServiceTaxRate);
        p.Add("@IAR_ServiceTax", m.ServiceTax);
        p.Add("@IAR_KC_LoadRate", 4.00m);
        p.Add("@IAR_KC_LoadPrem", m.KCLoadAmount);
        p.Add("@IAR_PayablePremium", m.PremiumPayable);
        p.Add("@IAR_Short_Rate_Premium", 0m);
        p.Add("@IAR_Short_Rate_GST_Premium", 0m);
        p.Add("@IAR_sortPeriodPremium", 0m);
        p.Add("@IAR_Clauses", string.Join(",", m.SelectedClauseIds));
        //p.Add("@IAR_Status", "New");
        //p.Add("@Renew_Status", false);
        //p.Add("@Renew_Date", DBNull.Value);
        //p.Add("@FK_LocationID", locationId);
        p.Add("@IAR_Status", true);
        if (quotationId.HasValue)
        {
            p.Add("@Generate_Slip_Status", "");
        }
        else
        {
            p.Add("@Renew_Status", false);
            p.Add("@Renew_Date", new DateTime(1800, 1, 1));
            p.Add("@FK_LocationID", locationId);
        }

        p.Add("@IAR_SumInsuredSlab", m.SumInsuredSlab);
        p.Add("@IAR_CoverageDetails", m.CoverageDetails);
        p.Add("@IAR_EQ_Discount", m.EqDiscount);
        p.Add("@IAR_Stfi_Discount", m.StfiDiscount);
        p.Add("@IAR_MBD_Discount", m.MbdDiscount);
        p.Add("@IAR_MLOP_Discount", m.MlopDiscount);
        p.Add("@IAR_FLOP_Desc", last?.FLOPDescription ?? "");
        p.Add("@PrevPolFrom", null, DbType.DateTime);
        p.Add("@PrevPolTo", null, DbType.DateTime);
        p.Add("@PropPolFrom", null, DbType.DateTime);
        p.Add("@PropPolTo", null, DbType.DateTime);
        p.Add("@PropPol_InceptionDate", ParseDate(m.ProposalInception));
        p.Add("@PropPol_ExpiryDate", ParseDate(m.ProposalExpiry));
        p.Add("@Subject_Matter_Insured", m.SubjectMatter);
        p.Add("@Coverage", m.Coverage);
        p.Add("@SpecialConditions", m.SpecialConditions);
        p.Add("@IAR_Notes", m.Notes);

        return p;
    }

    private static async Task ReplaceLocationsAsync(
        SqlConnection db, SqlTransaction tx, IarPremiumCalcViewModel m,
        long quotationId, long quoteId, CancellationToken ct)
    {
        await db.ExecuteAsync(new CommandDefinition(
           @"DELETE FROM [C358413_imguru].[IAR_Insured_Details_Location_Wise]
              WHERE IAR_QuotationId = @quotationId",
            new { quotationId }, transaction: tx, cancellationToken: ct));

        const string sql = @"
INSERT INTO [C358413_imguru].[IAR_Insured_Details_Location_Wise]
(
 IAR_QuotationId,IAR_QuoteId,IAR_Location,IAR_Listed_Entity,IAR_Insured_Name,
 IAR_InsuranceCompany,Address,IAR_Occupancy,IAR_OccupancyId,IAR_Country,
 IAR_State,IAR_City,IAR_Zone,IAR_Building_desc,IAR_Building_amount,
 IAR_PlantAndMachinery_desc,IAR_PlantAndMachinery_amount,
 IAR_StockAndPocess_desc,IAR_StockAndPocess_amount,
 IAR_Furniture_desc,IAR_Furniture_amount,IAR_OtherContents,IAR_OtherContents_amount,
 IAR_MBD_desc,IAR_MBD_amount,IAR_FLOP_Desc,IAR_flOP_amount,
 IAR_MLOP_desc,IAR_MLOP_amount,IAR_TotalSumInsured,IAR_Risk_rate,IAR_Risk_premium,
 IAR_Earthquake_rate,IAR_Earthquake_Premium,IAR_Stfi_rate,IAR_Stfi_premium,
 IAR_MBD_rate,IAR_MBD_Premium,IAR_MLOP_rate,IAR_MLOP_Premium,IAR_NetPremium
)
VALUES
(
 @QuotationId,@QuoteId,@Location,@ListedEntity,@InsuredName,@InsuranceCompany,
 @Address,@Occupancy,@OccupancyId,@Country,@State,@City,@Zone,@BuildingDescription,
 @BuildingAmount,@PnMDescription,@PnMAmount,@StockDescription,@StockAmount,
 @FFFDescription,@FFFAmount,@OtherDescription,@OtherAmount,@MBDDescription,
 @MBDAmount,@FLOPDescription,@FLOPAmount,@MLOPDescription,@MLOPAmount,
 @TotalSumInsured,@FireRate,@FirePremium,@EqRate,@EqPremium,@StfiRate,@StfiPremium,
 @MbdRate,@MbdPremium,@MlopRate,@MlopPremium,@NetPremium
)";

        foreach (var x in m.Locations)
        {
            await db.ExecuteAsync(new CommandDefinition(sql, new
            {
                QuotationId = quotationId,
                QuoteId = quoteId,
                Location = x.LocationNo.ToString(),
                ListedEntity = x.LocationName,
                InsuredName = x.InsuredName,
                InsuranceCompany = long.TryParse(m.InsuranceCompanyId, out var ic) ? ic : 0,
                x.Address,
                x.Occupancy,
                OccupancyId = long.TryParse(x.OccupancyId, out var oi) ? oi : 0,
                Country = int.TryParse(x.Country, out var country) ? country : 1,
                State = int.TryParse(x.State, out var state) ? state : 0,
                City = int.TryParse(x.District, out var city) ? city : 0,
                Zone = x.EQZone,
                x.BuildingDescription,
                x.BuildingAmount,
                x.PnMDescription,
                x.PnMAmount,
                x.StockDescription,
                x.StockAmount,
                x.FFFDescription,
                x.FFFAmount,
                x.OtherDescription,
                x.OtherAmount,
                x.MBDDescription,
                x.MBDAmount,
                x.FLOPDescription,
                FLOPAmount = x.FLOPAmount,
                x.MLOPDescription,
                MLOPAmount = x.MLOPAmount,
                x.TotalSumInsured,
                x.FireRate,
                x.FirePremium,
                x.EqRate,
                x.EqPremium,
                x.StfiRate,
                x.StfiPremium,
                x.MbdRate,
                x.MbdPremium,
                x.MlopRate,
                x.MlopPremium,
                x.NetPremium
            }, transaction: tx, cancellationToken: ct));
        }
    }

    // Module_Name stored in Fire_Deductible_Data for this page.
    private const string DeductibleModuleName = "IAR";

    // Inserts new rows, updates existing rows (matched by DeductibleID) and
    // deletes rows the user removed. Skipped entirely when the request did not
    // carry deductibles (Deductibles == null), so nothing is wiped by mistake.
    private static async Task SaveDeductiblesAsync(
        SqlConnection db, SqlTransaction tx, IarPremiumCalcViewModel m,
        long quoteId, long quotationId, CancellationToken ct)
    {
        if (m.Deductibles is null)
            return;

        var posted = m.Deductibles
            .Select(x => new IarDeductibleViewModel
            {
                DeductibleId = x.DeductibleId,
                Deductible = (x.Deductible ?? "").Trim(),
                DeductibleValue = (x.DeductibleValue ?? "").Trim()
            })
            .Where(x => x.Deductible.Length > 0 || x.DeductibleValue.Length > 0)
            .ToList();

        var existingIds = (await db.QueryAsync<long>(new CommandDefinition(
            @"SELECT DeductibleID FROM [C358413_imguru].[Fire_Deductible_Data]
              WHERE QuoteID = @quoteId AND QuotationID = @quotationId AND Module_Name = @module;",
            new { quoteId, quotationId, module = DeductibleModuleName },
            transaction: tx, cancellationToken: ct))).ToHashSet();

        var keepIds = new HashSet<long>();

        foreach (var d in posted)
        {
            if (d.DeductibleId > 0 && existingIds.Contains(d.DeductibleId) && keepIds.Add(d.DeductibleId))
            {
                await db.ExecuteAsync(new CommandDefinition(
                    @"UPDATE [C358413_imguru].[Fire_Deductible_Data]
                      SET Deductible = @Deductible, Deductible_Value = @DeductibleValue
                      WHERE DeductibleID = @DeductibleId
                        AND QuoteID = @quoteId AND QuotationID = @quotationId
                        AND Module_Name = @module;",
                    new { d.Deductible, d.DeductibleValue, d.DeductibleId, quoteId, quotationId, module = DeductibleModuleName },
                    transaction: tx, cancellationToken: ct));
            }
            else
            {
                d.DeductibleId = await db.ExecuteScalarAsync<long>(new CommandDefinition(
                    @"INSERT INTO [C358413_imguru].[Fire_Deductible_Data]
                        (QuoteID, QuotationID, Deductible, Deductible_Value, Module_Name)
                      VALUES (@quoteId, @quotationId, @Deductible, @DeductibleValue, @module);
                      SELECT CAST(SCOPE_IDENTITY() AS BIGINT);",
                    new { quoteId, quotationId, d.Deductible, d.DeductibleValue, module = DeductibleModuleName },
                    transaction: tx, cancellationToken: ct));
                keepIds.Add(d.DeductibleId);
            }
        }

        foreach (var staleId in existingIds.Where(id => !keepIds.Contains(id)))
        {
            await db.ExecuteAsync(new CommandDefinition(
                @"DELETE FROM [C358413_imguru].[Fire_Deductible_Data]
                  WHERE DeductibleID = @staleId
                    AND QuoteID = @quoteId AND QuotationID = @quotationId
                    AND Module_Name = @module;",
                new { staleId, quoteId, quotationId, module = DeductibleModuleName },
                transaction: tx, cancellationToken: ct));
        }

        m.Deductibles = posted;
    }

    private static async Task ReplaceAddonsAsync(
        SqlConnection db, SqlTransaction tx, IarPremiumCalcViewModel m,
        long quotationId, CancellationToken ct)
    {
        //foreach (var a in m.Addons.Where(x => x.Selected))
        //{
        //    await db.ExecuteAsync(new CommandDefinition(
        //        "[C358413_imguru].[sp_insert_IAR_Quotation_Addon_master]",
        //        new
        //        {
        //            QuotationId = quotationId,
        //            AddonId = a.AddonId,
        //            AddonType = a.AddonType,
        //            Cdate = DateTime.Now,
        //            UserId = 0,
        //            Rate = a.Rate,
        //            Premium = a.Premium,
        //            Value = a.Amount
        //        },
        //        transaction: tx,
        //        commandType: CommandType.StoredProcedure,
        //        cancellationToken: ct));
        //}

        foreach (var a in m.Addons.Where(x => x.Selected))
        {
            await ExecSpByPositionAsync(db, tx,
                "[C358413_imguru].[sp_insert_IAR_Quotation_Addon_master]", ct,
                quotationId, a.AddonId, a.AddonType, DateTime.Now, 0L, 0m, 0m,
                string.IsNullOrWhiteSpace(a.Amount) ? null : a.Amount.Trim());
        }
    }


    private static async Task ExecSpByPositionAsync(
    SqlConnection db, SqlTransaction tx, string procedure, CancellationToken ct,
    params object?[] values)
    {
        var names = (await db.QueryAsync<string>(new CommandDefinition(
            "SELECT name FROM sys.parameters WHERE object_id = OBJECT_ID(@procedure) ORDER BY parameter_id",
            new { procedure }, transaction: tx, cancellationToken: ct))).ToList();

        var parameters = new DynamicParameters();
        for (var i = 0; i < names.Count && i < values.Length; i++)
            parameters.Add(names[i], values[i]);

        await db.ExecuteAsync(new CommandDefinition(
            procedure, parameters, transaction: tx,
            commandType: CommandType.StoredProcedure, cancellationToken: ct));
    }

    private static async Task<string> GetEntityNameAsync(
        SqlConnection db,
        string entityId,
        CancellationToken ct)
    {
        if (!long.TryParse(entityId, out var id) || id <= 0)
            return "";

        return await db.QueryFirstOrDefaultAsync<string>(
            new CommandDefinition(
                @"SELECT TOP 1 ListedEntity
                  FROM [C358413_imguru].[ListedEntityMaster]
                  WHERE ID = @id",
                new { id },
                cancellationToken: ct)) ?? "";
    }

    public async Task<IReadOnlyList<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem>> GetCompanyCodesAsync(
        int entityId, CancellationToken ct)
    {
        if (entityId <= 0)
            return Array.Empty<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem>();

        await using var db = Connection;
        await db.OpenAsync(ct);

        var rows = await db.QueryAsync<dynamic>(
            new CommandDefinition(
                @"SELECT EntityName, CoCode
                  FROM [C358413_imguru].[EntityMigrationMaster]
                  WHERE ListedEntityId = @entityId
                  ORDER BY EntityName",
                new { entityId },
                cancellationToken: ct));

        return rows.Select(x => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
        {
            Value = Convert.ToString(x.CoCode),
            Text = $"{Convert.ToString(x.EntityName)} ({Convert.ToString(x.CoCode)})"
        }).ToList();
    }

    public async Task<IarPremiumCalcViewModel> PreparePostbackModelAsync(
        IarPremiumCalcViewModel model, CancellationToken ct)
    {
        var postedAddons = model.Addons ?? [];
        var postedSelectedClauses = model.SelectedClauseIds ?? [];
        var postedCompanyCodes = model.CompanyCodes ?? [];

        await BindLookupsAsync(model, ct);

        // Re-apply client selections after lookup lists are rebuilt.
        var addonById = postedAddons
            .ToDictionary(x => x.AddonId, x => x);

        foreach (var addon in model.Addons)
        {
            if (addonById.TryGetValue(addon.AddonId, out var posted))
            {
                addon.Selected = posted.Selected;
                addon.Amount = posted.Amount;
                addon.Rate = posted.Rate;
                addon.Premium = posted.Premium;
            }
        }

        var selectedClauses = postedSelectedClauses.ToHashSet();
        foreach (var clause in model.StandardClauses.Concat(model.AdditionalClauses))
            clause.Selected = selectedClauses.Contains(clause.ClauseId.ToString());

        model.SelectedClauseIds = postedSelectedClauses;
        model.CompanyCodes = postedCompanyCodes;

        // Entity selection is represented only by EntityId.
        // The dropdown options remain in model.Entities.
        if (!int.TryParse(model.EntityId, out var entityId) || entityId <= 0)
            model.EntityId = "0";

        if (model.CompanyCodes.Count == 0 &&
            !string.IsNullOrWhiteSpace(model.InsuredName) &&
            int.TryParse(model.EntityId, out var selectedEntityId) &&
            selectedEntityId > 0)
        {
            var options = model.CompanyCodesOptions.ToList();
            var names = model.InsuredName
                .Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            model.CompanyCodes = options
                .Where(x =>
                {
                    var name = System.Text.RegularExpressions.Regex
                        .Replace(x.Text ?? "", @"\s*\([^)]*\)\s*$", "")
                        .Trim();
                    return names.Contains(name);
                })
                .Select(x => x.Value)
                .ToList();
        }

        return model;
    }

    private static async Task ReplaceClaimsAsync(
        SqlConnection db, SqlTransaction tx, IarPremiumCalcViewModel model,
        long quotationId, long quoteId, CancellationToken ct)
    {
        await db.ExecuteAsync(new CommandDefinition(
            @"DELETE FROM [C358413_imguru].[IAR_Claim_Exp]
              WHERE QuotationId = @quotationId
                AND QuoteId = @quoteId",
            new { quotationId, quoteId },
            transaction: tx,
            cancellationToken: ct));

        if (model.Claims is null || model.Claims.Count == 0)
            return;

        const string sql = @"
INSERT INTO [C358413_imguru].[IAR_Claim_Exp]
(
    QuotationId,
    QuoteId,
    Company_Name,
    Line_of_Business,
    Year,
    Premium_bef_GST,
    Claim_Paid,
    Claim_Outstanding,
    Incurred_Claims,
    Claims_Ratio,
    Remarks
)
VALUES
(
    @QuotationId,
    @QuoteId,
    @CompanyName,
    @LineOfBusiness,
    @Year,
    @Premium,
    @ClaimPaid,
    @ClaimOutstanding,
    @Incurred,
    @Ratio,
    @Remarks
)";

        foreach (var claim in model.Claims)
        {
            if (string.IsNullOrWhiteSpace(claim.CompanyName) ||
                string.IsNullOrWhiteSpace(claim.Year))
                continue;

            var premium = claim.Premium_bef_GST;
            var paid = claim.ClaimPaid;
            var outstanding = claim.ClaimOutstanding;

            // Match legacy server-side calculation.
            var incurred = paid + outstanding;
            var ratio = premium > 0
                ? Math.Round((incurred / premium) * 100m, 2)
                : 0m;

            await db.ExecuteAsync(new CommandDefinition(
                sql,
                new
                {
                    QuotationId = quotationId,
                    QuoteId = quoteId,
                    CompanyName = claim.CompanyName,
                    LineOfBusiness = claim.LineOfBusiness ?? "",
                    Year = claim.Year,
                    Premium = premium,
                    ClaimPaid = paid,
                    ClaimOutstanding = outstanding,
                    Incurred = incurred,
                    Ratio = ratio,
                    Remarks = claim.Remarks ?? ""
                },
                transaction: tx,
                cancellationToken: ct));
        }
    }

    // Legacy LINQ-to-SQL passed stored-procedure arguments by position.
    // This reads the real parameter names from SQL Server and fills them in order.
    private static async Task<IEnumerable<dynamic>> QuerySpByPositionAsync(
        SqlConnection db, string procedure, CancellationToken ct, params object[] values)
    {
        var names = (await db.QueryAsync<string>(new CommandDefinition(
            "SELECT name FROM sys.parameters WHERE object_id = OBJECT_ID(@procedure) ORDER BY parameter_id",
            new { procedure },
            cancellationToken: ct))).ToList();

        var parameters = new DynamicParameters();
        for (var i = 0; i < names.Count && i < values.Length; i++)
            parameters.Add(names[i], values[i]);

        return await db.QueryAsync<dynamic>(new CommandDefinition(
            procedure,
            parameters,
            commandType: CommandType.StoredProcedure,
            cancellationToken: ct));
    }
    public async Task<object> GetLocationRatesAsync(
        string occupancyId, string inceptionDate, int countryId, int stateId,
        int districtId, CancellationToken ct)
    {
        await using var db = Connection;
        await db.OpenAsync(ct);

        var fire = (await QuerySpByPositionAsync(db,
        "[C358413_imguru].[sp_get_Fire_Industrial_RiskDiscription_byDescription]",
        ct, occupancyId)).FirstOrDefault();

        var iar = (await QuerySpByPositionAsync(db,
            "[C358413_imguru].[sp_get_IAR_Risk_Master_RiskDiscription_byId]",
            ct, 1)).FirstOrDefault();

        var zone = (await QuerySpByPositionAsync(db,
            "[C358413_imguru].[sp_get_fireZone]",
            ct, countryId, stateId, districtId)).FirstOrDefault();

        var eqRows = await db.QueryAsync<dynamic>(
            new CommandDefinition(
                "[C358413_imguru].[SP_Get_Fire_EarthQuakeRate_Master]",
                commandType: CommandType.StoredProcedure,
                cancellationToken: ct));

        var serviceTaxRows = await db.QueryAsync<dynamic>(
            new CommandDefinition(
                "[C358413_imguru].[SP_Get_ServiceTax_master]",
                commandType: CommandType.StoredProcedure,
                cancellationToken: ct));

        DateTime? effectiveDate = ParseDate(inceptionDate);

        decimal serviceTax = serviceTaxRows
            //.Where(x => effectiveDate.HasValue &&
            //            DateTime.TryParse(Convert.ToString(x.ApplicableFrom_Date), out var d) &&
            //            d <= effectiveDate.Value)

            .OrderByDescending(x => DateTime.Parse(Convert.ToString(x.ApplicableFrom_Date)))
            .Select(x => ToDecimal(x.ServiceTaxPer))
            .FirstOrDefault();

        //var eq = eqRows
        //    .Where(x => effectiveDate.HasValue &&
        //                DateTime.TryParse(Convert.ToString(x.Fire_ApplicableDate), out var d) &&
        //                d <= effectiveDate.Value)
        //    .OrderByDescending(x => DateTime.Parse(Convert.ToString(x.Fire_ApplicableDate)))
        //    .FirstOrDefault();

        var eq = eqRows
    .Where(x => effectiveDate.HasValue &&
                x.Fire_ApplicableDate <= effectiveDate.Value)
    .OrderByDescending(x => x.Fire_ApplicableDate)
    .FirstOrDefault();

        var zoneName = Convert.ToString(zone?.fire_zoneName) ?? "";

        decimal eqRate = zoneName switch
        {
            "I" => ToDecimal(eq?.Fire_Zone1Rate),
            "II" => ToDecimal(eq?.Fire_Zone2Rate),
            "III" => ToDecimal(eq?.Fire_Zone3Rate),
            "IV" => ToDecimal(eq?.Fire_Zone4Rate),
            _ => 0m
        };

        return new
        {
            zone = zoneName,
            fireRate = ToDecimal(fire?.fire_BuildingRate),
            stfiRate = ToDecimal(iar?.IAR_StfiRate),
            mbdRate = ToDecimal(iar?.IAR_MBD_rate),
            mlopRate = ToDecimal(iar?.IAR_MLOP_rate),
            eqRate = Math.Round(eqRate, 2),
            serviceTaxRate = serviceTax
        };
    }

    public async Task LoadDistrictsAsync(IarPremiumCalcViewModel model, int stateId, CancellationToken ct)
    {
        await using var db = Connection;
        var rows = await db.QueryAsync<dynamic>(
            new CommandDefinition(
                "[C358413_imguru].[sp_get_District_byStateId]",
                new { FK_StateId = stateId },
                commandType: CommandType.StoredProcedure,
                cancellationToken: ct));

        model.Districts = rows.Select(x => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
        {
            Value = Convert.ToString(x.PK_DistrictId),
            Text = Convert.ToString(x.DistrictName)
        }).ToList();
    }

    private static decimal ToDecimal(object? value) =>
        value is null || value is DBNull ? 0m :
        decimal.TryParse(Convert.ToString(value), out var d) ? d : 0m;

    private static bool ToBool(object? value, bool fallback) =>
        value is null || value is DBNull ? fallback :
        bool.TryParse(Convert.ToString(value), out var b) ? b : fallback;

    private static DateTime? ParseDate(string value)
    {
        if (DateTime.TryParseExact(value, "dd/MM/yyyy",
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out var d))
            return d;
        return DateTime.TryParse(value, out d) ? d : null;
    }

    private static string FormatDate(object? value)
    {
        if (value is null || value is DBNull) return "";
        return Convert.ToDateTime(value).ToString("dd/MM/yyyy");
    }
}