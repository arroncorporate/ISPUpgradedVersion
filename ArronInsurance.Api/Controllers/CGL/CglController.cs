using ArronInsurance.Api.DTOs;
using ArronInsurance.Api.DTOs.CGL;
using ArronInsurance.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Data;
using System.Diagnostics;
using System.Net.Mail;

namespace ArronInsurance.Api.Controllers;

[ApiController]
[Route("api/cgl")]
[Authorize]
public class CglController : ControllerBase
{
    private readonly ICglService _cglService;
    private readonly CglDocumentService _documentService;
    private readonly ICglEmailService _emailService;
    private readonly ILogger<CglController> _logger;

    private readonly IConfiguration _configuration;
    public CglController(
        ICglService cglService,
        CglDocumentService documentService,
        ICglEmailService emailService,
        ILogger<CglController> logger,
        IConfiguration configuration)
    {
        _cglService = cglService;
        _documentService = documentService;
        _emailService = emailService;
        _logger = logger;
        _configuration = configuration;
    }

    [HttpGet("lookups/clauses")]
    public async Task<IActionResult> GetClauses(
        [FromQuery] string type,
        CancellationToken cancellationToken)
    {
        if (type != "Clause" && type != "SpecialRequirement")
            return BadRequest(new { success = false, message = "Type must be Clause or SpecialRequirement." });

        var clauses = await _cglService.GetClausesAsync(type, cancellationToken);
        return Ok(clauses);
    }

    [HttpGet("email-recipients")]
    [ProducesResponseType<IReadOnlyList<CglEmailRecipientDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SearchEmailRecipients(
        [FromQuery] string searchTerm,
        CancellationToken cancellationToken)
    {
        if (!TryGetLoginId(out _))
            return BadRequest(new { success = false, message = "A valid X-Login-Id header is required." });

        var searchTimer = Stopwatch.StartNew();
        try
        {
            var recipients = await _cglService.SearchEmailRecipientsAsync(searchTerm, cancellationToken);
            _logger.LogInformation(
                "CGL recipient search completed in {ElapsedMilliseconds} ms for a {SearchTermLength}-character term; returned {RecipientCount} records.",
                searchTimer.ElapsedMilliseconds,
                searchTerm?.Length ?? 0,
                recipients.Count);
            return Ok(recipients);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { success = false, message = exception.Message });
        }
    }

    [HttpGet("view-cgl-quotation")]
    [HttpGet("quotes")]
    public async Task<IActionResult> GetQuotes(CancellationToken cancellationToken)
    {
        if (!TryGetLoginId(out var loginId))
            return BadRequest(new { success = false, message = "A valid X-Login-Id header is required." });

        var quotes = await _cglService.GetQuotesAsync(loginId, cancellationToken);

        //var quotes = await _cglService.GetQuotesAsync(cancellationToken);
        return Ok(quotes);
    }

    [HttpGet("view-cgl-quotation/{quoteId:int}")]
    [HttpGet("quotes/{quoteId:int}")]
    public async Task<IActionResult> GetQuote(
        int quoteId,
        [FromQuery] int? quotationId,
        CancellationToken cancellationToken)
    {
        if (quoteId <= 0 || quotationId is <= 0)
            return BadRequest(new { success = false, message = "Invalid quote ID." });

        var quote = await _cglService.GetQuoteAsync(quoteId, quotationId, cancellationToken);
        return quote == null
            ? NotFound(new { success = false, message = "Quote not found." })
            : Ok(quote);
    }

    [HttpDelete("quotes/{quoteId:int}")]
    public async Task<IActionResult> DeleteQuote(int quoteId, CancellationToken cancellationToken)
    {
        if (!TryGetLoginId(out _))
            return BadRequest(new { success = false, message = "A valid X-Login-Id header is required." });

        if (quoteId <= 0)
            return BadRequest(new { success = false, message = "Invalid quote ID." });

        if (!await _cglService.DeleteQuoteAsync(quoteId, cancellationToken))
            return NotFound(new { success = false, message = "Quotation not found." });

        return Ok(new CglQuoteDeleteResponse("Quotation deleted successfully."));
    }

