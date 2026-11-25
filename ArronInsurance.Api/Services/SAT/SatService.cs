using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using ArronInsurance.Api.Data;
using ArronInsurance.Api.DTOs;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ArronInsurance.Api.Services;

/// <summary>
/// Implements <see cref="ISatService"/>.
/// All database interaction uses raw <see cref="SqlCommand"/> / stored-procedure
/// calls (same pattern as <see cref="CommonLookupService"/>).
/// Controller → ISatService → SatService → InsuranceDbContext / raw SP calls.
/// </summary>
public sealed class SatService : ISatService
{
    private readonly InsuranceDbContext _db;
    private readonly ILogger<SatService> _logger;

    // Terms that exclude a company from the SAT insurance-company list
    private static readonly string[] _excludedCompanyTerms =
    [
        "life", "adani", "health", "uiic",
        "united india", "hdfc general", "testing company"
    ];

    public SatService(InsuranceDbContext db, ILogger<SatService> logger)
    {
        _db = db;
        _logger = logger;
    }

    // ── Connection helper ────────────────────────────────────────────────────────

    private SqlConnection CreateConnection() =>
        new SqlConnection(_db.Database.GetConnectionString());

    // ═════════════════════════════════════════════════════════════════════════════
    // LOOK-UPS
    // ═════════════════════════════════════════════════════════════════════════════

    public async Task<IReadOnlyList<EntityMasterDto>> GetEntityMastersAsync()
    {
        var list = new List<EntityMasterDto>();

        await using var conn = CreateConnection();
        await conn.OpenAsync();
        await using var cmd = new SqlCommand(
            "SELECT ID, ListedEntity FROM [C358413_imguru].[ListedEntityMaster] ORDER BY ListedEntity",
            conn);
        await using var rdr = await cmd.ExecuteReaderAsync();

        while (await rdr.ReadAsync())
            list.Add(new EntityMasterDto { Id = rdr.GetInt32(0), ListedEntity = rdr.GetString(1) });

        return list;
    }

