

//using ArronInsurance.Api.DTOs;
//using ArronInsurance.Api.DTOs.InsuranceCompanyRfq;
//using ArronInsurance.Api.Repositories;
//using Microsoft.AspNetCore.Authorization;
//using Microsoft.AspNetCore.Mvc;

//using Microsoft.Data.SqlClient;
//using System.Data;
//using OfficeOpenXml;
//using OfficeOpenXml.Style;
//using System.Drawing;
//using IAR.MVC10.Models.IAR;
//using IAR.MVC10.Services.IAR;
//using System.IO;
//using System.Linq;
//using System.Text.RegularExpressions;

//namespace ArronInsurance.Api.Controllers
//{
//    [ApiController]
//    [Route("api/insurance-company-rfq")]
//    [Authorize]
//    public class InsuranceCompanyRfqController : ControllerBase
//    {
//        private readonly IInsuranceCompanyRfqRepository _repository;
//        private readonly IConfiguration _configuration;
//        private readonly ILogger<InsuranceCompanyRfqController> _logger;
//        private readonly IGenerateSlipRepository _generateSlipRepository;
//        private readonly IGenerateSlipExportService _generateSlipExportService;

//        public InsuranceCompanyRfqController(
//        IInsuranceCompanyRfqRepository repository,
//        IConfiguration configuration,
//        ILogger<InsuranceCompanyRfqController> logger,
//        IGenerateSlipRepository generateSlipRepository,
//        IGenerateSlipExportService generateSlipExportService)
//        {
//            _repository = repository;
//            _configuration = configuration;
//            _logger = logger;

//            _generateSlipRepository = generateSlipRepository;
//            _generateSlipExportService = generateSlipExportService;
//        }

//        // GET: api/insurance-company-rfq/companies
//        [HttpGet("companies")]
//        public async Task<IActionResult> GetCompanies()
//        {
//            try
//            {
//                var companies = await _repository.GetCompaniesAsync();
//                return Ok(companies);
//            }
//            catch (Exception ex)
//            {
//                _logger.LogError(ex, "Error fetching insurance companies.");

//                return StatusCode(500, new
//                {
//                    success = false,
//                    message = "Unable to fetch insurance companies."
//                });
//            }
//        }

//        // GET: api/insurance-company-rfq/companies/7/recipients
//        [HttpGet("companies/{companyId:long}/recipients")]
//        public async Task<IActionResult> GetRecipients(long companyId)
//        {
//            if (companyId <= 0)
//            {
//                return BadRequest(new
//                {
//                    success = false,
//                    message = "Invalid insurance company ID."
//                });
//            }

//            try
//            {
//                var recipients =
//                    await _repository.GetRecipientsAsync(companyId);

//                return Ok(recipients);
//            }
//            catch (Exception ex)
//            {
//                _logger.LogError(
//                    ex,
//                    "Error fetching recipients for CompanyId {CompanyId}.",
//                    companyId);

//                return StatusCode(500, new
//                {
//                    success = false,
//                    message = "Unable to fetch insurance company recipients."
//                });
//            }
//        }

//        // POST: api/insurance-company-rfq/assign
//        [HttpPost("assign")]
//        public async Task<IActionResult> AssignRfq(
//            [FromBody] InsuranceCompanyRfqAssignmentRequest request)
//        {
//            if (!int.TryParse(
//                Request.Headers["X-Login-Id"].ToString(),
//                out var loginId) || loginId <= 0)
//            {
//                return Unauthorized(new
//                {
//                    success = false,
//                    message = "A valid X-Login-Id header is required."
//                });
//            }

//            try
//            {
//                await _repository.SaveAssignmentAsync(request, loginId);

//                return Ok(new
//                {
//                    success = true,
//                    message = "RFQ assignment saved successfully."
//                });
//            }
//            catch (ArgumentException ex)
//            {
//                return BadRequest(new
//                {
//                    success = false,
//                    message = ex.Message
//                });
//            }
//            catch (Exception ex)
//            {
//                _logger.LogError(ex, "Error assigning RFQ to insurance company.");

//                return StatusCode(500, new
//                {
//                    success = false,
//                    message = "Unable to save RFQ assignment."
//                });
//            }
//        }




//        // GET: api/insurance-company-rfq/rfqs?productCode=IAR
//        [HttpGet("rfqs")]
//        public async Task<IActionResult> GetInsuranceCompanyRfqs(
//            [FromQuery] string productCode,
//            CancellationToken cancellationToken)
//        {
//            if (!int.TryParse(
//                Request.Headers["X-Login-Id"].ToString(),
//                out var loginId) || loginId <= 0)
//            {
//                return Unauthorized(new
//                {
//                    success = false,
//                    message = "A valid X-Login-Id header is required."
//                });
//            }

//            if (string.IsNullOrWhiteSpace(productCode))
//            {
//                return BadRequest(new
//                {
//                    success = false,
//                    message = "Product code is required."
//                });
//            }

//            productCode = productCode.Trim().ToUpperInvariant();

//            if (productCode != "CGL" &&
//        productCode != "IAR" &&
//        productCode != "ALL")
//            {
//                return BadRequest(new
//                {
//                    success = false,
//                    message = "Invalid product code. Allowed values: CGL, IAR, ALL."
//                });
//            }
//            try
//            {
//                var rfqs = await _repository.GetInsuranceCompanyRfqsAsync(
//                    loginId,
//                    productCode,
//                    cancellationToken);

//                return Ok(new
//                {
//                    success = true,
//                    productCode,
//                    data = rfqs
//                });
//            }
//            catch (Exception ex)
//            {
//                _logger.LogError(
//                    ex,
//                    "Error fetching {ProductCode} RFQs for LoginId {LoginId}.",
//                    productCode,
//                    loginId);

//                return StatusCode(500, new
//                {
//                    success = false,
//                    message = "Unable to fetch assigned RFQs."
//                });
//            }
//        }









//        // POST: api/insurance-company-rfq/rfqs/{assignmentId}/response
//        [HttpPost("rfqs/{assignmentId:long}/response")]
//        public async Task<IActionResult> SaveInsuranceCompanyRfqResponse(
//            long assignmentId,
//            [FromBody] InsuranceCompanyRfqResponseSaveRequest request,
//            CancellationToken cancellationToken)
//        {
//            if (!int.TryParse(Request.Headers["X-Login-Id"].ToString(), out var loginId)
//                || loginId <= 0)
//            {
//                return Unauthorized(new
//                {
//                    success = false,
//                    message = "Valid login is required."
//                });
//            }

//            if (assignmentId <= 0)
//            {
//                return BadRequest(new
//                {
//                    success = false,
//                    message = "Invalid AssignmentId."
//                });
//            }

//            if (request == null)
//            {
//                return BadRequest(new
//                {
//                    success = false,
//                    message = "Response data is required."
//                });
//            }

//            try
//            {
//                var result = await _repository.SaveInsuranceCompanyRfqResponseAsync(
//                    assignmentId,
//                    request,
//                    loginId,
//                    cancellationToken);

//                return Ok(new
//                {
//                    success = true,
//                    responseId = result.ResponseId,
//                    message = result.Message
//                });
//            }
//            catch (UnauthorizedAccessException ex)
//            {
//                return Unauthorized(new
//                {
//                    success = false,
//                    message = ex.Message
//                });
//            }
//            catch (ArgumentException ex)
//            {
//                return BadRequest(new
//                {
//                    success = false,
//                    message = ex.Message
//                });
//            }
//            catch (Exception ex)
//            {
//                _logger.LogError(
//                    ex,
//                    "Error saving insurance company RFQ response for AssignmentId {AssignmentId}.",
//                    assignmentId);

//                return StatusCode(500, new
//                {
//                    success = false,
//                    message = "Unable to save RFQ response. Please try again."
//                });
//            }
//        }



//        // GET: api/insurance-company-rfq/rfqs/{assignmentId}/response
//        [HttpGet("rfqs/{assignmentId:long}/response")]
//        public async Task<IActionResult> GetInsuranceCompanyRfqResponse(
//            long assignmentId,
//            CancellationToken cancellationToken)
//        {
//            if (!int.TryParse(Request.Headers["X-Login-Id"].ToString(), out var loginId)
//                || loginId <= 0)
//            {
//                return Unauthorized(new
//                {
//                    success = false,
//                    message = "Valid login is required."
//                });
//            }

//            if (assignmentId <= 0)
//            {
//                return BadRequest(new
//                {
//                    success = false,
//                    message = "Invalid AssignmentId."
//                });
//            }

//            try
//            {
//                var response = await _repository.GetInsuranceCompanyRfqResponseAsync(
//                    assignmentId,
//                    loginId,
//                    cancellationToken);

//                return Ok(new
//                {
//                    success = true,
//                    data = response
//                });
//            }
//            catch (UnauthorizedAccessException ex)
//            {
//                return Unauthorized(new
//                {
//                    success = false,
//                    message = ex.Message
//                });
//            }
//            catch (ArgumentException ex)
//            {
//                return BadRequest(new
//                {
//                    success = false,
//                    message = ex.Message
//                });
//            }
//            catch (Exception ex)
//            {
//                _logger.LogError(
//                    ex,
//                    "Error fetching insurance company RFQ response for AssignmentId {AssignmentId}.",
//                    assignmentId);

//                return StatusCode(500, new
//                {
//                    success = false,
//                    message = "Unable to fetch RFQ response."
//                });
//            }
//        }

//        // POST: api/insurance-company-rfq/rfqs/{assignmentId}/iar-overall-remark
//        [HttpPost("rfqs/{assignmentId:long}/iar-overall-remark")]
//        public async Task<IActionResult> SaveIarOverallRemark(
//            long assignmentId,
//            [FromBody] IarInsuranceCompanyOverallRemarkRequestDto request,
//            CancellationToken cancellationToken)
//        {
//            if (!int.TryParse(Request.Headers["X-Login-Id"].ToString(), out var loginId)
//                || loginId <= 0)
//            {
//                return Unauthorized(new
//                {
//                    success = false,
//                    message = "Valid login is required."
//                });
//            }

//            if (assignmentId <= 0 || request == null)
//            {
//                return BadRequest(new
//                {
//                    success = false,
//                    message = "Invalid AssignmentId or request data."
//                });
//            }

//            try
//            {
//                await _repository.SaveIarOverallRemarkForAssignmentAsync(
//                    assignmentId,
//                    request.OverallRemark,
//                    loginId,
//                    cancellationToken);

//                return Ok(new
//                {
//                    success = true,
//                    message = "IAR Overall Remark saved successfully."
//                });
//            }
//            catch (UnauthorizedAccessException ex)
//            {
//                return Unauthorized(new
//                {
//                    success = false,
//                    message = ex.Message
//                });
//            }
//            catch (Exception ex)
//            {
//                _logger.LogError(
//                    ex,
//                    "Error saving IAR Overall Remark for AssignmentId {AssignmentId}.",
//                    assignmentId);

//                return StatusCode(500, new
//                {
//                    success = false,
//                    message = "Unable to save IAR Overall Remark."
//                });
//            }
//        }


//        // GET: api/insurance-company-rfq/rfqs/{assignmentId}/iar-overall-remark
//        [HttpGet("rfqs/{assignmentId:long}/iar-overall-remark")]
//        public async Task<IActionResult> GetIarOverallRemark(
//            long assignmentId,
//            CancellationToken cancellationToken)
//        {
//            if (!int.TryParse(Request.Headers["X-Login-Id"].ToString(), out var loginId)
//                || loginId <= 0)
//            {
//                return Unauthorized(new
//                {
//                    success = false,
//                    message = "Valid login is required."
//                });
//            }

//            if (assignmentId <= 0)
//            {
//                return BadRequest(new
//                {
//                    success = false,
//                    message = "Invalid AssignmentId."
//                });
//            }

//            try
//            {
//                var overallRemark =
//                    await _repository.GetIarOverallRemarkForAssignmentAsync(
//                        assignmentId,
//                        loginId,
//                        cancellationToken);

//                return Ok(new
//                {
//                    success = true,
//                    overallRemark
//                });
//            }
//            catch (UnauthorizedAccessException ex)
//            {
//                return Unauthorized(new
//                {
//                    success = false,
//                    message = ex.Message
//                });
//            }
//            catch (Exception ex)
//            {
//                _logger.LogError(
//                    ex,
//                    "Error fetching IAR Overall Remark for AssignmentId {AssignmentId}.",
//                    assignmentId);

//                return StatusCode(500, new
//                {
//                    success = false,
//                    message = "Unable to fetch IAR Overall Remark."
//                });
//            }
//        }



//        //        // GET: api/insurance-company-rfq/notifications/{responseId}/download
//        //        [HttpGet("notifications/{responseId:long}/download")]
//        //        public async Task<IActionResult> DownloadIarConsolidatedExcel(
//        //            long responseId,
//        //            CancellationToken cancellationToken)
//        //        {
//        //            if (!int.TryParse(
//        //                Request.Headers["X-Login-Id"].ToString(),
//        //                out var loginId) || loginId <= 0)
//        //            {
//        //                return Unauthorized();
//        //            }

//        //            if (responseId <= 0)
//        //                return BadRequest("Invalid ResponseId.");

//        //            try
//        //            {
//        //                await using var connection = new SqlConnection(
//        //                    _configuration.GetConnectionString("InsuranceDb"));

//        //                await connection.OpenAsync(cancellationToken);

//        //                // Verify that this response belongs to a notification
//        //                // received by the original sender.
//        //                const string verifySql = @"
//        //            SELECT TOP 1
//        //                A.QuoteId,
//        //                A.QuotationId
//        //            FROM dbo.Portal_Notification N
//        //            INNER JOIN dbo.RFQ_InsuranceCompany_Response R
//        //                ON R.ResponseId = N.ResponseId
//        //            INNER JOIN dbo.RFQ_InsuranceCompany_Assignment A
//        //                ON A.AssignmentId = R.AssignmentId
//        //            WHERE N.ResponseId = @ResponseId
//        //              AND N.RecipientLoginId = @LoginId
//        //              AND A.SentByLoginId = @LoginId
//        //              AND A.ProductCode = 'IAR'
//        //              AND R.ResponseStatus = 'Submitted';";

//        //                long quoteId;
//        //                long quotationId;

//        //                await using (var cmd = new SqlCommand(verifySql, connection))
//        //                {
//        //                    cmd.Parameters.Add("@ResponseId", SqlDbType.BigInt).Value = responseId;
//        //                    cmd.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

//        //                    await using var reader =
//        //                        await cmd.ExecuteReaderAsync(cancellationToken);

//        //                    if (!await reader.ReadAsync(cancellationToken))
//        //                        return Forbid();

//        //                    quoteId = Convert.ToInt64(reader["QuoteId"]);
//        //                    quotationId = Convert.ToInt64(reader["QuotationId"]);
//        //                }

//        //                // Get all submitted insurer responses for this same IAR quote.
//        //                const string responseSql = @"
//        //            SELECT
//        //                R.ResponseId,
//        //                A.Ins_CompanyId,
//        //                COALESCE(C.CompanyName, 'Insurance Company') AS CompanyName,
//        //                IR.OverallRemark
//        //            FROM dbo.RFQ_InsuranceCompany_Assignment A
//        //            INNER JOIN dbo.RFQ_InsuranceCompany_Response R
//        //                ON R.AssignmentId = A.AssignmentId
//        //            LEFT JOIN C358413_imguru.Insurance_Company_Master_New C
//        //                ON C.PK_CompanyID = A.Ins_CompanyId
//        //            LEFT JOIN dbo.RFQ_IAR_InsuranceCompany_Response IR
//        //                ON IR.ResponseId = R.ResponseId
//        //            WHERE A.QuoteId = @QuoteId
//        //              AND A.QuotationId = @QuotationId
//        //              AND A.SentByLoginId = @LoginId
//        //              AND A.ProductCode = 'IAR'
//        //              AND R.ResponseStatus = 'Submitted'
//        //            ORDER BY C.CompanyName;";

//        //                var responses = new DataTable();

//        //                await using (var cmd = new SqlCommand(responseSql, connection))
//        //                {
//        //                    cmd.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = quoteId;
//        //                    cmd.Parameters.Add("@QuotationId", SqlDbType.BigInt).Value = quotationId;
//        //                    cmd.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

//        //                    using var adapter = new SqlDataAdapter(cmd);
//        //                    adapter.Fill(responses);
//        //                }

//        //                if (responses.Rows.Count == 0)
//        //                    return NotFound("No submitted insurer responses found.");

//        //                var responseIds = responses.AsEnumerable()
//        //                    .Select(x => x.Field<long>("ResponseId"))
//        //                    .ToList();

//        //                var fields = new DataTable();
//        //                var details = new DataTable();

//        //                var idParameters = string.Join(",",
//        //                    responseIds.Select((x, i) => $"@id{i}"));

//        //                const string fieldsSql = @"
//        //            SELECT ResponseId, FieldCode, FieldValue
//        //            FROM dbo.RFQ_InsuranceCompany_Response_Field
//        //            WHERE ResponseId IN ({0});";

//        //                const string detailsSql = @"
//        //            SELECT ResponseId, SectionCode, ItemKey,
//        //                   ItemDescription, Agreed, Remark
//        //            FROM dbo.RFQ_InsuranceCompany_Response_Detail
//        //            WHERE ResponseId IN ({0})
//        //            ORDER BY SectionCode, ItemKey;";

//        //                await using (var cmd = new SqlCommand(
//        //                    string.Format(fieldsSql, idParameters), connection))
//        //                {
//        //                    for (int i = 0; i < responseIds.Count; i++)
//        //                        cmd.Parameters.Add($"@id{i}", SqlDbType.BigInt).Value = responseIds[i];

//        //                    using var adapter = new SqlDataAdapter(cmd);
//        //                    adapter.Fill(fields);
//        //                }

//        //                await using (var cmd = new SqlCommand(
//        //                    string.Format(detailsSql, idParameters), connection))
//        //                {
//        //                    for (int i = 0; i < responseIds.Count; i++)
//        //                        cmd.Parameters.Add($"@id{i}", SqlDbType.BigInt).Value = responseIds[i];

//        //                    using var adapter = new SqlDataAdapter(cmd);
//        //                    adapter.Fill(details);
//        //                }

//        //                ExcelPackage.License.SetNonCommercialPersonal("Adani");

//        //                using var package = new ExcelPackage();

//        //                // Sheet 1: Consolidated IAR Responses
//        //                var ws = package.Workbook.Worksheets.Add("RFQ-IAR");

//        //                ws.Cells[1, 1].Value = "IAR INSURANCE COMPANY RESPONSE COMPARISON";
//        //                ws.Cells[1, 1, 1, Math.Max(3, 1 + responses.Rows.Count * 2)]
//        //                    .Merge = true;

//        //                ws.Cells[1, 1].Style.Font.Bold = true;
//        //                ws.Cells[1, 1].Style.Font.Size = 14;

//        //                ws.Cells[3, 1].Value = "S.No.";
//        //                ws.Cells[3, 2].Value = "Particulars";

//        //                int col = 3;

//        //                foreach (DataRow insurer in responses.Rows)
//        //                {
//        //                    string companyName = Convert.ToString(insurer["CompanyName"]) ?? "";

//        //                    ws.Cells[2, col, 2, col + 1].Merge = true;
//        //                    ws.Cells[2, col].Value = companyName;

//        //                    ws.Cells[3, col].Value = "Agreed / Not Agreed";
//        //                    ws.Cells[3, col + 1].Value = "Remark";

//        //                    col += 2;
//        //                }

//        //                // Add all unique response items.
//        //                var uniqueItems = details.AsEnumerable()
//        //                    .GroupBy(x => new
//        //                    {
//        //                        Section = x.Field<string>("SectionCode") ?? "",
//        //                        Key = x.Field<string>("ItemKey") ?? "",
//        //                        Description = x.Field<string>("ItemDescription") ?? ""
//        //                    })
//        //                    .Select(x => x.Key)
//        //                    .ToList();

//        //                int row = 4;
//        //                int serial = 1;

//        //                foreach (var item in uniqueItems)
//        //                {
//        //                    ws.Cells[row, 1].Value = serial++;
//        //                    ws.Cells[row, 2].Value =
//        //                        string.IsNullOrWhiteSpace(item.Description)
//        //                            ? item.Key
//        //                            : item.Description;

//        //                    col = 3;

//        //                    foreach (DataRow insurer in responses.Rows)
//        //                    {
//        //                        long currentResponseId =
//        //                            Convert.ToInt64(insurer["ResponseId"]);

//        //                        var matched = details.AsEnumerable().FirstOrDefault(x =>
//        //                            x.Field<long>("ResponseId") == currentResponseId &&
//        //                            (x.Field<string>("SectionCode") ?? "") == item.Section &&
//        //                            (x.Field<string>("ItemKey") ?? "") == item.Key);

//        //                        if (matched != null)
//        //                        {
//        //                            ws.Cells[row, col].Value =
//        //                                matched.IsNull("Agreed")
//        //                                    ? ""
//        //                                    : Convert.ToBoolean(matched["Agreed"])
//        //                                        ? "Agreed"
//        //                                        : "Not Agreed";

//        //                            ws.Cells[row, col + 1].Value =
//        //                                matched["Remark"] == DBNull.Value
//        //                                    ? ""
//        //                                    : matched["Remark"].ToString();
//        //                        }

//        //                        col += 2;
//        //                    }

//        //                    row++;
//        //                }

//        //                // Premium, capacity and overall remark summary.
//        //                row += 2;

//        //                ws.Cells[row, 1].Value = "INSURER SUMMARY";
//        //                ws.Cells[row, 1].Style.Font.Bold = true;
//        //                row++;

//        //                ws.Cells[row, 1].Value = "Insurance Company";
//        //                ws.Cells[row, 2].Value = "Premium incl. GST";
//        //                ws.Cells[row, 3].Value = "Capacity";
//        //                ws.Cells[row, 4].Value = "Overall Remark";

//        //                foreach (DataRow insurer in responses.Rows)
//        //                {
//        //                    row++;

//        //                    long currentResponseId =
//        //                        Convert.ToInt64(insurer["ResponseId"]);

//        //                    ws.Cells[row, 1].Value = insurer["CompanyName"];

//        //                    string? premium = fields.AsEnumerable()
//        //                        .FirstOrDefault(x =>
//        //                            x.Field<long>("ResponseId") == currentResponseId &&
//        //                            x.Field<string>("FieldCode") == "PREMIUM_INCL_GST")
//        //                        ?.Field<string>("FieldValue");

//        //                    string? capacity = fields.AsEnumerable()
//        //                        .FirstOrDefault(x =>
//        //                            x.Field<long>("ResponseId") == currentResponseId &&
//        //                            x.Field<string>("FieldCode") == "BAGIC_CAPACITY")
//        //                        ?.Field<string>("FieldValue");

//        //                    ws.Cells[row, 2].Value = premium ?? "";
//        //                    ws.Cells[row, 3].Value = capacity ?? "";
//        //                    ws.Cells[row, 4].Value = insurer["OverallRemark"] == DBNull.Value
//        //                        ? ""
//        //                        : insurer["OverallRemark"].ToString();
//        //                }

//        //                // Formatting
//        //                using (var header = ws.Cells[2, 1, 3, Math.Max(4, 2 + responses.Rows.Count * 2)])
//        //                {
//        //                    header.Style.Font.Bold = true;
//        //                    header.Style.Fill.PatternType = ExcelFillStyle.Solid;
//        //                    header.Style.Fill.BackgroundColor.SetColor(Color.LightSteelBlue);
//        //                    header.Style.WrapText = true;
//        //                }

//        //                ws.Cells[ws.Dimension.Address].Style.VerticalAlignment =
//        //                    ExcelVerticalAlignment.Center;

//        //                ws.Cells[ws.Dimension.Address].Style.WrapText = true;
//        //                ws.Cells.AutoFitColumns();

//        //                // Other two sheets retained as response workbook tabs.
//        //                //package.Workbook.Worksheets.Add("IAR Annexure 1");
//        //                //package.Workbook.Worksheets.Add("IAR Claim exp.");


//        //                // =====================================================
//        //                // SHEET 2 - IAR ANNEXURE 1 (LIVE QUOTATION DATA)
//        //                // =====================================================

//        //                var ws2 = package.Workbook.Worksheets.Add("IAR Annexure 1");

//        //                const string annexureSql = @"
//        //    SELECT
//        //        IAR_Listed_Entity,
//        //        IAR_Building_amount,
//        //        IAR_PlantAndMachinery_amount,
//        //        IAR_StockAndPocess_amount,
//        //        IAR_Furniture_amount,
//        //        IAR_OtherContents_amount
//        //    FROM C358413_imguru.IAR_Insured_Details_Location_Wise
//        //    WHERE IAR_QuotationId = @QuotationId
//        //    ORDER BY IAR_Location_Wise_ID;";

//        //                var annexureData = new DataTable();

//        //                await using (var cmd = new SqlCommand(annexureSql, connection))
//        //                {
//        //                    cmd.Parameters.Add("@QuotationId", SqlDbType.BigInt)
//        //                        .Value = quotationId;

//        //                    using var adapter = new SqlDataAdapter(cmd);
//        //                    adapter.Fill(annexureData);
//        //                }

//        //                ws2.Cells[1, 1, 1, 7].Merge = true;
//        //                ws2.Cells[1, 1].Value =
//        //                    "IAR ANNEXURE 1 - Location Wise Sum Insured";

//        //                string[] annexureHeaders =
//        //                {
//        //    "Company Name",
//        //    "MD",
//        //    "MBD (already\nconsidered in MD SI)",
//        //    "Stocks",
//        //    "BI",
//        //    "Other",
//        //    "Total"
//        //};

//        //                for (int c = 1; c <= 7; c++)
//        //                {
//        //                    ws2.Cells[2, c].Value = annexureHeaders[c - 1];
//        //                }

//        //                int ar = 3;

//        //                foreach (DataRow item in annexureData.Rows)
//        //                {
//        //                    decimal building = item["IAR_Building_amount"] == DBNull.Value
//        //                        ? 0 : Convert.ToDecimal(item["IAR_Building_amount"]);

//        //                    decimal plant = item["IAR_PlantAndMachinery_amount"] == DBNull.Value
//        //                        ? 0 : Convert.ToDecimal(item["IAR_PlantAndMachinery_amount"]);

//        //                    decimal stock = item["IAR_StockAndPocess_amount"] == DBNull.Value
//        //                        ? 0 : Convert.ToDecimal(item["IAR_StockAndPocess_amount"]);

//        //                    decimal furniture = item["IAR_Furniture_amount"] == DBNull.Value
//        //                        ? 0 : Convert.ToDecimal(item["IAR_Furniture_amount"]);

//        //                    decimal other = item["IAR_OtherContents_amount"] == DBNull.Value
//        //                        ? 0 : Convert.ToDecimal(item["IAR_OtherContents_amount"]);

//        //                    decimal md = building + plant + furniture;
//        //                    decimal mbd = furniture;
//        //                    decimal total = md + stock + other;

//        //                    ws2.Cells[ar, 1].Value =
//        //                        item["IAR_Listed_Entity"]?.ToString() ?? "";

//        //                    ws2.Cells[ar, 2].Value = md;
//        //                    ws2.Cells[ar, 3].Value = mbd;
//        //                    ws2.Cells[ar, 4].Value = stock;
//        //                    ws2.Cells[ar, 5].Value = other;
//        //                    ws2.Cells[ar, 6].Value = other;
//        //                    ws2.Cells[ar, 7].Value = total;

//        //                    ar++;
//        //                }

//        //                ws2.Cells[ar, 1].Value = "Total";

//        //                for (int c = 2; c <= 7; c++)
//        //                {
//        //                    string colLetter = ExcelCellAddress.GetColumnLetter(c);

//        //                    if (ar > 3)
//        //                    {
//        //                        ws2.Cells[ar, c].Formula =
//        //                            $"SUM({colLetter}3:{colLetter}{ar - 1})";
//        //                    }
//        //                    else
//        //                    {
//        //                        ws2.Cells[ar, c].Value = 0;
//        //                    }

//        //                    ws2.Cells[ar, c].Style.Numberformat.Format = "#,##0";
//        //                }

//        //                ws2.Cells[1, 1, ar, 7].Style.Font.Name = "Arial";
//        //                ws2.Cells[1, 1, ar, 7].Style.WrapText = true;
//        //                ws2.Cells[1, 1, 2, 7].Style.Font.Bold = true;
//        //                ws2.Cells[1, 1, 2, 7].Style.Fill.PatternType =
//        //                    ExcelFillStyle.Solid;
//        //                ws2.Cells[1, 1, 2, 7].Style.Fill.BackgroundColor
//        //                    .SetColor(Color.LightSteelBlue);

//        //                ws2.Cells[1, 1, ar, 7].Style.Border.Top.Style =
//        //                    ExcelBorderStyle.Thin;
//        //                ws2.Cells[1, 1, ar, 7].Style.Border.Bottom.Style =
//        //                    ExcelBorderStyle.Thin;
//        //                ws2.Cells[1, 1, ar, 7].Style.Border.Left.Style =
//        //                    ExcelBorderStyle.Thin;
//        //                ws2.Cells[1, 1, ar, 7].Style.Border.Right.Style =
//        //                    ExcelBorderStyle.Thin;

//        //                ws2.Cells[1, 1, ar, 7].Style.VerticalAlignment =
//        //                    ExcelVerticalAlignment.Center;

//        //                ws2.Cells[1, 1, ar, 7].AutoFitColumns();

//        //                ws2.Column(1).Width = 35;
//        //                ws2.Column(3).Width = 25;
//        //                ws2.Column(6).Hidden = true;


//        //                // =====================================================
//        //                // SHEET 3 - IAR CLAIM EXPERIENCE (LIVE QUOTATION DATA)
//        //                // =====================================================

//        //                var ws3 = package.Workbook.Worksheets.Add("IAR Claim exp.");

//        //                const string claimsSql = @"
//        //    SELECT
//        //        Company_Name,
//        //        Year,
//        //        Premium_bef_GST,
//        //        Incurred_Claims
//        //    FROM C358413_imguru.IAR_Claim_Exp
//        //    WHERE QuotationId = @QuotationId
//        //    ORDER BY Company_Name, Year;";

//        //                var claimsData = new DataTable();

//        //                await using (var cmd = new SqlCommand(claimsSql, connection))
//        //                {
//        //                    cmd.Parameters.Add("@QuotationId", SqlDbType.BigInt)
//        //                        .Value = quotationId;

//        //                    using var adapter = new SqlDataAdapter(cmd);
//        //                    adapter.Fill(claimsData);
//        //                }

//        //                ws3.Cells[1, 1, 1, 4].Merge = true;
//        //                ws3.Cells[1, 1].Value = "CLAIMS EXPERIENCE";

//        //                string[] claimHeaders =
//        //                {
//        //    "Year",
//        //    "Premium\nbef. GST",
//        //    "Incurred\nclaims",
//        //    "Claims\nRatio"
//        //};

//        //                int cr = 2;

//        //                void AddClaimHeader()
//        //                {
//        //                    ws3.Cells[cr, 1, cr, 4].Merge = true;
//        //                    ws3.Cells[cr, 1].Value = "";

//        //                    cr++;

//        //                    for (int c = 1; c <= 4; c++)
//        //                    {
//        //                        ws3.Cells[cr, c].Value = claimHeaders[c - 1];
//        //                    }

//        //                    cr++;
//        //                }

//        //                void AddClaimRow(
//        //                    string year,
//        //                    decimal premium,
//        //                    decimal incurred,
//        //                    bool isTotal = false)
//        //                {
//        //                    ws3.Cells[cr, 1].Value = year;
//        //                    ws3.Cells[cr, 2].Value = premium;
//        //                    ws3.Cells[cr, 3].Value = incurred;