    [HttpPost("save-quotation")]
    public async Task<IActionResult> SaveQuotation(
        [FromBody] CglQuoteSaveRequest request,
        CancellationToken cancellationToken)
    {
        if (request.QuoteId.HasValue || request.QuotationId.HasValue)
            return BadRequest(new { success = false, message = "A new quotation must not include quote or quotation IDs." });

        return await SaveQuoteRequestAsync(request, cancellationToken);
    }

    [HttpPut("update-quotation")]
    public async Task<IActionResult> UpdateQuotation(
        [FromBody] CglQuoteSaveRequest request,
        CancellationToken cancellationToken)
    {
        if (request.QuoteId is null or <= 0 || request.QuotationId is null or <= 0)
            return BadRequest(new { success = false, message = "Valid quote and quotation IDs are required to update a quotation." });

        return await SaveQuoteRequestAsync(request, cancellationToken);
    }

    [HttpPost("slips/{quoteId:int}/mark-generated")]
    [ProducesResponseType<CglSlipGeneratedResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> MarkSlipGenerated(
        int quoteId,
        [FromQuery] int quotationId,
        CancellationToken cancellationToken)
    {
        var validationError = ValidateSlipRequest(quoteId, quotationId);
        if (validationError is not null)
            return validationError;

        if (!await _cglService.MarkSlipGeneratedAsync(quoteId, quotationId, cancellationToken))
            return NotFound(new { success = false, message = "Quotation not found." });

        return Ok(new CglSlipGeneratedResponse("Slip generation recorded."));
    }

    [HttpGet("slips/{quoteId:int}/export")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ExportSlip(
        int quoteId,
        [FromQuery] int quotationId,
        [FromQuery] string format,
        CancellationToken cancellationToken)
    {
        var validationError = ValidateSlipRequest(quoteId, quotationId);
        if (validationError is not null)
            return validationError;

        var slip = await _cglService.GetSlipAsync(quoteId, quotationId, cancellationToken);
        if (slip is null)
            return NotFound(new { success = false, message = "Quotation not found." });

        var normalizedFormat = string.IsNullOrWhiteSpace(format)
            ? ""
            : format.Trim().ToLowerInvariant();
        var document = normalizedFormat switch
        {
            "xlsx" => _documentService.CreateExcel(slip),
            "doc" => _documentService.CreateWord(slip),
            "pdf" => _documentService.CreatePdf(slip),
            _ => null
        };

        if (document is null)
            return BadRequest(new
            {
                success = false,
                message = "Format must be xlsx, doc, or pdf."
            });

        return File(document.Content, document.ContentType, document.FileName);
    }

    [HttpPost("slips/{quoteId:int}/email")]
    public async Task<IActionResult> EmailSlip(
        int quoteId,
        [FromQuery] int quotationId,
        [FromBody] CglSlipEmailRequest request,
        CancellationToken cancellationToken)
    {
        var validationError = ValidateSlipRequest(quoteId, quotationId);
        if (validationError is not null)
            return validationError;

        var recipient = request.To?.Trim();
        var subject = request.Subject?.Trim();
        if (string.IsNullOrWhiteSpace(recipient) || string.IsNullOrWhiteSpace(subject))
            return BadRequest(new { success = false, message = "Recipient and subject are required." });

        if (!AreValidEmailAddresses(recipient) || !AreValidEmailAddresses(request.Cc))
            return BadRequest(new { success = false, message = "Enter valid email addresses for To and CC." });

        var lookupTimer = Stopwatch.StartNew();
        var slip = await _cglService.GetSlipAsync(quoteId, quotationId, cancellationToken);
        _logger.LogInformation(
            "CGL email slip data lookup completed in {ElapsedMilliseconds} ms.",
            lookupTimer.ElapsedMilliseconds);
        if (slip is null)
            return NotFound(new { success = false, message = "Quotation not found." });

        try
        {
            var documentTimer = Stopwatch.StartNew();
            var attachments = new[]
            {
                _documentService.CreateExcel(slip),
                _documentService.CreatePdf(slip)
            };
            _logger.LogInformation(
                "CGL email attachments generated in {ElapsedMilliseconds} ms ({AttachmentCount} files, {AttachmentSize} bytes total).",
                documentTimer.ElapsedMilliseconds,
                attachments.Length,
                attachments.Sum(attachment => (long)attachment.Content.Length));

            var sendTimer = Stopwatch.StartNew();
            try
            {
                await _emailService.SendAsync(
                    recipient,
                    request.Cc ?? "",
                    subject,
                    request.Message ?? "",
                    attachments,
                    cancellationToken);
            }
            finally
            {
                _logger.LogInformation(
                    "CGL SMTP send completed or failed after {ElapsedMilliseconds} ms.",
                    sendTimer.ElapsedMilliseconds);
            }

            var recipientCount = recipient.Split(
                [';', ','],
                StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Length;
            return Ok(new CglSlipEmailResponse($"Quotation emailed to {recipientCount} recipient(s)."));
        }
        catch (FormatException)
        {
            return BadRequest(new { success = false, message = "Enter valid email addresses for To and CC." });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { success = false, message = ex.Message });
        }
        catch (SmtpException)
        {
            return StatusCode(
                StatusCodes.Status502BadGateway,
                new { success = false, message = "The email could not be sent. Check SMTP configuration and try again." });
        }
        catch (InvalidOperationException ex)
        {
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                new { success = false, message = ex.Message });
        }
    }

    private static bool AreValidEmailAddresses(string? addresses)
    {
        if (string.IsNullOrWhiteSpace(addresses))
            return true;

        var recipients = addresses.Split(
            [';', ','],
            StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return recipients.Length > 0 &&
            recipients.All(address => new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(address));
    }

    private async Task<IActionResult> SaveQuoteRequestAsync(
        CglQuoteSaveRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetLoginId(out var loginId))
            return BadRequest(new { success = false, message = "A valid X-Login-Id header is required." });

        try
        {
            var result = await _cglService.SaveQuoteAsync(
                request,
                loginId.ToString(),
                cancellationToken);
            return Ok(result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { success = false, message = ex.Message });
        }
    }

    private IActionResult? ValidateSlipRequest(int quoteId, int quotationId)
    {
        if (!TryGetLoginId(out _))
            return BadRequest(new { success = false, message = "A valid X-Login-Id header is required." });

        if (quoteId <= 0 || quotationId <= 0)
            return BadRequest(new { success = false, message = "Valid quote and quotation IDs are required." });

        return null;
    }

    private bool TryGetLoginId(out int loginId)
        => int.TryParse(Request.Headers["X-Login-Id"].FirstOrDefault(), out loginId) && loginId > 0;



    // GET: api/cgl/insurance-companies
    [HttpGet("insurance-companies")]
    public async Task<IActionResult> GetInsuranceCompanies(
        CancellationToken cancellationToken)
    {
        var connectionString =
            _configuration.GetConnectionString("InsuranceDb");

        const string sql = @"
        SELECT
            PK_CompanyID AS CompanyId,
            CompanyName,
            NewShortName AS CompanyShortName
        FROM C358413_imguru.Insurance_Company_Master_New
        WHERE CompanyStatus = 1
        ORDER BY CompanyName;";

        var companies = new List<object>();

        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(sql, connection);

        await using var reader =
            await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            companies.Add(new
            {
                companyId = Convert.ToInt64(reader["CompanyId"]),
                companyName = reader["CompanyName"]?.ToString(),
                companyShortName = reader["CompanyShortName"]?.ToString()
            });
        }

        return Ok(companies);
    }


