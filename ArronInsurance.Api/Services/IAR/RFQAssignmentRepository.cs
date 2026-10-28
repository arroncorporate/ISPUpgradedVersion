using System;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace IAR.MVC10.Services.IAR;

public interface IRFQAssignmentRepository
{
    Task SaveAssignmentAsync(
        long quoteId,
        long quotationId,
        string productCode,
        int insurerCompanyId,
        string recipientEmail,
        int sentByLoginId,
        CancellationToken ct = default);
}

public sealed class RFQAssignmentRepository : IRFQAssignmentRepository
{
    private readonly IConfiguration _configuration;

    public RFQAssignmentRepository(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    private SqlConnection Connection =>
        new(
            _configuration.GetConnectionString("InsuranceDb")
            ?? _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "Connection string 'InsuranceDb' or 'DefaultConnection' is required."));

    public async Task SaveAssignmentAsync(
        long quoteId,
        long quotationId,
        string productCode,
        int insurerCompanyId,
        string recipientEmail,
        int sentByLoginId,
        CancellationToken ct = default)
    {
        const string sql = @"
INSERT INTO dbo.RFQ_InsuranceCompany_Assignment
(
    QuoteId,
    QuotationId,
    ProductCode,
    Ins_CompanyId,
    RecipientEmail,
    SentByLoginId,
    SentDate,
    Status
)
VALUES
(
    @QuoteId,
    @QuotationId,
    @ProductCode,
    @Ins_CompanyId,
    @RecipientEmail,
    @SentByLoginId,
    SYSUTCDATETIME(),
    'Sent'
);";

        await using var db = Connection;

        await db.OpenAsync(ct);

        var parameters = new
        {
            QuoteId = quoteId,
            QuotationId = quotationId,
            ProductCode = productCode,
            Ins_CompanyId = insurerCompanyId,
            RecipientEmail = recipientEmail,
            SentByLoginId = sentByLoginId
        };

        await db.ExecuteAsync(
            new CommandDefinition(
                sql,
                parameters,
                cancellationToken: ct));
    }
}