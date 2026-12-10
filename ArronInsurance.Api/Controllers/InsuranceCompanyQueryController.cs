using ArronInsurance.Api.DTOs.InsuranceCompanyRfq;
using ArronInsurance.Api.Repositories;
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

    public InsuranceCompanyQueryController(
        IInsuranceCompanyQueryRepository repository,
        ILogger<InsuranceCompanyQueryController> logger)
    {
        _repository = repository;
        _logger = logger;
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
            var queryId = await _repository.CreateQueryAsync(
                responseId, request, loginId, cancellationToken);

            return Ok(new
            {
                success = true,
                queryId,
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
            await _repository.ReplyAsync(queryId, request, loginId, cancellationToken);

            return Ok(new { success = true, message = "Reply sent successfully." });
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

