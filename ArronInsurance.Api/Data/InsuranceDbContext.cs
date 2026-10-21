using Microsoft.EntityFrameworkCore;

namespace ArronInsurance.Api.Data;

public class InsuranceDbContext : DbContext
{
    public InsuranceDbContext(DbContextOptions<InsuranceDbContext> options) : base(options) { }
}