//        //                    ws3.Cells[cr, 4].Formula =
//        //                        $"IFERROR(C{cr}/B{cr},0)";

//        //                    ws3.Cells[cr, 4].Style.Numberformat.Format = "0.00%";

//        //                    if (isTotal)
//        //                    {
//        //                        ws3.Cells[cr, 1, cr, 4].Style.Font.Bold = true;
//        //                    }

//        //                    cr++;
//        //                }

//        //                // Company-wise claim experience
//        //                var claimGroups = claimsData.AsEnumerable()
//        //                    .GroupBy(x => x["Company_Name"]?.ToString() ?? "")
//        //                    .OrderBy(x => x.Key)
//        //                    .ToList();

//        //                foreach (var group in claimGroups)
//        //                {
//        //                    ws3.Cells[cr, 1, cr, 4].Merge = true;
//        //                    ws3.Cells[cr, 1].Value = group.Key;
//        //                    ws3.Cells[cr, 1].Style.Font.Bold = true;

//        //                    cr++;

//        //                    for (int c = 1; c <= 4; c++)
//        //                        ws3.Cells[cr, c].Value = claimHeaders[c - 1];

//        //                    cr++;

//        //                    decimal companyPremium = 0;
//        //                    decimal companyIncurred = 0;

//        //                    foreach (DataRow item in group)
//        //                    {
//        //                        decimal premium = item["Premium_bef_GST"] == DBNull.Value
//        //                            ? 0 : Convert.ToDecimal(item["Premium_bef_GST"]);

//        //                        decimal incurred = item["Incurred_Claims"] == DBNull.Value
//        //                            ? 0 : Convert.ToDecimal(item["Incurred_Claims"]);

//        //                        AddClaimRow(
//        //                            item["Year"]?.ToString() ?? "",
//        //                            premium,
//        //                            incurred);

//        //                        companyPremium += premium;
//        //                        companyIncurred += incurred;
//        //                    }

//        //                    AddClaimRow(
//        //                        "TOTAL",
//        //                        companyPremium,
//        //                        companyIncurred,
//        //                        true);

//        //                    cr++;
//        //                }

//        //                // Consolidated claim experience
//        //                if (claimsData.Rows.Count > 0)
//        //                {
//        //                    ws3.Cells[cr, 1, cr, 4].Merge = true;
//        //                    ws3.Cells[cr, 1].Value = "TOTAL (Consolidated)";
//        //                    ws3.Cells[cr, 1].Style.Font.Bold = true;

//        //                    cr++;

//        //                    for (int c = 1; c <= 4; c++)
//        //                        ws3.Cells[cr, c].Value = claimHeaders[c - 1];

//        //                    cr++;

//        //                    decimal consolidatedPremium = 0;
//        //                    decimal consolidatedIncurred = 0;

//        //                    var yearGroups = claimsData.AsEnumerable()
//        //                        .GroupBy(x => x["Year"]?.ToString() ?? "")
//        //                        .OrderBy(x => x.Key);

//        //                    foreach (var yearGroup in yearGroups)
//        //                    {
//        //                        decimal premium = yearGroup.Sum(x =>
//        //                            x["Premium_bef_GST"] == DBNull.Value
//        //                                ? 0 : Convert.ToDecimal(x["Premium_bef_GST"]));

//        //                        decimal incurred = yearGroup.Sum(x =>
//        //                            x["Incurred_Claims"] == DBNull.Value
//        //                                ? 0 : Convert.ToDecimal(x["Incurred_Claims"]));

//        //                        AddClaimRow(yearGroup.Key, premium, incurred);

//        //                        consolidatedPremium += premium;
//        //                        consolidatedIncurred += incurred;
//        //                    }

//        //                    AddClaimRow(
//        //                        "TOTAL",
//        //                        consolidatedPremium,
//        //                        consolidatedIncurred,
//        //                        true);
//        //                }

//        //                ws3.Cells[1, 1, cr, 4].Style.Font.Name = "Arial";
//        //                ws3.Cells[1, 1, cr, 4].Style.WrapText = true;
//        //                ws3.Cells[1, 1, cr, 4].Style.VerticalAlignment =
//        //                    ExcelVerticalAlignment.Center;

//        //                ws3.Cells[1, 1, 1, 4].Style.Font.Bold = true;
//        //                ws3.Cells[1, 1, 1, 4].Style.Fill.PatternType =
//        //                    ExcelFillStyle.Solid;
//        //                ws3.Cells[1, 1, 1, 4].Style.Fill.BackgroundColor
//        //                    .SetColor(Color.LightSteelBlue);

//        //                ws3.Cells[1, 1, cr, 4].AutoFitColumns();

//        //                ws3.Column(1).Width = 22;
//        //                ws3.Column(2).Width = 20;
//        //                ws3.Column(3).Width = 20;
//        //                ws3.Column(4).Width = 16;

//        //                ws3.Cells[1, 1, cr, 4].Style.Border.Top.Style =
//        //                    ExcelBorderStyle.Thin;
//        //                ws3.Cells[1, 1, cr, 4].Style.Border.Bottom.Style =
//        //                    ExcelBorderStyle.Thin;
//        //                ws3.Cells[1, 1, cr, 4].Style.Border.Left.Style =
//        //                    ExcelBorderStyle.Thin;
//        //                ws3.Cells[1, 1, cr, 4].Style.Border.Right.Style =
//        //                    ExcelBorderStyle.Thin;

//        //                var fileBytes = package.GetAsByteArray();

//        //                return File(
//        //                    fileBytes,
//        //                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
//        //                    $"IAR_Consolidated_Response_{quoteId}_{quotationId}.xlsx");
//        //            }
//        //            catch (Exception ex)
//        //            {
//        //                _logger.LogError(
//        //                    ex,
//        //                    "Error generating IAR consolidated response Excel. ResponseId: {ResponseId}",
//        //                    responseId
//        //                );

//        //                return StatusCode(500, new
//        //                {
//        //                    success = false,
//        //                    message = ex.Message,
//        //                    innerException = ex.InnerException?.Message
//        //                });
//        //            }
//        //        }




//        [HttpGet("notifications/{responseId:long}/download")]
//        public async Task<IActionResult> DownloadIarConsolidatedExcel(
//            long responseId,
//            CancellationToken cancellationToken)
//        {
//            if (!int.TryParse(
//                Request.Headers["X-Login-Id"].ToString(),
//                out var loginId) || loginId <= 0)
//            {
//                return Unauthorized(new
//                {
//                    success = false,
//                    message = "Valid login is required."
//                });
//            }

//            if (responseId <= 0)
//            {
//                return BadRequest(new
//                {
//                    success = false,
//                    message = "Invalid ResponseId."
//                });
//            }

//            try
//            {
//                await using var connection = new SqlConnection(
//                    _configuration.GetConnectionString("InsuranceDb"));

//                await connection.OpenAsync(cancellationToken);

//                // =========================================================
//                // STEP 1: VERIFY ORIGINAL SENDER AUTHORIZATION
//                // =========================================================

//                const string verifySql = @"
//            SELECT TOP 1
//                A.QuoteId,
//                A.QuotationId
//            FROM dbo.Portal_Notification N
//            INNER JOIN dbo.RFQ_InsuranceCompany_Response R
//                ON R.ResponseId = N.ResponseId
//            INNER JOIN dbo.RFQ_InsuranceCompany_Assignment A
//                ON A.AssignmentId = R.AssignmentId
//            WHERE N.ResponseId = @ResponseId
//              AND N.RecipientLoginId = @LoginId
//              AND A.SentByLoginId = @LoginId
//              AND A.ProductCode = 'IAR'
//              AND R.ResponseStatus = 'Submitted';";

//                long quoteId;
//                long quotationId;

//                await using (var cmd = new SqlCommand(verifySql, connection))
//                {
//                    cmd.Parameters.Add("@ResponseId", SqlDbType.BigInt).Value = responseId;
//                    cmd.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

//                    await using var reader =
//                        await cmd.ExecuteReaderAsync(cancellationToken);

//                    if (!await reader.ReadAsync(cancellationToken))
//                    {
//                        return Forbid();
//                    }

//                    quoteId = Convert.ToInt64(reader["QuoteId"]);
//                    quotationId = Convert.ToInt64(reader["QuotationId"]);
//                }

//                // =========================================================
//                // STEP 2: GET ALL SUBMITTED INSURER RESPONSES
//                // =========================================================

//                const string responseSql = @"
//            SELECT
//                R.ResponseId,
//                A.Ins_CompanyId,
//                COALESCE(C.CompanyName, 'Insurance Company') AS CompanyName,
//                IR.OverallRemark
//            FROM dbo.RFQ_InsuranceCompany_Assignment A
//            INNER JOIN dbo.RFQ_InsuranceCompany_Response R
//                ON R.AssignmentId = A.AssignmentId
//            LEFT JOIN C358413_imguru.Insurance_Company_Master_New C
//                ON C.PK_CompanyID = A.Ins_CompanyId
//            LEFT JOIN dbo.RFQ_IAR_InsuranceCompany_Response IR
//                ON IR.ResponseId = R.ResponseId
//            WHERE A.QuoteId = @QuoteId
//              AND A.QuotationId = @QuotationId
//              AND A.SentByLoginId = @LoginId
//              AND A.ProductCode = 'IAR'
//              AND R.ResponseStatus = 'Submitted'
//            ORDER BY C.CompanyName;";

//                var responses = new DataTable();

//                await using (var cmd = new SqlCommand(responseSql, connection))
//                {
//                    cmd.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = quoteId;
//                    cmd.Parameters.Add("@QuotationId", SqlDbType.BigInt).Value = quotationId;
//                    cmd.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

//                    using var adapter = new SqlDataAdapter(cmd);
//                    adapter.Fill(responses);
//                }

//                if (responses.Rows.Count == 0)
//                {
//                    return NotFound(new
//                    {
//                        success = false,
//                        message = "No submitted insurer responses found."
//                    });
//                }

//                var responseIds = responses.AsEnumerable()
//                    .Select(x => Convert.ToInt64(x["ResponseId"]))
//                    .ToList();

//                // =========================================================
//                // STEP 3: GET INSURER RESPONSE FIELDS AND DETAILS
//                // =========================================================

//                var fields = new DataTable();
//                var details = new DataTable();

//                string idParameters = string.Join(",",
//                    responseIds.Select((x, i) => $"@id{i}"));

//                const string fieldsSql = @"
//            SELECT ResponseId, FieldCode, FieldValue
//            FROM dbo.RFQ_InsuranceCompany_Response_Field
//            WHERE ResponseId IN ({0});";

//                const string detailsSql = @"
//            SELECT
//                ResponseId,
//                SectionCode,
//                ItemKey,
//                ItemDescription,
//                Agreed,
//                Remark
//            FROM dbo.RFQ_InsuranceCompany_Response_Detail
//            WHERE ResponseId IN ({0})
//            ORDER BY SectionCode, ItemKey;";

//                await using (var cmd = new SqlCommand(
//                    string.Format(fieldsSql, idParameters), connection))
//                {
//                    for (int i = 0; i < responseIds.Count; i++)
//                    {
//                        cmd.Parameters.Add($"@id{i}", SqlDbType.BigInt)
//                            .Value = responseIds[i];
//                    }

//                    using var adapter = new SqlDataAdapter(cmd);
//                    adapter.Fill(fields);
//                }

//                await using (var cmd = new SqlCommand(
//                    string.Format(detailsSql, idParameters), connection))
//                {
//                    for (int i = 0; i < responseIds.Count; i++)
//                    {
//                        cmd.Parameters.Add($"@id{i}", SqlDbType.BigInt)
//                            .Value = responseIds[i];
//                    }

//                    using var adapter = new SqlDataAdapter(cmd);
//                    adapter.Fill(details);
//                }

//                // =========================================================
//                // STEP 4: LOAD ORIGINAL GENERATE SLIP WORKBOOK
//                // =========================================================

//                var iarModel = await _generateSlipRepository.GetAsync(
//                    quoteId,
//                    quotationId,
//                    0,
//                    cancellationToken);

//                if (iarModel == null)
//                {
//                    return NotFound(new
//                    {
//                        success = false,
//                        message = "Original IAR quotation data not found."
//                    });
//                }


//                // =========================================================
//                // FIX: REMOVE PRE-CALCULATED TOTAL ROWS BEFORE BUILDEXCEL
//                // =========================================================

//                // Remove the pre-calculated consolidated company.
//                // BuildExcel itself creates the consolidated section.
//                iarModel.ClaimCompanies.RemoveAll(company =>
//                    string.Equals(
//                        company.CompanyName?.Trim(),
//                        "TOTAL (Consolidated)",
//                        StringComparison.OrdinalIgnoreCase));

//                // Remove company-wise TOTAL rows.
//                // BuildExcel itself calculates and writes these totals.
//                foreach (var company in iarModel.ClaimCompanies)
//                {
//                    company.Rows.RemoveAll(claimRow =>
//                        string.Equals(
//                            claimRow.Year?.Trim(),
//                            "TOTAL",
//                            StringComparison.OrdinalIgnoreCase));
//                }

//                // Generate original workbook after cleanup.
//                byte[] originalExcel =
//                    _generateSlipExportService.BuildExcel(iarModel);

//                // Existing GenerateSlip BuildExcel is reused.
//                // It creates the original RFQ-IAR, Annexure and Claim sheets.
//                //byte[] originalExcel =
//                //    _generateSlipExportService.BuildExcel(iarModel);

//                using var originalStream = new MemoryStream(originalExcel);
//                using var package = new ExcelPackage(originalStream);

//                var ws = package.Workbook.Worksheets["RFQ-IAR"];

//                if (ws == null || ws.Dimension == null)
//                {
//                    return StatusCode(500, new
//                    {
//                        success = false,
//                        message = "Original RFQ-IAR worksheet not found."
//                    });
//                }

//                int originalLastRow = ws.Dimension.End.Row;

//                // =========================================================
//                // STEP 5: MAP ORIGINAL QUOTATION PARTICULARS
//                // =========================================================

//                string NormalizeText(string? value)
//                {
//                    if (string.IsNullOrWhiteSpace(value))
//                        return "";

//                    return Regex.Replace(
//                        value.Trim().ToLowerInvariant(),
//                        @"[\s\-_./(),:;]+",
//                        "");
//                }

//                var quotationRowMap = new Dictionary<string, int>(
//                    StringComparer.OrdinalIgnoreCase);

//                for (int r = 1; r <= originalLastRow; r++)
//                {
//                    string particulars =
//                        Convert.ToString(ws.Cells[r, 2].Value) ?? "";

//                    string normalized = NormalizeText(particulars);

//                    if (!string.IsNullOrWhiteSpace(normalized))
//                    {
//                        quotationRowMap.TryAdd(normalized, r);
//                    }
//                }

//                // =========================================================
//                // STEP 6: ADD INSURER COLUMNS FROM COLUMN D ONWARDS
//                // =========================================================

//                var headerColor = Color.FromArgb(201, 216, 240);

//                int insurerStartColumn = 4;
//                int insurerIndex = 0;

//                foreach (DataRow insurer in responses.Rows)
//                {
//                    long currentResponseId =
//                        Convert.ToInt64(insurer["ResponseId"]);

//                    string companyName =
//                        Convert.ToString(insurer["CompanyName"])
//                        ?? "Insurance Company";

//                    int agreedColumn =
//                        insurerStartColumn + (insurerIndex * 2);

//                    int remarkColumn = agreedColumn + 1;

//                    // Company name heading in row 15.
//                    ws.Cells[15, agreedColumn, 15, remarkColumn].Merge = true;

//                    ws.Cells[15, agreedColumn].Value = companyName;

//                    var companyHeader =
//                        ws.Cells[15, agreedColumn, 15, remarkColumn];

//                    companyHeader.Style.Font.Bold = true;
//                    companyHeader.Style.Fill.PatternType = ExcelFillStyle.Solid;
//                    companyHeader.Style.Fill.BackgroundColor.SetColor(headerColor);
//                    companyHeader.Style.HorizontalAlignment =
//                        ExcelHorizontalAlignment.Center;
//                    companyHeader.Style.VerticalAlignment =
//                        ExcelVerticalAlignment.Center;
//                    companyHeader.Style.WrapText = true;

//                    // Subheaders in row 16.
//                    ws.Cells[16, agreedColumn].Value = "Agreed / Not Agreed";
//                    ws.Cells[16, remarkColumn].Value = "Remark";

//                    for (int c = agreedColumn; c <= remarkColumn; c++)
//                    {
//                        var cell = ws.Cells[16, c];

//                        cell.Style.Font.Bold = true;
//                        cell.Style.Fill.PatternType = ExcelFillStyle.Solid;
//                        cell.Style.Fill.BackgroundColor.SetColor(headerColor);
//                        cell.Style.HorizontalAlignment =
//                            ExcelHorizontalAlignment.Center;
//                        cell.Style.VerticalAlignment =
//                            ExcelVerticalAlignment.Center;
//                        cell.Style.WrapText = true;

//                        cell.Style.Border.Top.Style = ExcelBorderStyle.Thin;
//                        cell.Style.Border.Bottom.Style = ExcelBorderStyle.Thin;
//                        cell.Style.Border.Left.Style = ExcelBorderStyle.Thin;
//                        cell.Style.Border.Right.Style = ExcelBorderStyle.Thin;
//                    }

//                    // -----------------------------------------------------
//                    // MATCH INSURER DETAILS WITH EXISTING QUOTATION ROWS
//                    // -----------------------------------------------------

//                    var insurerDetails = details.AsEnumerable()
//                        .Where(x =>
//                            Convert.ToInt64(x["ResponseId"]) == currentResponseId)
//                        .ToList();

//                    foreach (DataRow detail in insurerDetails)
//                    {
//                        string itemDescription =
//                            detail["ItemDescription"] == DBNull.Value
//                                ? ""
//                                : Convert.ToString(detail["ItemDescription"]) ?? "";

//                        string itemKey =
//                            detail["ItemKey"] == DBNull.Value
//                                ? ""
//                                : Convert.ToString(detail["ItemKey"]) ?? "";

//                        int matchedRow = 0;

//                        string normalizedDescription =
//                            NormalizeText(itemDescription);

//                        if (!string.IsNullOrWhiteSpace(normalizedDescription))
//                        {
//                            quotationRowMap.TryGetValue(
//                                normalizedDescription,
//                                out matchedRow);
//                        }

//                        // Fallback: try ItemKey against original Particulars.
//                        if (matchedRow == 0)
//                        {
//                            string normalizedKey = NormalizeText(itemKey);

//                            if (!string.IsNullOrWhiteSpace(normalizedKey))
//                            {
//                                quotationRowMap.TryGetValue(
//                                    normalizedKey,
//                                    out matchedRow);
//                            }
//                        }

//                        // Never overwrite or recreate original A:C quotation data.
//                        if (matchedRow == 0)
//                            continue;

//                        ws.Cells[matchedRow, agreedColumn].Value =
//                            detail["Agreed"] == DBNull.Value
//                                ? ""
//                                : Convert.ToBoolean(detail["Agreed"])
//                                    ? "Agreed"
//                                    : "Not Agreed";

//                        ws.Cells[matchedRow, remarkColumn].Value =
//                            detail["Remark"] == DBNull.Value
//                                ? ""
//                                : Convert.ToString(detail["Remark"]);

//                        for (int c = agreedColumn; c <= remarkColumn; c++)
//                        {
//                            var responseCell = ws.Cells[matchedRow, c];

//                            responseCell.Style.WrapText = true;
//                            responseCell.Style.VerticalAlignment =
//                                ExcelVerticalAlignment.Top;

//                            responseCell.Style.Border.Top.Style =
//                                ExcelBorderStyle.Thin;
//                            responseCell.Style.Border.Bottom.Style =
//                                ExcelBorderStyle.Thin;
//                            responseCell.Style.Border.Left.Style =
//                                ExcelBorderStyle.Thin;
//                            responseCell.Style.Border.Right.Style =
//                                ExcelBorderStyle.Thin;
//                        }
//                    }

//                    insurerIndex++;
//                }

//                // =========================================================
//                // STEP 7: ADD PREMIUM, CAPACITY AND OVERALL REMARK SUMMARY
//                // =========================================================

//                int summaryRow = originalLastRow + 3;

//                ws.Cells[summaryRow, 1].Value = "INSURER SUMMARY";
//                ws.Cells[summaryRow, 1, summaryRow, 4].Merge = true;

//                var summaryTitle = ws.Cells[summaryRow, 1, summaryRow, 4];

//                summaryTitle.Style.Font.Bold = true;
//                summaryTitle.Style.Fill.PatternType = ExcelFillStyle.Solid;
//                summaryTitle.Style.Fill.BackgroundColor.SetColor(headerColor);

//                summaryRow++;

//                string[] summaryHeaders =
//                {
//            "Insurance Company",
//            "Premium incl. GST",
//            "Capacity",
//            "Overall Remark"
//        };

//                for (int c = 1; c <= 4; c++)
//                {
//                    var cell = ws.Cells[summaryRow, c];

//                    cell.Value = summaryHeaders[c - 1];
//                    cell.Style.Font.Bold = true;
//                    cell.Style.Fill.PatternType = ExcelFillStyle.Solid;
//                    cell.Style.Fill.BackgroundColor.SetColor(headerColor);
//                    cell.Style.WrapText = true;
//                }

//                summaryRow++;

//                foreach (DataRow insurer in responses.Rows)
//                {
//                    long currentResponseId =
//                        Convert.ToInt64(insurer["ResponseId"]);

//                    string? premium = fields.AsEnumerable()
//                        .FirstOrDefault(x =>
//                            Convert.ToInt64(x["ResponseId"]) == currentResponseId &&
//                            string.Equals(
//                                Convert.ToString(x["FieldCode"]),
//                                "PREMIUM_INCL_GST",
//                                StringComparison.OrdinalIgnoreCase))
//                        ?.Field<string>("FieldValue");

//                    string? capacity = fields.AsEnumerable()
//                        .FirstOrDefault(x =>
//                            Convert.ToInt64(x["ResponseId"]) == currentResponseId &&
//                            string.Equals(
//                                Convert.ToString(x["FieldCode"]),
//                                "BAGIC_CAPACITY",
//                                StringComparison.OrdinalIgnoreCase))
//                        ?.Field<string>("FieldValue");

//                    ws.Cells[summaryRow, 1].Value = insurer["CompanyName"];
//                    ws.Cells[summaryRow, 2].Value = premium ?? "";
//                    ws.Cells[summaryRow, 3].Value = capacity ?? "";

//                    ws.Cells[summaryRow, 4].Value =
//                        insurer["OverallRemark"] == DBNull.Value
//                            ? ""
//                            : Convert.ToString(insurer["OverallRemark"]);

//                    summaryRow++;
//                }

//                // =========================================================
//                // STEP 7A: ADD ONLY SUBMITTED OCCUPANCY / RATE FIELDS
//                //         AND IAR DEDUCTIBLE RESPONSES
//                // =========================================================

//                int extraSectionLastColumn = responses.Rows.Count + 1;
//                int extraRow = summaryRow + 2;

//                // Canonical field labels. Only non-empty fields actually saved
//                // by the insurer are written; no placeholder rows are generated.
//                var iarFieldLabels = new Dictionary<string, string>(
//                    StringComparer.OrdinalIgnoreCase)
//                {
//                    ["OCCUPANCY"] = "Selected Occupancy",
//                    ["OCCUPANCYNAME"] = "Selected Occupancy",
//                    ["TOTALSI"] = "Total Sum Insured",
//                    ["TOTALSUMINSURED"] = "Total Sum Insured",
//                    ["FIRERATE"] = "Fire Rate / Per Mille",
//                    ["EQRATE"] = "Earthquake Rate / Per Mille",
//                    ["EARTHQUAKERATE"] = "Earthquake Rate / Per Mille",
//                    ["STFIRATE"] = "STFI Rate / Per Mille",
//                    ["MBDRATE"] = "MBD Rate / Per Mille",
//                    ["MLOPRATE"] = "MLOP Rate / Per Mille",
//                    ["DISCOUNTPERCENT"] = "Discount (%)",
//                    ["DISCOUNTPERCENTAGE"] = "Discount (%)",
//                    ["FIREDISCOUNT"] = "Fire Discount (%)",
//                    ["GSTRATE"] = "GST Rate (%)",
//                    ["GST"] = "GST (%)",
//                    ["NETPREMIUM"] = "Net Premium",
//                    ["PREMIUMAFTERDISCOUNT"] = "Premium After Discount",
//                    ["KCLOADING"] = "KC Loading",
//                    ["KCLOADINGAMOUNT"] = "KC Loading Amount",
//                    ["PREMIUMINCLGST"] = "Premium Including GST",
//                    ["PREMIUM_INCL_GST"] = "Premium Including GST",
//                    ["PREMIUMPAYABLE"] = "Premium Payable",
//                    ["TOTALSUMINSURED"] = "Total Sum Insured",
//                    ["MBDSUMINSURED"] = "MBD Sum Insured",
//                    ["FLOPSUMINSURED"] = "FLOP Sum Insured",
//                    ["MLOPSUMINSURED"] = "MLOP Sum Insured",
//                    ["FIRERATE"] = "Fire Rate / Per Mille",
//                    ["EQRATE"] = "Earthquake Rate / Per Mille",
//                    ["STFIRATE"] = "STFI Rate / Per Mille",
//                    ["MBDRATE"] = "MBD Rate / Per Mille",
//                    ["FLOPRATE"] = "FLOP Rate / Per Mille",
//                    ["MLOPRATE"] = "MLOP Rate / Per Mille",
//                    ["FIREBASEPREMIUM"] = "Fire Premium (Before Discount)",
//                    ["FIREDISCOUNTAMOUNT"] = "Fire Discount Amount",
//                    ["FIREPREMIUMAFTERDISCOUNT"] = "Fire Premium After Discount",
//                    ["EQCHECKED"] = "Earthquake Selected",
//                    ["EQPREMIUM"] = "Earthquake Premium",
//                    ["STFICHECKED"] = "STFI Selected",
//                    ["STFIPREMIUM"] = "STFI Premium",
//                    ["MBDCHECKED"] = "MBD Selected",
//                    ["MBDPREMIUM"] = "MBD Premium",
//                    ["FLOPPREMIUM"] = "FLOP Premium",
//                    ["MLOPCHECKED"] = "MLOP Selected",
//                    ["MLOPPREMIUM"] = "MLOP Premium",
//                    ["KCLOADINGCHECKED"] = "Kachcha Construction Loading Selected",
//                    ["KCLOADINGPERCENT"] = "KC Loading (%)",
//                    ["ODDISCOUNT"] = "Fire Discount (%)",
//                    ["EQDISCOUNT"] = "Earthquake Discount (%)",
//                    ["STFIDISCOUNT"] = "STFI Discount (%)",
//                    ["MBDDISCOUNT"] = "MBD Discount (%)",
//                    ["MLOPDISCOUNT"] = "MLOP Discount (%)",
//                    ["IAROCCUPANCYNAME"] = "Selected Occupancy",
//                };

//                string NormalizeIarFieldCode(string? value)
//                {
//                    if (string.IsNullOrWhiteSpace(value))
//                        return "";

//                    return Regex.Replace(value, "[^a-zA-Z0-9]", "")
//                        .ToUpperInvariant();
//                }

//                var submittedIarFields = new Dictionary<string, Dictionary<long, string>>(
//                    StringComparer.OrdinalIgnoreCase);

//                foreach (DataRow field in fields.Rows)
//                {
//                    long fieldResponseId = Convert.ToInt64(field["ResponseId"]);
//                    string rawCode = Convert.ToString(field["FieldCode"]) ?? "";
//                    string normalizedCode = NormalizeIarFieldCode(rawCode);

//                    if (!iarFieldLabels.TryGetValue(normalizedCode, out var label))
//                        continue;

//                    string fieldValue = field["FieldValue"] == DBNull.Value
//                        ? ""
//                        : Convert.ToString(field["FieldValue"])?.Trim() ?? "";

//                    if (string.IsNullOrWhiteSpace(fieldValue))
//                        continue;

//                    // Collapse aliases (e.g. OCCUPANCYNAME / OCCUPANCY)
//                    // into one display row.
//                    string canonicalCode = normalizedCode switch
//                    {
//                        "OCCUPANCYNAME" => "OCCUPANCY",
//                        "IAROCCUPANCYNAME" => "OCCUPANCY",
//                        "IAROCCUPANCYID" => "OCCUPANCYID",
//                        "TOTALSUMINSURED" => "TOTALSI",
//                        "EARTHQUAKERATE" => "EQRATE",
//                        "DISCOUNTPERCENTAGE" => "DISCOUNTPERCENT",
//                        "PREMIUMINCLGST" => "PREMIUM_INCL_GST",
//                        _ => normalizedCode
//                    };

//                    if (!submittedIarFields.TryGetValue(canonicalCode, out var companyValues))
//                    {
//                        companyValues = new Dictionary<long, string>();
//                        submittedIarFields[canonicalCode] = companyValues;
//                    }

//                    if (!companyValues.ContainsKey(fieldResponseId))
//                        companyValues[fieldResponseId] = fieldValue;
//                }

//                var orderedIarFields = submittedIarFields
//                    .Where(x => !string.Equals(x.Key, "OCCUPANCYID", StringComparison.OrdinalIgnoreCase))
//                    .OrderBy(x =>
//                    {
//                        string[] order =
//                        {
//                            "OCCUPANCY", "FIRERATE", "EQRATE", "STFIRATE",
//                            "MBDRATE", "MLOPRATE", "ODDISCOUNT", "FIREDISCOUNT",
//                            "EQDISCOUNT", "STFIDISCOUNT", "MBDDISCOUNT", "MLOPDISCOUNT",
//                            "TOTALSI", "MBDSUMINSURED", "FLOPSUMINSURED", "MLOPSUMINSURED",
//                            "FIREBASEPREMIUM", "FIREDISCOUNTAMOUNT", "FIREPREMIUMAFTERDISCOUNT",
//                            "EQCHECKED", "EQPREMIUM", "STFICHECKED", "STFIPREMIUM",
//                            "MBDCHECKED", "MBDPREMIUM", "FLOPRATE", "FLOPPREMIUM",
//                            "MLOPCHECKED", "MLOPPREMIUM", "NETPREMIUM", "KCLOADINGCHECKED",
//                            "KCLOADINGPERCENT", "KCAMOUNT", "GSTRATE", "GSTAMOUNT",
//                            "PREMIUM_INCL_GST", "PREMIUMPAYABLE"
//                        };

//                        int index = Array.IndexOf(order, x.Key);
//                        return index < 0 ? int.MaxValue : index;
//                    })
//                    .ToList();

//                var occupancyRateCodes = new HashSet<string>(
//                    new[]
//                    {
//                        "OCCUPANCY", "FIRERATE", "EQRATE", "STFIRATE",
//                        "MBDRATE", "MLOPRATE", "ODDISCOUNT", "FIREDISCOUNT",
//                        "EQDISCOUNT", "STFIDISCOUNT", "MBDDISCOUNT", "MLOPDISCOUNT"
//                    },
//                    StringComparer.OrdinalIgnoreCase);

//                var occupancyRateFields = orderedIarFields
//                    .Where(x => occupancyRateCodes.Contains(x.Key))
//                    .ToList();

//                var premiumSummaryFields = orderedIarFields
//                    .Where(x => !occupancyRateCodes.Contains(x.Key))
//                    .ToList();

//                void WriteIarFieldSection(string sectionTitle, List<KeyValuePair<string, Dictionary<long, string>>> sectionFields)
//                {
//                    if (sectionFields.Count == 0)
//                        return;

