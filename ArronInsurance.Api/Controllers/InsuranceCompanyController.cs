using ArronInsurance.Api.DTOs;
using Dapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Data;

namespace ArronInsurance.Api.Controllers
{
    [ApiController]
    [Route("api/insurance-company")]
    public class InsuranceCompanyController : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public InsuranceCompanyController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

     
    }
}