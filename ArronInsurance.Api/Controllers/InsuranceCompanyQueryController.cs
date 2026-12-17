using ArronInsurance.Api.DTOs.InsuranceCompanyRfq;
using ArronInsurance.Api.Repositories;
using ArronInsurance.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArronInsurance.Api.Controllers;

[ApiController]
[Route("api/insurance-company-queries")]
[Authorize]
public sealed class InsuranceCompanyQueryController : ControllerBase
{
    private readonly IInsuranceCompanyQueryRepository _repository;
    private readonly ILogger<InsuranceCompanyQueryController> _logger;
        private readonly QueryAttachmentStorageService _attachmentStorage;
    private readonly IConfiguration _configuration;
    private readonly IWebHostEnvironment _environment;


   public InsuranceCompanyQueryController(
    IInsuranceCompanyQueryRepository repository,
    ILogger<InsuranceCompanyQueryController> logger,
    QueryAttachmentStorageService attachmentStorage,
    IConfiguration configuration,
    IWebHostEnvironment environment)
    {
        _repository = repository;
        _logger = logger;
        _attachmentStorage = attachmentStorage;
        _configuration = configuration;
        _environment = environment;
    }

    private bool TryGetLoginId(out int loginId)
    {
        return int.TryParse(Request.Headers["X-Login-Id"].ToString(), out loginId)
               && loginId > 0;
    }

    // POST: api/insurance-company-queries/responses/{responseId}
    // Only the assigned insurer can raise a query on its submitted response.
    [HttpPost("responses/{responseId:long}")]
    public async Task<IActionResult> CreateQuery(
        long responseId,
        [FromBody] InsuranceCompanyQueryCreateRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetLoginId(out var loginId))
            return Unauthorized(new { success = false, message = "Valid X-Login-Id header is required." });

        if (responseId <= 0 || request == null)
            return BadRequest(new { success = false, message = "Invalid request." });