//                    ws.Cells[extraRow, 1, extraRow, extraSectionLastColumn].Merge = true;
//                    ws.Cells[extraRow, 1].Value = sectionTitle;

//                    var sectionTitleRange = ws.Cells[extraRow, 1, extraRow, extraSectionLastColumn];
//                    sectionTitleRange.Style.Font.Bold = true;
//                    sectionTitleRange.Style.Fill.PatternType = ExcelFillStyle.Solid;
//                    sectionTitleRange.Style.Fill.BackgroundColor.SetColor(headerColor);
//                    sectionTitleRange.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;

//                    extraRow++;

//                    ws.Cells[extraRow, 1].Value = "Particulars";
//                    for (int i = 0; i < responses.Rows.Count; i++)
//                    {
//                        ws.Cells[extraRow, i + 2].Value =
//                            Convert.ToString(responses.Rows[i]["CompanyName"]) ?? "Insurance Company";
//                    }

//                    for (int c = 1; c <= extraSectionLastColumn; c++)
//                    {
//                        var headerCell = ws.Cells[extraRow, c];
//                        headerCell.Style.Font.Bold = true;
//                        headerCell.Style.Fill.PatternType = ExcelFillStyle.Solid;
//                        headerCell.Style.Fill.BackgroundColor.SetColor(headerColor);
//                        headerCell.Style.WrapText = true;
//                        headerCell.Style.Border.BorderAround(ExcelBorderStyle.Thin);
//                    }

//                    extraRow++;

//                    foreach (var fieldRow in sectionFields)
//                    {
//                        string label = iarFieldLabels[fieldRow.Key];

//                        if (fieldRow.Key == "OCCUPANCY") label = "Selected Occupancy";
//                        if (fieldRow.Key == "TOTALSI") label = "Total Sum Insured";
//                        if (fieldRow.Key == "EQRATE") label = "Earthquake Rate / Per Mille";
//                        if (fieldRow.Key == "DISCOUNTPERCENT") label = "Discount (%)";
//                        if (fieldRow.Key == "PREMIUM_INCL_GST") label = "Premium Including GST";

//                        ws.Cells[extraRow, 1].Value = label;

//                        for (int i = 0; i < responses.Rows.Count; i++)
//                        {
//                            long companyResponseId =
//                                Convert.ToInt64(responses.Rows[i]["ResponseId"]);

//                            ws.Cells[extraRow, i + 2].Value =
//                                fieldRow.Value.TryGetValue(companyResponseId, out var value)
//                                    ? value
//                                    : "";
//                        }

//                        for (int c = 1; c <= extraSectionLastColumn; c++)
//                        {
//                            var cell = ws.Cells[extraRow, c];
//                            cell.Style.WrapText = true;
//                            cell.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
//                            cell.Style.Border.BorderAround(ExcelBorderStyle.Thin);
//                        }

//                        extraRow++;
//                    }
//                }

//                WriteIarFieldSection("OCCUPANCY & APPLIED RATES", occupancyRateFields);
//                WriteIarFieldSection("PREMIUM SUMMARY – INSURANCE COMPANY WISE", premiumSummaryFields);

//                // Add deductible decision and remark rows from the existing
//                // generic response-detail table. Other sections remain untouched.
//                var deductibleRows = details.AsEnumerable()
//                    .Where(x => string.Equals(
//                        Convert.ToString(x["SectionCode"]),
//                        "IAR_DEDUCTIBLE",
//                        StringComparison.OrdinalIgnoreCase))
//                    .GroupBy(x => Convert.ToString(x["ItemKey"]) ?? "",
//                        StringComparer.OrdinalIgnoreCase)
//                    .Where(x => !string.IsNullOrWhiteSpace(x.Key))
//                    .ToList();

//                if (deductibleRows.Count > 0)
//                {
//                    extraRow += orderedIarFields.Count > 0 ? 1 : 0;

//                    ws.Cells[extraRow, 1, extraRow, extraSectionLastColumn].Merge = true;
//                    ws.Cells[extraRow, 1].Value = "DEDUCTIBLES";

//                    var deductibleTitle = ws.Cells[extraRow, 1, extraRow, extraSectionLastColumn];
//                    deductibleTitle.Style.Font.Bold = true;
//                    deductibleTitle.Style.Fill.PatternType = ExcelFillStyle.Solid;
//                    deductibleTitle.Style.Fill.BackgroundColor.SetColor(headerColor);
//                    deductibleTitle.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;

//                    extraRow++;

//                    ws.Cells[extraRow, 1].Value = "Deductible / Excess";
//                    for (int i = 0; i < responses.Rows.Count; i++)
//                    {
//                        ws.Cells[extraRow, i + 2].Value =
//                            Convert.ToString(responses.Rows[i]["CompanyName"]) ?? "Insurance Company";
//                    }

//                    for (int c = 1; c <= extraSectionLastColumn; c++)
//                    {
//                        var headerCell = ws.Cells[extraRow, c];
//                        headerCell.Style.Font.Bold = true;
//                        headerCell.Style.Fill.PatternType = ExcelFillStyle.Solid;
//                        headerCell.Style.Fill.BackgroundColor.SetColor(headerColor);
//                        headerCell.Style.WrapText = true;
//                        headerCell.Style.Border.BorderAround(ExcelBorderStyle.Thin);
//                    }

//                    extraRow++;

//                    foreach (var deductibleGroup in deductibleRows)
//                    {
//                        var firstDetail = deductibleGroup.First();
//                        string description = firstDetail["ItemDescription"] == DBNull.Value
//                            ? deductibleGroup.Key
//                            : Convert.ToString(firstDetail["ItemDescription"]) ?? deductibleGroup.Key;

//                        ws.Cells[extraRow, 1].Value = description;

//                        for (int i = 0; i < responses.Rows.Count; i++)
//                        {
//                            long companyResponseId =
//                                Convert.ToInt64(responses.Rows[i]["ResponseId"]);

//                            var insurerDetail = deductibleGroup.FirstOrDefault(x =>
//                                Convert.ToInt64(x["ResponseId"]) == companyResponseId);

//                            if (insurerDetail == null)
//                            {
//                                ws.Cells[extraRow, i + 2].Value = "Not Responded";
//                                continue;
//                            }

//                            string agreedText = insurerDetail["Agreed"] == DBNull.Value
//                                ? ""
//                                : Convert.ToBoolean(insurerDetail["Agreed"])
//                                    ? "Agreed"
//                                    : "Not Agreed";

//                            string remarkText = insurerDetail["Remark"] == DBNull.Value
//                                ? ""
//                                : Convert.ToString(insurerDetail["Remark"]) ?? "";

//                            ws.Cells[extraRow, i + 2].Value =
//                                string.IsNullOrWhiteSpace(remarkText)
//                                    ? agreedText
//                                    : $"{agreedText} | Remark: {remarkText}";
//                        }

//                        for (int c = 1; c <= extraSectionLastColumn; c++)
//                        {
//                            var cell = ws.Cells[extraRow, c];
//                            cell.Style.WrapText = true;
//                            cell.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
//                            cell.Style.Border.BorderAround(ExcelBorderStyle.Thin);
//                        }

//                        extraRow++;
//                    }
//                }

//                // Set readable widths for the additional comparison section only.
//                ws.Column(1).Width = Math.Max(ws.Column(1).Width, 30);
//                for (int c = 2; c <= extraSectionLastColumn; c++)
//                    ws.Column(c).Width = Math.Max(ws.Column(c).Width, 24);

//                // =========================================================
//                // STEP 8: FORMAT ADDED COLUMNS ONLY
//                // =========================================================

//                int lastInsurerColumn =
//                    insurerStartColumn + (insurerIndex * 2) - 1;

//                if (insurerIndex > 0)
//                {
//                    ws.Row(15).Height = 30;
//                    ws.Row(16).Height = 30;

//                    for (int c = insurerStartColumn;
//                         c <= lastInsurerColumn;
//                         c++)
//                    {
//                        ws.Column(c).Width =
//                            (c % 2 == 0) ? 22 : 30;
//                    }

//                    ws.Cells[
//                        15,
//                        insurerStartColumn,
//                        originalLastRow,
//                        lastInsurerColumn
//                    ].Style.WrapText = true;
//                }

//                // Summary borders and formatting.
//                int summaryFirstRow = originalLastRow + 3;

//                for (int r = summaryFirstRow; r < summaryRow; r++)
//                {
//                    for (int c = 1; c <= 4; c++)
//                    {
//                        var cell = ws.Cells[r, c];

//                        cell.Style.Border.Top.Style = ExcelBorderStyle.Thin;
//                        cell.Style.Border.Bottom.Style = ExcelBorderStyle.Thin;
//                        cell.Style.Border.Left.Style = ExcelBorderStyle.Thin;
//                        cell.Style.Border.Right.Style = ExcelBorderStyle.Thin;

//                        cell.Style.VerticalAlignment =
//                            ExcelVerticalAlignment.Center;
//                        cell.Style.WrapText = true;
//                    }
//                }

//                ws.Column(1).Width = Math.Max(ws.Column(1).Width, 12);
//                ws.Column(2).Width = Math.Max(ws.Column(2).Width, 35);
//                ws.Column(3).Width = Math.Max(ws.Column(3).Width, 50);

//                // IMPORTANT:
//                // IAR Annexure 1 and IAR Claim exp. are already populated
//                // by the original GenerateSlip BuildExcel() method.
//                // Do not recreate or overwrite those worksheets.

//                // =========================================================
//                // STEP 9: DOWNLOAD EXCEL
//                // =========================================================

//                byte[] fileBytes = package.GetAsByteArray();

//                return File(
//                    fileBytes,
//                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
//                    $"IAR_Consolidated_Response_{quoteId}_{quotationId}.xlsx");
//            }
//            catch (Exception ex)
//            {
//                _logger.LogError(
//                    ex,
//                    "Error generating IAR consolidated response Excel. ResponseId: {ResponseId}",
//                    responseId);

//                return StatusCode(500, new
//                {
//                    success = false,
//                    message = ex.Message,
//                    innerException = ex.InnerException?.Message
//                });
//            }
//        }






//        // GET: api/insurance-company-rfq/iar-comparison?quoteId=123&quotationId=456
//        [HttpGet("iar-comparison")]
//        public async Task<IActionResult> GetIarComparison(
//            [FromQuery] long quoteId,
//            [FromQuery] long quotationId,
//            CancellationToken cancellationToken)
//        {
//            if (!int.TryParse(
//                Request.Headers["X-Login-Id"].ToString(),
//                out var loginId) || loginId <= 0)
//            {
//                return Unauthorized(new
//                {
//                    success = false,
//                    message = "Valid login is required."
//                });
//            }

//            if (quoteId <= 0 || quotationId <= 0)
//            {
//                return BadRequest(new
//                {
//                    success = false,
//                    message = "Valid QuoteId and QuotationId are required."
//                });
//            }

//            try
//            {
//                await using var connection = new SqlConnection(
//                    _configuration.GetConnectionString("InsuranceDb"));

//                await connection.OpenAsync(cancellationToken);

//                // Only assignments created by the logged-in original sender.
//                // Include pending companies also.
//                //    const string responseSql = @"
//                //SELECT
//                //    A.AssignmentId,
//                //    R.ResponseId,
//                //    A.Ins_CompanyId,
//                //    COALESCE(C.CompanyName, 'Insurance Company') AS CompanyName,
//                //    CASE
//                //        WHEN R.ResponseStatus = 'Submitted' THEN 'Responded'
//                //        ELSE ISNULL(A.Status, 'Pending')
//                //    END AS ResponseStatus,
//                //    IR.OverallRemark
//                //FROM dbo.RFQ_InsuranceCompany_Assignment A
//                //LEFT JOIN dbo.RFQ_InsuranceCompany_Response R
//                //    ON R.AssignmentId = A.AssignmentId
//                //   AND R.ResponseStatus = 'Submitted'
//                //LEFT JOIN C358413_imguru.Insurance_Company_Master_New C
//                //    ON C.PK_CompanyID = A.Ins_CompanyId
//                //LEFT JOIN dbo.RFQ_IAR_InsuranceCompany_Response IR
//                //    ON IR.ResponseId = R.ResponseId
//                //WHERE A.QuoteId = @QuoteId
//                //  AND A.QuotationId = @QuotationId
//                //  AND A.SentByLoginId = @LoginId
//                //  AND A.ProductCode = 'IAR'
//                //ORDER BY C.CompanyName;";


//                const string responseSql = @"
//    WITH CompanyAssignments AS
//    (
//        SELECT
//            A.AssignmentId,
//            R.ResponseId,
//            A.Ins_CompanyId,
//            COALESCE(C.CompanyName, 'Insurance Company') AS CompanyName,
//            CASE
//                WHEN R.ResponseStatus = 'Submitted' THEN 'Responded'
//                ELSE ISNULL(A.Status, 'Pending')
//            END AS ResponseStatus,
//            IR.OverallRemark,
//            ROW_NUMBER() OVER
//            (
//                PARTITION BY A.Ins_CompanyId
//                ORDER BY
//                    CASE WHEN R.ResponseId IS NOT NULL THEN 0 ELSE 1 END,
//                    A.AssignmentId DESC,
//                    R.ResponseId DESC
//            ) AS RowNum
//        FROM dbo.RFQ_InsuranceCompany_Assignment A

//        OUTER APPLY
//        (
//            SELECT TOP 1
//                R1.ResponseId,
//                R1.ResponseStatus
//            FROM dbo.RFQ_InsuranceCompany_Response R1
//            WHERE R1.AssignmentId = A.AssignmentId
//              AND R1.ResponseStatus = 'Submitted'
//            ORDER BY R1.ResponseId DESC
//        ) R

//        LEFT JOIN C358413_imguru.Insurance_Company_Master_New C
//            ON C.PK_CompanyID = A.Ins_CompanyId

//        LEFT JOIN dbo.RFQ_IAR_InsuranceCompany_Response IR
//            ON IR.ResponseId = R.ResponseId

//        WHERE A.QuoteId = @QuoteId
//          AND A.QuotationId = @QuotationId
//          AND A.SentByLoginId = @LoginId
//          AND A.ProductCode = 'IAR'
//    )
//    SELECT
//        AssignmentId,
//        ResponseId,
//        Ins_CompanyId,
//        CompanyName,
//        ResponseStatus,
//        OverallRemark
//    FROM CompanyAssignments
//    WHERE RowNum = 1
//    ORDER BY CompanyName;";
//                var companies = new DataTable();

//                await using (var command = new SqlCommand(responseSql, connection))
//                {
//                    command.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = quoteId;
//                    command.Parameters.Add("@QuotationId", SqlDbType.BigInt).Value = quotationId;
//                    command.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

//                    using var adapter = new SqlDataAdapter(command);
//                    adapter.Fill(companies);
//                }

//                if (companies.Rows.Count == 0)
//                {
//                    return NotFound(new
//                    {
//                        success = false,
//                        message = "No IAR insurance company assignments found."
//                    });
//                }

//                var responseIds = companies.AsEnumerable()
//                    .Where(x => x["ResponseId"] != DBNull.Value)
//                    .Select(x => Convert.ToInt64(x["ResponseId"]))
//                    .Distinct()
//                    .ToList();

//                var details = new DataTable();
//                var fields = new DataTable();

//                if (responseIds.Count > 0)
//                {
//                    var parameters = string.Join(",",
//                        responseIds.Select((x, i) => $"@id{i}"));

//                    string detailsSql = $@"
//                SELECT
//                    ResponseId,
//                    SectionCode,
//                    ItemKey,
//                    ItemDescription,
//                    Agreed,
//                    Remark
//                FROM dbo.RFQ_InsuranceCompany_Response_Detail
//                WHERE ResponseId IN ({parameters})
//                ORDER BY SectionCode, ItemKey;";

//                    await using (var command = new SqlCommand(detailsSql, connection))
//                    {
//                        for (int i = 0; i < responseIds.Count; i++)
//                        {
//                            command.Parameters.Add($"@id{i}", SqlDbType.BigInt)
//                                .Value = responseIds[i];
//                        }

//                        using var adapter = new SqlDataAdapter(command);
//                        adapter.Fill(details);
//                    }

//                    string fieldsSql = $@"
//                SELECT
//                    ResponseId,
//                    FieldCode,
//                    FieldValue
//                FROM dbo.RFQ_InsuranceCompany_Response_Field
//                WHERE ResponseId IN ({parameters});";

//                    await using (var command = new SqlCommand(fieldsSql, connection))
//                    {
//                        for (int i = 0; i < responseIds.Count; i++)
//                        {
//                            command.Parameters.Add($"@id{i}", SqlDbType.BigInt)
//                                .Value = responseIds[i];
//                        }

//                        using var adapter = new SqlDataAdapter(command);
//                        adapter.Fill(fields);
//                    }
//                }

//                var result = companies.AsEnumerable().Select(company =>
//                {
//                    long responseId = company["ResponseId"] == DBNull.Value
//                        ? 0
//                        : Convert.ToInt64(company["ResponseId"]);

//                    var companyDetails = details.AsEnumerable()
//                        .Where(x => Convert.ToInt64(x["ResponseId"]) == responseId)
//                        .Select(x => new
//                        {
//                            sectionCode = Convert.ToString(x["SectionCode"]) ?? "",
//                            itemKey = Convert.ToString(x["ItemKey"]) ?? "",
//                            itemDescription = x["ItemDescription"] == DBNull.Value
//                                ? ""
//                                : Convert.ToString(x["ItemDescription"]),
//                            agreed = x["Agreed"] == DBNull.Value
//                                ? (bool?)null
//                                : Convert.ToBoolean(x["Agreed"]),
//                            remark = x["Remark"] == DBNull.Value
//                                ? ""
//                                : Convert.ToString(x["Remark"])
//                        })
//                        .ToList();

//                    string? GetField(string fieldCode)
//                    {
//                        return fields.AsEnumerable()
//                            .Where(x =>
//                                Convert.ToInt64(x["ResponseId"]) == responseId &&
//                                string.Equals(
//                                    Convert.ToString(x["FieldCode"]),
//                                    fieldCode,
//                                    StringComparison.OrdinalIgnoreCase))
//                            .Select(x => x["FieldValue"] == DBNull.Value
//                                ? null
//                                : Convert.ToString(x["FieldValue"]))
//                            .FirstOrDefault();
//                    }

//                    return new
//                    {
//                        assignmentId = Convert.ToInt64(company["AssignmentId"]),
//                        responseId,
//                        companyId = Convert.ToInt32(company["Ins_CompanyId"]),
//                        companyName = Convert.ToString(company["CompanyName"]),
//                        responseStatus = Convert.ToString(company["ResponseStatus"]),
//                        premiumInclGst = GetField("PREMIUM_INCL_GST"),
//                        capacity = GetField("BAGIC_CAPACITY"),
//                        overallRemark = company["OverallRemark"] == DBNull.Value
//                            ? ""
//                            : Convert.ToString(company["OverallRemark"]),
//                        details = companyDetails,
//                        responseFields = fields.AsEnumerable()
//                            .Where(x => Convert.ToInt64(x["ResponseId"]) == responseId)
//                            .Select(x => new
//                            {
//                                fieldCode = Convert.ToString(x["FieldCode"]) ?? "",
//                                fieldValue = x["FieldValue"] == DBNull.Value
//                                    ? ""
//                                    : Convert.ToString(x["FieldValue"]) ?? ""
//                            })
//                            .ToList()
//                    };
//                }).ToList();

//                return Ok(new
//                {
//                    success = true,
//                    quoteId,
//                    quotationId,
//                    data = result
//                });
//            }
//            catch (Exception ex)
//            {
//                _logger.LogError(
//                    ex,
//                    "Error loading IAR comparison for QuoteId {QuoteId}, QuotationId {QuotationId}.",
//                    quoteId,
//                    quotationId);

//                return StatusCode(500, new
//                {
//                    success = false,
//                    message = "Unable to load IAR comparison."
//                });
//            }
//        }


//    }
//}


//het




//using ArronInsurance.Api.DTOs;
//using ArronInsurance.Api.DTOs.InsuranceCompanyRfq;
//using ArronInsurance.Api.Repositories;
//using Microsoft.AspNetCore.Authorization;
//using Microsoft.AspNetCore.Mvc;

//using Microsoft.Data.SqlClient;
//using System.Data;
//using OfficeOpenXml;
//using OfficeOpenXml.Style;
//using System.Drawing;
//using IAR.MVC10.Models.IAR;
//using IAR.MVC10.Services.IAR;
//using System.IO;
//using System.Linq;
//using System.Text.RegularExpressions;

//namespace ArronInsurance.Api.Controllers
//{
//    [ApiController]
//    [Route("api/insurance-company-rfq")]
//    [Authorize]
//    public class InsuranceCompanyRfqController : ControllerBase
//    {
//        private readonly IInsuranceCompanyRfqRepository _repository;
//        private readonly IConfiguration _configuration;
//        private readonly ILogger<InsuranceCompanyRfqController> _logger;
//        private readonly IGenerateSlipRepository _generateSlipRepository;
//        private readonly IGenerateSlipExportService _generateSlipExportService;

//        public InsuranceCompanyRfqController(
//        IInsuranceCompanyRfqRepository repository,
//        IConfiguration configuration,
//        ILogger<InsuranceCompanyRfqController> logger,
//        IGenerateSlipRepository generateSlipRepository,
//        IGenerateSlipExportService generateSlipExportService)
//        {
//            _repository = repository;
//            _configuration = configuration;
//            _logger = logger;

//            _generateSlipRepository = generateSlipRepository;
//            _generateSlipExportService = generateSlipExportService;
//        }

//        // GET: api/insurance-company-rfq/companies
//        [HttpGet("companies")]
//        public async Task<IActionResult> GetCompanies()
//        {
//            try
//            {
//                var companies = await _repository.GetCompaniesAsync();
//                return Ok(companies);
//            }
//            catch (Exception ex)
//            {
//                _logger.LogError(ex, "Error fetching insurance companies.");

//                return StatusCode(500, new
//                {
//                    success = false,
//                    message = "Unable to fetch insurance companies."
//                });
//            }
//        }

//        // GET: api/insurance-company-rfq/companies/7/recipients
//        [HttpGet("companies/{companyId:long}/recipients")]
//        public async Task<IActionResult> GetRecipients(long companyId)
//        {
//            if (companyId <= 0)
//            {
//                return BadRequest(new
//                {
//                    success = false,
//                    message = "Invalid insurance company ID."
//                });
//            }

//            try
//            {
//                var recipients =
//                    await _repository.GetRecipientsAsync(companyId);

//                return Ok(recipients);
//            }
//            catch (Exception ex)
//            {
//                _logger.LogError(
//                    ex,
//                    "Error fetching recipients for CompanyId {CompanyId}.",
//                    companyId);

//                return StatusCode(500, new
//                {
//                    success = false,
//                    message = "Unable to fetch insurance company recipients."
//                });
//            }
//        }

//        // POST: api/insurance-company-rfq/assign
//        [HttpPost("assign")]
//        public async Task<IActionResult> AssignRfq(
//            [FromBody] InsuranceCompanyRfqAssignmentRequest request)
//        {
//            if (!int.TryParse(
//                Request.Headers["X-Login-Id"].ToString(),
//                out var loginId) || loginId <= 0)
//            {
//                return Unauthorized(new
//                {
//                    success = false,
//                    message = "A valid X-Login-Id header is required."
//                });
//            }

//            try
//            {
//                await _repository.SaveAssignmentAsync(request, loginId);

//                return Ok(new
//                {
//                    success = true,
//                    message = "RFQ assignment saved successfully."
//                });
//            }
//            catch (ArgumentException ex)
//            {
//                return BadRequest(new
//                {
//                    success = false,
//                    message = ex.Message
//                });
//            }
//            catch (Exception ex)
//            {
//                _logger.LogError(ex, "Error assigning RFQ to insurance company.");

//                return StatusCode(500, new
//                {
//                    success = false,
//                    message = "Unable to save RFQ assignment."
//                });
//            }
//        }




//        // GET: api/insurance-company-rfq/rfqs?productCode=IAR
//        [HttpGet("rfqs")]
//        public async Task<IActionResult> GetInsuranceCompanyRfqs(
//            [FromQuery] string productCode,
//            CancellationToken cancellationToken)
//        {
//            if (!int.TryParse(
//                Request.Headers["X-Login-Id"].ToString(),
//                out var loginId) || loginId <= 0)
//            {
//                return Unauthorized(new
//                {
//                    success = false,
//                    message = "A valid X-Login-Id header is required."
//                });
//            }

//            if (string.IsNullOrWhiteSpace(productCode))
//            {
//                return BadRequest(new
//                {
//                    success = false,
//                    message = "Product code is required."
//                });
//            }

//            productCode = productCode.Trim().ToUpperInvariant();

//            if (productCode != "CGL" &&
//        productCode != "IAR" &&
//        productCode != "ALL")
//            {
//                return BadRequest(new
//                {
//                    success = false,
//                    message = "Invalid product code. Allowed values: CGL, IAR, ALL."
//                });
//            }
//            try
//            {
//                var rfqs = await _repository.GetInsuranceCompanyRfqsAsync(
//                    loginId,
//                    productCode,
//                    cancellationToken);

//                return Ok(new
//                {
//                    success = true,
//                    productCode,
//                    data = rfqs
//                });
//            }
//            catch (Exception ex)
//            {
//                _logger.LogError(
//                    ex,
//                    "Error fetching {ProductCode} RFQs for LoginId {LoginId}.",
//                    productCode,
//                    loginId);

//                return StatusCode(500, new
//                {
//                    success = false,
//                    message = "Unable to fetch assigned RFQs."
//                });
//            }
//        }









//        // POST: api/insurance-company-rfq/rfqs/{assignmentId}/response
//        [HttpPost("rfqs/{assignmentId:long}/response")]
//        public async Task<IActionResult> SaveInsuranceCompanyRfqResponse(
//            long assignmentId,
//            [FromBody] InsuranceCompanyRfqResponseSaveRequest request,
//            CancellationToken cancellationToken)
//        {
//            if (!int.TryParse(Request.Headers["X-Login-Id"].ToString(), out var loginId)
//                || loginId <= 0)
//            {
//                return Unauthorized(new
//                {
//                    success = false,
//                    message = "Valid login is required."
//                });
//            }

//            if (assignmentId <= 0)
//            {
//                return BadRequest(new
//                {
//                    success = false,
//                    message = "Invalid AssignmentId."
//                });
//            }

//            if (request == null)
//            {
//                return BadRequest(new
//                {
//                    success = false,
//                    message = "Response data is required."
//                });
//            }

//            try
//            {
//                var result = await _repository.SaveInsuranceCompanyRfqResponseAsync(
//                    assignmentId,
//                    request,
//                    loginId,
//                    cancellationToken);

//                return Ok(new
//                {
//                    success = true,
//                    responseId = result.ResponseId,
//                    message = result.Message
//                });
//            }
//            catch (UnauthorizedAccessException ex)
//            {
//                return Unauthorized(new
//                {
//                    success = false,
//                    message = ex.Message
//                });
//            }
//            catch (ArgumentException ex)
//            {
//                return BadRequest(new
//                {
//                    success = false,
//                    message = ex.Message
//                });
//            }
//            catch (Exception ex)
//            {
//                _logger.LogError(
//                    ex,
//                    "Error saving insurance company RFQ response for AssignmentId {AssignmentId}.",
//                    assignmentId);

//                return StatusCode(500, new
//                {
//                    success = false,
//                    message = "Unable to save RFQ response. Please try again."
//                });
//            }
//        }



//        // GET: api/insurance-company-rfq/rfqs/{assignmentId}/response
//        [HttpGet("rfqs/{assignmentId:long}/response")]
//        public async Task<IActionResult> GetInsuranceCompanyRfqResponse(
//            long assignmentId,
//            CancellationToken cancellationToken)
//        {
//            if (!int.TryParse(Request.Headers["X-Login-Id"].ToString(), out var loginId)
//                || loginId <= 0)
//            {
//                return Unauthorized(new
//                {
//                    success = false,
//                    message = "Valid login is required."
//                });
//            }

//            if (assignmentId <= 0)
//            {
//                return BadRequest(new
//                {
//                    success = false,
//                    message = "Invalid AssignmentId."
//                });
//            }

//            try
//            {
//                var response = await _repository.GetInsuranceCompanyRfqResponseAsync(
//                    assignmentId,
//                    loginId,
//                    cancellationToken);

//                return Ok(new
//                {
//                    success = true,
//                    data = response
//                });
//            }
//            catch (UnauthorizedAccessException ex)
//            {
//                return Unauthorized(new
//                {
//                    success = false,
//                    message = ex.Message
//                });
//            }
//            catch (ArgumentException ex)
//            {
//                return BadRequest(new
//                {
//                    success = false,
//                    message = ex.Message
//                });
//            }
//            catch (Exception ex)
//            {
//                _logger.LogError(
//                    ex,
//                    "Error fetching insurance company RFQ response for AssignmentId {AssignmentId}.",
//                    assignmentId);

//                return StatusCode(500, new
//                {
//                    success = false,
//                    message = "Unable to fetch RFQ response."
//                });
//            }
//        }

//        // POST: api/insurance-company-rfq/rfqs/{assignmentId}/iar-overall-remark
//        [HttpPost("rfqs/{assignmentId:long}/iar-overall-remark")]
//        public async Task<IActionResult> SaveIarOverallRemark(
//            long assignmentId,
//            [FromBody] IarInsuranceCompanyOverallRemarkRequestDto request,
//            CancellationToken cancellationToken)
//        {
//            if (!int.TryParse(Request.Headers["X-Login-Id"].ToString(), out var loginId)
//                || loginId <= 0)
//            {
//                return Unauthorized(new
//                {
//                    success = false,
//                    message = "Valid login is required."
//                });
//            }

//            if (assignmentId <= 0 || request == null)
//            {
//                return BadRequest(new
//                {
//                    success = false,
//                    message = "Invalid AssignmentId or request data."
//                });
//            }

//            try
//            {
//                await _repository.SaveIarOverallRemarkForAssignmentAsync(
//                    assignmentId,
//                    request.OverallRemark,
//                    loginId,
//                    cancellationToken);

//                return Ok(new
//                {
//                    success = true,
//                    message = "IAR Overall Remark saved successfully."
//                });
//            }
//            catch (UnauthorizedAccessException ex)
//            {
//                return Unauthorized(new
//                {
//                    success = false,
//                    message = ex.Message
//                });
//            }
//            catch (Exception ex)
//            {
//                _logger.LogError(
//                    ex,
//                    "Error saving IAR Overall Remark for AssignmentId {AssignmentId}.",
//                    assignmentId);

//                return StatusCode(500, new
//                {
//                    success = false,
//                    message = "Unable to save IAR Overall Remark."
//                });
//            }
//        }


//        // GET: api/insurance-company-rfq/rfqs/{assignmentId}/iar-overall-remark
//        [HttpGet("rfqs/{assignmentId:long}/iar-overall-remark")]
//        public async Task<IActionResult> GetIarOverallRemark(
//            long assignmentId,
//            CancellationToken cancellationToken)
//        {
//            if (!int.TryParse(Request.Headers["X-Login-Id"].ToString(), out var loginId)
//                || loginId <= 0)
//            {
//                return Unauthorized(new
//                {
//                    success = false,
//                    message = "Valid login is required."
//                });
//            }

//            if (assignmentId <= 0)
//            {
//                return BadRequest(new
//                {
//                    success = false,
//                    message = "Invalid AssignmentId."
//                });
//            }