    public async Task<IReadOnlyList<CompanyCodeDto>> GetCompanyCodesAsync(int entityId)
    {
        if (entityId <= 0) return [];

        var list = new List<CompanyCodeDto>();

        await using var conn = CreateConnection();
        await conn.OpenAsync();
        await using var cmd = new SqlCommand(
            @"SELECT CoCode, EntityName
              FROM   [C358413_imguru].[EntityMigrationMaster]
              WHERE  ListedEntityId = @EntityId
              ORDER BY EntityName", conn);
        cmd.Parameters.AddWithValue("@EntityId", entityId);
        await using var rdr = await cmd.ExecuteReaderAsync();

        while (await rdr.ReadAsync())
            list.Add(new CompanyCodeDto
            {
                CoCode = GetString(rdr, 0),
                EntityName = GetString(rdr, 1)
            });

        return list;
    }

    public async Task<(string InsuredName, IReadOnlyList<string> InsuredNames)>
        ResolveInsuredNamesAsync(int entityId, IReadOnlyList<string> coCodes)
    {
        if (entityId <= 0 || coCodes.Count == 0)
            return (string.Empty, []);

        var paramNames = coCodes.Select((_, i) => $"@c{i}").ToList();
        var inList = string.Join(",", paramNames);

        var sql = $@"SELECT EntityName
                     FROM   [C358413_imguru].[EntityMigrationMaster]
                     WHERE  ListedEntityId = @EntityId
                     AND    CoCode IN ({inList})
                     GROUP BY EntityName
                     ORDER BY EntityName";

        await using var conn = CreateConnection();
        await conn.OpenAsync();
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@EntityId", entityId);
        for (int i = 0; i < coCodes.Count; i++)
            cmd.Parameters.AddWithValue(paramNames[i], coCodes[i]);

        var names = new List<string>();
        await using var rdr = await cmd.ExecuteReaderAsync();
        while (await rdr.ReadAsync())
            names.Add(rdr.GetString(0));

        string insuredName = names.Count > 0
            ? string.Join(", ", names)
            : string.Join(", ", coCodes);

        return (insuredName, names);
    }

    public async Task<IReadOnlyList<InsuranceCompanyDto>> GetInsuranceCompaniesAsync()
    {
        var list = new List<InsuranceCompanyDto>();

        await using var conn = CreateConnection();
        await conn.OpenAsync();
        await using var cmd = new SqlCommand(
            "[C358413_imguru].[SP_Get_Insurance_Company_New]", conn)
        {
            CommandType = CommandType.StoredProcedure
        };
        await using var rdr = await cmd.ExecuteReaderAsync();

        while (await rdr.ReadAsync())
        {
            string name = rdr.IsDBNull(rdr.GetOrdinal("CompanyName"))
                ? string.Empty
                : rdr["CompanyName"].ToString()!;

            if (_excludedCompanyTerms.Any(t => name.Contains(t, StringComparison.OrdinalIgnoreCase)))
                continue;

            list.Add(new InsuranceCompanyDto
            {
                PkCompanyId = Convert.ToInt32(rdr["PK_CompanyID"]),
                CompanyName = name
            });
        }

        return [.. list.OrderBy(x => x.CompanyName, StringComparer.OrdinalIgnoreCase)];
    }

    public async Task<IReadOnlyList<SatClauseDto>> GetClausesAsync()
    {
        var list = new List<SatClauseDto>();

        await using var conn = CreateConnection();
        await conn.OpenAsync();
        await using var cmd = new SqlCommand(
            "[C358413_imguru].[sp_get_SAT_Clauses]", conn)
        {
            CommandType = CommandType.StoredProcedure
        };
        await using var rdr = await cmd.ExecuteReaderAsync();

        while (await rdr.ReadAsync())
            list.Add(new SatClauseDto
            {
                ClauseId = rdr.GetInt32(rdr.GetOrdinal("ClauseId")),
                ClauseName = GetStringCol(rdr, "ClauseName")
            });

        return list;
    }

    // ═════════════════════════════════════════════════════════════════════════════
    // QUOTATION  –  GET
    // ═════════════════════════════════════════════════════════════════════════════

    // ═════════════════════════════════════════════════════════════════════════════
    // QUOTATION  –  LIST (View SAT Quotations page)
    // ═════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Backs the View SAT Quotations list/search page. Mirrors
    /// CglRepository.GetQuotesAsync -- returns every header row and lets the
    /// page filter client-side, same as the legacy
    /// View_SAT_PremiumCalc_Detail.aspx.cs GetAllRows()/BindGrid() pair.
    /// Relies on sp_getAll_SAT_New_Header already exposing CreatedByName and
    /// InsuranceCompanyName (per the "v2" SP referenced in the legacy code).
    /// </summary>
    public async Task<IReadOnlyList<SatQuoteListItemDto>> GetQuotesAsync(long loginId)
    {
        var quotes = new List<SatQuoteListItemDto>();

        await using var conn = CreateConnection();
        await conn.OpenAsync();
        await using var cmd = new SqlCommand(
            "[C358413_imguru].[sp_getAll_SAT_New_Header]", conn)
        {
            CommandType = CommandType.StoredProcedure
        };
        // Same call shape as the legacy ASPX's GetAllRows(): location 0 = all,
        // no month/year/name filter at the SP level -- filtering happens in
        // the UI, same as CGL's list page.
        cmd.Parameters.AddWithValue("@LocationId", 0);
        cmd.Parameters.AddWithValue("@Month", DBNull.Value);
        cmd.Parameters.AddWithValue("@Year", DBNull.Value);
        cmd.Parameters.AddWithValue("@InsuredName", DBNull.Value);
        // User-rights filter (applied inside the SP).
        cmd.Parameters.AddWithValue("@LoginId", loginId);

        await using var rdr = await cmd.ExecuteReaderAsync();
        while (await rdr.ReadAsync())
        {
            quotes.Add(new SatQuoteListItemDto
            {
                QuotationId = Convert.ToInt64(rdr["QuotationId"]),
                QuoteNumber = GetStringCol(rdr, "QuoteNumber"),
                InsuredName = GetStringCol(rdr, "InsuredName"),
                InsuranceCompanyName = GetStringCol(rdr, "InsuranceCompanyName"),
                PeriodFrom = NullableDate(rdr, "PeriodFrom"),
                PeriodTo = NullableDate(rdr, "PeriodTo"),
                PremiumWithGst = NullableDecimal(rdr, "PremiumWithGST"),
                CreatedOn = NullableDate(rdr, "CreatedDate"),
                CreatedByName = GetStringCol(rdr, "CreatedByName"),
                SlipGeneratedOn = NullableDate(rdr, "SlipGeneratedOn"),
                PlacementGeneratedOn = NullableDate(rdr, "PlacementGeneratedOn"),
            });
        }

        return quotes;
    }

    public async Task<SatQuotationDetailDto?> GetQuotationAsync(long quotationId)
    {
        SatQuotationDetailDto? dto = null;

        // 1. Master row
        await using (var conn = CreateConnection())
        {
            await conn.OpenAsync();
            await using var cmd = new SqlCommand(
                "[C358413_imguru].[sp_get_SAT_Quotation_master]", conn)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.AddWithValue("@QuotationId", quotationId);
            await using var rdr = await cmd.ExecuteReaderAsync();

            if (await rdr.ReadAsync())
            {
                dto = new SatQuotationDetailDto
                {
                    QuotationId = quotationId,
                    // NOTE: requires sp_get_SAT_Quotation_master to SELECT QuoteNumber
                    // (see 01_SAT_QuoteNumber_AuditFields.sql). GetStringCol returns ""
                    // for NULL, which is fine for display but keep an eye out if the
                    // column isn't added to the SP's SELECT list yet -- it'll just come
                    // back blank instead of throwing.
                    QuoteNumber = GetStringCol(rdr, "QuoteNumber"),
                    EntityId = NullableInt(rdr, "EntityId"),
                    EntityName = GetStringCol(rdr, "EntityName"),
                    InsuredName = GetStringCol(rdr, "InsuredName"),
                    InsuredAddress = GetStringCol(rdr, "InsuredAddress"),
                    EmailAddress = GetStringCol(rdr, "EmailAddress"),
                    MobileNumber = GetStringCol(rdr, "MobileNumber"),
                    InsuranceCompanyId = NullableInt(rdr, "InsuranceCompanyId"),
                    InsuranceCompanyName = GetStringCol(rdr, "InsuranceCompanyName"),
                    PeriodFrom = NullableDate(rdr, "PeriodFrom"),
                    PeriodTo = NullableDate(rdr, "PeriodTo"),
                    RiskLocation = GetStringCol(rdr, "RiskLocation"),
                    Occupancy = GetStringCol(rdr, "Occupancy"),
                    LossLimit = GetStringCol(rdr, "LossLimit"),
                    Interest = GetStringCol(rdr, "Interest"),
                    Deductibles = GetStringCol(rdr, "Deductibles"),
                    ClaimHistory = GetStringCol(rdr, "ClaimHistory"),
                    Notes = GetStringCol(rdr, "Notes"),
                    SumInsured = DecimalCol(rdr, "SumInsured"),
                    PremiumBeforeGst = DecimalCol(rdr, "PremiumBeforeGST"),
                    GstPercent = DecimalCol(rdr, "GSTPercent"),
                    GstAmount = DecimalCol(rdr, "GSTAmount"),
                    PremiumWithGst = DecimalCol(rdr, "PremiumWithGST"),
                    ClausesRequired = GetStringCol(rdr, "ClausesRequired"),
                    //SelectedCompanyCodes = GetStringCol(rdr, "SelectedCompanyCodes"), 
                };
            }
        }

        if (dto is null) return null;

        // 2. Annexure rows
        await using (var conn = CreateConnection())
        {
            await conn.OpenAsync();
            await using var cmd = new SqlCommand(
                "[C358413_imguru].[sp_get_SAT_Annexure_List]", conn)
            {
                CommandType = CommandType.StoredProcedure
            };
            cmd.Parameters.AddWithValue("@QuotationId", quotationId);
            await using var rdr = await cmd.ExecuteReaderAsync();

            while (await rdr.ReadAsync())
                dto.AnnexureRows.Add(new SatAnnexureRowDto
                {
                    AnnexureId = Convert.ToInt64(rdr["SAT_Annexure_Id"]),
                    SerialNo = Convert.ToInt32(rdr["SerialNo"]),
                    InsuredName = GetStringCol(rdr, "InsuredName"),
                    LocationAddress = GetStringCol(rdr, "LocationAddress"),
                    VillageCity = GetStringCol(rdr, "VillageCity"),
                    State = GetStringCol(rdr, "State"),
                    MaterialDamage = DecimalCol(rdr, "MaterialDamage"),
                    BusinessInterruption = DecimalCol(rdr, "BusinessInterruption"),
                });
        }

        return dto;
    }

    // ═════════════════════════════════════════════════════════════════════════════
    // QUOTATION  –  SAVE / UPDATE
    // ═════════════════════════════════════════════════════════════════════════════

    public async Task<SaveSatQuotationResponse> SaveQuotationAsync(
        SaveSatQuotationRequest req,
        long? locationId,
        long? loginId,
        string? loginName) // FIX: Accept loginName
    {
        await using var conn = CreateConnection();
        await conn.OpenAsync();
        await using var tran = (SqlTransaction)await conn.BeginTransactionAsync();

        try
        {
            // FIX: Determine if this is truly a new record based on QuotationId
            bool isNew = req.QuotationId <= 0;
            long quotationId = req.QuotationId;
            bool exists = false;

            if (!isNew)
            {
                await using var chk = new SqlCommand(
                    "SELECT COUNT(1) FROM [C358413_imguru].[SAT_Quotation_Master] WHERE QuotationId=@q",
                    conn, tran);
                chk.Parameters.AddWithValue("@q", quotationId);
                exists = (int)(await chk.ExecuteScalarAsync())! > 0;

                // If it doesn't exist but we have an ID, it's still treated as new for insertion
                if (!exists) isNew = true;
            }

            string spName = isNew
                ? "[C358413_imguru].[sp_insert_SAT_Quotation_master]"
                : "[C358413_imguru].[sp_update_SAT_Quotation_master]";

            long generatedId = 0;

            // CreatedBy/ModifiedBy store the numeric LOGIN ID, not the display
            // name -- sp_getAll_SAT_New_Header resolves the name at read time
            // via TRY_CAST(m.CreatedBy AS BIGINT) = u.pk_LogInId, falling back
            // to the raw value if no user matches. Storing the name directly
            // here would both break that join and go stale if a user's name
            // is later edited, which is why the previous "store loginName"
            // fix was wrong and was producing blank values (loginName arrives
            // as an empty string, not null, whenever sessionStorage doesn't
            // have loginName/welcomeUser set -- "" ?? x never falls through).
            string createdByValue = loginId?.ToString(CultureInfo.InvariantCulture) ?? "System";

            // Quote Number is generated only for brand-new quotations, following
            // the same shape as CGL's QuoteNumber: Year + "RE" + CompanyCode + "SAT" + 4-digit.
            string? generatedQuoteNumber = null;
            string? existingQuoteNumber = null;
            if (isNew)
            {
                var firstCompanyCode = GetFirstCompanyCode(req.SelectedCompanyCodes);
                generatedQuoteNumber = await GenerateUniqueQuoteNumberAsync(conn, tran, firstCompanyCode);
            }
            else
            {
                // Preserve the already-assigned QuoteNumber — the update SP's
                // @QuoteNumber defaults to NULL when not supplied, which previously
                // wiped it out on every edit.
                existingQuoteNumber = await GetQuoteNumberAsync(conn, tran, quotationId);
                if (string.IsNullOrEmpty(existingQuoteNumber))
                {
                    var firstCompanyCode = GetFirstCompanyCode(req.SelectedCompanyCodes);
                    existingQuoteNumber = await GenerateUniqueQuoteNumberAsync(conn, tran, firstCompanyCode);
                }
            }

            await using (var cmd = new SqlCommand(spName, conn, tran)
            { CommandType = CommandType.StoredProcedure })
            {
                // Pass 0 for new, existing ID for update
                cmd.Parameters.AddWithValue("@QuotationId", isNew ? 0L : quotationId);
                // Always the CURRENT session's location, on both insert and update
                // (per spec: LocationID is synced to current session on every save,
                // not preserved from the original quotation on edit).
                cmd.Parameters.AddWithValue("@LocationID", locationId.HasValue ? (object)locationId.Value : DBNull.Value);
                cmd.Parameters.AddWithValue("@ProductId", req.ProductId.HasValue ? (object)req.ProductId.Value : DBNull.Value);
                cmd.Parameters.AddWithValue("@EntityId", req.EntityId.HasValue ? (object)req.EntityId.Value : DBNull.Value);
                cmd.Parameters.AddWithValue("@EntityName", Db(req.EntityName));
                cmd.Parameters.AddWithValue("@InsuredName", Db(req.InsuredName));
                cmd.Parameters.AddWithValue("@InsuredAddress", Db(req.InsuredAddress));
                cmd.Parameters.AddWithValue("@EmailAddress", Db(req.EmailAddress));
                cmd.Parameters.AddWithValue("@MobileNumber", Db(req.MobileNumber));
                cmd.Parameters.AddWithValue("@InsuranceCompanyId", req.InsuranceCompanyId.HasValue ? (object)req.InsuranceCompanyId.Value : DBNull.Value);
                cmd.Parameters.AddWithValue("@InsuranceCompanyName", Db(req.InsuranceCompanyName));
                cmd.Parameters.AddWithValue("@PeriodFrom", req.PeriodFrom.HasValue ? (object)req.PeriodFrom.Value : DBNull.Value);
                cmd.Parameters.AddWithValue("@PeriodTo", req.PeriodTo.HasValue ? (object)req.PeriodTo.Value : DBNull.Value);
                cmd.Parameters.AddWithValue("@RiskLocation", Db(req.RiskLocation));
                cmd.Parameters.AddWithValue("@Occupancy", Db(req.Occupancy));
                cmd.Parameters.AddWithValue("@Interest", Db(req.Interest));
                cmd.Parameters.AddWithValue("@SumInsured", req.SumInsured);
                cmd.Parameters.AddWithValue("@LossLimit", Db(req.LossLimit));
                cmd.Parameters.AddWithValue("@Deductibles", Db(req.Deductibles));
                cmd.Parameters.AddWithValue("@ClaimHistory", Db(req.ClaimHistory));
                cmd.Parameters.AddWithValue("@Notes", Db(req.Notes));
                cmd.Parameters.AddWithValue("@RatePercent", 0);
                cmd.Parameters.AddWithValue("@PremiumBeforeGST", req.PremiumBeforeGst);
                cmd.Parameters.AddWithValue("@GSTPercent", req.GstPercent);
                cmd.Parameters.AddWithValue("@GSTAmount", req.GstAmount);
                cmd.Parameters.AddWithValue("@PremiumWithGST", req.PremiumWithGst);
                cmd.Parameters.AddWithValue("@ClausesRequired", Db(req.ClausesRequired));

                if (!isNew)
                {
                    cmd.Parameters.AddWithValue("@ModifiedBy", createdByValue);
                    cmd.Parameters.AddWithValue("@QuoteNumber", (object?)existingQuoteNumber ?? DBNull.Value);
                    await cmd.ExecuteNonQueryAsync();
                }
                else
                {
                    // FIX: Pass the name string for CreatedBy
                    cmd.Parameters.AddWithValue("@CreatedBy", createdByValue);
                    // Requires sp_insert_SAT_Quotation_master to accept @QuoteNumber
                    // and persist it -- see 01_SAT_QuoteNumber_AuditFields.sql.
                    cmd.Parameters.AddWithValue("@QuoteNumber", (object?)generatedQuoteNumber ?? DBNull.Value);

                    // We need to retrieve the new QuotationId. 
                    // Assuming your SP returns the new QuotationId in @NewId
                    var outParam = new SqlParameter("@NewId", SqlDbType.BigInt)
                    { Direction = ParameterDirection.Output };
                    cmd.Parameters.Add(outParam);

                    await cmd.ExecuteNonQueryAsync();

                    generatedId = outParam.Value is not null && outParam.Value != DBNull.Value
                        ? Convert.ToInt64(outParam.Value) : 0;

                    // If the SP didn't return an ID, we need to query for the last inserted ID
                    if (generatedId == 0)
                    {
                        await using var getIdCmd = new SqlCommand(
                            "SELECT TOP 1 QuotationId FROM [C358413_imguru].[SAT_Quotation_Master] ORDER BY SAT_Quotation_Id DESC",
                            conn, tran);
                        var result = await getIdCmd.ExecuteScalarAsync();
                        if (result != null && result != DBNull.Value)
                        {
                            generatedId = Convert.ToInt64(result);
                        }
                    }
                    quotationId = generatedId;
                }
            }

            // Ensure we have a valid QuotationId before inserting annexures
            if (quotationId <= 0)
                throw new Exception("Failed to retrieve valid QuotationId after insert.");

            // Delete + re-insert annexure rows
            await using (var del = new SqlCommand(
                "DELETE FROM [C358413_imguru].[SAT_Annexure_Location_Wise] WHERE QuotationId=@q",
                conn, tran))
            {
                del.Parameters.AddWithValue("@q", quotationId);
                await del.ExecuteNonQueryAsync();
            }

            foreach (var row in req.AnnexureRows)
            {
                await using var ins = new SqlCommand(
                    "[C358413_imguru].[sp_insert_SAT_Annexure_Location]", conn, tran)
                {
                    CommandType = CommandType.StoredProcedure
                };
                ins.Parameters.AddWithValue("@QuotationId", quotationId);
                ins.Parameters.AddWithValue("@SerialNo", row.SerialNo);
                ins.Parameters.AddWithValue("@InsuredName", Db(row.InsuredName));
                ins.Parameters.AddWithValue("@LocationAddress", Db(row.LocationAddress));
                ins.Parameters.AddWithValue("@VillageCity", Db(row.VillageCity));
                ins.Parameters.AddWithValue("@State", Db(row.State));
                ins.Parameters.AddWithValue("@MaterialDamage", row.MaterialDamage);
                ins.Parameters.AddWithValue("@BusinessInterruption", row.BusinessInterruption);
                // FIX: Pass name string for CreatedBy
                ins.Parameters.AddWithValue("@CreatedBy", createdByValue);
                ins.Parameters.Add(new SqlParameter("@NewId", SqlDbType.BigInt) { Direction = ParameterDirection.Output });
                await ins.ExecuteNonQueryAsync();
            }

            // On update, the quote number was never (re)generated above -- fetch
            // the existing one so the response/UI always has it to display.
            var quoteNumberForResponse = generatedQuoteNumber ?? existingQuoteNumber;

            await tran.CommitAsync();

            return new SaveSatQuotationResponse
            {
                Success = true,
                Message = isNew ? "SAT quotation saved successfully." : "SAT quotation updated successfully.",
                QuotationId = quotationId,
                QuoteNumber = quoteNumberForResponse
            };
        }
        catch (Exception ex)
        {
            await tran.RollbackAsync();
            _logger.LogError(ex, "Error saving SAT quotation {QuotationId}", req.QuotationId);
            return new SaveSatQuotationResponse
            {
                Success = false,
                Message = "Error saving SAT quotation. Please try again."
            };
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════
    // MARK SLIP / PLACEMENT GENERATED
    // ═════════════════════════════════════════════════════════════════════════════

    public async Task MarkSlipGeneratedAsync(long quotationId)
    {
        if (quotationId <= 0) return;
        await using var conn = CreateConnection();
        await conn.OpenAsync();
        await using var cmd = new SqlCommand(
            "[C358413_imguru].[sp_mark_SAT_Slip_Generated]", conn)
        {
            CommandType = CommandType.StoredProcedure
        };
        cmd.Parameters.AddWithValue("@QuotationId", quotationId);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task MarkPlacementGeneratedAsync(long quotationId)
    {
        if (quotationId <= 0) return;
        await using var conn = CreateConnection();
        await conn.OpenAsync();
        await using var cmd = new SqlCommand(
            "[C358413_imguru].[sp_mark_SAT_Placement_Generated]", conn)
        {
            CommandType = CommandType.StoredProcedure
        };
        cmd.Parameters.AddWithValue("@QuotationId", quotationId);
        await cmd.ExecuteNonQueryAsync();
    }

    // ═════════════════════════════════════════════════════════════════════════════
    // DELETE
    // ═════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Deletes a SAT quotation. Mirrors CglRepository.DeleteQuoteAsync: checks
    /// the row exists inside a transaction, then calls the legacy delete SP
    /// (sp_delete_SAT_Quotation, same one used by
    /// View_SAT_PremiumCalc_Detail.aspx.cs grdQuotes_RowCommand's "DeleteQuote").
    /// </summary>
    public async Task<bool> DeleteQuoteAsync(long quotationId)
    {
        if (quotationId <= 0) return false;

        await using var conn = CreateConnection();
        await conn.OpenAsync();
        await using var tran = (SqlTransaction)await conn.BeginTransactionAsync();

        await using (var existsCmd = conn.CreateCommand())
        {
            existsCmd.Transaction = tran;
            existsCmd.CommandText = """
                SELECT 1
                FROM C358413_imguru.SAT_Quotation_Master
                WHERE QuotationId = @QuotationId;
                """;
            existsCmd.Parameters.Add("@QuotationId", SqlDbType.BigInt).Value = quotationId;
            if (await existsCmd.ExecuteScalarAsync() is null)
            {
                await tran.RollbackAsync();
                return false;
            }
        }

        await using (var deleteCmd = new SqlCommand(
            "[C358413_imguru].[sp_delete_SAT_Quotation]", conn, tran)
        {
            CommandType = CommandType.StoredProcedure
        })
        {
            deleteCmd.Parameters.Add("@SAT_Quotation_Id", SqlDbType.BigInt).Value = quotationId;
            await deleteCmd.ExecuteNonQueryAsync();
        }

        await tran.CommitAsync();
        return true;
    }

    // ═════════════════════════════════════════════════════════════════════════════
    // PRIVATE HELPERS
    // ═════════════════════════════════════════════════════════════════════════════

    // ═════════════════════════════════════════════════════════════════════════════
    // QUOTE NUMBER GENERATION  –  mirrors CglRepository.GenerateUniqueQuoteNumberAsync
    // Format: Year + "RE" + CompanyCode + "SAT" + 4-digit random (e.g. 2026RE61L0SAT1585)
    // NOTE: this is NOT a true sequential running number -- same as CGL, the
    // last 4 digits are random and retried up to 10,000 times against a
    // table-locked uniqueness check. Confirmed with the business owner that
    // this is the intended behavior (copy of CGL's actual implementation).
    // ═════════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// SelectedCompanyCodes arrives as a CSV string (unlike CGL, which resolves
    /// a company ID to a CoCode via a lookup). We take the first code verbatim,
    /// as typed/selected on the client -- no DB round-trip to validate it.
    /// </summary>
    private static string GetFirstCompanyCode(string? selectedCompanyCodesCsv)
    {
        var first = (selectedCompanyCodesCsv ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault();

        if (string.IsNullOrWhiteSpace(first))
            throw new InvalidOperationException(
                "At least one company code must be selected to generate a SAT quote number.");

        if (first.Length > 37)
            throw new InvalidOperationException(
                "The company code is too long to fit in a SAT quote number.");

        return first;
    }

    private static async Task<string> GenerateUniqueQuoteNumberAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        string companyCode)
    {
        for (var attempt = 0; attempt < 10_000; attempt++)
        {
            var quoteNumber = string.Concat(
                DateTime.Now.Year.ToString(CultureInfo.InvariantCulture),
                "RE",
                companyCode,
                "SAT",
                RandomNumberGenerator.GetInt32(0, 10_000).ToString("D4", CultureInfo.InvariantCulture));

            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                SELECT TOP (1) 1
                FROM C358413_imguru.SAT_Quotation_Master WITH (UPDLOCK, HOLDLOCK)
                WHERE QuoteNumber = @QuoteNumber;
                """;
            command.Parameters.Add("@QuoteNumber", SqlDbType.NVarChar, 50).Value = quoteNumber;

            if (await command.ExecuteScalarAsync() is null)
                return quoteNumber;
        }

        throw new InvalidOperationException(
            "Unable to generate an unused SAT quote number after repeated random collisions.");
    }

    private static async Task<string?> GetQuoteNumberAsync(
        SqlConnection connection,
        SqlTransaction transaction,
        long quotationId)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT QuoteNumber
            FROM C358413_imguru.SAT_Quotation_Master
            WHERE QuotationId = @QuotationId;
            """;
        command.Parameters.Add("@QuotationId", SqlDbType.BigInt).Value = quotationId;

        var result = await command.ExecuteScalarAsync();
        return result is null || result == DBNull.Value
            ? null
            : Convert.ToString(result, CultureInfo.InvariantCulture);
    }

    private static object Db(string? s) =>
        string.IsNullOrEmpty(s) ? DBNull.Value : (object)s;

    private static string GetString(SqlDataReader r, int ordinal) =>
        r.IsDBNull(ordinal) ? string.Empty : r.GetValue(ordinal).ToString()!;

    private static string GetStringCol(SqlDataReader r, string col)
    {
        int i = r.GetOrdinal(col);
        return r.IsDBNull(i) ? string.Empty : r.GetValue(i).ToString()!;
    }

    private static decimal DecimalCol(SqlDataReader r, string col)
    {
        int i = r.GetOrdinal(col);
        return r.IsDBNull(i) ? 0m : Convert.ToDecimal(r.GetValue(i));
    }

    private static decimal? NullableDecimal(SqlDataReader r, string col)
    {
        int i = r.GetOrdinal(col);
        return r.IsDBNull(i) ? null : Convert.ToDecimal(r.GetValue(i));
    }

    private static int? NullableInt(SqlDataReader r, string col)
    {
        int i = r.GetOrdinal(col);
        return r.IsDBNull(i) ? null : Convert.ToInt32(r.GetValue(i));
    }

    private static DateTime? NullableDate(SqlDataReader r, string col)
    {
        int i = r.GetOrdinal(col);
        return r.IsDBNull(i) ? null : Convert.ToDateTime(r.GetValue(i));
    }
}