        try
        {
            //var queryId = await _repository.CreateQueryAsync(
            //    responseId, request, loginId, cancellationToken);

            var result = await _repository.CreateQueryAsync(
    responseId, request, loginId, cancellationToken);

            //return Ok(new
            //{
            //    success = true,
            //    queryId,
            //    message = "Query raised successfully."
            //});

            return Ok(new
            {
                success = true,
                queryId = result.QueryId,
                messageId = result.MessageId,
                message = "Query raised successfully."
            });
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden,
                new { success = false, message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { success = false, message = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating query for ResponseId {ResponseId}", responseId);
            return StatusCode(500, new { success = false, message = "Unable to raise query." });
        }
    }

    // GET: api/insurance-company-queries/responses/{responseId}
    [HttpGet("responses/{responseId:long}")]
    public async Task<IActionResult> GetQueries(
        long responseId,
        CancellationToken cancellationToken)
    {
        if (!TryGetLoginId(out var loginId))
            return Unauthorized(new { success = false, message = "Valid X-Login-Id header is required." });

        if (responseId <= 0)
            return BadRequest(new { success = false, message = "Invalid ResponseId." });

        try
        {
            var data = await _repository.GetQueriesAsync(
                responseId, loginId, cancellationToken);

            return Ok(new { success = true, data });
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden,
                new { success = false, message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { success = false, message = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching queries for ResponseId {ResponseId}", responseId);
            return StatusCode(500, new { success = false, message = "Unable to fetch queries." });
        }
    }


    // GET: api/insurance-company-queries
    // Returns all Open and Replied queries for the logged-in Arron user.
    [HttpGet]
    public async Task<IActionResult> GetMyOpenQueries(
        CancellationToken cancellationToken)
    {
        if (!TryGetLoginId(out var loginId))
            return Unauthorized(new
            {
                success = false,
                message = "Valid X-Login-Id header is required."
            });

        try
        {
            var data = await _repository.GetMyOpenQueriesAsync(
                loginId, cancellationToken);

            return Ok(new
            {
                success = true,
                data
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
                "Error fetching open queries for LoginId {LoginId}",
                loginId);

            return StatusCode(500, new
            {
                success = false,
                message = "Unable to fetch queries."
            });
        }
    }

    // POST: api/insurance-company-queries/{queryId}/messages
    [HttpPost("{queryId:long}/messages")]
    public async Task<IActionResult> Reply(
        long queryId,
        [FromBody] InsuranceCompanyQueryReplyRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetLoginId(out var loginId))
            return Unauthorized(new { success = false, message = "Valid X-Login-Id header is required." });

        if (queryId <= 0 || request == null)
            return BadRequest(new { success = false, message = "Invalid request." });

        try
        {
            //await _repository.ReplyAsync(queryId, request, loginId, cancellationToken);

            //return Ok(new { success = true, message = "Reply sent successfully." });

            var messageId = await _repository.ReplyAsync(
    queryId, request, loginId, cancellationToken);

            return Ok(new
            {
                success = true,
                messageId,
                message = "Reply sent successfully."
            });
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden,
                new { success = false, message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { success = false, message = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error replying to QueryId {QueryId}", queryId);
            return StatusCode(500, new { success = false, message = "Unable to send reply." });
        }

    }



    [HttpPost("attachments/upload")]
    [RequestSizeLimit(55 * 1024 * 1024)]
    public async Task<IActionResult> UploadAttachments(
        [FromForm] QueryAttachmentUploadRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetLoginId(out var loginId))
            return Unauthorized(new
            {
                success = false,
                message = "Valid X-Login-Id header is required."
            });

        if (request == null || request.MessageId <= 0 ||
            request.Files == null || request.Files.Count == 0)
            return BadRequest(new
            {
                success = false,
                message = "MessageId and at least one file are required."
            });

        if (request.Files.Count > 5)
            return BadRequest(new
            {
                success = false,
                message = "Maximum 5 files are allowed per message."
            });

        var savedFiles = new List<string>();
        var attachmentIds = new List<long>();

        try
        {
            foreach (var file in request.Files)
            {
                var saved = await _attachmentStorage.SaveAsync(
                    file, cancellationToken);

                savedFiles.Add(saved.FilePath);

                var attachmentId = await _repository.AddAttachmentAsync(
                    request.MessageId,
                    Path.GetFileName(file.FileName),
                    saved.StoredFileName,
                    saved.FilePath,
                    file.ContentType,
                    file.Length,
                    loginId,
                    cancellationToken);

                attachmentIds.Add(attachmentId);
            }

            return Ok(new
            {
                success = true,
                attachmentIds,
                message = "Attachments uploaded successfully."
            });
        }
        catch (UnauthorizedAccessException ex)
        {
            foreach (var path in savedFiles)
            {
                if (System.IO.File.Exists(path))
                    System.IO.File.Delete(path);
            }

            return StatusCode(403, new
            {
                success = false,
                message = ex.Message
            });
        }
        catch (ArgumentException ex)
        {
            foreach (var path in savedFiles)
            {
                if (System.IO.File.Exists(path))
                    System.IO.File.Delete(path);
            }

            return BadRequest(new
            {
                success = false,
                message = ex.Message
            });
        }
        catch (Exception ex)
        {
            foreach (var path in savedFiles)
            {
                if (System.IO.File.Exists(path))
                    System.IO.File.Delete(path);
            }

            _logger.LogError(ex,
                "Error uploading attachments for MessageId {MessageId}",
                request.MessageId);

            return StatusCode(500, new
            {
                success = false,
                message = "Unable to upload attachments."
            });
        }
    }


    [HttpGet("attachments/{attachmentId:long}/download")]
    public async Task<IActionResult> DownloadAttachment(
        long attachmentId,
        CancellationToken cancellationToken)
    {
        if (!TryGetLoginId(out var loginId))
            return Unauthorized(new
            {
                success = false,
                message = "Valid X-Login-Id header is required."
            });

        if (attachmentId <= 0)
            return BadRequest(new
            {
                success = false,
                message = "Invalid AttachmentId."
            });

        try
        {
            var attachment =
                await _repository.GetAttachmentForDownloadAsync(
                    attachmentId, loginId, cancellationToken);

            if (attachment == null)
                return NotFound(new
                {
                    success = false,
                    message = "Attachment not found or access denied."
                });

            var configuredPath =
                _configuration["FileStorage:QueryAttachmentPath"];

            if (string.IsNullOrWhiteSpace(configuredPath))
                throw new InvalidOperationException(
                    "Attachment storage path is not configured.");

            var rootPath = Path.GetFullPath(
                Path.Combine(_environment.ContentRootPath, configuredPath));

            var fullPath = Path.GetFullPath(attachment.Value.FilePath);

            var relativePath = Path.GetRelativePath(rootPath, fullPath);

            if (Path.IsPathRooted(relativePath) ||
                relativePath == ".." ||
                relativePath.StartsWith(
                    ".." + Path.DirectorySeparatorChar,
                    StringComparison.Ordinal))
            {
                _logger.LogWarning(
                    "Invalid attachment storage path for AttachmentId {AttachmentId}",
                    attachmentId);

                return NotFound();
            }

            if (!System.IO.File.Exists(fullPath))
                return NotFound(new
                {
                    success = false,
                    message = "Attachment file not found."
                });

            return PhysicalFile(
                fullPath,
                string.IsNullOrWhiteSpace(attachment.Value.ContentType)
                    ? "application/octet-stream"
                    : attachment.Value.ContentType,
                Path.GetFileName(attachment.Value.FileName));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Error downloading AttachmentId {AttachmentId}",
                attachmentId);

            return StatusCode(500, new
            {
                success = false,
                message = "Unable to download attachment."
            });
        }
    }



    // Only the original Arron RFQ sender can close the query.
    // PUT: api/insurance-company-queries/{queryId}/close
    [HttpPut("{queryId:long}/close")]
        public async Task<IActionResult> CloseQuery(long queryId, CancellationToken cancellationToken)
        {
            if (!TryGetLoginId(out var loginId))
                return Unauthorized(new { success = false, message = "Valid X-Login-Id header is required." });

            if (queryId <= 0)
                return BadRequest(new { success = false, message = "Invalid QueryId." });

            try
            {
                var closed = await _repository.CloseQueryAsync(queryId, loginId, cancellationToken);
                if (!closed)
                    return NotFound(new { success = false, message = "Query not found or already closed." });

                return Ok(new { success = true, status = "Closed", message = "Query closed successfully." });
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = ex.Message });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error closing QueryId {QueryId}", queryId);
                return StatusCode(500, new { success = false, message = "Unable to close query." });
            }
        }






    }