//            try
//            {
//                var overallRemark =
//                    await _repository.GetIarOverallRemarkForAssignmentAsync(
//                        assignmentId,
//                        loginId,
//                        cancellationToken);

//                return Ok(new
//                {
//                    success = true,
//                    overallRemark
//                });
//            }
//            catch (UnauthorizedAccessException ex)
//            {
//                return Unauthorized(new
//                {
//                    success = false,
//                    message = ex.Message
//                });
//            }
//            catch (Exception ex)
//            {
//                _logger.LogError(
//                    ex,
//                    "Error fetching IAR Overall Remark for AssignmentId {AssignmentId}.",
//                    assignmentId);

//                return StatusCode(500, new
//                {
//                    success = false,
//                    message = "Unable to fetch IAR Overall Remark."
//                });
//            }
//        }



//        //        // GET: api/insurance-company-rfq/notifications/{responseId}/download
//        //        [HttpGet("notifications/{responseId:long}/download")]
//        //        public async Task<IActionResult> DownloadIarConsolidatedExcel(
//        //            long responseId,
//        //            CancellationToken cancellationToken)
//        //        {
//        //            if (!int.TryParse(
//        //                Request.Headers["X-Login-Id"].ToString(),
//        //                out var loginId) || loginId <= 0)
//        //            {
//        //                return Unauthorized();
//        //            }

//        //            if (responseId <= 0)
//        //                return BadRequest("Invalid ResponseId.");

//        //            try
//        //            {
//        //                await using var connection = new SqlConnection(
//        //                    _configuration.GetConnectionString("InsuranceDb"));

//        //                await connection.OpenAsync(cancellationToken);

//        //                // Verify that this response belongs to a notification
//        //                // received by the original sender.
//        //                const string verifySql = @"
//        //            SELECT TOP 1
//        //                A.QuoteId,
//        //                A.QuotationId
//        //            FROM dbo.Portal_Notification N
//        //            INNER JOIN dbo.RFQ_InsuranceCompany_Response R
//        //                ON R.ResponseId = N.ResponseId
//        //            INNER JOIN dbo.RFQ_InsuranceCompany_Assignment A
//        //                ON A.AssignmentId = R.AssignmentId
//        //            WHERE N.ResponseId = @ResponseId
//        //              AND N.RecipientLoginId = @LoginId
//        //              AND A.SentByLoginId = @LoginId
//        //              AND A.ProductCode = 'IAR'
//        //              AND R.ResponseStatus = 'Submitted';";

//        //                long quoteId;
//        //                long quotationId;

//        //                await using (var cmd = new SqlCommand(verifySql, connection))
//        //                {
//        //                    cmd.Parameters.Add("@ResponseId", SqlDbType.BigInt).Value = responseId;
//        //                    cmd.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

//        //                    await using var reader =
//        //                        await cmd.ExecuteReaderAsync(cancellationToken);

//        //                    if (!await reader.ReadAsync(cancellationToken))
//        //                        return Forbid();

//        //                    quoteId = Convert.ToInt64(reader["QuoteId"]);
//        //                    quotationId = Convert.ToInt64(reader["QuotationId"]);
//        //                }

//        //                // Get all submitted insurer responses for this same IAR quote.
//        //                const string responseSql = @"
//        //            SELECT
//        //                R.ResponseId,
//        //                A.Ins_CompanyId,
//        //                COALESCE(C.CompanyName, 'Insurance Company') AS CompanyName,
//        //                IR.OverallRemark
//        //            FROM dbo.RFQ_InsuranceCompany_Assignment A
//        //            INNER JOIN dbo.RFQ_InsuranceCompany_Response R
//        //                ON R.AssignmentId = A.AssignmentId
//        //            LEFT JOIN C358413_imguru.Insurance_Company_Master_New C
//        //                ON C.PK_CompanyID = A.Ins_CompanyId
//        //            LEFT JOIN dbo.RFQ_IAR_InsuranceCompany_Response IR
//        //                ON IR.ResponseId = R.ResponseId
//        //            WHERE A.QuoteId = @QuoteId
//        //              AND A.QuotationId = @QuotationId
//        //              AND A.SentByLoginId = @LoginId
//        //              AND A.ProductCode = 'IAR'
//        //              AND R.ResponseStatus = 'Submitted'
//        //            ORDER BY C.CompanyName;";

//        //                var responses = new DataTable();

//        //                await using (var cmd = new SqlCommand(responseSql, connection))
//        //                {
//        //                    cmd.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = quoteId;
//        //                    cmd.Parameters.Add("@QuotationId", SqlDbType.BigInt).Value = quotationId;
//        //                    cmd.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

//        //                    using var adapter = new SqlDataAdapter(cmd);
//        //                    adapter.Fill(responses);
//        //                }

//        //                if (responses.Rows.Count == 0)
//        //                    return NotFound("No submitted insurer responses found.");

//        //                var responseIds = responses.AsEnumerable()
//        //                    .Select(x => x.Field<long>("ResponseId"))
//        //                    .ToList();

//        //                var fields = new DataTable();
//        //                var details = new DataTable();

//        //                var idParameters = string.Join(",",
//        //                    responseIds.Select((x, i) => $"@id{i}"));

//        //                const string fieldsSql = @"
//        //            SELECT ResponseId, FieldCode, FieldValue
//        //            FROM dbo.RFQ_InsuranceCompany_Response_Field
//        //            WHERE ResponseId IN ({0});";

//        //                const string detailsSql = @"
//        //            SELECT ResponseId, SectionCode, ItemKey,
//        //                   ItemDescription, Agreed, Remark
//        //            FROM dbo.RFQ_InsuranceCompany_Response_Detail
//        //            WHERE ResponseId IN ({0})
//        //            ORDER BY SectionCode, ItemKey;";

//        //                await using (var cmd = new SqlCommand(
//        //                    string.Format(fieldsSql, idParameters), connection))
//        //                {
//        //                    for (int i = 0; i < responseIds.Count; i++)
//        //                        cmd.Parameters.Add($"@id{i}", SqlDbType.BigInt).Value = responseIds[i];

//        //                    using var adapter = new SqlDataAdapter(cmd);
//        //                    adapter.Fill(fields);
//        //                }

//        //                await using (var cmd = new SqlCommand(
//        //                    string.Format(detailsSql, idParameters), connection))
//        //                {
//        //                    for (int i = 0; i < responseIds.Count; i++)
//        //                        cmd.Parameters.Add($"@id{i}", SqlDbType.BigInt).Value = responseIds[i];

//        //                    using var adapter = new SqlDataAdapter(cmd);
//        //                    adapter.Fill(details);
//        //                }

//        //                ExcelPackage.License.SetNonCommercialPersonal("Adani");

//        //                using var package = new ExcelPackage();

//        //                // Sheet 1: Consolidated IAR Responses
//        //                var ws = package.Workbook.Worksheets.Add("RFQ-IAR");

//        //                ws.Cells[1, 1].Value = "IAR INSURANCE COMPANY RESPONSE COMPARISON";
//        //                ws.Cells[1, 1, 1, Math.Max(3, 1 + responses.Rows.Count * 2)]
//        //                    .Merge = true;

//        //                ws.Cells[1, 1].Style.Font.Bold = true;
//        //                ws.Cells[1, 1].Style.Font.Size = 14;

//        //                ws.Cells[3, 1].Value = "S.No.";
//        //                ws.Cells[3, 2].Value = "Particulars";

//        //                int col = 3;

//        //                foreach (DataRow insurer in responses.Rows)
//        //                {
//        //                    string companyName = Convert.ToString(insurer["CompanyName"]) ?? "";

//        //                    ws.Cells[2, col, 2, col + 1].Merge = true;
//        //                    ws.Cells[2, col].Value = companyName;

//        //                    ws.Cells[3, col].Value = "Agreed / Not Agreed";
//        //                    ws.Cells[3, col + 1].Value = "Remark";

//        //                    col += 2;
//        //                }

//        //                // Add all unique response items.
//        //                var uniqueItems = details.AsEnumerable()
//        //                    .GroupBy(x => new
//        //                    {
//        //                        Section = x.Field<string>("SectionCode") ?? "",
//        //                        Key = x.Field<string>("ItemKey") ?? "",
//        //                        Description = x.Field<string>("ItemDescription") ?? ""
//        //                    })
//        //                    .Select(x => x.Key)
//        //                    .ToList();

//        //                int row = 4;
//        //                int serial = 1;

//        //                foreach (var item in uniqueItems)
//        //                {
//        //                    ws.Cells[row, 1].Value = serial++;
//        //                    ws.Cells[row, 2].Value =
//        //                        string.IsNullOrWhiteSpace(item.Description)
//        //                            ? item.Key
//        //                            : item.Description;

//        //                    col = 3;

//        //                    foreach (DataRow insurer in responses.Rows)
//        //                    {
//        //                        long currentResponseId =
//        //                            Convert.ToInt64(insurer["ResponseId"]);

//        //                        var matched = details.AsEnumerable().FirstOrDefault(x =>
//        //                            x.Field<long>("ResponseId") == currentResponseId &&
//        //                            (x.Field<string>("SectionCode") ?? "") == item.Section &&
//        //                            (x.Field<string>("ItemKey") ?? "") == item.Key);

//        //                        if (matched != null)
//        //                        {
//        //                            ws.Cells[row, col].Value =
//        //                                matched.IsNull("Agreed")
//        //                                    ? ""
//        //                                    : Convert.ToBoolean(matched["Agreed"])
//        //                                        ? "Agreed"
//        //                                        : "Not Agreed";

//        //                            ws.Cells[row, col + 1].Value =
//        //                                matched["Remark"] == DBNull.Value
//        //                                    ? ""
//        //                                    : matched["Remark"].ToString();
//        //                        }

//        //                        col += 2;
//        //                    }

//        //                    row++;
//        //                }

//        //                // Premium, capacity and overall remark summary.
//        //                row += 2;

//        //                ws.Cells[row, 1].Value = "INSURER SUMMARY";
//        //                ws.Cells[row, 1].Style.Font.Bold = true;
//        //                row++;

//        //                ws.Cells[row, 1].Value = "Insurance Company";
//        //                ws.Cells[row, 2].Value = "Premium incl. GST";
//        //                ws.Cells[row, 3].Value = "Capacity";
//        //                ws.Cells[row, 4].Value = "Overall Remark";

//        //                foreach (DataRow insurer in responses.Rows)
//        //                {
//        //                    row++;

//        //                    long currentResponseId =
//        //                        Convert.ToInt64(insurer["ResponseId"]);

//        //                    ws.Cells[row, 1].Value = insurer["CompanyName"];

//        //                    string? premium = fields.AsEnumerable()
//        //                        .FirstOrDefault(x =>
//        //                            x.Field<long>("ResponseId") == currentResponseId &&
//        //                            x.Field<string>("FieldCode") == "PREMIUM_INCL_GST")
//        //                        ?.Field<string>("FieldValue");

//        //                    string? capacity = fields.AsEnumerable()
//        //                        .FirstOrDefault(x =>
//        //                            x.Field<long>("ResponseId") == currentResponseId &&
//        //                            x.Field<string>("FieldCode") == "BAGIC_CAPACITY")
//        //                        ?.Field<string>("FieldValue");

//        //                    ws.Cells[row, 2].Value = premium ?? "";
//        //                    ws.Cells[row, 3].Value = capacity ?? "";
//        //                    ws.Cells[row, 4].Value = insurer["OverallRemark"] == DBNull.Value
//        //                        ? ""
//        //                        : insurer["OverallRemark"].ToString();
//        //                }

//        //                // Formatting
//        //                using (var header = ws.Cells[2, 1, 3, Math.Max(4, 2 + responses.Rows.Count * 2)])
//        //                {
//        //                    header.Style.Font.Bold = true;
//        //                    header.Style.Fill.PatternType = ExcelFillStyle.Solid;
//        //                    header.Style.Fill.BackgroundColor.SetColor(Color.LightSteelBlue);
//        //                    header.Style.WrapText = true;
//        //                }

//        //                ws.Cells[ws.Dimension.Address].Style.VerticalAlignment =
//        //                    ExcelVerticalAlignment.Center;

//        //                ws.Cells[ws.Dimension.Address].Style.WrapText = true;
//        //                ws.Cells.AutoFitColumns();

//        //                // Other two sheets retained as response workbook tabs.
//        //                //package.Workbook.Worksheets.Add("IAR Annexure 1");
//        //                //package.Workbook.Worksheets.Add("IAR Claim exp.");


//        //                // =====================================================
//        //                // SHEET 2 - IAR ANNEXURE 1 (LIVE QUOTATION DATA)
//        //                // =====================================================

//        //                var ws2 = package.Workbook.Worksheets.Add("IAR Annexure 1");

//        //                const string annexureSql = @"
//        //    SELECT
//        //        IAR_Listed_Entity,
//        //        IAR_Building_amount,
//        //        IAR_PlantAndMachinery_amount,
//        //        IAR_StockAndPocess_amount,
//        //        IAR_Furniture_amount,
//        //        IAR_OtherContents_amount
//        //    FROM C358413_imguru.IAR_Insured_Details_Location_Wise
//        //    WHERE IAR_QuotationId = @QuotationId
//        //    ORDER BY IAR_Location_Wise_ID;";

//        //                var annexureData = new DataTable();

//        //                await using (var cmd = new SqlCommand(annexureSql, connection))
//        //                {
//        //                    cmd.Parameters.Add("@QuotationId", SqlDbType.BigInt)
//        //                        .Value = quotationId;

//        //                    using var adapter = new SqlDataAdapter(cmd);
//        //                    adapter.Fill(annexureData);
//        //                }

//        //                ws2.Cells[1, 1, 1, 7].Merge = true;
//        //                ws2.Cells[1, 1].Value =
//        //                    "IAR ANNEXURE 1 - Location Wise Sum Insured";

//        //                string[] annexureHeaders =
//        //                {
//        //    "Company Name",
//        //    "MD",
//        //    "MBD (already\nconsidered in MD SI)",
//        //    "Stocks",
//        //    "BI",
//        //    "Other",
//        //    "Total"
//        //};

//        //                for (int c = 1; c <= 7; c++)
//        //                {
//        //                    ws2.Cells[2, c].Value = annexureHeaders[c - 1];
//        //                }

//        //                int ar = 3;

//        //                foreach (DataRow item in annexureData.Rows)
//        //                {
//        //                    decimal building = item["IAR_Building_amount"] == DBNull.Value
//        //                        ? 0 : Convert.ToDecimal(item["IAR_Building_amount"]);

//        //                    decimal plant = item["IAR_PlantAndMachinery_amount"] == DBNull.Value
//        //                        ? 0 : Convert.ToDecimal(item["IAR_PlantAndMachinery_amount"]);

//        //                    decimal stock = item["IAR_StockAndPocess_amount"] == DBNull.Value
//        //                        ? 0 : Convert.ToDecimal(item["IAR_StockAndPocess_amount"]);

//        //                    decimal furniture = item["IAR_Furniture_amount"] == DBNull.Value
//        //                        ? 0 : Convert.ToDecimal(item["IAR_Furniture_amount"]);

//        //                    decimal other = item["IAR_OtherContents_amount"] == DBNull.Value
//        //                        ? 0 : Convert.ToDecimal(item["IAR_OtherContents_amount"]);

//        //                    decimal md = building + plant + furniture;
//        //                    decimal mbd = furniture;
//        //                    decimal total = md + stock + other;

//        //                    ws2.Cells[ar, 1].Value =
//        //                        item["IAR_Listed_Entity"]?.ToString() ?? "";

//        //                    ws2.Cells[ar, 2].Value = md;
//        //                    ws2.Cells[ar, 3].Value = mbd;
//        //                    ws2.Cells[ar, 4].Value = stock;
//        //                    ws2.Cells[ar, 5].Value = other;
//        //                    ws2.Cells[ar, 6].Value = other;
//        //                    ws2.Cells[ar, 7].Value = total;

//        //                    ar++;
//        //                }

//        //                ws2.Cells[ar, 1].Value = "Total";

//        //                for (int c = 2; c <= 7; c++)
//        //                {
//        //                    string colLetter = ExcelCellAddress.GetColumnLetter(c);

//        //                    if (ar > 3)
//        //                    {
//        //                        ws2.Cells[ar, c].Formula =
//        //                            $"SUM({colLetter}3:{colLetter}{ar - 1})";
//        //                    }
//        //                    else
//        //                    {
//        //                        ws2.Cells[ar, c].Value = 0;
//        //                    }

//        //                    ws2.Cells[ar, c].Style.Numberformat.Format = "#,##0";
//        //                }

//        //                ws2.Cells[1, 1, ar, 7].Style.Font.Name = "Arial";
//        //                ws2.Cells[1, 1, ar, 7].Style.WrapText = true;
//        //                ws2.Cells[1, 1, 2, 7].Style.Font.Bold = true;
//        //                ws2.Cells[1, 1, 2, 7].Style.Fill.PatternType =
//        //                    ExcelFillStyle.Solid;
//        //                ws2.Cells[1, 1, 2, 7].Style.Fill.BackgroundColor
//        //                    .SetColor(Color.LightSteelBlue);

//        //                ws2.Cells[1, 1, ar, 7].Style.Border.Top.Style =
//        //                    ExcelBorderStyle.Thin;
//        //                ws2.Cells[1, 1, ar, 7].Style.Border.Bottom.Style =
//        //                    ExcelBorderStyle.Thin;
//        //                ws2.Cells[1, 1, ar, 7].Style.Border.Left.Style =
//        //                    ExcelBorderStyle.Thin;
//        //                ws2.Cells[1, 1, ar, 7].Style.Border.Right.Style =
//        //                    ExcelBorderStyle.Thin;

//        //                ws2.Cells[1, 1, ar, 7].Style.VerticalAlignment =
//        //                    ExcelVerticalAlignment.Center;

//        //                ws2.Cells[1, 1, ar, 7].AutoFitColumns();

//        //                ws2.Column(1).Width = 35;
//        //                ws2.Column(3).Width = 25;
//        //                ws2.Column(6).Hidden = true;


//        //                // =====================================================
//        //                // SHEET 3 - IAR CLAIM EXPERIENCE (LIVE QUOTATION DATA)
//        //                // =====================================================

//        //                var ws3 = package.Workbook.Worksheets.Add("IAR Claim exp.");

//        //                const string claimsSql = @"
//        //    SELECT
//        //        Company_Name,
//        //        Year,
//        //        Premium_bef_GST,
//        //        Incurred_Claims
//        //    FROM C358413_imguru.IAR_Claim_Exp
//        //    WHERE QuotationId = @QuotationId
//        //    ORDER BY Company_Name, Year;";

//        //                var claimsData = new DataTable();

//        //                await using (var cmd = new SqlCommand(claimsSql, connection))
//        //                {
//        //                    cmd.Parameters.Add("@QuotationId", SqlDbType.BigInt)
//        //                        .Value = quotationId;

//        //                    using var adapter = new SqlDataAdapter(cmd);
//        //                    adapter.Fill(claimsData);
//        //                }

//        //                ws3.Cells[1, 1, 1, 4].Merge = true;
//        //                ws3.Cells[1, 1].Value = "CLAIMS EXPERIENCE";

//        //                string[] claimHeaders =
//        //                {
//        //    "Year",
//        //    "Premium\nbef. GST",
//        //    "Incurred\nclaims",
//        //    "Claims\nRatio"
//        //};

//        //                int cr = 2;

//        //                void AddClaimHeader()
//        //                {
//        //                    ws3.Cells[cr, 1, cr, 4].Merge = true;
//        //                    ws3.Cells[cr, 1].Value = "";

//        //                    cr++;

//        //                    for (int c = 1; c <= 4; c++)
//        //                    {
//        //                        ws3.Cells[cr, c].Value = claimHeaders[c - 1];
//        //                    }

//        //                    cr++;
//        //                }

//        //                void AddClaimRow(
//        //                    string year,
//        //                    decimal premium,
//        //                    decimal incurred,
//        //                    bool isTotal = false)
//        //                {
//        //                    ws3.Cells[cr, 1].Value = year;
//        //                    ws3.Cells[cr, 2].Value = premium;
//        //                    ws3.Cells[cr, 3].Value = incurred;

//        //                    ws3.Cells[cr, 4].Formula =
//        //                        $"IFERROR(C{cr}/B{cr},0)";

//        //                    ws3.Cells[cr, 4].Style.Numberformat.Format = "0.00%";

//        //                    if (isTotal)
//        //                    {
//        //                        ws3.Cells[cr, 1, cr, 4].Style.Font.Bold = true;
//        //                    }

//        //                    cr++;
//        //                }

//        //                // Company-wise claim experience
//        //                var claimGroups = claimsData.AsEnumerable()
//        //                    .GroupBy(x => x["Company_Name"]?.ToString() ?? "")
//        //                    .OrderBy(x => x.Key)
//        //                    .ToList();

//        //                foreach (var group in claimGroups)
//        //                {
//        //                    ws3.Cells[cr, 1, cr, 4].Merge = true;
//        //                    ws3.Cells[cr, 1].Value = group.Key;
//        //                    ws3.Cells[cr, 1].Style.Font.Bold = true;

//        //                    cr++;

//        //                    for (int c = 1; c <= 4; c++)
//        //                        ws3.Cells[cr, c].Value = claimHeaders[c - 1];

//        //                    cr++;

//        //                    decimal companyPremium = 0;
//        //                    decimal companyIncurred = 0;

//        //                    foreach (DataRow item in group)
//        //                    {
//        //                        decimal premium = item["Premium_bef_GST"] == DBNull.Value
//        //                            ? 0 : Convert.ToDecimal(item["Premium_bef_GST"]);

//        //                        decimal incurred = item["Incurred_Claims"] == DBNull.Value
//        //                            ? 0 : Convert.ToDecimal(item["Incurred_Claims"]);

//        //                        AddClaimRow(
//        //                            item["Year"]?.ToString() ?? "",
//        //                            premium,
//        //                            incurred);

//        //                        companyPremium += premium;
//        //                        companyIncurred += incurred;
//        //                    }

//        //                    AddClaimRow(
//        //                        "TOTAL",
//        //                        companyPremium,
//        //                        companyIncurred,
//        //                        true);

//        //                    cr++;
//        //                }

//        //                // Consolidated claim experience
//        //                if (claimsData.Rows.Count > 0)
//        //                {
//        //                    ws3.Cells[cr, 1, cr, 4].Merge = true;
//        //                    ws3.Cells[cr, 1].Value = "TOTAL (Consolidated)";
//        //                    ws3.Cells[cr, 1].Style.Font.Bold = true;

//        //                    cr++;

//        //                    for (int c = 1; c <= 4; c++)
//        //                        ws3.Cells[cr, c].Value = claimHeaders[c - 1];

//        //                    cr++;

//        //                    decimal consolidatedPremium = 0;
//        //                    decimal consolidatedIncurred = 0;

//        //                    var yearGroups = claimsData.AsEnumerable()
//        //                        .GroupBy(x => x["Year"]?.ToString() ?? "")
//        //                        .OrderBy(x => x.Key);

//        //                    foreach (var yearGroup in yearGroups)
//        //                    {
//        //                        decimal premium = yearGroup.Sum(x =>
//        //                            x["Premium_bef_GST"] == DBNull.Value
//        //                                ? 0 : Convert.ToDecimal(x["Premium_bef_GST"]));

//        //                        decimal incurred = yearGroup.Sum(x =>
//        //                            x["Incurred_Claims"] == DBNull.Value
//        //                                ? 0 : Convert.ToDecimal(x["Incurred_Claims"]));

//        //                        AddClaimRow(yearGroup.Key, premium, incurred);

//        //                        consolidatedPremium += premium;
//        //                        consolidatedIncurred += incurred;
//        //                    }

//        //                    AddClaimRow(
//        //                        "TOTAL",
//        //                        consolidatedPremium,
//        //                        consolidatedIncurred,
//        //                        true);
//        //                }

//        //                ws3.Cells[1, 1, cr, 4].Style.Font.Name = "Arial";
//        //                ws3.Cells[1, 1, cr, 4].Style.WrapText = true;
//        //                ws3.Cells[1, 1, cr, 4].Style.VerticalAlignment =
//        //                    ExcelVerticalAlignment.Center;

//        //                ws3.Cells[1, 1, 1, 4].Style.Font.Bold = true;
//        //                ws3.Cells[1, 1, 1, 4].Style.Fill.PatternType =
//        //                    ExcelFillStyle.Solid;
//        //                ws3.Cells[1, 1, 1, 4].Style.Fill.BackgroundColor
//        //                    .SetColor(Color.LightSteelBlue);

//        //                ws3.Cells[1, 1, cr, 4].AutoFitColumns();

//        //                ws3.Column(1).Width = 22;
//        //                ws3.Column(2).Width = 20;
//        //                ws3.Column(3).Width = 20;
//        //                ws3.Column(4).Width = 16;

//        //                ws3.Cells[1, 1, cr, 4].Style.Border.Top.Style =
//        //                    ExcelBorderStyle.Thin;
//        //                ws3.Cells[1, 1, cr, 4].Style.Border.Bottom.Style =
//        //                    ExcelBorderStyle.Thin;
//        //                ws3.Cells[1, 1, cr, 4].Style.Border.Left.Style =
//        //                    ExcelBorderStyle.Thin;
//        //                ws3.Cells[1, 1, cr, 4].Style.Border.Right.Style =
//        //                    ExcelBorderStyle.Thin;

//        //                var fileBytes = package.GetAsByteArray();

//        //                return File(
//        //                    fileBytes,
//        //                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
//        //                    $"IAR_Consolidated_Response_{quoteId}_{quotationId}.xlsx");
//        //            }
//        //            catch (Exception ex)
//        //            {
//        //                _logger.LogError(
//        //                    ex,
//        //                    "Error generating IAR consolidated response Excel. ResponseId: {ResponseId}",
//        //                    responseId
//        //                );

//        //                return StatusCode(500, new
//        //                {
//        //                    success = false,
//        //                    message = ex.Message,
//        //                    innerException = ex.InnerException?.Message
//        //                });
//        //            }
//        //        }




//        [HttpGet("notifications/{responseId:long}/download")]
//        [HttpGet("iar-comparison/download")]
//        public async Task<IActionResult> DownloadIarConsolidatedExcel(
//            long responseId = 0,
//            [FromQuery] long quoteId = 0,
//            [FromQuery] long quotationId = 0,
//            CancellationToken cancellationToken = default)
//        {
//            if (!int.TryParse(
//                Request.Headers["X-Login-Id"].ToString(),
//                out var loginId) || loginId <= 0)
//            {
//                return Unauthorized(new
//                {
//                    success = false,
//                    message = "Valid login is required."
//                });
//            }

//            // Notification downloads use ResponseId. The comparison screen uses
//            // QuoteId + QuotationId and is authorized against the original sender.
//            if (responseId <= 0 && (quoteId <= 0 || quotationId <= 0))
//            {
//                return BadRequest(new
//                {
//                    success = false,
//                    message = "A valid ResponseId or QuoteId and QuotationId are required."
//                });
//            }

//            try
//            {
//                await using var connection = new SqlConnection(
//                    _configuration.GetConnectionString("InsuranceDb"));

//                await connection.OpenAsync(cancellationToken);

//                // =========================================================
//                // STEP 1: VERIFY ORIGINAL SENDER AUTHORIZATION
//                // =========================================================

//                long verifiedQuoteId = quoteId;
//                long verifiedQuotationId = quotationId;

//                if (responseId > 0)
//                {
//                    // Preserve the existing notification-download authorization.
//                    const string verifyNotificationSql = @"
//                SELECT TOP 1
//                    A.QuoteId,
//                    A.QuotationId
//                FROM dbo.Portal_Notification N
//                INNER JOIN dbo.RFQ_InsuranceCompany_Response R
//                    ON R.ResponseId = N.ResponseId
//                INNER JOIN dbo.RFQ_InsuranceCompany_Assignment A
//                    ON A.AssignmentId = R.AssignmentId
//                WHERE N.ResponseId = @ResponseId
//                  AND N.RecipientLoginId = @LoginId
//                  AND A.SentByLoginId = @LoginId
//                  AND A.ProductCode = 'IAR'
//                  AND R.ResponseStatus = 'Submitted';";

//                    await using var cmd = new SqlCommand(verifyNotificationSql, connection);
//                    cmd.Parameters.Add("@ResponseId", SqlDbType.BigInt).Value = responseId;
//                    cmd.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

//                    await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
//                    if (!await reader.ReadAsync(cancellationToken))
//                        return Forbid();

//                    verifiedQuoteId = Convert.ToInt64(reader["QuoteId"]);
//                    verifiedQuotationId = Convert.ToInt64(reader["QuotationId"]);
//                }
//                else
//                {
//                    // Comparison-screen download does not depend on a notification.
//                    // Only the original sender of this IAR assignment may download it.
//                    const string verifyComparisonSql = @"
//                SELECT TOP 1 A.QuoteId, A.QuotationId
//                FROM dbo.RFQ_InsuranceCompany_Assignment A
//                WHERE A.QuoteId = @QuoteId
//                  AND A.QuotationId = @QuotationId
//                  AND A.SentByLoginId = @LoginId
//                  AND A.ProductCode = 'IAR';";

//                    await using var cmd = new SqlCommand(verifyComparisonSql, connection);
//                    cmd.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = verifiedQuoteId;
//                    cmd.Parameters.Add("@QuotationId", SqlDbType.BigInt).Value = verifiedQuotationId;
//                    cmd.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

//                    await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
//                    if (!await reader.ReadAsync(cancellationToken))
//                        return Forbid();

//                    verifiedQuoteId = Convert.ToInt64(reader["QuoteId"]);
//                    verifiedQuotationId = Convert.ToInt64(reader["QuotationId"]);
//                }

//                quoteId = verifiedQuoteId;
//                quotationId = verifiedQuotationId;

//                // =========================================================
//                // STEP 2: GET ALL SUBMITTED INSURER RESPONSES
//                // =========================================================

//                const string responseSql = @"
//            SELECT
//                R.ResponseId,
//                A.Ins_CompanyId,
//                COALESCE(C.CompanyName, 'Insurance Company') AS CompanyName,
//                IR.OverallRemark
//            FROM dbo.RFQ_InsuranceCompany_Assignment A
//            INNER JOIN dbo.RFQ_InsuranceCompany_Response R
//                ON R.AssignmentId = A.AssignmentId
//            LEFT JOIN C358413_imguru.Insurance_Company_Master_New C
//                ON C.PK_CompanyID = A.Ins_CompanyId
//            LEFT JOIN dbo.RFQ_IAR_InsuranceCompany_Response IR
//                ON IR.ResponseId = R.ResponseId
//            WHERE A.QuoteId = @QuoteId
//              AND A.QuotationId = @QuotationId
//              AND A.SentByLoginId = @LoginId
//              AND A.ProductCode = 'IAR'
//              AND R.ResponseStatus = 'Submitted'
//            ORDER BY C.CompanyName;";

//                var responses = new DataTable();

//                await using (var cmd = new SqlCommand(responseSql, connection))
//                {
//                    cmd.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = quoteId;
//                    cmd.Parameters.Add("@QuotationId", SqlDbType.BigInt).Value = quotationId;
//                    cmd.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

//                    using var adapter = new SqlDataAdapter(cmd);
//                    adapter.Fill(responses);
//                }

//                if (responses.Rows.Count == 0)
//                {
//                    return NotFound(new
//                    {
//                        success = false,
//                        message = "No submitted insurer responses found."
//                    });
//                }

//                var responseIds = responses.AsEnumerable()
//                    .Select(x => Convert.ToInt64(x["ResponseId"]))
//                    .ToList();