    // GET: api/cgl/insurance-companies/7/recipients
    [HttpGet("insurance-companies/{companyId:long}/recipients")]
    public async Task<IActionResult> GetInsuranceCompanyRecipients(
        long companyId,
        CancellationToken cancellationToken)
    {
        if (companyId <= 0)
        {
            return BadRequest(new
            {
                success = false,
                message = "Invalid insurance company ID."
            });
        }

        var connectionString =
            _configuration.GetConnectionString("InsuranceDb");

        const string sql = @"
        SELECT
            U.pk_LoginId AS LoginId,
            U.login_Name AS UserName,
            U.login_Email AS Email,
            U.login_Password As loginPassword
        FROM dbo.Insurance_Company_Login_Mapping M
        INNER JOIN C358413_imguru.User_Login_master U
            ON U.pk_LoginId = M.LoginId
        INNER JOIN C358413_imguru.Insurance_Company_Master_New C
            ON C.PK_CompanyID = M.Ins_CompanyId
        WHERE M.Ins_CompanyId = @CompanyId
          AND C.CompanyStatus = 1
          AND U.login_status = 1
          AND ISNULL(U.login_Email, '') <> ''
        ORDER BY U.login_Name;";

        var recipients = new List<object>();

        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(sql, connection);

        command.Parameters.Add("@CompanyId", SqlDbType.BigInt)
            .Value = companyId;

        await using var reader =
            await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            recipients.Add(new
            {
                loginId = Convert.ToInt64(reader["LoginId"]),
                userName = reader["UserName"]?.ToString(),
                email = reader["Email"]?.ToString(),
                portalUrl = _configuration["InsuranceCompanyPortal:Url"],
                loginPassword = reader["loginPassword"]?.ToString(),
            });
        }

