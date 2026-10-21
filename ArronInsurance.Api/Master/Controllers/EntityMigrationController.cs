using ArronInsurance.Api.Master.DTOs;
using ArronInsurance.Api.Master.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ArronInsurance.Api.Master.Controllers;

[ApiController]
[Route("api/master/entity")]
[Authorize]
public class EntityMigrationController : ControllerBase
{
    private const string XlsxType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private readonly IEntityMigrationService _service;

    public EntityMigrationController(IEntityMigrationService service)
    {
        _service = service;
    }

    private int CurrentLoginId
    {
        get
        {
            if (int.TryParse(Request.Headers["X-Login-Id"].FirstOrDefault(), out var id))
                return id;
            return 0;
        }
    }

    [HttpGet("listed-entities")]
    public async Task<IActionResult> ListedEntities()
        => Ok(await _service.GetListedEntitiesAsync());

    [HttpGet("list")]
    public async Task<IActionResult> List([FromQuery] string? coCode, [FromQuery] string? name)
        => Ok(await _service.GetListAsync(coCode, name));

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        var result = await _service.GetByIdAsync(id);
        return result == null ? NotFound(new { message = "Entity not found." }) : Ok(result);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] EntityMigrationRequest request)
    {
        var result = await _service.SaveAsync(request, CurrentLoginId);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] EntityMigrationRequest request)
    {
        request.Id = id;
        var result = await _service.UpdateAsync(request, CurrentLoginId);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var result = await _service.DeleteAsync(id, CurrentLoginId);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpPost("bulk-delete")]
    public async Task<IActionResult> BulkDelete([FromBody] List<int> ids)
    {
        var result = await _service.BulkDeleteAsync(ids, CurrentLoginId);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpPost("upload-validate")]
    public async Task<IActionResult> UploadValidate(IFormFile file)
    {
        if (file == null || file.Length == 0)
            return BadRequest(new { message = "Please select a file." });

        if (!Path.GetExtension(file.FileName).Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { message = "Only .xlsx files are supported." });

        try
        {
            await using var stream = file.OpenReadStream();
            return Ok(await _service.ValidateUploadAsync(stream));
        }
        catch (Exception)
        {
            return BadRequest(new { message = "Unable to read the file. Please use the blank template." });
        }
    }

    [HttpPost("bulk-save")]
    public async Task<IActionResult> BulkSave([FromBody] List<EntityMigrationDto> records)
    {
        var result = await _service.BulkSaveAsync(records, CurrentLoginId);
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpGet("template")]
    public IActionResult Template()
        => File(_service.BuildTemplate(), XlsxType, "EntityMigrationTemplate.xlsx");

    [HttpGet("export")]
    public async Task<IActionResult> Export([FromQuery] string? coCode, [FromQuery] string? name)
        => File(await _service.ExportAsync(coCode, name), XlsxType, "EntityList.xlsx");
}