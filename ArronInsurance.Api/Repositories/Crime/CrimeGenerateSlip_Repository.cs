using ArronInsurance.Api.Crime.DTOs;

namespace ArronInsurance.Api.Crime.Repositories;

/// <summary>
/// View page (quotation list) + Generate Slip page data access. Uses ONLY the new Crime_* procedures.
/// Shared helpers (connection, readers, location / coverage / note loaders) live in CrimeRepositoryBase.
/// </summary>
public class Crime_GenerateSlip_Repository : CrimeRepositoryBase, ICrime_GenerateSlip_Repository
{
    public Crime_GenerateSlip_Repository(IConfiguration configuration) : base(configuration) { }

    // =====================================================================
    //  VIEW PAGE (quotation list)
    // =====================================================================
    public Task<List<CrimeQuoteListDto>> GetQuoteListAsync() =>
        QueryAsync(Sp.QuoteList, r => new CrimeQuoteListDto
        {
            QuoteId = GetLong(r, "Crime_QuoteId"),
            QuotationId = GetLong(r, "Crime_QuotationId"),
            QuoteNumber = GetString(r, "QuoteNumber"),
            CreatedDate = GetNullableDate(r, "Crime_Cdate"),
            PolicyFrom = GetNullableDate(r, "Crime_PolicyFrom"),
            PolicyTo = GetNullableDate(r, "Crime_PolicyTo"),
            InsuredName = GetString(r, "Crime_InsuredName"),
            CreatedByName = GetString(r, "CreatedByName"),
            SlipGenerated = GetBool(r, "Generate_Slip_Status")
        });

    public async Task<long> GetQuotationIdByQuoteAsync(long quoteId)
    {
        var v = await ScalarAsync(Sp.QuotationIdByQuote, ("@quoteId", quoteId));
        return v == null ? 0 : Convert.ToInt64(v, Inv);
    }

    public async Task DeleteQuoteAsync(long quoteId)
    {
        await using var con = await OpenAsync();
        await using var cmd = Cmd(con, null, Sp.DeleteQuotation, ("@Crime_QuoteId", quoteId));
        await cmd.ExecuteNonQueryAsync();
    }

    // =====================================================================
    //  GENERATE SLIP PAGE
    // =====================================================================
    public Task<CrimeSlipHeaderRaw?> GetSlipHeaderAsync(long quoteId, long quotationId) =>
        QueryFirstAsync(Sp.SlipHeader, r => new CrimeSlipHeaderRaw
        {
            QuoteNumber = GetString(r, "QuoteNumber"),
            InsuredName = GetString(r, "HeaderInsuredName"),
            Address = GetString(r, "HeaderAddress"),
            PolicyType = GetString(r, "Crime_PolicyType"),
            PolicyFrom = GetNullableDate(r, "Crime_PolicyFrom"),
            PolicyTo = GetNullableDate(r, "Crime_PolicyTo"),
            SlipGenerated = GetBool(r, "Generate_Slip_Status")
        }, ("@quoteId", quoteId), ("@quotationId", quotationId));

    public Task<List<CrimeLocationDto>> GetLocationsAsync(long quotationId) => LoadLocationsAsync(quotationId);

    public Task<List<CrimeCoverageLineDto>> GetCoverageLinesAsync(long quotationId) => LoadCoverageLinesAsync(quotationId);

    public async Task<List<string>> GetQuotationNotesAsync(long quotationId) =>
        (await LoadNotesAsync(quotationId)).Where(n => n.LocationId == null).Select(n => n.Text).ToList();

    // =====================================================================
    //  SEND MAIL POPUP : group / e-mail search
    //  Same common stored procedure the PEEI slip uses (SP_SEARCH_EMAILMASTER).
    // =====================================================================
    public Task<List<CrimeEmailRecipientDto>> SearchEmailRecipientsAsync(string searchTerm) =>
        QueryPositionalAsync(ArronInsurance.Api.Data.StoredProcedureNamesOld.SP_SEARCH_EMAILMASTER,
            r => new CrimeEmailRecipientDto
            {
                EmailAddress = GetString(r, "EmailAddress"),
                GroupName = GetString(r, "GroupName"),
                DisplayName = GetString(r, "DisplayName")
            }, searchTerm);
}