        return Ok(recipients);
    }


    // POST: api/cgl/rfq/assign
    [HttpPost("rfq/assign")]
    public async Task<IActionResult> AssignRfqToInsuranceCompany(
        [FromBody] CglRfqAssignmentRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetLoginId(out var loginId))
        {
            return BadRequest(new
            {
                success = false,
                message = "A valid X-Login-Id header is required."
            });
        }

        if (request.QuoteId <= 0 ||
            request.QuotationId <= 0 ||
            request.CompanyId <= 0 ||
            request.RecipientLoginIds == null ||
            request.RecipientLoginIds.Count == 0)
        {
            return BadRequest(new
            {
                success = false,
                message = "Quote, quotation, company and recipient IDs are required."
            });
        }

        var connectionString =
            _configuration.GetConnectionString("InsuranceDb");

        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        // Validate selected recipients against the company mapping.
        const string recipientSql = @"
        SELECT U.login_Email
        FROM dbo.Insurance_Company_Login_Mapping M
        INNER JOIN C358413_imguru.User_Login_master U
            ON U.pk_LoginId = M.LoginId
        INNER JOIN C358413_imguru.Insurance_Company_Master_New C
            ON C.PK_CompanyID = M.Ins_CompanyId
        WHERE M.Ins_CompanyId = @CompanyId
          AND M.LoginId = @LoginId
          AND C.CompanyStatus = 1
          AND U.login_status = 1
          AND ISNULL(U.login_Email, '') <> '';";

        var recipientEmails = new List<string>();

        foreach (var recipientLoginId in request.RecipientLoginIds.Distinct())
        {
            await using var command =
                new SqlCommand(recipientSql, connection);

            command.Parameters.Add("@CompanyId", SqlDbType.BigInt)
                .Value = request.CompanyId;

            command.Parameters.Add("@LoginId", SqlDbType.BigInt)
                .Value = recipientLoginId;

            var email = await command.ExecuteScalarAsync(cancellationToken);

            if (email == null || email == DBNull.Value)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "One or more selected recipients are not mapped to this insurance company."
                });
            }

            recipientEmails.Add(email.ToString()!);
        }

        // Store assignment after frontend has successfully sent the email.
        const string insertSql = @"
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
            @CompanyId,
            @RecipientEmail,
            @LoginId,
            GETDATE(),
            'Sent'
        );";

        foreach (var email in recipientEmails)
        {
            await using var command =
                new SqlCommand(insertSql, connection);

            command.Parameters.Add("@QuoteId", SqlDbType.BigInt)
                .Value = request.QuoteId;

            command.Parameters.Add("@QuotationId", SqlDbType.BigInt)
                .Value = request.QuotationId;

            command.Parameters.Add("@ProductCode", SqlDbType.NVarChar, 20)
                .Value = request.ProductCode ?? "CGL";

            command.Parameters.Add("@CompanyId", SqlDbType.Int)
                .Value = request.CompanyId;

            command.Parameters.Add("@RecipientEmail", SqlDbType.NVarChar, 500)
                .Value = email;

            command.Parameters.Add("@LoginId", SqlDbType.Int)
                .Value = loginId;

            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        return Ok(new
        {
            success = true,
            message = "RFQ assignment saved successfully.",
            recipientEmails
        });
    }

    [HttpGet("insurance-company/rfqs")]
    public async Task<IActionResult> GetInsuranceCompanyRfqs(
    CancellationToken cancellationToken)
    {
        if (!TryGetLoginId(out var loginId))
            return Unauthorized(new
            {
                success = false,
                message = "Valid login is required."
            });

        var rfqs = await _cglService.GetInsuranceCompanyRfqsAsync(
            loginId,
            cancellationToken);

        return Ok(rfqs);
    }



    // POST: api/cgl/insurance-company/rfqs/{assignmentId}/response
    [HttpPost("insurance-company/rfqs/{assignmentId:long}/response")]
    public async Task<IActionResult> SaveInsuranceCompanyRfqResponse(
        long assignmentId,
        [FromBody] InsuranceCompanyRfqResponseSaveRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetLoginId(out var loginId))
        {
            return Unauthorized(new
            {
                success = false,
                message = "Valid login is required."
            });
        }

        if (assignmentId <= 0)
        {
            return BadRequest(new
            {
                success = false,
                message = "Invalid AssignmentId."
            });
        }

        if (request == null)
        {
            return BadRequest(new
            {
                success = false,
                message = "Response data is required."
            });
        }

        try
        {
            var result = await _cglService.SaveInsuranceCompanyRfqResponseAsync(
                assignmentId,
                request,
                loginId,
                cancellationToken);

            return Ok(new
            {
                success = true,
                responseId = result.ResponseId,
                message = result.Message
            });
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new
            {
                success = false,
                message = ex.Message
            });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new
            {
                success = false,
                message = ex.Message
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Error saving insurance company RFQ response for AssignmentId {AssignmentId}.",
                assignmentId);

            return StatusCode(500, new
            {
                success = false,
                message = "Unable to save RFQ response. Please try again."
            });
        }
    }

    // GET: api/cgl/insurance-company/rfqs/{assignmentId}/response
    [HttpGet("insurance-company/rfqs/{assignmentId:long}/response")]
    public async Task<IActionResult> GetInsuranceCompanyRfqResponse(
        long assignmentId,
        CancellationToken cancellationToken)
    {
        if (!TryGetLoginId(out var loginId))
        {
            return Unauthorized(new
            {
                success = false,
                message = "Valid login is required."
            });
        }

        if (assignmentId <= 0)
        {
            return BadRequest(new
            {
                success = false,
                message = "Invalid AssignmentId."
            });
        }

        try
        {
            var response = await _cglService.GetInsuranceCompanyRfqResponseAsync(
                assignmentId,
                loginId,
                cancellationToken);

            return Ok(response);
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new
            {
                success = false,
                message = ex.Message
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Error fetching insurance company RFQ response for AssignmentId {AssignmentId}.",
                assignmentId);

            return StatusCode(500, new
            {
                success = false,
                message = "Unable to fetch RFQ response. Please try again."
            });
        }
    }

}