//                // =========================================================
//                // STEP 3: GET INSURER RESPONSE FIELDS AND DETAILS
//                // =========================================================

//                var fields = new DataTable();
//                var details = new DataTable();

//                string idParameters = string.Join(",",
//                    responseIds.Select((x, i) => $"@id{i}"));

//                const string fieldsSql = @"
//            SELECT ResponseId, FieldCode, FieldValue
//            FROM dbo.RFQ_InsuranceCompany_Response_Field
//            WHERE ResponseId IN ({0});";

//                const string detailsSql = @"
//            SELECT
//                ResponseId,
//                SectionCode,
//                ItemKey,
//                ItemDescription,
//                Agreed,
//                Remark
//            FROM dbo.RFQ_InsuranceCompany_Response_Detail
//            WHERE ResponseId IN ({0})
//            ORDER BY SectionCode, ItemKey;";

//                await using (var cmd = new SqlCommand(
//                    string.Format(fieldsSql, idParameters), connection))
//                {
//                    for (int i = 0; i < responseIds.Count; i++)
//                    {
//                        cmd.Parameters.Add($"@id{i}", SqlDbType.BigInt)
//                            .Value = responseIds[i];
//                    }

//                    using var adapter = new SqlDataAdapter(cmd);
//                    adapter.Fill(fields);
//                }

//                await using (var cmd = new SqlCommand(
//                    string.Format(detailsSql, idParameters), connection))
//                {
//                    for (int i = 0; i < responseIds.Count; i++)
//                    {
//                        cmd.Parameters.Add($"@id{i}", SqlDbType.BigInt)
//                            .Value = responseIds[i];
//                    }

//                    using var adapter = new SqlDataAdapter(cmd);
//                    adapter.Fill(details);
//                }

//                // =========================================================
//                // STEP 4: LOAD ORIGINAL GENERATE SLIP WORKBOOK
//                // =========================================================

//                var iarModel = await _generateSlipRepository.GetAsync(
//                    quoteId,
//                    quotationId,
//                    0,
//                    cancellationToken);

//                if (iarModel == null)
//                {
//                    return NotFound(new
//                    {
//                        success = false,
//                        message = "Original IAR quotation data not found."
//                    });
//                }


//                // =========================================================
//                // FIX: REMOVE PRE-CALCULATED TOTAL ROWS BEFORE BUILDEXCEL
//                // =========================================================

//                // Remove the pre-calculated consolidated company.
//                // BuildExcel itself creates the consolidated section.
//                iarModel.ClaimCompanies.RemoveAll(company =>
//                    string.Equals(
//                        company.CompanyName?.Trim(),
//                        "TOTAL (Consolidated)",
//                        StringComparison.OrdinalIgnoreCase));

//                // Remove company-wise TOTAL rows.
//                // BuildExcel itself calculates and writes these totals.
//                foreach (var company in iarModel.ClaimCompanies)
//                {
//                    company.Rows.RemoveAll(claimRow =>
//                        string.Equals(
//                            claimRow.Year?.Trim(),
//                            "TOTAL",
//                            StringComparison.OrdinalIgnoreCase));
//                }

//                // Generate original workbook after cleanup.
//                byte[] originalExcel =
//                    _generateSlipExportService.BuildExcel(iarModel);

//                // Existing GenerateSlip BuildExcel is reused.
//                // It creates the original RFQ-IAR, Annexure and Claim sheets.
//                //byte[] originalExcel =
//                //    _generateSlipExportService.BuildExcel(iarModel);

//                using var originalStream = new MemoryStream(originalExcel);
//                using var package = new ExcelPackage(originalStream);

//                var ws = package.Workbook.Worksheets["RFQ-IAR"];

//                if (ws == null || ws.Dimension == null)
//                {
//                    return StatusCode(500, new
//                    {
//                        success = false,
//                        message = "Original RFQ-IAR worksheet not found."
//                    });
//                }

//                int originalLastRow = ws.Dimension.End.Row;

//                // =========================================================
//                // STEP 5: MAP ORIGINAL QUOTATION PARTICULARS
//                // =========================================================

//                string NormalizeText(string? value)
//                {
//                    if (string.IsNullOrWhiteSpace(value))
//                        return "";

//                    return Regex.Replace(
//                        value.Trim().ToLowerInvariant(),
//                        @"[\s\-_./(),:;]+",
//                        "");
//                }

//                var quotationRowMap = new Dictionary<string, int>(
//                    StringComparer.OrdinalIgnoreCase);

//                for (int r = 1; r <= originalLastRow; r++)
//                {
//                    string particulars =
//                        Convert.ToString(ws.Cells[r, 2].Value) ?? "";

//                    string normalized = NormalizeText(particulars);

//                    if (!string.IsNullOrWhiteSpace(normalized))
//                    {
//                        quotationRowMap.TryAdd(normalized, r);
//                    }
//                }

//                // =========================================================
//                // STEP 6: ADD INSURER COLUMNS FROM COLUMN D ONWARDS
//                // =========================================================

//                var headerColor = Color.FromArgb(201, 216, 240);

//                int insurerStartColumn = 4;
//                int insurerIndex = 0;

//                foreach (DataRow insurer in responses.Rows)
//                {
//                    long currentResponseId =
//                        Convert.ToInt64(insurer["ResponseId"]);

//                    string companyName =
//                        Convert.ToString(insurer["CompanyName"])
//                        ?? "Insurance Company";

//                    int agreedColumn =
//                        insurerStartColumn + (insurerIndex * 2);

//                    int remarkColumn = agreedColumn + 1;

//                    // Company name heading in row 15.
//                    ws.Cells[15, agreedColumn, 15, remarkColumn].Merge = true;

//                    ws.Cells[15, agreedColumn].Value = companyName;

//                    var companyHeader =
//                        ws.Cells[15, agreedColumn, 15, remarkColumn];

//                    companyHeader.Style.Font.Bold = true;
//                    companyHeader.Style.Fill.PatternType = ExcelFillStyle.Solid;
//                    companyHeader.Style.Fill.BackgroundColor.SetColor(headerColor);
//                    companyHeader.Style.HorizontalAlignment =
//                        ExcelHorizontalAlignment.Center;
//                    companyHeader.Style.VerticalAlignment =
//                        ExcelVerticalAlignment.Center;
//                    companyHeader.Style.WrapText = true;

//                    // Subheaders in row 16.
//                    ws.Cells[16, agreedColumn].Value = "Agreed / Not Agreed";
//                    ws.Cells[16, remarkColumn].Value = "Remark";

//                    for (int c = agreedColumn; c <= remarkColumn; c++)
//                    {
//                        var cell = ws.Cells[16, c];

//                        cell.Style.Font.Bold = true;
//                        cell.Style.Fill.PatternType = ExcelFillStyle.Solid;
//                        cell.Style.Fill.BackgroundColor.SetColor(headerColor);
//                        cell.Style.HorizontalAlignment =
//                            ExcelHorizontalAlignment.Center;
//                        cell.Style.VerticalAlignment =
//                            ExcelVerticalAlignment.Center;
//                        cell.Style.WrapText = true;

//                        cell.Style.Border.Top.Style = ExcelBorderStyle.Thin;
//                        cell.Style.Border.Bottom.Style = ExcelBorderStyle.Thin;
//                        cell.Style.Border.Left.Style = ExcelBorderStyle.Thin;
//                        cell.Style.Border.Right.Style = ExcelBorderStyle.Thin;
//                    }

//                    // -----------------------------------------------------
//                    // MATCH INSURER DETAILS WITH EXISTING QUOTATION ROWS
//                    // -----------------------------------------------------

//                    var insurerDetails = details.AsEnumerable()
//                        .Where(x =>
//                            Convert.ToInt64(x["ResponseId"]) == currentResponseId)
//                        .ToList();

//                    foreach (DataRow detail in insurerDetails)
//                    {
//                        string itemDescription =
//                            detail["ItemDescription"] == DBNull.Value
//                                ? ""
//                                : Convert.ToString(detail["ItemDescription"]) ?? "";

//                        string itemKey =
//                            detail["ItemKey"] == DBNull.Value
//                                ? ""
//                                : Convert.ToString(detail["ItemKey"]) ?? "";

//                        int matchedRow = 0;

//                        string normalizedDescription =
//                            NormalizeText(itemDescription);

//                        if (!string.IsNullOrWhiteSpace(normalizedDescription))
//                        {
//                            quotationRowMap.TryGetValue(
//                                normalizedDescription,
//                                out matchedRow);
//                        }

//                        // Fallback: try ItemKey against original Particulars.
//                        if (matchedRow == 0)
//                        {
//                            string normalizedKey = NormalizeText(itemKey);

//                            if (!string.IsNullOrWhiteSpace(normalizedKey))
//                            {
//                                quotationRowMap.TryGetValue(
//                                    normalizedKey,
//                                    out matchedRow);
//                            }
//                        }

//                        // Never overwrite or recreate original A:C quotation data.
//                        if (matchedRow == 0)
//                            continue;

//                        ws.Cells[matchedRow, agreedColumn].Value =
//                            detail["Agreed"] == DBNull.Value
//                                ? ""
//                                : Convert.ToBoolean(detail["Agreed"])
//                                    ? "Agreed"
//                                    : "Not Agreed";

//                        ws.Cells[matchedRow, remarkColumn].Value =
//                            detail["Remark"] == DBNull.Value
//                                ? ""
//                                : Convert.ToString(detail["Remark"]);

//                        for (int c = agreedColumn; c <= remarkColumn; c++)
//                        {
//                            var responseCell = ws.Cells[matchedRow, c];

//                            responseCell.Style.WrapText = true;
//                            responseCell.Style.VerticalAlignment =
//                                ExcelVerticalAlignment.Top;

//                            responseCell.Style.Border.Top.Style =
//                                ExcelBorderStyle.Thin;
//                            responseCell.Style.Border.Bottom.Style =
//                                ExcelBorderStyle.Thin;
//                            responseCell.Style.Border.Left.Style =
//                                ExcelBorderStyle.Thin;
//                            responseCell.Style.Border.Right.Style =
//                                ExcelBorderStyle.Thin;
//                        }
//                    }

//                    insurerIndex++;
//                }

//                // =========================================================
//                // STEP 7: ADD PREMIUM, CAPACITY AND OVERALL REMARK SUMMARY
//                // =========================================================

//                int summaryRow = originalLastRow + 3;

//                ws.Cells[summaryRow, 1].Value = "INSURER SUMMARY";
//                ws.Cells[summaryRow, 1, summaryRow, 4].Merge = true;

//                var summaryTitle = ws.Cells[summaryRow, 1, summaryRow, 4];

//                summaryTitle.Style.Font.Bold = true;
//                summaryTitle.Style.Fill.PatternType = ExcelFillStyle.Solid;
//                summaryTitle.Style.Fill.BackgroundColor.SetColor(headerColor);

//                summaryRow++;

//                string[] summaryHeaders =
//                {
//            "Insurance Company",
//            "Premium incl. GST",
//            "Capacity",
//            "Overall Remark"
//        };

//                for (int c = 1; c <= 4; c++)
//                {
//                    var cell = ws.Cells[summaryRow, c];

//                    cell.Value = summaryHeaders[c - 1];
//                    cell.Style.Font.Bold = true;
//                    cell.Style.Fill.PatternType = ExcelFillStyle.Solid;
//                    cell.Style.Fill.BackgroundColor.SetColor(headerColor);
//                    cell.Style.WrapText = true;
//                }

//                summaryRow++;

//                foreach (DataRow insurer in responses.Rows)
//                {
//                    long currentResponseId =
//                        Convert.ToInt64(insurer["ResponseId"]);

//                    string? premium = fields.AsEnumerable()
//                        .FirstOrDefault(x =>
//                            Convert.ToInt64(x["ResponseId"]) == currentResponseId &&
//                            string.Equals(
//                                Convert.ToString(x["FieldCode"]),
//                                "PREMIUM_INCL_GST",
//                                StringComparison.OrdinalIgnoreCase))
//                        ?.Field<string>("FieldValue");

//                    string? capacity = fields.AsEnumerable()
//                        .FirstOrDefault(x =>
//                            Convert.ToInt64(x["ResponseId"]) == currentResponseId &&
//                            string.Equals(
//                                Convert.ToString(x["FieldCode"]),
//                                "BAGIC_CAPACITY",
//                                StringComparison.OrdinalIgnoreCase))
//                        ?.Field<string>("FieldValue");

//                    ws.Cells[summaryRow, 1].Value = insurer["CompanyName"];
//                    ws.Cells[summaryRow, 2].Value = premium ?? "";
//                    ws.Cells[summaryRow, 3].Value = capacity ?? "";

//                    ws.Cells[summaryRow, 4].Value =
//                        insurer["OverallRemark"] == DBNull.Value
//                            ? ""
//                            : Convert.ToString(insurer["OverallRemark"]);

//                    summaryRow++;
//                }

//                // =========================================================
//                // STEP 7A: ADD ONLY SUBMITTED OCCUPANCY / RATE FIELDS
//                //         AND IAR DEDUCTIBLE RESPONSES
//                // =========================================================

//                int extraSectionLastColumn = responses.Rows.Count + 1;
//                int extraRow = summaryRow + 2;

//                // Canonical field labels. Only non-empty fields actually saved
//                // by the insurer are written; no placeholder rows are generated.
//                var iarFieldLabels = new Dictionary<string, string>(
//                    StringComparer.OrdinalIgnoreCase)
//                {
//                    ["OCCUPANCY"] = "Selected Occupancy",
//                    ["OCCUPANCYNAME"] = "Selected Occupancy",
//                    ["TOTALSI"] = "Total Sum Insured",
//                    ["TOTALSUMINSURED"] = "Total Sum Insured",
//                    ["FIRERATE"] = "Fire Rate / Per Mille",
//                    ["EQRATE"] = "Earthquake Rate / Per Mille",
//                    ["EARTHQUAKERATE"] = "Earthquake Rate / Per Mille",
//                    ["STFIRATE"] = "STFI Rate / Per Mille",
//                    ["MBDRATE"] = "MBD Rate / Per Mille",
//                    ["MLOPRATE"] = "MLOP Rate / Per Mille",
//                    ["DISCOUNTPERCENT"] = "Discount (%)",
//                    ["DISCOUNTPERCENTAGE"] = "Discount (%)",
//                    ["FIREDISCOUNT"] = "Fire Discount (%)",
//                    ["GSTRATE"] = "GST Rate (%)",
//                    ["GST"] = "GST (%)",
//                    ["NETPREMIUM"] = "Net Premium",
//                    ["PREMIUMAFTERDISCOUNT"] = "Premium After Discount",
//                    ["KCLOADING"] = "KC Loading",
//                    ["KCLOADINGAMOUNT"] = "KC Loading Amount",
//                    ["PREMIUMINCLGST"] = "Premium Including GST",
//                    ["PREMIUM_INCL_GST"] = "Premium Including GST",
//                    ["PREMIUMPAYABLE"] = "Premium Payable",
//                    ["TOTALSUMINSURED"] = "Total Sum Insured",
//                    ["MBDSUMINSURED"] = "MBD Sum Insured",
//                    ["FLOPSUMINSURED"] = "FLOP Sum Insured",
//                    ["MLOPSUMINSURED"] = "MLOP Sum Insured",
//                    ["FIRERATE"] = "Fire Rate / Per Mille",
//                    ["EQRATE"] = "Earthquake Rate / Per Mille",
//                    ["STFIRATE"] = "STFI Rate / Per Mille",
//                    ["MBDRATE"] = "MBD Rate / Per Mille",
//                    ["FLOPRATE"] = "FLOP Rate / Per Mille",
//                    ["MLOPRATE"] = "MLOP Rate / Per Mille",
//                    ["FIREBASEPREMIUM"] = "Fire Premium (Before Discount)",
//                    ["FIREDISCOUNTAMOUNT"] = "Fire Discount Amount",
//                    ["FIREPREMIUMAFTERDISCOUNT"] = "Fire Premium After Discount",
//                    ["EQCHECKED"] = "Earthquake Selected",
//                    ["EQPREMIUM"] = "Earthquake Premium",
//                    ["STFICHECKED"] = "STFI Selected",
//                    ["STFIPREMIUM"] = "STFI Premium",
//                    ["MBDCHECKED"] = "MBD Selected",
//                    ["MBDPREMIUM"] = "MBD Premium",
//                    ["FLOPPREMIUM"] = "FLOP Premium",
//                    ["MLOPCHECKED"] = "MLOP Selected",
//                    ["MLOPPREMIUM"] = "MLOP Premium",
//                    ["KCLOADINGCHECKED"] = "Kachcha Construction Loading Selected",
//                    ["KCLOADINGPERCENT"] = "KC Loading (%)",
//                    ["ODDISCOUNT"] = "Fire Discount (%)",
//                    ["EQDISCOUNT"] = "Earthquake Discount (%)",
//                    ["STFIDISCOUNT"] = "STFI Discount (%)",
//                    ["MBDDISCOUNT"] = "MBD Discount (%)",
//                    ["MLOPDISCOUNT"] = "MLOP Discount (%)",
//                    ["IAROCCUPANCYNAME"] = "Selected Occupancy",
//                };

//                string NormalizeIarFieldCode(string? value)
//                {
//                    if (string.IsNullOrWhiteSpace(value))
//                        return "";

//                    return Regex.Replace(value, "[^a-zA-Z0-9]", "")
//                        .ToUpperInvariant();
//                }

//                var submittedIarFields = new Dictionary<string, Dictionary<long, string>>(
//                    StringComparer.OrdinalIgnoreCase);

//                foreach (DataRow field in fields.Rows)
//                {
//                    long fieldResponseId = Convert.ToInt64(field["ResponseId"]);
//                    string rawCode = Convert.ToString(field["FieldCode"]) ?? "";
//                    string normalizedCode = NormalizeIarFieldCode(rawCode);

//                    if (!iarFieldLabels.TryGetValue(normalizedCode, out var label))
//                        continue;

//                    string fieldValue = field["FieldValue"] == DBNull.Value
//                        ? ""
//                        : Convert.ToString(field["FieldValue"])?.Trim() ?? "";

//                    if (string.IsNullOrWhiteSpace(fieldValue))
//                        continue;

//                    // Collapse aliases (e.g. OCCUPANCYNAME / OCCUPANCY)
//                    // into one display row.
//                    string canonicalCode = normalizedCode switch
//                    {
//                        "OCCUPANCYNAME" => "OCCUPANCY",
//                        "IAROCCUPANCYNAME" => "OCCUPANCY",
//                        "TOTALSUMINSURED" => "TOTALSI",
//                        "EARTHQUAKERATE" => "EQRATE",
//                        "DISCOUNTPERCENTAGE" => "DISCOUNTPERCENT",
//                        "PREMIUMINCLGST" => "PREMIUM_INCL_GST",
//                        _ => normalizedCode
//                    };

//                    if (!submittedIarFields.TryGetValue(canonicalCode, out var companyValues))
//                    {
//                        companyValues = new Dictionary<long, string>();
//                        submittedIarFields[canonicalCode] = companyValues;
//                    }

//                    if (!companyValues.ContainsKey(fieldResponseId))
//                        companyValues[fieldResponseId] = fieldValue;
//                }

//                var orderedIarFields = submittedIarFields
//                    .OrderBy(x =>
//                    {
//                        string[] order =
//                        {
//                            "OCCUPANCY", "TOTALSI",
//                            "FIRERATE", "EQRATE", "STFIRATE", "MBDRATE",
//                            "MLOPRATE", "DISCOUNTPERCENT", "FIREDISCOUNT",
//                            "GSTRATE", "GST", "NETPREMIUM",
//                            "PREMIUMAFTERDISCOUNT", "KCLOADING",
//                            "KCLOADINGAMOUNT", "PREMIUM_INCL_GST",
//                            "PREMIUMPAYABLE"
//                        };

//                        int index = Array.IndexOf(order, x.Key);
//                        return index < 0 ? int.MaxValue : index;
//                    })
//                    .ToList();

//                if (orderedIarFields.Count > 0)
//                {
//                    ws.Cells[extraRow, 1, extraRow, extraSectionLastColumn].Merge = true;
//                    ws.Cells[extraRow, 1].Value = "OCCUPANCY, APPLIED RATES & PREMIUM SUMMARY";

//                    var rateTitle = ws.Cells[extraRow, 1, extraRow, extraSectionLastColumn];
//                    rateTitle.Style.Font.Bold = true;
//                    rateTitle.Style.Fill.PatternType = ExcelFillStyle.Solid;
//                    rateTitle.Style.Fill.BackgroundColor.SetColor(headerColor);
//                    rateTitle.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;

//                    extraRow++;

//                    ws.Cells[extraRow, 1].Value = "Particulars";
//                    for (int i = 0; i < responses.Rows.Count; i++)
//                    {
//                        ws.Cells[extraRow, i + 2].Value =
//                            Convert.ToString(responses.Rows[i]["CompanyName"]) ?? "Insurance Company";
//                    }

//                    for (int c = 1; c <= extraSectionLastColumn; c++)
//                    {
//                        var headerCell = ws.Cells[extraRow, c];
//                        headerCell.Style.Font.Bold = true;
//                        headerCell.Style.Fill.PatternType = ExcelFillStyle.Solid;
//                        headerCell.Style.Fill.BackgroundColor.SetColor(headerColor);
//                        headerCell.Style.WrapText = true;
//                        headerCell.Style.Border.BorderAround(ExcelBorderStyle.Thin);
//                    }

//                    extraRow++;

//                    foreach (var fieldRow in orderedIarFields)
//                    {
//                        string label = iarFieldLabels[fieldRow.Key];

//                        // Canonical labels for aliases.
//                        if (fieldRow.Key == "OCCUPANCY") label = "Selected Occupancy";
//                        if (fieldRow.Key == "TOTALSI") label = "Total Sum Insured";
//                        if (fieldRow.Key == "EQRATE") label = "Earthquake Rate / Per Mille";
//                        if (fieldRow.Key == "DISCOUNTPERCENT") label = "Discount (%)";
//                        if (fieldRow.Key == "PREMIUM_INCL_GST") label = "Premium Including GST";

//                        ws.Cells[extraRow, 1].Value = label;

//                        for (int i = 0; i < responses.Rows.Count; i++)
//                        {
//                            long companyResponseId =
//                                Convert.ToInt64(responses.Rows[i]["ResponseId"]);

//                            ws.Cells[extraRow, i + 2].Value =
//                                fieldRow.Value.TryGetValue(companyResponseId, out var value)
//                                    ? value
//                                    : "";
//                        }

//                        for (int c = 1; c <= extraSectionLastColumn; c++)
//                        {
//                            var cell = ws.Cells[extraRow, c];
//                            cell.Style.WrapText = true;
//                            cell.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
//                            cell.Style.Border.BorderAround(ExcelBorderStyle.Thin);
//                        }

//                        extraRow++;
//                    }
//                }

//                // Add deductible decision and remark rows from the existing
//                // generic response-detail table. Other sections remain untouched.
//                var deductibleRows = details.AsEnumerable()
//                    .Where(x => string.Equals(
//                        Convert.ToString(x["SectionCode"]),
//                        "IAR_DEDUCTIBLE",
//                        StringComparison.OrdinalIgnoreCase))
//                    .GroupBy(x => Convert.ToString(x["ItemKey"]) ?? "",
//                        StringComparer.OrdinalIgnoreCase)
//                    .Where(x => !string.IsNullOrWhiteSpace(x.Key))
//                    .ToList();

//                if (deductibleRows.Count > 0)
//                {
//                    extraRow += orderedIarFields.Count > 0 ? 1 : 0;

//                    ws.Cells[extraRow, 1, extraRow, extraSectionLastColumn].Merge = true;
//                    ws.Cells[extraRow, 1].Value = "DEDUCTIBLES";

//                    var deductibleTitle = ws.Cells[extraRow, 1, extraRow, extraSectionLastColumn];
//                    deductibleTitle.Style.Font.Bold = true;
//                    deductibleTitle.Style.Fill.PatternType = ExcelFillStyle.Solid;
//                    deductibleTitle.Style.Fill.BackgroundColor.SetColor(headerColor);
//                    deductibleTitle.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;

//                    extraRow++;

//                    ws.Cells[extraRow, 1].Value = "Deductible / Excess";
//                    for (int i = 0; i < responses.Rows.Count; i++)
//                    {
//                        ws.Cells[extraRow, i + 2].Value =
//                            Convert.ToString(responses.Rows[i]["CompanyName"]) ?? "Insurance Company";
//                    }

//                    for (int c = 1; c <= extraSectionLastColumn; c++)
//                    {
//                        var headerCell = ws.Cells[extraRow, c];
//                        headerCell.Style.Font.Bold = true;
//                        headerCell.Style.Fill.PatternType = ExcelFillStyle.Solid;
//                        headerCell.Style.Fill.BackgroundColor.SetColor(headerColor);
//                        headerCell.Style.WrapText = true;
//                        headerCell.Style.Border.BorderAround(ExcelBorderStyle.Thin);
//                    }

//                    extraRow++;

//                    foreach (var deductibleGroup in deductibleRows)
//                    {
//                        var firstDetail = deductibleGroup.First();
//                        string description = firstDetail["ItemDescription"] == DBNull.Value
//                            ? deductibleGroup.Key
//                            : Convert.ToString(firstDetail["ItemDescription"]) ?? deductibleGroup.Key;

//                        ws.Cells[extraRow, 1].Value = description;

//                        for (int i = 0; i < responses.Rows.Count; i++)
//                        {
//                            long companyResponseId =
//                                Convert.ToInt64(responses.Rows[i]["ResponseId"]);

//                            var insurerDetail = deductibleGroup.FirstOrDefault(x =>
//                                Convert.ToInt64(x["ResponseId"]) == companyResponseId);

//                            if (insurerDetail == null)
//                            {
//                                ws.Cells[extraRow, i + 2].Value = "Not Responded";
//                                continue;
//                            }

//                            string agreedText = insurerDetail["Agreed"] == DBNull.Value
//                                ? ""
//                                : Convert.ToBoolean(insurerDetail["Agreed"])
//                                    ? "Agreed"
//                                    : "Not Agreed";

//                            string remarkText = insurerDetail["Remark"] == DBNull.Value
//                                ? ""
//                                : Convert.ToString(insurerDetail["Remark"]) ?? "";

//                            ws.Cells[extraRow, i + 2].Value =
//                                string.IsNullOrWhiteSpace(remarkText)
//                                    ? agreedText
//                                    : $"{agreedText} | Remark: {remarkText}";
//                        }

//                        for (int c = 1; c <= extraSectionLastColumn; c++)
//                        {
//                            var cell = ws.Cells[extraRow, c];
//                            cell.Style.WrapText = true;
//                            cell.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
//                            cell.Style.Border.BorderAround(ExcelBorderStyle.Thin);
//                        }

//                        extraRow++;
//                    }
//                }

//                // Set readable widths for the additional comparison section only.
//                ws.Column(1).Width = Math.Max(ws.Column(1).Width, 30);
//                for (int c = 2; c <= extraSectionLastColumn; c++)
//                    ws.Column(c).Width = Math.Max(ws.Column(c).Width, 24);

//                // =========================================================
//                // STEP 8: FORMAT ADDED COLUMNS ONLY
//                // =========================================================

//                int lastInsurerColumn =
//                    insurerStartColumn + (insurerIndex * 2) - 1;

//                if (insurerIndex > 0)
//                {
//                    ws.Row(15).Height = 30;
//                    ws.Row(16).Height = 30;

//                    for (int c = insurerStartColumn;
//                         c <= lastInsurerColumn;
//                         c++)
//                    {
//                        ws.Column(c).Width =
//                            (c % 2 == 0) ? 22 : 30;
//                    }

//                    ws.Cells[
//                        15,
//                        insurerStartColumn,
//                        originalLastRow,
//                        lastInsurerColumn
//                    ].Style.WrapText = true;
//                }

//                // Summary borders and formatting.
//                int summaryFirstRow = originalLastRow + 3;

//                for (int r = summaryFirstRow; r < summaryRow; r++)
//                {
//                    for (int c = 1; c <= 4; c++)
//                    {
//                        var cell = ws.Cells[r, c];

//                        cell.Style.Border.Top.Style = ExcelBorderStyle.Thin;
//                        cell.Style.Border.Bottom.Style = ExcelBorderStyle.Thin;
//                        cell.Style.Border.Left.Style = ExcelBorderStyle.Thin;
//                        cell.Style.Border.Right.Style = ExcelBorderStyle.Thin;

//                        cell.Style.VerticalAlignment =
//                            ExcelVerticalAlignment.Center;
//                        cell.Style.WrapText = true;
//                    }
//                }

//                ws.Column(1).Width = Math.Max(ws.Column(1).Width, 12);
//                ws.Column(2).Width = Math.Max(ws.Column(2).Width, 35);
//                ws.Column(3).Width = Math.Max(ws.Column(3).Width, 50);

//                // IMPORTANT:
//                // IAR Annexure 1 and IAR Claim exp. are already populated
//                // by the original GenerateSlip BuildExcel() method.
//                // Do not recreate or overwrite those worksheets.

//                // =========================================================
//                // STEP 9: DOWNLOAD EXCEL
//                // =========================================================

//                byte[] fileBytes = package.GetAsByteArray();

//                return File(
//                    fileBytes,
//                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
//                    $"IAR_Consolidated_Response_{quoteId}_{quotationId}.xlsx");
//            }
//            catch (Exception ex)
//            {
//                _logger.LogError(
//                    ex,
//                    "Error generating IAR consolidated response Excel. ResponseId: {ResponseId}, QuoteId: {QuoteId}, QuotationId: {QuotationId}",
//                    responseId, quoteId, quotationId);

//                return StatusCode(500, new
//                {
//                    success = false,
//                    message = ex.Message,
//                    innerException = ex.InnerException?.Message
//                });
//            }
//        }






//        // GET: api/insurance-company-rfq/iar-comparison?quoteId=123&quotationId=456
//        [HttpGet("iar-comparison")]
//        public async Task<IActionResult> GetIarComparison(
//            [FromQuery] long quoteId,
//            [FromQuery] long quotationId,
//            CancellationToken cancellationToken)
//        {
//            if (!int.TryParse(
//                Request.Headers["X-Login-Id"].ToString(),
//                out var loginId) || loginId <= 0)
//            {
//                return Unauthorized(new
//                {
//                    success = false,
//                    message = "Valid login is required."
//                });
//            }

//            if (quoteId <= 0 || quotationId <= 0)
//            {
//                return BadRequest(new
//                {
//                    success = false,
//                    message = "Valid QuoteId and QuotationId are required."
//                });
//            }

//            try
//            {
//                await using var connection = new SqlConnection(
//                    _configuration.GetConnectionString("InsuranceDb"));

//                await connection.OpenAsync(cancellationToken);

//                // Only assignments created by the logged-in original sender.
//                // Include pending companies also.
//                //    const string responseSql = @"
//                //SELECT
//                //    A.AssignmentId,
//                //    R.ResponseId,
//                //    A.Ins_CompanyId,
//                //    COALESCE(C.CompanyName, 'Insurance Company') AS CompanyName,
//                //    CASE
//                //        WHEN R.ResponseStatus = 'Submitted' THEN 'Responded'
//                //        ELSE ISNULL(A.Status, 'Pending')
//                //    END AS ResponseStatus,
//                //    IR.OverallRemark
//                //FROM dbo.RFQ_InsuranceCompany_Assignment A
//                //LEFT JOIN dbo.RFQ_InsuranceCompany_Response R
//                //    ON R.AssignmentId = A.AssignmentId
//                //   AND R.ResponseStatus = 'Submitted'
//                //LEFT JOIN C358413_imguru.Insurance_Company_Master_New C
//                //    ON C.PK_CompanyID = A.Ins_CompanyId
//                //LEFT JOIN dbo.RFQ_IAR_InsuranceCompany_Response IR
//                //    ON IR.ResponseId = R.ResponseId
//                //WHERE A.QuoteId = @QuoteId
//                //  AND A.QuotationId = @QuotationId
//                //  AND A.SentByLoginId = @LoginId
//                //  AND A.ProductCode = 'IAR'
//                //ORDER BY C.CompanyName;";


