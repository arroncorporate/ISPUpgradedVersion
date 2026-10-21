using ArronInsurance.Api.Master.DTOs;
using ArronInsurance.Api.Master.Services;
using Microsoft.AspNetCore.Mvc;
namespace ArronInsurance.Api.Master.Controllers
{
    [ApiController]
    [Route("api/master/menu")]
    public class MenuMasterController : ControllerBase
    {
        private readonly IMenuMasterService _service;
        public MenuMasterController(IMenuMasterService service) => _service = service;
        [HttpGet("list")]
        public async Task<IActionResult> GetAll() { try { return Ok(await _service.GetAllAsync()); } catch (Exception ex) { return StatusCode(500, new { success = false, message = ex.Message }); } }
        [HttpGet("parents")]
        public async Task<IActionResult> GetParents() { try { return Ok(await _service.GetParentsAsync()); } catch (Exception ex) { return StatusCode(500, new { success = false, message = ex.Message }); } }
        [HttpGet("{id:long}")]
        public async Task<IActionResult> GetById(long id) { try { if (id <= 0) return BadRequest(new { success = false, message = "Invalid Page ID." }); var result = await _service.GetByIdAsync(id); return result == null ? NotFound(new { success = false, message = "Menu not found." }) : Ok(result); } catch (Exception ex) { return StatusCode(500, new { success = false, message = ex.Message }); } }
        [HttpPost]
        public async Task<IActionResult> Create([FromBody] MenuMasterRequest request) { try { if (request == null) return BadRequest(new { success = false, message = "Request is required." }); return Ok(await _service.CreateAsync(request)); } catch (ArgumentException ex) { return BadRequest(new { success = false, message = ex.Message }); } catch (Exception ex) { return StatusCode(500, new { success = false, message = ex.Message }); } }
        [HttpPut("{id:long}")]
        public async Task<IActionResult> Update(long id, [FromBody] MenuMasterRequest request) { try { if (id <= 0) return BadRequest(new { success = false, message = "Invalid Page ID." }); if (request == null) return BadRequest(new { success = false, message = "Request is required." }); return Ok(await _service.UpdateAsync(id, request)); } catch (ArgumentException ex) { return BadRequest(new { success = false, message = ex.Message }); } catch (Exception ex) { return StatusCode(500, new { success = false, message = ex.Message }); } }
    }
}