//                const string responseSql = @"
//    WITH CompanyAssignments AS
//    (
//        SELECT
//            A.AssignmentId,
//            R.ResponseId,
//            A.Ins_CompanyId,
//            COALESCE(C.CompanyName, 'Insurance Company') AS CompanyName,
//            CASE
//                WHEN R.ResponseStatus = 'Submitted' THEN 'Responded'
//                ELSE ISNULL(A.Status, 'Pending')
//            END AS ResponseStatus,
//            IR.OverallRemark,
//            ROW_NUMBER() OVER
//            (
//                PARTITION BY A.Ins_CompanyId
//                ORDER BY
//                    CASE WHEN R.ResponseId IS NOT NULL THEN 0 ELSE 1 END,
//                    A.AssignmentId DESC,
//                    R.ResponseId DESC
//            ) AS RowNum
//        FROM dbo.RFQ_InsuranceCompany_Assignment A

//        OUTER APPLY
//        (
//            SELECT TOP 1
//                R1.ResponseId,
//                R1.ResponseStatus
//            FROM dbo.RFQ_InsuranceCompany_Response R1
//            WHERE R1.AssignmentId = A.AssignmentId
//              AND R1.ResponseStatus = 'Submitted'
//            ORDER BY R1.ResponseId DESC
//        ) R

//        LEFT JOIN C358413_imguru.Insurance_Company_Master_New C
//            ON C.PK_CompanyID = A.Ins_CompanyId

//        LEFT JOIN dbo.RFQ_IAR_InsuranceCompany_Response IR
//            ON IR.ResponseId = R.ResponseId

//        WHERE A.QuoteId = @QuoteId
//          AND A.QuotationId = @QuotationId
//          AND A.SentByLoginId = @LoginId
//          AND A.ProductCode = 'IAR'
//    )
//    SELECT
//        AssignmentId,
//        ResponseId,
//        Ins_CompanyId,
//        CompanyName,
//        ResponseStatus,
//        OverallRemark
//    FROM CompanyAssignments
//    WHERE RowNum = 1
//    ORDER BY CompanyName;";
//                var companies = new DataTable();

//                await using (var command = new SqlCommand(responseSql, connection))
//                {
//                    command.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = quoteId;
//                    command.Parameters.Add("@QuotationId", SqlDbType.BigInt).Value = quotationId;
//                    command.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

//                    using var adapter = new SqlDataAdapter(command);
//                    adapter.Fill(companies);
//                }

//                if (companies.Rows.Count == 0)
//                {
//                    return NotFound(new
//                    {
//                        success = false,
//                        message = "No IAR insurance company assignments found."
//                    });
//                }

//                var responseIds = companies.AsEnumerable()
//                    .Where(x => x["ResponseId"] != DBNull.Value)
//                    .Select(x => Convert.ToInt64(x["ResponseId"]))
//                    .Distinct()
//                    .ToList();

//                var details = new DataTable();
//                var fields = new DataTable();

//                if (responseIds.Count > 0)
//                {
//                    var parameters = string.Join(",",
//                        responseIds.Select((x, i) => $"@id{i}"));

//                    string detailsSql = $@"
//                SELECT
//                    ResponseId,
//                    SectionCode,
//                    ItemKey,
//                    ItemDescription,
//                    Agreed,
//                    Remark
//                FROM dbo.RFQ_InsuranceCompany_Response_Detail
//                WHERE ResponseId IN ({parameters})
//                ORDER BY SectionCode, ItemKey;";

//                    await using (var command = new SqlCommand(detailsSql, connection))
//                    {
//                        for (int i = 0; i < responseIds.Count; i++)
//                        {
//                            command.Parameters.Add($"@id{i}", SqlDbType.BigInt)
//                                .Value = responseIds[i];
//                        }

//                        using var adapter = new SqlDataAdapter(command);
//                        adapter.Fill(details);
//                    }

//                    string fieldsSql = $@"
//                SELECT
//                    ResponseId,
//                    FieldCode,
//                    FieldValue
//                FROM dbo.RFQ_InsuranceCompany_Response_Field
//                WHERE ResponseId IN ({parameters});";

//                    await using (var command = new SqlCommand(fieldsSql, connection))
//                    {
//                        for (int i = 0; i < responseIds.Count; i++)
//                        {
//                            command.Parameters.Add($"@id{i}", SqlDbType.BigInt)
//                                .Value = responseIds[i];
//                        }

//                        using var adapter = new SqlDataAdapter(command);
//                        adapter.Fill(fields);
//                    }
//                }

//                var result = companies.AsEnumerable().Select(company =>
//                {
//                    long responseId = company["ResponseId"] == DBNull.Value
//                        ? 0
//                        : Convert.ToInt64(company["ResponseId"]);

//                    var companyDetails = details.AsEnumerable()
//                        .Where(x => Convert.ToInt64(x["ResponseId"]) == responseId)
//                        .Select(x => new
//                        {
//                            sectionCode = Convert.ToString(x["SectionCode"]) ?? "",
//                            itemKey = Convert.ToString(x["ItemKey"]) ?? "",
//                            itemDescription = x["ItemDescription"] == DBNull.Value
//                                ? ""
//                                : Convert.ToString(x["ItemDescription"]),
//                            agreed = x["Agreed"] == DBNull.Value
//                                ? (bool?)null
//                                : Convert.ToBoolean(x["Agreed"]),
//                            remark = x["Remark"] == DBNull.Value
//                                ? ""
//                                : Convert.ToString(x["Remark"])
//                        })
//                        .ToList();

//                    string? GetField(string fieldCode)
//                    {
//                        return fields.AsEnumerable()
//                            .Where(x =>
//                                Convert.ToInt64(x["ResponseId"]) == responseId &&
//                                string.Equals(
//                                    Convert.ToString(x["FieldCode"]),
//                                    fieldCode,
//                                    StringComparison.OrdinalIgnoreCase))
//                            .Select(x => x["FieldValue"] == DBNull.Value
//                                ? null
//                                : Convert.ToString(x["FieldValue"]))
//                            .FirstOrDefault();
//                    }

//                    return new
//                    {
//                        assignmentId = Convert.ToInt64(company["AssignmentId"]),
//                        responseId,
//                        companyId = Convert.ToInt32(company["Ins_CompanyId"]),
//                        companyName = Convert.ToString(company["CompanyName"]),
//                        responseStatus = Convert.ToString(company["ResponseStatus"]),
//                        premiumInclGst = GetField("PREMIUM_INCL_GST"),
//                        capacity = GetField("BAGIC_CAPACITY"),
//                        overallRemark = company["OverallRemark"] == DBNull.Value
//                            ? ""
//                            : Convert.ToString(company["OverallRemark"]),
//                        details = companyDetails,
//                        responseFields = fields.AsEnumerable()
//                            .Where(x => Convert.ToInt64(x["ResponseId"]) == responseId)
//                            .Select(x => new
//                            {
//                                fieldCode = Convert.ToString(x["FieldCode"]) ?? "",
//                                fieldValue = x["FieldValue"] == DBNull.Value
//                                    ? ""
//                                    : Convert.ToString(x["FieldValue"]) ?? ""
//                            })
//                            .ToList()
//                    };
//                }).ToList();

//                return Ok(new
//                {
//                    success = true,
//                    quoteId,
//                    quotationId,
//                    data = result
//                });
//            }
//            catch (Exception ex)
//            {
//                _logger.LogError(
//                    ex,
//                    "Error loading IAR comparison for QuoteId {QuoteId}, QuotationId {QuotationId}.",
//                    quoteId,
//                    quotationId);

//                return StatusCode(500, new
//                {
//                    success = false,
//                    message = "Unable to load IAR comparison."
//                });
//            }
//        }


//    }
//}




using ArronInsurance.Api.DTOs;
using ArronInsurance.Api.DTOs.InsuranceCompanyRfq;
using ArronInsurance.Api.Repositories;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

using Microsoft.Data.SqlClient;
using System.Data;
using OfficeOpenXml;
using OfficeOpenXml.Style;
using System.Drawing;
using IAR.MVC10.Models.IAR;
using IAR.MVC10.Services.IAR;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ArronInsurance.Api.Controllers
{
    [ApiController]
    [Route("api/insurance-company-rfq")]
    [Authorize]
    public class InsuranceCompanyRfqController : ControllerBase
    {
        private readonly IInsuranceCompanyRfqRepository _repository;
        private readonly IConfiguration _configuration;
        private readonly ILogger<InsuranceCompanyRfqController> _logger;
        private readonly IGenerateSlipRepository _generateSlipRepository;
        private readonly IGenerateSlipExportService _generateSlipExportService;

        public InsuranceCompanyRfqController(
        IInsuranceCompanyRfqRepository repository,
        IConfiguration configuration,
        ILogger<InsuranceCompanyRfqController> logger,
        IGenerateSlipRepository generateSlipRepository,
        IGenerateSlipExportService generateSlipExportService)
        {
            _repository = repository;
            _configuration = configuration;
            _logger = logger;

            _generateSlipRepository = generateSlipRepository;
            _generateSlipExportService = generateSlipExportService;
        }

        // GET: api/insurance-company-rfq/companies
        [HttpGet("companies")]
        public async Task<IActionResult> GetCompanies()
        {
            try
            {
                var companies = await _repository.GetCompaniesAsync();
                return Ok(companies);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching insurance companies.");

                return StatusCode(500, new
                {
                    success = false,
                    message = "Unable to fetch insurance companies."
                });
            }
        }

        // GET: api/insurance-company-rfq/companies/7/recipients
        [HttpGet("companies/{companyId:long}/recipients")]
        public async Task<IActionResult> GetRecipients(long companyId)
        {
            if (companyId <= 0)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Invalid insurance company ID."
                });
            }

            try
            {
                var recipients =
                    await _repository.GetRecipientsAsync(companyId);

                return Ok(recipients);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error fetching recipients for CompanyId {CompanyId}.",
                    companyId);

                return StatusCode(500, new
                {
                    success = false,
                    message = "Unable to fetch insurance company recipients."
                });
            }
        }

        // POST: api/insurance-company-rfq/assign
        [HttpPost("assign")]
        public async Task<IActionResult> AssignRfq(
            [FromBody] InsuranceCompanyRfqAssignmentRequest request)
        {
            if (!int.TryParse(
                Request.Headers["X-Login-Id"].ToString(),
                out var loginId) || loginId <= 0)
            {
                return Unauthorized(new
                {
                    success = false,
                    message = "A valid X-Login-Id header is required."
                });
            }

            try
            {
                await _repository.SaveAssignmentAsync(request, loginId);

                return Ok(new
                {
                    success = true,
                    message = "RFQ assignment saved successfully."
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
                _logger.LogError(ex, "Error assigning RFQ to insurance company.");

                return StatusCode(500, new
                {
                    success = false,
                    message = "Unable to save RFQ assignment."
                });
            }
        }




        // GET: api/insurance-company-rfq/rfqs?productCode=IAR
        [HttpGet("rfqs")]
        public async Task<IActionResult> GetInsuranceCompanyRfqs(
            [FromQuery] string productCode,
            CancellationToken cancellationToken)
        {
            if (!int.TryParse(
                Request.Headers["X-Login-Id"].ToString(),
                out var loginId) || loginId <= 0)
            {
                return Unauthorized(new
                {
                    success = false,
                    message = "A valid X-Login-Id header is required."
                });
            }

            if (string.IsNullOrWhiteSpace(productCode))
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Product code is required."
                });
            }

            productCode = productCode.Trim().ToUpperInvariant();

            if (productCode != "CGL" &&
        productCode != "IAR" &&
        productCode != "ALL")
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Invalid product code. Allowed values: CGL, IAR, ALL."
                });
            }
            try
            {
                var rfqs = await _repository.GetInsuranceCompanyRfqsAsync(
                    loginId,
                    productCode,
                    cancellationToken);

                return Ok(new
                {
                    success = true,
                    productCode,
                    data = rfqs
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error fetching {ProductCode} RFQs for LoginId {LoginId}.",
                    productCode,
                    loginId);

                return StatusCode(500, new
                {
                    success = false,
                    message = "Unable to fetch assigned RFQs."
                });
            }
        }









        // POST: api/insurance-company-rfq/rfqs/{assignmentId}/response
        [HttpPost("rfqs/{assignmentId:long}/response")]
        public async Task<IActionResult> SaveInsuranceCompanyRfqResponse(
            long assignmentId,
            [FromBody] InsuranceCompanyRfqResponseSaveRequest request,
            CancellationToken cancellationToken)
        {
            if (!int.TryParse(Request.Headers["X-Login-Id"].ToString(), out var loginId)
                || loginId <= 0)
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
                var result = await _repository.SaveInsuranceCompanyRfqResponseAsync(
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



        // GET: api/insurance-company-rfq/rfqs/{assignmentId}/response
        [HttpGet("rfqs/{assignmentId:long}/response")]
        public async Task<IActionResult> GetInsuranceCompanyRfqResponse(
            long assignmentId,
            CancellationToken cancellationToken)
        {
            if (!int.TryParse(Request.Headers["X-Login-Id"].ToString(), out var loginId)
                || loginId <= 0)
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
                var response = await _repository.GetInsuranceCompanyRfqResponseAsync(
                    assignmentId,
                    loginId,
                    cancellationToken);

                return Ok(new
                {
                    success = true,
                    data = response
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
                    "Error fetching insurance company RFQ response for AssignmentId {AssignmentId}.",
                    assignmentId);

                return StatusCode(500, new
                {
                    success = false,
                    message = "Unable to fetch RFQ response."
                });
            }
        }

        // POST: api/insurance-company-rfq/rfqs/{assignmentId}/iar-overall-remark
        [HttpPost("rfqs/{assignmentId:long}/iar-overall-remark")]
        public async Task<IActionResult> SaveIarOverallRemark(
            long assignmentId,
            [FromBody] IarInsuranceCompanyOverallRemarkRequestDto request,
            CancellationToken cancellationToken)
        {
            if (!int.TryParse(Request.Headers["X-Login-Id"].ToString(), out var loginId)
                || loginId <= 0)
            {
                return Unauthorized(new
                {
                    success = false,
                    message = "Valid login is required."
                });
            }

            if (assignmentId <= 0 || request == null)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Invalid AssignmentId or request data."
                });
            }

            try
            {
                await _repository.SaveIarOverallRemarkForAssignmentAsync(
                    assignmentId,
                    request.OverallRemark,
                    loginId,
                    cancellationToken);

                return Ok(new
                {
                    success = true,
                    message = "IAR Overall Remark saved successfully."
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
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error saving IAR Overall Remark for AssignmentId {AssignmentId}.",
                    assignmentId);

                return StatusCode(500, new
                {
                    success = false,
                    message = "Unable to save IAR Overall Remark."
                });
            }
        }


        // GET: api/insurance-company-rfq/rfqs/{assignmentId}/iar-overall-remark
        [HttpGet("rfqs/{assignmentId:long}/iar-overall-remark")]
        public async Task<IActionResult> GetIarOverallRemark(
            long assignmentId,
            CancellationToken cancellationToken)
        {
            if (!int.TryParse(Request.Headers["X-Login-Id"].ToString(), out var loginId)
                || loginId <= 0)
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
                var overallRemark =
                    await _repository.GetIarOverallRemarkForAssignmentAsync(
                        assignmentId,
                        loginId,
                        cancellationToken);

                return Ok(new
                {
                    success = true,
                    overallRemark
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
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error fetching IAR Overall Remark for AssignmentId {AssignmentId}.",
                    assignmentId);

                return StatusCode(500, new
                {
                    success = false,
                    message = "Unable to fetch IAR Overall Remark."
                });
            }
        }



        //        // GET: api/insurance-company-rfq/notifications/{responseId}/download
        //        [HttpGet("notifications/{responseId:long}/download")]
        //        public async Task<IActionResult> DownloadIarConsolidatedExcel(
        //            long responseId,
        //            CancellationToken cancellationToken)
        //        {
        //            if (!int.TryParse(
        //                Request.Headers["X-Login-Id"].ToString(),
        //                out var loginId) || loginId <= 0)
        //            {
        //                return Unauthorized();
        //            }

        //            if (responseId <= 0)
        //                return BadRequest("Invalid ResponseId.");

        //            try
        //            {
        //                await using var connection = new SqlConnection(
        //                    _configuration.GetConnectionString("InsuranceDb"));

        //                await connection.OpenAsync(cancellationToken);

        //                // Verify that this response belongs to a notification
        //                // received by the original sender.
        //                const string verifySql = @"
        //            SELECT TOP 1
        //                A.QuoteId,
        //                A.QuotationId
        //            FROM dbo.Portal_Notification N
        //            INNER JOIN dbo.RFQ_InsuranceCompany_Response R
        //                ON R.ResponseId = N.ResponseId
        //            INNER JOIN dbo.RFQ_InsuranceCompany_Assignment A
        //                ON A.AssignmentId = R.AssignmentId
        //            WHERE N.ResponseId = @ResponseId
        //              AND N.RecipientLoginId = @LoginId
        //              AND A.SentByLoginId = @LoginId
        //              AND A.ProductCode = 'IAR'
        //              AND R.ResponseStatus = 'Submitted';";

        //                long quoteId;
        //                long quotationId;

        //                await using (var cmd = new SqlCommand(verifySql, connection))
        //                {
        //                    cmd.Parameters.Add("@ResponseId", SqlDbType.BigInt).Value = responseId;
        //                    cmd.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

        //                    await using var reader =
        //                        await cmd.ExecuteReaderAsync(cancellationToken);

        //                    if (!await reader.ReadAsync(cancellationToken))
        //                        return Forbid();

        //                    quoteId = Convert.ToInt64(reader["QuoteId"]);
        //                    quotationId = Convert.ToInt64(reader["QuotationId"]);
        //                }

        //                // Get all submitted insurer responses for this same IAR quote.
        //                const string responseSql = @"
        //            SELECT
        //                R.ResponseId,
        //                A.Ins_CompanyId,
        //                COALESCE(C.CompanyName, 'Insurance Company') AS CompanyName,
        //                IR.OverallRemark
        //            FROM dbo.RFQ_InsuranceCompany_Assignment A
        //            INNER JOIN dbo.RFQ_InsuranceCompany_Response R
        //                ON R.AssignmentId = A.AssignmentId
        //            LEFT JOIN C358413_imguru.Insurance_Company_Master_New C
        //                ON C.PK_CompanyID = A.Ins_CompanyId
        //            LEFT JOIN dbo.RFQ_IAR_InsuranceCompany_Response IR
        //                ON IR.ResponseId = R.ResponseId
        //            WHERE A.QuoteId = @QuoteId
        //              AND A.QuotationId = @QuotationId
        //              AND A.SentByLoginId = @LoginId
        //              AND A.ProductCode = 'IAR'
        //              AND R.ResponseStatus = 'Submitted'
        //            ORDER BY C.CompanyName;";

        //                var responses = new DataTable();

        //                await using (var cmd = new SqlCommand(responseSql, connection))
        //                {
        //                    cmd.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = quoteId;
        //                    cmd.Parameters.Add("@QuotationId", SqlDbType.BigInt).Value = quotationId;
        //                    cmd.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

        //                    using var adapter = new SqlDataAdapter(cmd);
        //                    adapter.Fill(responses);
        //                }

        //                if (responses.Rows.Count == 0)
        //                    return NotFound("No submitted insurer responses found.");

        //                var responseIds = responses.AsEnumerable()
        //                    .Select(x => x.Field<long>("ResponseId"))
        //                    .ToList();

        //                var fields = new DataTable();
        //                var details = new DataTable();

        //                var idParameters = string.Join(",",
        //                    responseIds.Select((x, i) => $"@id{i}"));

        //                const string fieldsSql = @"
        //            SELECT ResponseId, FieldCode, FieldValue
        //            FROM dbo.RFQ_InsuranceCompany_Response_Field
        //            WHERE ResponseId IN ({0});";

        //                const string detailsSql = @"
        //            SELECT ResponseId, SectionCode, ItemKey,
        //                   ItemDescription, Agreed, Remark
        //            FROM dbo.RFQ_InsuranceCompany_Response_Detail
        //            WHERE ResponseId IN ({0})
        //            ORDER BY SectionCode, ItemKey;";

        //                await using (var cmd = new SqlCommand(
        //                    string.Format(fieldsSql, idParameters), connection))
        //                {
        //                    for (int i = 0; i < responseIds.Count; i++)
        //                        cmd.Parameters.Add($"@id{i}", SqlDbType.BigInt).Value = responseIds[i];

        //                    using var adapter = new SqlDataAdapter(cmd);
        //                    adapter.Fill(fields);
        //                }

        //                await using (var cmd = new SqlCommand(
        //                    string.Format(detailsSql, idParameters), connection))
        //                {
        //                    for (int i = 0; i < responseIds.Count; i++)
        //                        cmd.Parameters.Add($"@id{i}", SqlDbType.BigInt).Value = responseIds[i];

        //                    using var adapter = new SqlDataAdapter(cmd);
        //                    adapter.Fill(details);
        //                }

        //                ExcelPackage.License.SetNonCommercialPersonal("Adani");

        //                using var package = new ExcelPackage();

        //                // Sheet 1: Consolidated IAR Responses
        //                var ws = package.Workbook.Worksheets.Add("RFQ-IAR");

        //                ws.Cells[1, 1].Value = "IAR INSURANCE COMPANY RESPONSE COMPARISON";
        //                ws.Cells[1, 1, 1, Math.Max(3, 1 + responses.Rows.Count * 2)]
        //                    .Merge = true;

        //                ws.Cells[1, 1].Style.Font.Bold = true;
        //                ws.Cells[1, 1].Style.Font.Size = 14;

        //                ws.Cells[3, 1].Value = "S.No.";
        //                ws.Cells[3, 2].Value = "Particulars";

        //                int col = 3;

        //                foreach (DataRow insurer in responses.Rows)
        //                {
        //                    string companyName = Convert.ToString(insurer["CompanyName"]) ?? "";

        //                    ws.Cells[2, col, 2, col + 1].Merge = true;
        //                    ws.Cells[2, col].Value = companyName;

        //                    ws.Cells[3, col].Value = "Agreed / Not Agreed";
        //                    ws.Cells[3, col + 1].Value = "Remark";

        //                    col += 2;
        //                }

        //                // Add all unique response items.
        //                var uniqueItems = details.AsEnumerable()
        //                    .GroupBy(x => new
        //                    {
        //                        Section = x.Field<string>("SectionCode") ?? "",
        //                        Key = x.Field<string>("ItemKey") ?? "",
        //                        Description = x.Field<string>("ItemDescription") ?? ""
        //                    })
        //                    .Select(x => x.Key)
        //                    .ToList();

        //                int row = 4;
        //                int serial = 1;

        //                foreach (var item in uniqueItems)
        //                {
        //                    ws.Cells[row, 1].Value = serial++;
        //                    ws.Cells[row, 2].Value =
        //                        string.IsNullOrWhiteSpace(item.Description)
        //                            ? item.Key
        //                            : item.Description;

        //                    col = 3;

        //                    foreach (DataRow insurer in responses.Rows)
        //                    {
        //                        long currentResponseId =
        //                            Convert.ToInt64(insurer["ResponseId"]);

        //                        var matched = details.AsEnumerable().FirstOrDefault(x =>
        //                            x.Field<long>("ResponseId") == currentResponseId &&
        //                            (x.Field<string>("SectionCode") ?? "") == item.Section &&
        //                            (x.Field<string>("ItemKey") ?? "") == item.Key);

        //                        if (matched != null)
        //                        {
        //                            ws.Cells[row, col].Value =
        //                                matched.IsNull("Agreed")
        //                                    ? ""
        //                                    : Convert.ToBoolean(matched["Agreed"])
        //                                        ? "Agreed"
        //                                        : "Not Agreed";

        //                            ws.Cells[row, col + 1].Value =
        //                                matched["Remark"] == DBNull.Value
        //                                    ? ""
        //                                    : matched["Remark"].ToString();
        //                        }

        //                        col += 2;
        //                    }

        //                    row++;
        //                }

        //                // Premium, capacity and overall remark summary.
        //                row += 2;

        //                ws.Cells[row, 1].Value = "INSURER SUMMARY";
        //                ws.Cells[row, 1].Style.Font.Bold = true;
        //                row++;

        //                ws.Cells[row, 1].Value = "Insurance Company";
        //                ws.Cells[row, 2].Value = "Premium incl. GST";
        //                ws.Cells[row, 3].Value = "Capacity";
        //                ws.Cells[row, 4].Value = "Overall Remark";

        //                foreach (DataRow insurer in responses.Rows)
        //                {
        //                    row++;

        //                    long currentResponseId =
        //                        Convert.ToInt64(insurer["ResponseId"]);

        //                    ws.Cells[row, 1].Value = insurer["CompanyName"];

        //                    string? premium = fields.AsEnumerable()
        //                        .FirstOrDefault(x =>
        //                            x.Field<long>("ResponseId") == currentResponseId &&
        //                            x.Field<string>("FieldCode") == "PREMIUM_INCL_GST")
        //                        ?.Field<string>("FieldValue");

        //                    string? capacity = fields.AsEnumerable()
        //                        .FirstOrDefault(x =>
        //                            x.Field<long>("ResponseId") == currentResponseId &&
        //                            x.Field<string>("FieldCode") == "BAGIC_CAPACITY")
        //                        ?.Field<string>("FieldValue");

        //                    ws.Cells[row, 2].Value = premium ?? "";
        //                    ws.Cells[row, 3].Value = capacity ?? "";
        //                    ws.Cells[row, 4].Value = insurer["OverallRemark"] == DBNull.Value
        //                        ? ""
        //                        : insurer["OverallRemark"].ToString();
        //                }

        //                // Formatting
        //                using (var header = ws.Cells[2, 1, 3, Math.Max(4, 2 + responses.Rows.Count * 2)])
        //                {
        //                    header.Style.Font.Bold = true;
        //                    header.Style.Fill.PatternType = ExcelFillStyle.Solid;
        //                    header.Style.Fill.BackgroundColor.SetColor(Color.LightSteelBlue);
        //                    header.Style.WrapText = true;
        //                }

        //                ws.Cells[ws.Dimension.Address].Style.VerticalAlignment =
        //                    ExcelVerticalAlignment.Center;

        //                ws.Cells[ws.Dimension.Address].Style.WrapText = true;
        //                ws.Cells.AutoFitColumns();

        //                // Other two sheets retained as response workbook tabs.
        //                //package.Workbook.Worksheets.Add("IAR Annexure 1");
        //                //package.Workbook.Worksheets.Add("IAR Claim exp.");


        //                // =====================================================
        //                // SHEET 2 - IAR ANNEXURE 1 (LIVE QUOTATION DATA)
        //                // =====================================================

        //                var ws2 = package.Workbook.Worksheets.Add("IAR Annexure 1");

        //                const string annexureSql = @"
        //    SELECT
        //        IAR_Listed_Entity,
        //        IAR_Building_amount,
        //        IAR_PlantAndMachinery_amount,
        //        IAR_StockAndPocess_amount,
        //        IAR_Furniture_amount,
        //        IAR_OtherContents_amount
        //    FROM C358413_imguru.IAR_Insured_Details_Location_Wise
        //    WHERE IAR_QuotationId = @QuotationId
        //    ORDER BY IAR_Location_Wise_ID;";

        //                var annexureData = new DataTable();

        //                await using (var cmd = new SqlCommand(annexureSql, connection))
        //                {
        //                    cmd.Parameters.Add("@QuotationId", SqlDbType.BigInt)
        //                        .Value = quotationId;

        //                    using var adapter = new SqlDataAdapter(cmd);
        //                    adapter.Fill(annexureData);
        //                }

        //                ws2.Cells[1, 1, 1, 7].Merge = true;
        //                ws2.Cells[1, 1].Value =
        //                    "IAR ANNEXURE 1 - Location Wise Sum Insured";

        //                string[] annexureHeaders =
        //                {
        //    "Company Name",
        //    "MD",
        //    "MBD (already\nconsidered in MD SI)",
        //    "Stocks",
        //    "BI",
        //    "Other",
        //    "Total"
        //};

        //                for (int c = 1; c <= 7; c++)
        //                {
        //                    ws2.Cells[2, c].Value = annexureHeaders[c - 1];
        //                }

        //                int ar = 3;

        //                foreach (DataRow item in annexureData.Rows)
        //                {
        //                    decimal building = item["IAR_Building_amount"] == DBNull.Value
        //                        ? 0 : Convert.ToDecimal(item["IAR_Building_amount"]);

        //                    decimal plant = item["IAR_PlantAndMachinery_amount"] == DBNull.Value
        //                        ? 0 : Convert.ToDecimal(item["IAR_PlantAndMachinery_amount"]);

        //                    decimal stock = item["IAR_StockAndPocess_amount"] == DBNull.Value
        //                        ? 0 : Convert.ToDecimal(item["IAR_StockAndPocess_amount"]);

        //                    decimal furniture = item["IAR_Furniture_amount"] == DBNull.Value
        //                        ? 0 : Convert.ToDecimal(item["IAR_Furniture_amount"]);

        //                    decimal other = item["IAR_OtherContents_amount"] == DBNull.Value
        //                        ? 0 : Convert.ToDecimal(item["IAR_OtherContents_amount"]);

        //                    decimal md = building + plant + furniture;
        //                    decimal mbd = furniture;
        //                    decimal total = md + stock + other;

        //                    ws2.Cells[ar, 1].Value =
        //                        item["IAR_Listed_Entity"]?.ToString() ?? "";

        //                    ws2.Cells[ar, 2].Value = md;
        //                    ws2.Cells[ar, 3].Value = mbd;
        //                    ws2.Cells[ar, 4].Value = stock;
        //                    ws2.Cells[ar, 5].Value = other;
        //                    ws2.Cells[ar, 6].Value = other;
        //                    ws2.Cells[ar, 7].Value = total;

        //                    ar++;
        //                }

        //                ws2.Cells[ar, 1].Value = "Total";

        //                for (int c = 2; c <= 7; c++)
        //                {
        //                    string colLetter = ExcelCellAddress.GetColumnLetter(c);

        //                    if (ar > 3)
        //                    {
        //                        ws2.Cells[ar, c].Formula =
        //                            $"SUM({colLetter}3:{colLetter}{ar - 1})";
        //                    }
        //                    else
        //                    {
        //                        ws2.Cells[ar, c].Value = 0;
        //                    }

        //                    ws2.Cells[ar, c].Style.Numberformat.Format = "#,##0";
        //                }

        //                ws2.Cells[1, 1, ar, 7].Style.Font.Name = "Arial";
        //                ws2.Cells[1, 1, ar, 7].Style.WrapText = true;
        //                ws2.Cells[1, 1, 2, 7].Style.Font.Bold = true;
        //                ws2.Cells[1, 1, 2, 7].Style.Fill.PatternType =
        //                    ExcelFillStyle.Solid;
        //                ws2.Cells[1, 1, 2, 7].Style.Fill.BackgroundColor
        //                    .SetColor(Color.LightSteelBlue);

        //                ws2.Cells[1, 1, ar, 7].Style.Border.Top.Style =
        //                    ExcelBorderStyle.Thin;
        //                ws2.Cells[1, 1, ar, 7].Style.Border.Bottom.Style =
        //                    ExcelBorderStyle.Thin;
        //                ws2.Cells[1, 1, ar, 7].Style.Border.Left.Style =
        //                    ExcelBorderStyle.Thin;
        //                ws2.Cells[1, 1, ar, 7].Style.Border.Right.Style =
        //                    ExcelBorderStyle.Thin;

        //                ws2.Cells[1, 1, ar, 7].Style.VerticalAlignment =
        //                    ExcelVerticalAlignment.Center;

        //                ws2.Cells[1, 1, ar, 7].AutoFitColumns();

        //                ws2.Column(1).Width = 35;
        //                ws2.Column(3).Width = 25;
        //                ws2.Column(6).Hidden = true;


        //                // =====================================================
        //                // SHEET 3 - IAR CLAIM EXPERIENCE (LIVE QUOTATION DATA)
        //                // =====================================================

        //                var ws3 = package.Workbook.Worksheets.Add("IAR Claim exp.");

        //                const string claimsSql = @"
        //    SELECT
        //        Company_Name,
        //        Year,
        //        Premium_bef_GST,
        //        Incurred_Claims
        //    FROM C358413_imguru.IAR_Claim_Exp
        //    WHERE QuotationId = @QuotationId
        //    ORDER BY Company_Name, Year;";

        //                var claimsData = new DataTable();

        //                await using (var cmd = new SqlCommand(claimsSql, connection))
        //                {
        //                    cmd.Parameters.Add("@QuotationId", SqlDbType.BigInt)
        //                        .Value = quotationId;

        //                    using var adapter = new SqlDataAdapter(cmd);
        //                    adapter.Fill(claimsData);
        //                }

        //                ws3.Cells[1, 1, 1, 4].Merge = true;
        //                ws3.Cells[1, 1].Value = "CLAIMS EXPERIENCE";

        //                string[] claimHeaders =
        //                {
        //    "Year",
        //    "Premium\nbef. GST",
        //    "Incurred\nclaims",
        //    "Claims\nRatio"
        //};

        //                int cr = 2;

        //                void AddClaimHeader()
        //                {
        //                    ws3.Cells[cr, 1, cr, 4].Merge = true;
        //                    ws3.Cells[cr, 1].Value = "";

        //                    cr++;

        //                    for (int c = 1; c <= 4; c++)
        //                    {
        //                        ws3.Cells[cr, c].Value = claimHeaders[c - 1];
        //                    }

        //                    cr++;
        //                }

        //                void AddClaimRow(
        //                    string year,
        //                    decimal premium,
        //                    decimal incurred,
        //                    bool isTotal = false)
        //                {
        //                    ws3.Cells[cr, 1].Value = year;
        //                    ws3.Cells[cr, 2].Value = premium;
        //                    ws3.Cells[cr, 3].Value = incurred;

        //                    ws3.Cells[cr, 4].Formula =
        //                        $"IFERROR(C{cr}/B{cr},0)";

        //                    ws3.Cells[cr, 4].Style.Numberformat.Format = "0.00%";

        //                    if (isTotal)
        //                    {
        //                        ws3.Cells[cr, 1, cr, 4].Style.Font.Bold = true;
        //                    }

        //                    cr++;
        //                }

        //                // Company-wise claim experience
        //                var claimGroups = claimsData.AsEnumerable()
        //                    .GroupBy(x => x["Company_Name"]?.ToString() ?? "")
        //                    .OrderBy(x => x.Key)
        //                    .ToList();

        //                foreach (var group in claimGroups)
        //                {
        //                    ws3.Cells[cr, 1, cr, 4].Merge = true;
        //                    ws3.Cells[cr, 1].Value = group.Key;
        //                    ws3.Cells[cr, 1].Style.Font.Bold = true;

        //                    cr++;

        //                    for (int c = 1; c <= 4; c++)
        //                        ws3.Cells[cr, c].Value = claimHeaders[c - 1];

        //                    cr++;

        //                    decimal companyPremium = 0;
        //                    decimal companyIncurred = 0;

        //                    foreach (DataRow item in group)
        //                    {
        //                        decimal premium = item["Premium_bef_GST"] == DBNull.Value
        //                            ? 0 : Convert.ToDecimal(item["Premium_bef_GST"]);

        //                        decimal incurred = item["Incurred_Claims"] == DBNull.Value
        //                            ? 0 : Convert.ToDecimal(item["Incurred_Claims"]);

        //                        AddClaimRow(
        //                            item["Year"]?.ToString() ?? "",
        //                            premium,
        //                            incurred);

        //                        companyPremium += premium;
        //                        companyIncurred += incurred;
        //                    }

        //                    AddClaimRow(
        //                        "TOTAL",
        //                        companyPremium,
        //                        companyIncurred,
        //                        true);

        //                    cr++;
        //                }

        //                // Consolidated claim experience
        //                if (claimsData.Rows.Count > 0)
        //                {
        //                    ws3.Cells[cr, 1, cr, 4].Merge = true;
        //                    ws3.Cells[cr, 1].Value = "TOTAL (Consolidated)";
        //                    ws3.Cells[cr, 1].Style.Font.Bold = true;

        //                    cr++;

        //                    for (int c = 1; c <= 4; c++)
        //                        ws3.Cells[cr, c].Value = claimHeaders[c - 1];

        //                    cr++;

        //                    decimal consolidatedPremium = 0;
        //                    decimal consolidatedIncurred = 0;

        //                    var yearGroups = claimsData.AsEnumerable()
        //                        .GroupBy(x => x["Year"]?.ToString() ?? "")
        //                        .OrderBy(x => x.Key);

        //                    foreach (var yearGroup in yearGroups)
        //                    {
        //                        decimal premium = yearGroup.Sum(x =>
        //                            x["Premium_bef_GST"] == DBNull.Value
        //                                ? 0 : Convert.ToDecimal(x["Premium_bef_GST"]));

        //                        decimal incurred = yearGroup.Sum(x =>
        //                            x["Incurred_Claims"] == DBNull.Value
        //                                ? 0 : Convert.ToDecimal(x["Incurred_Claims"]));

        //                        AddClaimRow(yearGroup.Key, premium, incurred);

        //                        consolidatedPremium += premium;
        //                        consolidatedIncurred += incurred;
        //                    }

        //                    AddClaimRow(
        //                        "TOTAL",
        //                        consolidatedPremium,
        //                        consolidatedIncurred,
        //                        true);
        //                }

        //                ws3.Cells[1, 1, cr, 4].Style.Font.Name = "Arial";
        //                ws3.Cells[1, 1, cr, 4].Style.WrapText = true;
        //                ws3.Cells[1, 1, cr, 4].Style.VerticalAlignment =
        //                    ExcelVerticalAlignment.Center;

        //                ws3.Cells[1, 1, 1, 4].Style.Font.Bold = true;
        //                ws3.Cells[1, 1, 1, 4].Style.Fill.PatternType =
        //                    ExcelFillStyle.Solid;
        //                ws3.Cells[1, 1, 1, 4].Style.Fill.BackgroundColor
        //                    .SetColor(Color.LightSteelBlue);

        //                ws3.Cells[1, 1, cr, 4].AutoFitColumns();

        //                ws3.Column(1).Width = 22;
        //                ws3.Column(2).Width = 20;
        //                ws3.Column(3).Width = 20;
        //                ws3.Column(4).Width = 16;

        //                ws3.Cells[1, 1, cr, 4].Style.Border.Top.Style =
        //                    ExcelBorderStyle.Thin;
        //                ws3.Cells[1, 1, cr, 4].Style.Border.Bottom.Style =
        //                    ExcelBorderStyle.Thin;
        //                ws3.Cells[1, 1, cr, 4].Style.Border.Left.Style =
        //                    ExcelBorderStyle.Thin;
        //                ws3.Cells[1, 1, cr, 4].Style.Border.Right.Style =
        //                    ExcelBorderStyle.Thin;

        //                var fileBytes = package.GetAsByteArray();

        //                return File(
        //                    fileBytes,
        //                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        //                    $"IAR_Consolidated_Response_{quoteId}_{quotationId}.xlsx");
        //            }
        //            catch (Exception ex)
        //            {
        //                _logger.LogError(
        //                    ex,
        //                    "Error generating IAR consolidated response Excel. ResponseId: {ResponseId}",
        //                    responseId
        //                );

        //                return StatusCode(500, new
        //                {
        //                    success = false,
        //                    message = ex.Message,
        //                    innerException = ex.InnerException?.Message
        //                });
        //            }
        //        }




        [HttpGet("notifications/{responseId:long}/download")]
        [HttpGet("iar-comparison/download")]
        public async Task<IActionResult> DownloadIarConsolidatedExcel(
            long responseId = 0,
            [FromQuery] long quoteId = 0,
            [FromQuery] long quotationId = 0,
            CancellationToken cancellationToken = default)
        {
            if (!int.TryParse(
                Request.Headers["X-Login-Id"].ToString(),
                out var loginId) || loginId <= 0)
            {
                return Unauthorized(new
                {
                    success = false,
                    message = "Valid login is required."
                });
            }

            // Notification downloads use ResponseId. The comparison screen uses
            // QuoteId + QuotationId and is authorized against the original sender.
            if (responseId <= 0 && (quoteId <= 0 || quotationId <= 0))
            {
                return BadRequest(new
                {
                    success = false,
                    message = "A valid ResponseId or QuoteId and QuotationId are required."
                });
            }

            try
            {
                await using var connection = new SqlConnection(
                    _configuration.GetConnectionString("InsuranceDb"));

                await connection.OpenAsync(cancellationToken);

                // =========================================================
                // STEP 1: VERIFY ORIGINAL SENDER AUTHORIZATION
                // =========================================================

                long verifiedQuoteId = quoteId;
                long verifiedQuotationId = quotationId;

                if (responseId > 0)
                {
                    // Preserve the existing notification-download authorization.
                    const string verifyNotificationSql = @"
                SELECT TOP 1
                    A.QuoteId,
                    A.QuotationId
                FROM dbo.Portal_Notification N
                INNER JOIN dbo.RFQ_InsuranceCompany_Response R
                    ON R.ResponseId = N.ResponseId
                INNER JOIN dbo.RFQ_InsuranceCompany_Assignment A
                    ON A.AssignmentId = R.AssignmentId
                WHERE N.ResponseId = @ResponseId
                  AND N.RecipientLoginId = @LoginId
                  AND A.SentByLoginId = @LoginId
                  AND A.ProductCode = 'IAR'
                  AND R.ResponseStatus = 'Submitted';";

                    await using var cmd = new SqlCommand(verifyNotificationSql, connection);
                    cmd.Parameters.Add("@ResponseId", SqlDbType.BigInt).Value = responseId;
                    cmd.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

                    await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
                    if (!await reader.ReadAsync(cancellationToken))
                        return Forbid();

                    verifiedQuoteId = Convert.ToInt64(reader["QuoteId"]);
                    verifiedQuotationId = Convert.ToInt64(reader["QuotationId"]);
                }
                else
                {
                    // Comparison-screen download does not depend on a notification.
                    // Only the original sender of this IAR assignment may download it.
                    const string verifyComparisonSql = @"
                SELECT TOP 1 A.QuoteId, A.QuotationId
                FROM dbo.RFQ_InsuranceCompany_Assignment A
                WHERE A.QuoteId = @QuoteId
                  AND A.QuotationId = @QuotationId
                  AND A.SentByLoginId = @LoginId
                  AND A.ProductCode = 'IAR';";

                    await using var cmd = new SqlCommand(verifyComparisonSql, connection);
                    cmd.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = verifiedQuoteId;
                    cmd.Parameters.Add("@QuotationId", SqlDbType.BigInt).Value = verifiedQuotationId;
                    cmd.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

                    await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
                    if (!await reader.ReadAsync(cancellationToken))
                        return Forbid();

                    verifiedQuoteId = Convert.ToInt64(reader["QuoteId"]);
                    verifiedQuotationId = Convert.ToInt64(reader["QuotationId"]);
                }

                quoteId = verifiedQuoteId;
                quotationId = verifiedQuotationId;

                // =========================================================
                // STEP 2: GET ALL SUBMITTED INSURER RESPONSES
                // =========================================================

                const string responseSql = @"
            SELECT
                R.ResponseId,
                A.Ins_CompanyId,
                COALESCE(C.CompanyName, 'Insurance Company') AS CompanyName,
                IR.OverallRemark
            FROM dbo.RFQ_InsuranceCompany_Assignment A
            INNER JOIN dbo.RFQ_InsuranceCompany_Response R
                ON R.AssignmentId = A.AssignmentId
            LEFT JOIN C358413_imguru.Insurance_Company_Master_New C
                ON C.PK_CompanyID = A.Ins_CompanyId
            LEFT JOIN dbo.RFQ_IAR_InsuranceCompany_Response IR
                ON IR.ResponseId = R.ResponseId
            WHERE A.QuoteId = @QuoteId
              AND A.QuotationId = @QuotationId
              AND A.SentByLoginId = @LoginId
              AND A.ProductCode = 'IAR'
              AND R.ResponseStatus = 'Submitted'
            ORDER BY C.CompanyName;";

                var responses = new DataTable();

                await using (var cmd = new SqlCommand(responseSql, connection))
                {
                    cmd.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = quoteId;
                    cmd.Parameters.Add("@QuotationId", SqlDbType.BigInt).Value = quotationId;
                    cmd.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

                    using var adapter = new SqlDataAdapter(cmd);
                    adapter.Fill(responses);
                }

                if (responses.Rows.Count == 0)
                {
                    return NotFound(new
                    {
                        success = false,
                        message = "No submitted insurer responses found."
                    });
                }

                var responseIds = responses.AsEnumerable()
                    .Select(x => Convert.ToInt64(x["ResponseId"]))
                    .ToList();

                // =========================================================
                // STEP 3: GET INSURER RESPONSE FIELDS AND DETAILS
                // =========================================================

                var fields = new DataTable();
                var details = new DataTable();

                string idParameters = string.Join(",",
                    responseIds.Select((x, i) => $"@id{i}"));

                const string fieldsSql = @"
            SELECT ResponseId, FieldCode, FieldValue
            FROM dbo.RFQ_InsuranceCompany_Response_Field
            WHERE ResponseId IN ({0});";

                const string detailsSql = @"
            SELECT
                ResponseId,
                SectionCode,
                ItemKey,
                ItemDescription,
                Agreed,
                Remark
            FROM dbo.RFQ_InsuranceCompany_Response_Detail
            WHERE ResponseId IN ({0})
            ORDER BY SectionCode, ItemKey;";

                await using (var cmd = new SqlCommand(
                    string.Format(fieldsSql, idParameters), connection))
                {
                    for (int i = 0; i < responseIds.Count; i++)
                    {
                        cmd.Parameters.Add($"@id{i}", SqlDbType.BigInt)
                            .Value = responseIds[i];
                    }

                    using var adapter = new SqlDataAdapter(cmd);
                    adapter.Fill(fields);
                }

                await using (var cmd = new SqlCommand(
                    string.Format(detailsSql, idParameters), connection))
                {
                    for (int i = 0; i < responseIds.Count; i++)
                    {
                        cmd.Parameters.Add($"@id{i}", SqlDbType.BigInt)
                            .Value = responseIds[i];
                    }

                    using var adapter = new SqlDataAdapter(cmd);
                    adapter.Fill(details);
                }

                // =========================================================
                // STEP 4: LOAD ORIGINAL GENERATE SLIP WORKBOOK
                // =========================================================

                var iarModel = await _generateSlipRepository.GetAsync(
                    quoteId,
                    quotationId,
                    0,
                    cancellationToken);

                if (iarModel == null)
                {
                    return NotFound(new
                    {
                        success = false,
                        message = "Original IAR quotation data not found."
                    });
                }


                // =========================================================
                // FIX: REMOVE PRE-CALCULATED TOTAL ROWS BEFORE BUILDEXCEL
                // =========================================================

                // Remove the pre-calculated consolidated company.
                // BuildExcel itself creates the consolidated section.
                iarModel.ClaimCompanies.RemoveAll(company =>
                    string.Equals(
                        company.CompanyName?.Trim(),
                        "TOTAL (Consolidated)",
                        StringComparison.OrdinalIgnoreCase));

                // Remove company-wise TOTAL rows.
                // BuildExcel itself calculates and writes these totals.
                foreach (var company in iarModel.ClaimCompanies)
                {
                    company.Rows.RemoveAll(claimRow =>
                        string.Equals(
                            claimRow.Year?.Trim(),
                            "TOTAL",
                            StringComparison.OrdinalIgnoreCase));
                }

                // Generate original workbook after cleanup.
                byte[] originalExcel =
                    _generateSlipExportService.BuildExcel(iarModel);

                // Existing GenerateSlip BuildExcel is reused.
                // It creates the original RFQ-IAR, Annexure and Claim sheets.
                //byte[] originalExcel =
                //    _generateSlipExportService.BuildExcel(iarModel);

                using var originalStream = new MemoryStream(originalExcel);
                using var package = new ExcelPackage(originalStream);

                var ws = package.Workbook.Worksheets["RFQ-IAR"];

                if (ws == null || ws.Dimension == null)
                {
                    return StatusCode(500, new
                    {
                        success = false,
                        message = "Original RFQ-IAR worksheet not found."
                    });
                }

                int originalLastRow = ws.Dimension.End.Row;

                // =========================================================
                // STEP 5: MAP ORIGINAL QUOTATION PARTICULARS
                // =========================================================

                string NormalizeText(string? value)
                {
                    if (string.IsNullOrWhiteSpace(value))
                        return "";

                    return Regex.Replace(
                        value.Trim().ToLowerInvariant(),
                        @"[\s\-_./(),:;]+",
                        "");
                }

                var quotationRowMap = new Dictionary<string, int>(
                    StringComparer.OrdinalIgnoreCase);

                for (int r = 1; r <= originalLastRow; r++)
                {
                    string particulars =
                        Convert.ToString(ws.Cells[r, 2].Value) ?? "";

                    string normalized = NormalizeText(particulars);

                    if (!string.IsNullOrWhiteSpace(normalized))
                    {
                        quotationRowMap.TryAdd(normalized, r);
                    }
                }

                // =========================================================
                // STEP 6: ADD INSURER COLUMNS FROM COLUMN D ONWARDS
                // =========================================================

                var headerColor = Color.FromArgb(201, 216, 240);

                int insurerStartColumn = 4;
                int insurerIndex = 0;

                foreach (DataRow insurer in responses.Rows)
                {
                    long currentResponseId =
                        Convert.ToInt64(insurer["ResponseId"]);

                    string companyName =
                        Convert.ToString(insurer["CompanyName"])
                        ?? "Insurance Company";

                    int agreedColumn =
                        insurerStartColumn + (insurerIndex * 2);

                    int remarkColumn = agreedColumn + 1;

                    // Company name heading in row 15.
                    ws.Cells[15, agreedColumn, 15, remarkColumn].Merge = true;

                    ws.Cells[15, agreedColumn].Value = companyName;

                    var companyHeader =
                        ws.Cells[15, agreedColumn, 15, remarkColumn];

                    companyHeader.Style.Font.Bold = true;
                    companyHeader.Style.Fill.PatternType = ExcelFillStyle.Solid;
                    companyHeader.Style.Fill.BackgroundColor.SetColor(headerColor);
                    companyHeader.Style.HorizontalAlignment =
                        ExcelHorizontalAlignment.Center;
                    companyHeader.Style.VerticalAlignment =
                        ExcelVerticalAlignment.Center;
                    companyHeader.Style.WrapText = true;

                    // Subheaders in row 16.
                    ws.Cells[16, agreedColumn].Value = "Agreed / Not Agreed";
                    ws.Cells[16, remarkColumn].Value = "Remark";

                    for (int c = agreedColumn; c <= remarkColumn; c++)
                    {
                        var cell = ws.Cells[16, c];

                        cell.Style.Font.Bold = true;
                        cell.Style.Fill.PatternType = ExcelFillStyle.Solid;
                        cell.Style.Fill.BackgroundColor.SetColor(headerColor);
                        cell.Style.HorizontalAlignment =
                            ExcelHorizontalAlignment.Center;
                        cell.Style.VerticalAlignment =
                            ExcelVerticalAlignment.Center;
                        cell.Style.WrapText = true;

                        cell.Style.Border.Top.Style = ExcelBorderStyle.Thin;
                        cell.Style.Border.Bottom.Style = ExcelBorderStyle.Thin;
                        cell.Style.Border.Left.Style = ExcelBorderStyle.Thin;
                        cell.Style.Border.Right.Style = ExcelBorderStyle.Thin;
                    }

                    // -----------------------------------------------------
                    // MATCH INSURER DETAILS WITH EXISTING QUOTATION ROWS
                    // -----------------------------------------------------

                    var insurerDetails = details.AsEnumerable()
                        .Where(x =>
                            Convert.ToInt64(x["ResponseId"]) == currentResponseId)
                        .ToList();

                    foreach (DataRow detail in insurerDetails)
                    {
                        string itemDescription =
                            detail["ItemDescription"] == DBNull.Value
                                ? ""
                                : Convert.ToString(detail["ItemDescription"]) ?? "";

                        string itemKey =
                            detail["ItemKey"] == DBNull.Value
                                ? ""
                                : Convert.ToString(detail["ItemKey"]) ?? "";

                        int matchedRow = 0;

                        string normalizedDescription =
                            NormalizeText(itemDescription);

                        if (!string.IsNullOrWhiteSpace(normalizedDescription))
                        {
                            quotationRowMap.TryGetValue(
                                normalizedDescription,
                                out matchedRow);
                        }

                        // Fallback: try ItemKey against original Particulars.
                        if (matchedRow == 0)
                        {
                            string normalizedKey = NormalizeText(itemKey);

                            if (!string.IsNullOrWhiteSpace(normalizedKey))
                            {
                                quotationRowMap.TryGetValue(
                                    normalizedKey,
                                    out matchedRow);
                            }
                        }

                        // Never overwrite or recreate original A:C quotation data.
                        if (matchedRow == 0)
                            continue;

                        ws.Cells[matchedRow, agreedColumn].Value =
                            detail["Agreed"] == DBNull.Value
                                ? ""
                                : Convert.ToBoolean(detail["Agreed"])
                                    ? "Agreed"
                                    : "Not Agreed";

                        ws.Cells[matchedRow, remarkColumn].Value =
                            detail["Remark"] == DBNull.Value
                                ? ""
                                : Convert.ToString(detail["Remark"]);

                        for (int c = agreedColumn; c <= remarkColumn; c++)
                        {
                            var responseCell = ws.Cells[matchedRow, c];

                            responseCell.Style.WrapText = true;
                            responseCell.Style.VerticalAlignment =
                                ExcelVerticalAlignment.Top;

                            responseCell.Style.Border.Top.Style =
                                ExcelBorderStyle.Thin;
                            responseCell.Style.Border.Bottom.Style =
                                ExcelBorderStyle.Thin;
                            responseCell.Style.Border.Left.Style =
                                ExcelBorderStyle.Thin;
                            responseCell.Style.Border.Right.Style =
                                ExcelBorderStyle.Thin;
                        }
                    }

                    insurerIndex++;
                }

                // =========================================================
                // STEP 7: ADD PREMIUM, CAPACITY AND OVERALL REMARK SUMMARY
                // =========================================================

                int summaryRow = originalLastRow + 3;

                ws.Cells[summaryRow, 1].Value = "INSURER SUMMARY";
                ws.Cells[summaryRow, 1, summaryRow, 4].Merge = true;

                var summaryTitle = ws.Cells[summaryRow, 1, summaryRow, 4];

                summaryTitle.Style.Font.Bold = true;
                summaryTitle.Style.Fill.PatternType = ExcelFillStyle.Solid;
                summaryTitle.Style.Fill.BackgroundColor.SetColor(headerColor);

                summaryRow++;

                string[] summaryHeaders =
                {
            "Insurance Company",
            "Premium incl. GST",
            "Capacity",
            "Overall Remark"
        };

                for (int c = 1; c <= 4; c++)
                {
                    var cell = ws.Cells[summaryRow, c];

                    cell.Value = summaryHeaders[c - 1];
                    cell.Style.Font.Bold = true;
                    cell.Style.Fill.PatternType = ExcelFillStyle.Solid;
                    cell.Style.Fill.BackgroundColor.SetColor(headerColor);
                    cell.Style.WrapText = true;
                }

                summaryRow++;

                foreach (DataRow insurer in responses.Rows)
                {
                    long currentResponseId =
                        Convert.ToInt64(insurer["ResponseId"]);

                    string? premium = fields.AsEnumerable()
                        .FirstOrDefault(x =>
                            Convert.ToInt64(x["ResponseId"]) == currentResponseId &&
                            string.Equals(
                                Convert.ToString(x["FieldCode"]),
                                "PREMIUM_INCL_GST",
                                StringComparison.OrdinalIgnoreCase))
                        ?.Field<string>("FieldValue");

                    string? capacity = fields.AsEnumerable()
                        .FirstOrDefault(x =>
                            Convert.ToInt64(x["ResponseId"]) == currentResponseId &&
                            string.Equals(
                                Convert.ToString(x["FieldCode"]),
                                "BAGIC_CAPACITY",
                                StringComparison.OrdinalIgnoreCase))
                        ?.Field<string>("FieldValue");

                    ws.Cells[summaryRow, 1].Value = insurer["CompanyName"];
                    ws.Cells[summaryRow, 2].Value = premium ?? "";
                    ws.Cells[summaryRow, 3].Value = capacity ?? "";

                    ws.Cells[summaryRow, 4].Value =
                        insurer["OverallRemark"] == DBNull.Value
                            ? ""
                            : Convert.ToString(insurer["OverallRemark"]);

                    summaryRow++;
                }

                // =========================================================
                // STEP 7A: ADD ONLY SUBMITTED OCCUPANCY / RATE FIELDS
                //         AND IAR DEDUCTIBLE RESPONSES
                // =========================================================

                int extraSectionLastColumn = responses.Rows.Count + 1;
                int extraRow = summaryRow + 2;

                // Canonical field labels. Only non-empty fields actually saved
                // by the insurer are written; no placeholder rows are generated.
                var iarFieldLabels = new Dictionary<string, string>(
                    StringComparer.OrdinalIgnoreCase)
                {
                    ["OCCUPANCY"] = "Selected Occupancy",
                    ["OCCUPANCYNAME"] = "Selected Occupancy",
                    ["TOTALSI"] = "Total Sum Insured",
                    ["TOTALSUMINSURED"] = "Total Sum Insured",
                    ["FIRERATE"] = "Fire Rate / Per Mille",
                    ["EQRATE"] = "Earthquake Rate / Per Mille",
                    ["EARTHQUAKERATE"] = "Earthquake Rate / Per Mille",
                    ["STFIRATE"] = "STFI Rate / Per Mille",
                    ["MBDRATE"] = "MBD Rate / Per Mille",
                    ["MLOPRATE"] = "MLOP Rate / Per Mille",
                    ["DISCOUNTPERCENT"] = "Discount (%)",
                    ["DISCOUNTPERCENTAGE"] = "Discount (%)",
                    ["FIREDISCOUNT"] = "Fire Discount (%)",
                    ["GSTRATE"] = "GST Rate (%)",
                    ["GST"] = "GST (%)",
                    ["NETPREMIUM"] = "Net Premium",
                    ["PREMIUMAFTERDISCOUNT"] = "Premium After Discount",
                    ["KCLOADING"] = "KC Loading",
                    ["KCLOADINGAMOUNT"] = "KC Loading Amount",
                    ["PREMIUMINCLGST"] = "Premium Including GST",
                    ["PREMIUM_INCL_GST"] = "Premium Including GST",
                    ["PREMIUMPAYABLE"] = "Premium Payable",
                    ["TOTALSUMINSURED"] = "Total Sum Insured",
                    ["MBDSUMINSURED"] = "MBD Sum Insured",
                    ["FLOPSUMINSURED"] = "FLOP Sum Insured",
                    ["MLOPSUMINSURED"] = "MLOP Sum Insured",
                    ["FIRERATE"] = "Fire Rate / Per Mille",
                    ["EQRATE"] = "Earthquake Rate / Per Mille",
                    ["STFIRATE"] = "STFI Rate / Per Mille",
                    ["MBDRATE"] = "MBD Rate / Per Mille",
                    ["FLOPRATE"] = "FLOP Rate / Per Mille",
                    ["MLOPRATE"] = "MLOP Rate / Per Mille",
                    ["FIREBASEPREMIUM"] = "Fire Premium (Before Discount)",
                    ["FIREDISCOUNTAMOUNT"] = "Fire Discount Amount",
                    ["FIREPREMIUMAFTERDISCOUNT"] = "Fire Premium After Discount",
                    ["EQCHECKED"] = "Earthquake Selected",
                    ["EQPREMIUM"] = "Earthquake Premium",
                    ["STFICHECKED"] = "STFI Selected",
                    ["STFIPREMIUM"] = "STFI Premium",
                    ["MBDCHECKED"] = "MBD Selected",
                    ["MBDPREMIUM"] = "MBD Premium",
                    ["FLOPPREMIUM"] = "FLOP Premium",
                    ["MLOPCHECKED"] = "MLOP Selected",
                    ["MLOPPREMIUM"] = "MLOP Premium",
                    ["KCLOADINGCHECKED"] = "Kachcha Construction Loading Selected",
                    ["KCLOADINGPERCENT"] = "KC Loading (%)",
                    ["ODDISCOUNT"] = "Fire Discount (%)",
                    ["EQDISCOUNT"] = "Earthquake Discount (%)",
                    ["STFIDISCOUNT"] = "STFI Discount (%)",
                    ["MBDDISCOUNT"] = "MBD Discount (%)",
                    ["MLOPDISCOUNT"] = "MLOP Discount (%)",
                    ["IAROCCUPANCYNAME"] = "Selected Occupancy",
                };

                string NormalizeIarFieldCode(string? value)
                {
                    if (string.IsNullOrWhiteSpace(value))
                        return "";

                    return Regex.Replace(value, "[^a-zA-Z0-9]", "")
                        .ToUpperInvariant();
                }

                var submittedIarFields = new Dictionary<string, Dictionary<long, string>>(
                    StringComparer.OrdinalIgnoreCase);

                foreach (DataRow field in fields.Rows)
                {
                    long fieldResponseId = Convert.ToInt64(field["ResponseId"]);
                    string rawCode = Convert.ToString(field["FieldCode"]) ?? "";
                    string normalizedCode = NormalizeIarFieldCode(rawCode);

                    if (!iarFieldLabels.TryGetValue(normalizedCode, out var label))
                        continue;

                    string fieldValue = field["FieldValue"] == DBNull.Value
                        ? ""
                        : Convert.ToString(field["FieldValue"])?.Trim() ?? "";

                    if (string.IsNullOrWhiteSpace(fieldValue))
                        continue;

                    // Collapse aliases (e.g. OCCUPANCYNAME / OCCUPANCY)
                    // into one display row.
                    string canonicalCode = normalizedCode switch
                    {
                        "OCCUPANCYNAME" => "OCCUPANCY",
                        "IAROCCUPANCYNAME" => "OCCUPANCY",
                        "TOTALSUMINSURED" => "TOTALSI",
                        "EARTHQUAKERATE" => "EQRATE",
                        "DISCOUNTPERCENTAGE" => "DISCOUNTPERCENT",
                        "PREMIUMINCLGST" => "PREMIUM_INCL_GST",
                        _ => normalizedCode
                    };

                    if (!submittedIarFields.TryGetValue(canonicalCode, out var companyValues))
                    {
                        companyValues = new Dictionary<long, string>();
                        submittedIarFields[canonicalCode] = companyValues;
                    }

                    if (!companyValues.ContainsKey(fieldResponseId))
                        companyValues[fieldResponseId] = fieldValue;
                }

                var orderedIarFields = submittedIarFields
                    .OrderBy(x =>
                    {
                        string[] order =
                        {
                            "OCCUPANCY", "TOTALSI",
                            "FIRERATE", "EQRATE", "STFIRATE", "MBDRATE",
                            "MLOPRATE", "DISCOUNTPERCENT", "FIREDISCOUNT",
                            "GSTRATE", "GST", "NETPREMIUM",
                            "PREMIUMAFTERDISCOUNT", "KCLOADING",
                            "KCLOADINGAMOUNT", "PREMIUM_INCL_GST",
                            "PREMIUMPAYABLE"
                        };

                        int index = Array.IndexOf(order, x.Key);
                        return index < 0 ? int.MaxValue : index;
                    })
                    .ToList();

                if (orderedIarFields.Count > 0)
                {
                    ws.Cells[extraRow, 1, extraRow, extraSectionLastColumn].Merge = true;
                    ws.Cells[extraRow, 1].Value = "OCCUPANCY, APPLIED RATES & PREMIUM SUMMARY";

                    var rateTitle = ws.Cells[extraRow, 1, extraRow, extraSectionLastColumn];
                    rateTitle.Style.Font.Bold = true;
                    rateTitle.Style.Fill.PatternType = ExcelFillStyle.Solid;
                    rateTitle.Style.Fill.BackgroundColor.SetColor(headerColor);
                    rateTitle.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;

                    extraRow++;

                    ws.Cells[extraRow, 1].Value = "Particulars";
                    for (int i = 0; i < responses.Rows.Count; i++)
                    {
                        ws.Cells[extraRow, i + 2].Value =
                            Convert.ToString(responses.Rows[i]["CompanyName"]) ?? "Insurance Company";
                    }

                    for (int c = 1; c <= extraSectionLastColumn; c++)
                    {
                        var headerCell = ws.Cells[extraRow, c];
                        headerCell.Style.Font.Bold = true;
                        headerCell.Style.Fill.PatternType = ExcelFillStyle.Solid;
                        headerCell.Style.Fill.BackgroundColor.SetColor(headerColor);
                        headerCell.Style.WrapText = true;
                        headerCell.Style.Border.BorderAround(ExcelBorderStyle.Thin);
                    }

                    extraRow++;

                    foreach (var fieldRow in orderedIarFields)
                    {
                        string label = iarFieldLabels[fieldRow.Key];

                        // Canonical labels for aliases.
                        if (fieldRow.Key == "OCCUPANCY") label = "Selected Occupancy";
                        if (fieldRow.Key == "TOTALSI") label = "Total Sum Insured";
                        if (fieldRow.Key == "EQRATE") label = "Earthquake Rate / Per Mille";
                        if (fieldRow.Key == "DISCOUNTPERCENT") label = "Discount (%)";
                        if (fieldRow.Key == "PREMIUM_INCL_GST") label = "Premium Including GST";

                        ws.Cells[extraRow, 1].Value = label;

                        for (int i = 0; i < responses.Rows.Count; i++)
                        {
                            long companyResponseId =
                                Convert.ToInt64(responses.Rows[i]["ResponseId"]);

                            ws.Cells[extraRow, i + 2].Value =
                                fieldRow.Value.TryGetValue(companyResponseId, out var value)
                                    ? value
                                    : "";
                        }

                        for (int c = 1; c <= extraSectionLastColumn; c++)
                        {
                            var cell = ws.Cells[extraRow, c];
                            cell.Style.WrapText = true;
                            cell.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
                            cell.Style.Border.BorderAround(ExcelBorderStyle.Thin);
                        }

                        extraRow++;
                    }
                }

                // Add deductible decision and remark rows from the existing
                // generic response-detail table. Other sections remain untouched.
                var deductibleRows = details.AsEnumerable()
                    .Where(x => string.Equals(
                        Convert.ToString(x["SectionCode"]),
                        "IAR_DEDUCTIBLE",
                        StringComparison.OrdinalIgnoreCase))
                    .GroupBy(x => Convert.ToString(x["ItemKey"]) ?? "",
                        StringComparer.OrdinalIgnoreCase)
                    .Where(x => !string.IsNullOrWhiteSpace(x.Key))
                    .ToList();

                if (deductibleRows.Count > 0)
                {
                    extraRow += orderedIarFields.Count > 0 ? 1 : 0;

                    ws.Cells[extraRow, 1, extraRow, extraSectionLastColumn].Merge = true;
                    ws.Cells[extraRow, 1].Value = "DEDUCTIBLES";

                    var deductibleTitle = ws.Cells[extraRow, 1, extraRow, extraSectionLastColumn];
                    deductibleTitle.Style.Font.Bold = true;
                    deductibleTitle.Style.Fill.PatternType = ExcelFillStyle.Solid;
                    deductibleTitle.Style.Fill.BackgroundColor.SetColor(headerColor);
                    deductibleTitle.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;

                    extraRow++;

                    ws.Cells[extraRow, 1].Value = "Deductible / Excess";
                    for (int i = 0; i < responses.Rows.Count; i++)
                    {
                        ws.Cells[extraRow, i + 2].Value =
                            Convert.ToString(responses.Rows[i]["CompanyName"]) ?? "Insurance Company";
                    }

                    for (int c = 1; c <= extraSectionLastColumn; c++)
                    {
                        var headerCell = ws.Cells[extraRow, c];
                        headerCell.Style.Font.Bold = true;
                        headerCell.Style.Fill.PatternType = ExcelFillStyle.Solid;
                        headerCell.Style.Fill.BackgroundColor.SetColor(headerColor);
                        headerCell.Style.WrapText = true;
                        headerCell.Style.Border.BorderAround(ExcelBorderStyle.Thin);
                    }

                    extraRow++;

                    foreach (var deductibleGroup in deductibleRows)
                    {
                        var firstDetail = deductibleGroup.First();
                        string description = firstDetail["ItemDescription"] == DBNull.Value
                            ? deductibleGroup.Key
                            : Convert.ToString(firstDetail["ItemDescription"]) ?? deductibleGroup.Key;

                        ws.Cells[extraRow, 1].Value = description;

                        for (int i = 0; i < responses.Rows.Count; i++)
                        {
                            long companyResponseId =
                                Convert.ToInt64(responses.Rows[i]["ResponseId"]);

                            var insurerDetail = deductibleGroup.FirstOrDefault(x =>
                                Convert.ToInt64(x["ResponseId"]) == companyResponseId);

                            if (insurerDetail == null)
                            {
                                ws.Cells[extraRow, i + 2].Value = "Not Responded";
                                continue;
                            }

                            string agreedText = insurerDetail["Agreed"] == DBNull.Value
                                ? ""
                                : Convert.ToBoolean(insurerDetail["Agreed"])
                                    ? "Agreed"
                                    : "Not Agreed";

                            string remarkText = insurerDetail["Remark"] == DBNull.Value
                                ? ""
                                : Convert.ToString(insurerDetail["Remark"]) ?? "";

                            ws.Cells[extraRow, i + 2].Value =
                                string.IsNullOrWhiteSpace(remarkText)
                                    ? agreedText
                                    : $"{agreedText} | Remark: {remarkText}";
                        }

                        for (int c = 1; c <= extraSectionLastColumn; c++)
                        {
                            var cell = ws.Cells[extraRow, c];
                            cell.Style.WrapText = true;
                            cell.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
                            cell.Style.Border.BorderAround(ExcelBorderStyle.Thin);
                        }

                        extraRow++;
                    }
                }

                // Set readable widths for the additional comparison section only.
                ws.Column(1).Width = Math.Max(ws.Column(1).Width, 30);
                for (int c = 2; c <= extraSectionLastColumn; c++)
                    ws.Column(c).Width = Math.Max(ws.Column(c).Width, 24);

                // =========================================================
                // STEP 8: FORMAT ADDED COLUMNS ONLY
                // =========================================================

                int lastInsurerColumn =
                    insurerStartColumn + (insurerIndex * 2) - 1;

                if (insurerIndex > 0)
                {
                    ws.Row(15).Height = 30;
                    ws.Row(16).Height = 30;

                    for (int c = insurerStartColumn;
                         c <= lastInsurerColumn;
                         c++)
                    {
                        ws.Column(c).Width =
                            (c % 2 == 0) ? 22 : 30;
                    }

                    ws.Cells[
                        15,
                        insurerStartColumn,
                        originalLastRow,
                        lastInsurerColumn
                    ].Style.WrapText = true;
                }

                // Summary borders and formatting.
                int summaryFirstRow = originalLastRow + 3;

                for (int r = summaryFirstRow; r < summaryRow; r++)
                {
                    for (int c = 1; c <= 4; c++)
                    {
                        var cell = ws.Cells[r, c];

                        cell.Style.Border.Top.Style = ExcelBorderStyle.Thin;
                        cell.Style.Border.Bottom.Style = ExcelBorderStyle.Thin;
                        cell.Style.Border.Left.Style = ExcelBorderStyle.Thin;
                        cell.Style.Border.Right.Style = ExcelBorderStyle.Thin;

                        cell.Style.VerticalAlignment =
                            ExcelVerticalAlignment.Center;
                        cell.Style.WrapText = true;
                    }
                }

                ws.Column(1).Width = Math.Max(ws.Column(1).Width, 12);
                ws.Column(2).Width = Math.Max(ws.Column(2).Width, 35);
                ws.Column(3).Width = Math.Max(ws.Column(3).Width, 50);

                // IMPORTANT:
                // IAR Annexure 1 and IAR Claim exp. are already populated
                // by the original GenerateSlip BuildExcel() method.
                // Do not recreate or overwrite those worksheets.

                // =========================================================
                // STEP 9: APPLY CONSISTENT FORMATTING TO THE COMPLETE WORKBOOK
                // This formats the same workbook used by both notification
                // download and Add to Comparison download routes.
                // It does not change cell values, formulas, or response data.
                // =========================================================
                FormatIarConsolidatedWorkbook(package);

                // =========================================================
                // STEP 10: DOWNLOAD EXCEL
                // =========================================================

                // =====================================================
                // FIX: ADD ON COVER & CLAUSES DETAIL ROW FORMATTING
                // =====================================================

                bool isAddOnSection = false;
                bool isClausesSection = false;

                for (int r = 1; r <= ws.Dimension.End.Row; r++)
                {
                    string sectionText = Convert.ToString(ws.Cells[r, 2].Value)?.Trim() ?? "";

                    // Detect section headings
                    if (sectionText.Equals("ADD ON COVER:", StringComparison.OrdinalIgnoreCase))
                    {
                        isAddOnSection = true;
                        isClausesSection = false;
                        continue;
                    }

                    if (sectionText.Equals("Clauses", StringComparison.OrdinalIgnoreCase))
                    {
                        isClausesSection = true;
                        isAddOnSection = false;
                        continue;
                    }

                    // Stop formatting when another section starts
                    if (sectionText.Equals("Special Conditions", StringComparison.OrdinalIgnoreCase))
                    {
                        isAddOnSection = false;
                        isClausesSection = false;
                        continue;
                    }

                    if (isAddOnSection || isClausesSection)
                    {
                        // Keep section heading rows untouched.
                        if (string.IsNullOrWhiteSpace(sectionText))
                            continue;

                        // Only original description and value columns.
                        for (int c = 2; c <= 3; c++)
                        {
                            var cell = ws.Cells[r, c];

                            cell.Style.Fill.PatternType = ExcelFillStyle.Solid;
                            cell.Style.Fill.BackgroundColor.SetColor(Color.White);

                            cell.Style.Font.Color.SetColor(Color.FromArgb(45, 55, 65));
                            cell.Style.Font.Bold = false;

                            cell.Style.WrapText = true;
                            cell.Style.VerticalAlignment = ExcelVerticalAlignment.Center;

                            cell.Style.Border.BorderAround(ExcelBorderStyle.Thin);
                        }

                        ws.Row(r).CustomHeight = false;
                    }

                }
                byte[] fileBytes = package.GetAsByteArray();

                return File(
                    fileBytes,
                    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                    $"IAR_Consolidated_Response_{quoteId}_{quotationId}.xlsx");
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error generating IAR consolidated response Excel. ResponseId: {ResponseId}, QuoteId: {QuoteId}, QuotationId: {QuotationId}",
                    responseId, quoteId, quotationId);

                return StatusCode(500, new
                {
                    success = false,
                    message = ex.Message,
                    innerException = ex.InnerException?.Message
                });
            }
        }






        // GET: api/insurance-company-rfq/iar-comparison?quoteId=123&quotationId=456
        [HttpGet("iar-comparison")]
        public async Task<IActionResult> GetIarComparison(
            [FromQuery] long quoteId,
            [FromQuery] long quotationId,
            CancellationToken cancellationToken)
        {
            if (!int.TryParse(
                Request.Headers["X-Login-Id"].ToString(),
                out var loginId) || loginId <= 0)
            {
                return Unauthorized(new
                {
                    success = false,
                    message = "Valid login is required."
                });
            }

            if (quoteId <= 0 || quotationId <= 0)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Valid QuoteId and QuotationId are required."
                });
            }

            try
            {
                await using var connection = new SqlConnection(
                    _configuration.GetConnectionString("InsuranceDb"));

                await connection.OpenAsync(cancellationToken);

                // Only assignments created by the logged-in original sender.
                // Include pending companies also.
                //    const string responseSql = @"
                //SELECT
                //    A.AssignmentId,
                //    R.ResponseId,
                //    A.Ins_CompanyId,
                //    COALESCE(C.CompanyName, 'Insurance Company') AS CompanyName,
                //    CASE
                //        WHEN R.ResponseStatus = 'Submitted' THEN 'Responded'
                //        ELSE ISNULL(A.Status, 'Pending')
                //    END AS ResponseStatus,
                //    IR.OverallRemark
                //FROM dbo.RFQ_InsuranceCompany_Assignment A
                //LEFT JOIN dbo.RFQ_InsuranceCompany_Response R
                //    ON R.AssignmentId = A.AssignmentId
                //   AND R.ResponseStatus = 'Submitted'
                //LEFT JOIN C358413_imguru.Insurance_Company_Master_New C
                //    ON C.PK_CompanyID = A.Ins_CompanyId
                //LEFT JOIN dbo.RFQ_IAR_InsuranceCompany_Response IR
                //    ON IR.ResponseId = R.ResponseId
                //WHERE A.QuoteId = @QuoteId
                //  AND A.QuotationId = @QuotationId
                //  AND A.SentByLoginId = @LoginId
                //  AND A.ProductCode = 'IAR'
                //ORDER BY C.CompanyName;";


                const string responseSql = @"
    WITH CompanyAssignments AS
    (
        SELECT
            A.AssignmentId,
            R.ResponseId,
            A.Ins_CompanyId,
            COALESCE(C.CompanyName, 'Insurance Company') AS CompanyName,
            CASE
                WHEN R.ResponseStatus = 'Submitted' THEN 'Responded'
                ELSE ISNULL(A.Status, 'Pending')
            END AS ResponseStatus,
            IR.OverallRemark,
            ROW_NUMBER() OVER
            (
                PARTITION BY A.Ins_CompanyId
                ORDER BY
                    CASE WHEN R.ResponseId IS NOT NULL THEN 0 ELSE 1 END,
                    A.AssignmentId DESC,
                    R.ResponseId DESC
            ) AS RowNum
        FROM dbo.RFQ_InsuranceCompany_Assignment A

        OUTER APPLY
        (
            SELECT TOP 1
                R1.ResponseId,
                R1.ResponseStatus
            FROM dbo.RFQ_InsuranceCompany_Response R1
            WHERE R1.AssignmentId = A.AssignmentId
              AND R1.ResponseStatus = 'Submitted'
            ORDER BY R1.ResponseId DESC
        ) R

        LEFT JOIN C358413_imguru.Insurance_Company_Master_New C
            ON C.PK_CompanyID = A.Ins_CompanyId

        LEFT JOIN dbo.RFQ_IAR_InsuranceCompany_Response IR
            ON IR.ResponseId = R.ResponseId

        WHERE A.QuoteId = @QuoteId
          AND A.QuotationId = @QuotationId
          AND A.SentByLoginId = @LoginId
          AND A.ProductCode = 'IAR'
    )
    SELECT
        AssignmentId,
        ResponseId,
        Ins_CompanyId,
        CompanyName,
        ResponseStatus,
        OverallRemark
    FROM CompanyAssignments
    WHERE RowNum = 1
    ORDER BY CompanyName;";
                var companies = new DataTable();

                await using (var command = new SqlCommand(responseSql, connection))
                {
                    command.Parameters.Add("@QuoteId", SqlDbType.BigInt).Value = quoteId;
                    command.Parameters.Add("@QuotationId", SqlDbType.BigInt).Value = quotationId;
                    command.Parameters.Add("@LoginId", SqlDbType.Int).Value = loginId;

                    using var adapter = new SqlDataAdapter(command);
                    adapter.Fill(companies);
                }

                if (companies.Rows.Count == 0)
                {
                    return NotFound(new
                    {
                        success = false,
                        message = "No IAR insurance company assignments found."
                    });
                }

                var responseIds = companies.AsEnumerable()
                    .Where(x => x["ResponseId"] != DBNull.Value)
                    .Select(x => Convert.ToInt64(x["ResponseId"]))
                    .Distinct()
                    .ToList();

                var details = new DataTable();
                var fields = new DataTable();

                if (responseIds.Count > 0)
                {
                    var parameters = string.Join(",",
                        responseIds.Select((x, i) => $"@id{i}"));

                    string detailsSql = $@"
                SELECT
                    ResponseId,
                    SectionCode,
                    ItemKey,
                    ItemDescription,
                    Agreed,
                    Remark
                FROM dbo.RFQ_InsuranceCompany_Response_Detail
                WHERE ResponseId IN ({parameters})
                ORDER BY SectionCode, ItemKey;";

                    await using (var command = new SqlCommand(detailsSql, connection))
                    {
                        for (int i = 0; i < responseIds.Count; i++)
                        {
                            command.Parameters.Add($"@id{i}", SqlDbType.BigInt)
                                .Value = responseIds[i];
                        }

                        using var adapter = new SqlDataAdapter(command);
                        adapter.Fill(details);
                    }

                    string fieldsSql = $@"
                SELECT
                    ResponseId,
                    FieldCode,
                    FieldValue
                FROM dbo.RFQ_InsuranceCompany_Response_Field
                WHERE ResponseId IN ({parameters});";

                    await using (var command = new SqlCommand(fieldsSql, connection))
                    {
                        for (int i = 0; i < responseIds.Count; i++)
                        {
                            command.Parameters.Add($"@id{i}", SqlDbType.BigInt)
                                .Value = responseIds[i];
                        }

                        using var adapter = new SqlDataAdapter(command);
                        adapter.Fill(fields);
                    }
                }

                var result = companies.AsEnumerable().Select(company =>
                {
                    long responseId = company["ResponseId"] == DBNull.Value
                        ? 0
                        : Convert.ToInt64(company["ResponseId"]);

                    var companyDetails = details.AsEnumerable()
                        .Where(x => Convert.ToInt64(x["ResponseId"]) == responseId)
                        .Select(x => new
                        {
                            sectionCode = Convert.ToString(x["SectionCode"]) ?? "",
                            itemKey = Convert.ToString(x["ItemKey"]) ?? "",
                            itemDescription = x["ItemDescription"] == DBNull.Value
                                ? ""
                                : Convert.ToString(x["ItemDescription"]),
                            agreed = x["Agreed"] == DBNull.Value
                                ? (bool?)null
                                : Convert.ToBoolean(x["Agreed"]),
                            remark = x["Remark"] == DBNull.Value
                                ? ""
                                : Convert.ToString(x["Remark"])
                        })
                        .ToList();

                    string? GetField(string fieldCode)
                    {
                        return fields.AsEnumerable()
                            .Where(x =>
                                Convert.ToInt64(x["ResponseId"]) == responseId &&
                                string.Equals(
                                    Convert.ToString(x["FieldCode"]),
                                    fieldCode,
                                    StringComparison.OrdinalIgnoreCase))
                            .Select(x => x["FieldValue"] == DBNull.Value
                                ? null
                                : Convert.ToString(x["FieldValue"]))
                            .FirstOrDefault();
                    }

                    return new
                    {
                        assignmentId = Convert.ToInt64(company["AssignmentId"]),
                        responseId,
                        companyId = Convert.ToInt32(company["Ins_CompanyId"]),
                        companyName = Convert.ToString(company["CompanyName"]),
                        responseStatus = Convert.ToString(company["ResponseStatus"]),
                        premiumInclGst = GetField("PREMIUM_INCL_GST"),
                        capacity = GetField("BAGIC_CAPACITY"),
                        overallRemark = company["OverallRemark"] == DBNull.Value
                            ? ""
                            : Convert.ToString(company["OverallRemark"]),
                        details = companyDetails,
                        responseFields = fields.AsEnumerable()
                            .Where(x => Convert.ToInt64(x["ResponseId"]) == responseId)
                            .Select(x => new
                            {
                                fieldCode = Convert.ToString(x["FieldCode"]) ?? "",
                                fieldValue = x["FieldValue"] == DBNull.Value
                                    ? ""
                                    : Convert.ToString(x["FieldValue"]) ?? ""
                            })
                            .ToList()
                    };
                }).ToList();

                return Ok(new
                {
                    success = true,
                    quoteId,
                    quotationId,
                    data = result
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error loading IAR comparison for QuoteId {QuoteId}, QuotationId {QuotationId}.",
                    quoteId,
                    quotationId);

                return StatusCode(500, new
                {
                    success = false,
                    message = "Unable to load IAR comparison."
                });
            }
        }


        /// <summary>
        /// Applies a consistent, readable format to the IAR consolidated
        /// response workbook generated for both notification and comparison.
        /// Only styles, widths, heights and print settings are changed.
        /// </summary>
        private static void FormatIarConsolidatedWorkbook(ExcelPackage package)
        {
            var navy = Color.FromArgb(23, 54, 93);       // #17365D
            var blue = Color.FromArgb(31, 78, 121);      // #1F4E79
            var paleBlue = Color.FromArgb(234, 242, 248);
            var alternate = Color.FromArgb(247, 249, 252);
            var border = Color.FromArgb(203, 213, 225);
            var white = Color.White;
            var darkText = Color.FromArgb(36, 52, 71);
            var greenFill = Color.FromArgb(226, 240, 217);
            var greenText = Color.FromArgb(39, 98, 33);
            var redFill = Color.FromArgb(252, 228, 214);
            var redText = Color.FromArgb(156, 0, 6);
            var purpleFill = Color.FromArgb(237, 233, 247);

            foreach (var ws in package.Workbook.Worksheets)
            {
                if (ws?.Dimension == null)
                    continue;

                int lastRow = ws.Dimension.End.Row;
                int lastCol = ws.Dimension.End.Column;
                if (lastRow < 1 || lastCol < 1)
                    continue;

                ws.View.ShowGridLines = false;
                ws.View.ZoomScale = 85;
                var used = ws.Cells[1, 1, lastRow, lastCol];
                used.Style.Font.Name = "Aptos";
                used.Style.Font.Size = 10;
                used.Style.Font.Color.SetColor(darkText);
                used.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
                used.Style.WrapText = true;

                used.Style.Border.Top.Style = ExcelBorderStyle.Thin;
                used.Style.Border.Bottom.Style = ExcelBorderStyle.Thin;
                used.Style.Border.Left.Style = ExcelBorderStyle.Thin;
                used.Style.Border.Right.Style = ExcelBorderStyle.Thin;
                used.Style.Border.Top.Color.SetColor(border);
                used.Style.Border.Bottom.Color.SetColor(border);
                used.Style.Border.Left.Color.SetColor(border);
                used.Style.Border.Right.Color.SetColor(border);

                // Title row.
                var title = ws.Cells[1, 1, 1, lastCol];
                title.Style.Fill.PatternType = ExcelFillStyle.Solid;
                title.Style.Fill.BackgroundColor.SetColor(navy);
                title.Style.Font.Bold = true;
                title.Style.Font.Size = 15;
                title.Style.Font.Color.SetColor(white);
                title.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
                title.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
                title.Style.WrapText = true;
                ws.Row(1).Height = 34;

                // Header row for Annexure / Claim sheets. RFQ-IAR uses a
                // separate insurer header row (styled below when detected).
                string sheetName = ws.Name ?? string.Empty;
                if (!sheetName.Equals("RFQ-IAR", StringComparison.OrdinalIgnoreCase) && lastRow >= 2)
                {
                    var header = ws.Cells[2, 1, 2, lastCol];
                    header.Style.Fill.PatternType = ExcelFillStyle.Solid;
                    header.Style.Fill.BackgroundColor.SetColor(blue);
                    header.Style.Font.Bold = true;
                    header.Style.Font.Color.SetColor(white);
                    header.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
                    header.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
                    header.Style.WrapText = true;
                    ws.Row(2).Height = 38;
                }

                // Alternating row shading and content-based row heights.
                for (int r = 2; r <= lastRow; r++)
                {
                    int maxTextLength = 0;
                    for (int c = 1; c <= lastCol; c++)
                    {
                        string value = Convert.ToString(ws.Cells[r, c].Text) ?? string.Empty;
                        if (value.Length > maxTextLength)
                            maxTextLength = value.Length;
                    }

                    if (r > 2 && r % 2 == 0)
                    {
                        for (int c = 1; c <= lastCol; c++)
                        {
                            var cell = ws.Cells[r, c];
                            if (cell.Style.Fill.PatternType == ExcelFillStyle.None)
                            {
                                cell.Style.Fill.PatternType = ExcelFillStyle.Solid;
                                cell.Style.Fill.BackgroundColor.SetColor(alternate);
                            }
                        }
                    }

                    if (r > 2)
                    {
                        ws.Row(r).CustomHeight = false;
                        if (maxTextLength > 220) ws.Row(r).Height = 72;
                        else if (maxTextLength > 130) ws.Row(r).Height = 58;
                        else if (maxTextLength > 75) ws.Row(r).Height = 44;
                        else if (maxTextLength > 38) ws.Row(r).Height = 32;
                        else ws.Row(r).Height = 23;
                    }
                }

                // Highlight section-heading rows by their actual heading text.
                string[] sectionTerms =
                {
                    "SECTION", "ADD ON", "ADD-ON", "CLAUSE", "SPECIAL CONDITION",
                    "DEDUCTIBLE", "PREMIUM SUMMARY", "INSURER SUMMARY",
                    "INSURANCE COMPANY WISE", "CLAIM EXPERIENCE", "SUM INSURED"
                };

                for (int r = 2; r <= lastRow; r++)
                {
                    string rowText = string.Join(" ", Enumerable.Range(1, lastCol)
                        .Select(c => Convert.ToString(ws.Cells[r, c].Text) ?? string.Empty));
                    string normalized = rowText.Trim().ToUpperInvariant();
                    bool sectionRow = sectionTerms.Any(term => normalized.Contains(term))
                        && normalized.Length < 180;

                    if (sectionRow)
                    {
                        var section = ws.Cells[r, 1, r, lastCol];
                        section.Style.Fill.PatternType = ExcelFillStyle.Solid;
                        section.Style.Fill.BackgroundColor.SetColor(blue);
                        section.Style.Font.Bold = true;
                        section.Style.Font.Color.SetColor(white);
                        section.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
                        ws.Row(r).Height = Math.Max(ws.Row(r).Height, 29);
                    }
                }

                // Status colours are applied to any response status cell,
                // regardless of the number of insurers/columns.
                for (int r = 2; r <= lastRow; r++)
                {
                    for (int c = 1; c <= lastCol; c++)
                    {
                        string value = (Convert.ToString(ws.Cells[r, c].Text) ?? string.Empty).Trim();
                        if (value.Equals("Agreed", StringComparison.OrdinalIgnoreCase))
                        {
                            ws.Cells[r, c].Style.Fill.PatternType = ExcelFillStyle.Solid;
                            ws.Cells[r, c].Style.Fill.BackgroundColor.SetColor(greenFill);
                            ws.Cells[r, c].Style.Font.Color.SetColor(greenText);
                            ws.Cells[r, c].Style.Font.Bold = true;
                        }
                        else if (value.Equals("Not Agreed", StringComparison.OrdinalIgnoreCase))
                        {
                            ws.Cells[r, c].Style.Fill.PatternType = ExcelFillStyle.Solid;
                            ws.Cells[r, c].Style.Fill.BackgroundColor.SetColor(redFill);
                            ws.Cells[r, c].Style.Font.Color.SetColor(redText);
                            ws.Cells[r, c].Style.Font.Bold = true;
                        }
                    }
                }

                // Sensible default widths; preserve wider existing columns.
                if (sheetName.Equals("RFQ-IAR", StringComparison.OrdinalIgnoreCase))
                {
                    if (lastCol >= 1) ws.Column(1).Width = Math.Max(ws.Column(1).Width, 10);
                    if (lastCol >= 2) ws.Column(2).Width = Math.Max(ws.Column(2).Width, 38);
                    if (lastCol >= 3) ws.Column(3).Width = Math.Max(ws.Column(3).Width, 48);
                    for (int c = 4; c <= lastCol; c++)
                        ws.Column(c).Width = Math.Max(Math.Min(Math.Max(ws.Column(c).Width, 22), 34), 22);
                   // ws.View.FreezePanes(16, 3);
                    //ws.PrinterSettings.PrintTitleRows = "$1:$2";
                }
                else if (sheetName.IndexOf("Annexure", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (lastCol >= 1) ws.Column(1).Width = Math.Max(ws.Column(1).Width, 38);
                    for (int c = 2; c <= lastCol; c++)
                        ws.Column(c).Width = Math.Max(Math.Min(Math.Max(ws.Column(c).Width, 15), 25), 15);
                    //ws.View.FreezePanes(3, 2);
                }
                else if (sheetName.IndexOf("Claim", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    for (int c = 1; c <= lastCol; c++)
                        ws.Column(c).Width = Math.Max(Math.Min(Math.Max(ws.Column(c).Width, 22), 32), 22);
                }
                else
                {
                    for (int c = 1; c <= lastCol; c++)
                        ws.Column(c).Width = Math.Max(Math.Min(Math.Max(ws.Column(c).Width, 18), 36), 18);
                }

                ws.PrinterSettings.Orientation = eOrientation.Landscape;
                ws.PrinterSettings.FitToPage = true;
                ws.PrinterSettings.FitToWidth = 1;
                ws.PrinterSettings.FitToHeight = 0;
                ws.PrinterSettings.PaperSize = ePaperSize.A4;
                ws.PrinterSettings.LeftMargin = 0.25;
                ws.PrinterSettings.RightMargin = 0.25;
                ws.PrinterSettings.TopMargin = 0.45;
                ws.PrinterSettings.BottomMargin = 0.45;
            }
        }




        [HttpGet("submitted-iar")]
        public async Task<IActionResult> GetSubmittedIarRfqs(
            CancellationToken cancellationToken)
        {
            if (!Request.Headers.TryGetValue("X-Login-Id", out var loginHeader) ||
                !int.TryParse(loginHeader, out int loginId) ||
                loginId <= 0)
            {
                return Unauthorized(new
                {
                    success = false,
                    message = "Invalid Login ID."
                });
            }

            var data = await _repository.GetSubmittedIarRfqsAsync(
                loginId,
                cancellationToken);

            return Ok(new
            {
                success = true,
                productCode = "IAR",
                data
            });
  }












    }












}

