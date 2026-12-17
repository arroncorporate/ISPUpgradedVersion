//using ArronInsurance.Api.Common;
//using ArronInsurance.Api.Data;
//using ArronInsurance.Api.Master.Services;
//using ArronInsurance.Api.Services;
//using Microsoft.EntityFrameworkCore;
//using ArronInsurance.Api.Master.Repositories;
//using ArronInsurance.Api.Master.UserPermission.Repositories;
//using ArronInsurance.Api.Master.UserPermission.Services;
//using ArronInsurance.Api.Marine.Services;

//var builder = WebApplication.CreateBuilder(args);

//builder.Services.AddScoped<IUserMasterService, UserMasterService>();
//builder.Services.AddControllers();
//builder.Services.AddScoped<IMenuService, MenuService>();
//builder.Services.AddDbContext<InsuranceDbContext>(o =>
//    o.UseSqlServer(builder.Configuration.GetConnectionString("InsuranceDb")));
//builder.Services.AddScoped<IAuthService, AuthService>();
//builder.Services.AddScoped<IOtpService, OtpService>();
//builder.Services.AddEndpointsApiExplorer();
//builder.Services.AddSwaggerGen();
//builder.Services.AddScoped<IDashboardService, DashboardService>();
//builder.Services.AddScoped<IMenuMasterRepository, MenuMasterRepository>();
//builder.Services.AddScoped<IMenuMasterService, MenuMasterService>();
//builder.Services.AddScoped<IUserPermissionRepository, UserPermissionRepository>();
//builder.Services.AddScoped<IUserPermissionService, UserPermissionService>();
//System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
//builder.Services.AddScoped<IEntityMigrationService, EntityMigrationService>();
//builder.Services.AddScoped<IMarineImportService, MarineImportService>();
//var app = builder.Build();
//app.UseMiddleware<LegacyUrlMiddleware>();
//app.UseDefaultFiles();
//app.UseStaticFiles();

//if (app.Environment.IsDevelopment())
//{
//    app.UseSwagger();
//    app.UseSwaggerUI();
//}
//app.UseAuthorization();
//app.UseHttpsRedirection();
//app.MapControllers();
//app.Run();


using ArronInsurance.Api.Common;
using ArronInsurance.Api.Data;
using ArronInsurance.Api.Master.Repositories;
using ArronInsurance.Api.Master.Services;
using ArronInsurance.Api.Master.UserPermission.Repositories;
using ArronInsurance.Api.Master.UserPermission.Services;
using ArronInsurance.Api.Peei.Repositories;
using ArronInsurance.Api.Repositories;
using ArronInsurance.Api.Repositories.AllRisk;
using ArronInsurance.Api.Repositories.Burglary;
using ArronInsurance.Api.Repositories.Cyber;
using ArronInsurance.Api.Repositories.DirectorsOfficers;
using ArronInsurance.Api.Repositories.SuretyBond;
using ArronInsurance.Api.Services;
using ArronInsurance.Api.Services.AllRisk;
using ArronInsurance.Api.Services.Burglary;
using ArronInsurance.Api.Services.Cyber;
using ArronInsurance.Api.Services.DirectorsOfficers;
using ArronInsurance.Api.Services.SuretyBond;
using IAR.MVC10.Data;
using IAR.MVC10.Services.IAR;
using IAR.MVC10.Services.Engineering;
using IAR.MVC10.Repositories.Engineering;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using MigraDoc;
using MigraDoc.Rendering;
using System.Text;


var builder = WebApplication.CreateBuilder(args);
if (OperatingSystem.IsWindows())
{
    PdfSharp.Fonts.GlobalFontSettings.UseWindowsFontsUnderWindows = true;
}
PredefinedFontsAndChars.ErrorFontName = "Arial";

// =====================================================
// SERVICES
// =====================================================

builder.Services.AddControllers();


// =====================================================
// DATABASE
// =====================================================

builder.Services.AddDbContext<InsuranceDbContext>(o =>
    o.UseSqlServer(
        builder.Configuration.GetConnectionString("InsuranceDb")
    ));


// =====================================================
// EXISTING SERVICES
// =====================================================

builder.Services.AddScoped<IUserMasterService, UserMasterService>();

builder.Services.AddScoped<IMenuService, MenuService>();

builder.Services.AddScoped<IAuthService, AuthService>();

builder.Services.AddScoped<IOtpService, OtpService>();

builder.Services.AddScoped<IJwtService, JwtService>();

builder.Services.AddScoped<IDashboardService, DashboardService>();

builder.Services.AddScoped<IMenuMasterRepository, MenuMasterRepository>();

builder.Services.AddScoped<IMenuMasterService, MenuMasterService>();

builder.Services.AddScoped<IUserPermissionRepository, UserPermissionRepository>();

builder.Services.AddScoped<IUserPermissionService, UserPermissionService>();

builder.Services.AddScoped<IEntityMigrationService, EntityMigrationService>();

//builder.Services.AddScoped<IMarineImportService, MarineImportService>();

//=====================================================
// ── SAT module ────────────────────────────────────────────────────────────────
//=====================================================
builder.Services.AddScoped<ISatService, SatService>();
builder.Services.AddScoped<ISatSlipService, SatSlipService>();
builder.Services.AddScoped<SatDocumentService>();
builder.Services.AddScoped<ISatEmailDirectoryService, SatEmailDirectoryService>();
builder.Services.AddScoped<ISatEmailService, SatEmailService>();
PdfSharp.Fonts.GlobalFontSettings.FontResolver = new ArronInsurance.Api.Services.Pdf.AppFontResolver();

// =====================================================
// JWT AUTHENTICATION
// =====================================================

var jwtKey = builder.Configuration["Jwt:Key"];

if (string.IsNullOrWhiteSpace(jwtKey))
{
    throw new InvalidOperationException(
        "JWT Key is not configured in appsettings.json."
    );
}

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters =
            new TokenValidationParameters
            {
                // Validate JWT signature
                ValidateIssuerSigningKey = true,

                IssuerSigningKey =
                    new SymmetricSecurityKey(
                        Encoding.UTF8.GetBytes(jwtKey)
                    ),

                // Validate issuer
                ValidateIssuer = true,

                ValidIssuer =
                    builder.Configuration["Jwt:Issuer"],

                // Validate audience
                ValidateAudience = true,

                ValidAudience =
                    builder.Configuration["Jwt:Audience"],

                // Validate token expiry
                ValidateLifetime = true,

                // Allow only 1 minute clock difference
                ClockSkew = TimeSpan.FromMinutes(1)
            };
    });


// =====================================================
// AUTHORIZATION
// =====================================================

builder.Services.AddAuthorization();


// =====================================================
// SWAGGER
// =====================================================

builder.Services.AddEndpointsApiExplorer();

//builder.Services.AddSwaggerGen();

builder.Services.AddSwaggerGen(options =>
{
    options.CustomSchemaIds(type => type.FullName?.Replace('+', '.') ?? type.Name);
    options.AddSecurityDefinition("Bearer",
        new OpenApiSecurityScheme
        {
            Name = "Authorization",
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            In = ParameterLocation.Header,
            Description = "Enter your JWT token."
        });

    options.AddSecurityRequirement(document =>
        new OpenApiSecurityRequirement
        {
            {
                new OpenApiSecuritySchemeReference("Bearer", document),
                new List<string>()
            }
        });
});

// =====================================================
// Marine
// =====================================================
builder.Services.AddScoped<IEmailService, EmailService>();
builder.Services.AddScoped<IMarineService, MarineService>();
builder.Services.AddScoped<IMarineQuoteRepository, MarineQuoteRepository>();
builder.Services.AddScoped<MarineDocumentService>();

// =====================================================
// CGL
// =====================================================


builder.Services.AddScoped<ICommonLookupService, CommonLookupService>();
builder.Services.AddScoped<ICglRepository, CglRepository>();
builder.Services.AddScoped<ICglService, CglService>();
builder.Services.AddScoped<CglDocumentService>();
builder.Services.AddScoped<ICglEmailService, lEmailService>();

// =====================================================
// ALL RISK LOOKUPS
// =====================================================
builder.Services.AddScoped<IAllRiskLookupService, AllRiskLookupService>();
builder.Services.AddScoped<IAllRiskQuoteRepository, AllRiskQuoteRepository>();
builder.Services.AddScoped<IAllRiskQuoteService, AllRiskQuoteService>();
builder.Services.AddScoped<AllRiskDocumentService>();

// =====================================================
// BURGLARY
// =====================================================
builder.Services.AddScoped<IBurglaryQuotationRepository, BurglaryQuotationRepository>();
builder.Services.AddScoped<IBurglaryQuotationService, BurglaryQuotationService>();
builder.Services.AddScoped<BurglaryDocumentService>();

// =====================================================
// SURETY BOND
// =====================================================
builder.Services.AddScoped<ISuretyBondRepository, SuretyBondRepository>();
builder.Services.AddScoped<ISuretyBondService, SuretyBondService>();
builder.Services.AddScoped<SuretyBondFileStorageService>();
builder.Services.AddScoped<SuretyBondDocumentService>();

// =====================================================
// DIRECTORS & OFFICERS
// =====================================================
builder.Services.AddScoped<IDirectorsOfficersRepository, DirectorsOfficersRepository>();
builder.Services.AddScoped<IDirectorsOfficersService, DirectorsOfficersService>();
builder.Services.AddScoped<DirectorsOfficersDocumentService>();

// =====================================================
// CYBER
// =====================================================
builder.Services.AddScoped<ICyberRepository, CyberRepository>();
builder.Services.AddScoped<ICyberService, CyberService>();
builder.Services.AddScoped<CyberFileStorageService>();
builder.Services.AddScoped<CyberDocumentService>();

// =====================================================
// ENGINEERING ABOVE RISK
// =====================================================

// ENGINEERING ABOVE RISK (quotation list)
builder.Services.AddScoped<
    IAR.MVC10.Repositories.Engineering.IEngineeringAboveRiskQuotationRepository,
    IAR.MVC10.Repositories.Engineering.EngineeringAboveRiskQuotationRepository>();

builder.Services.AddScoped<
    IAR.MVC10.Services.Engineering.IEngineeringAboveRiskQuotationService,
    IAR.MVC10.Services.Engineering.EngineeringAboveRiskQuotationService>();

// ENGINEERING GENERATE SLIP
builder.Services.AddScoped<
    ArronInsurance.Api.Repositories.Engineering.IEngineeringAboveGenerateSlipRepository,
    ArronInsurance.Api.Repositories.Engineering.EngineeringAboveGenerateSlipRepository>();

builder.Services.AddScoped<
    ArronInsurance.Api.Services.Engineering.IEngineeringAboveGenerateSlipService,
    ArronInsurance.Api.Services.Engineering.EngineeringAboveGenerateSlipService>();

builder.Services.AddScoped<
    ArronInsurance.Api.Services.Engineering.IEngineeringAboveGenerateSlipExportService,
    ArronInsurance.Api.Services.Engineering.EngineeringAboveGenerateSlipExportService>();

// ENGINEERING ABOVE RISK (premium calculator)
builder.Services.AddScoped<
    IAR.MVC10.Repositories.Engineering.IEngineeringAboveRiskRepository,
    IAR.MVC10.Repositories.Engineering.EngineeringAboveRiskRepository>();

builder.Services.AddScoped<
    IAR.MVC10.Services.Engineering.IEngineeringAboveRiskService,
    IAR.MVC10.Services.Engineering.EngineeringAboveRiskService>();


// =====================================================
// IAR SERVICES
// =====================================================

builder.Services.AddScoped<
    IRFQAssignmentRepository,
    RFQAssignmentRepository>();

builder.Services.AddScoped<IIARRepository, IARRepository>();

builder.Services.AddScoped<IIARPremiumService, IARPremiumService>();

builder.Services.AddScoped<
    IIarQuotationListRepository,
    IarQuotationListRepository>();

builder.Services.AddScoped<
    IGenerateSlipRepository,
    GenerateSlipRepository>();

builder.Services.AddScoped<
    IGenerateSlipExportService,
    GenerateSlipExportService>();


// =====================================================
// Crime
// =====================================================

builder.Services.AddScoped<ArronInsurance.Api.Crime.Repositories.ICrime_Risk_Calc_Repository, ArronInsurance.Api.Crime.Repositories.Crime_Risk_Calc_Repository>();
builder.Services.AddScoped<ArronInsurance.Api.Services.Crime.ICrime_Risk_Calc_Service, ArronInsurance.Api.Services.Crime.Crime_Risk_Calc_Service>();
builder.Services.AddScoped<ArronInsurance.Api.Crime.Repositories.ICrime_GenerateSlip_Repository, ArronInsurance.Api.Crime.Repositories.Crime_GenerateSlip_Repository>();
builder.Services.AddScoped<ArronInsurance.Api.Services.Crime.ICrime_GenerateSlip_Service, ArronInsurance.Api.Services.Crime.Crime_GenerateSlip_Service>();


// =====================================================
// PEEI
// =====================================================


builder.Services.AddScoped<IPEEIGenerateSlip_Repository, PEEIGenerateSlip_Repository>();
builder.Services.AddScoped<ArronInsurance.Api.Peei.Services.IPEEIGenerateSlip_Service, ArronInsurance.Api.Peei.Services.PEEIGenerateSlip_Service>();
builder.Services.AddScoped<ArronInsurance.Api.Peei.Repositories.IPEEI_Risk_Calc_Repository, ArronInsurance.Api.Peei.Repositories.PEEI_Risk_Calc_Repository>();
builder.Services.AddScoped<ArronInsurance.Api.Peei.Services.IPEEI_Risk_Calc_Service, ArronInsurance.Api.Peei.Services.PEEI_Risk_Calc_Service>();


// =====================================================
// Notofocation
// =====================================================

builder.Services.AddScoped<IPortalNotificationRepository, PortalNotificationRepository>();
builder.Services.AddScoped<IPortalNotificationService, PortalNotificationService>();

// =====================================================
// Insurance Portal
// =====================================================
builder.Services.AddScoped<IInsuranceCompanyRfqRepository, InsuranceCompanyRfqRepository>();
//builder.Services.AddScoped<IInsuranceCompanyRfqRepository,InsuranceCompanyRfqRepositoryOld>();
builder.Services.AddScoped<IInsuranceCompanyQueryRepository, InsuranceCompanyQueryRepository>();
//=====================================================
// =====================================================
// ENCODING
// =====================================================

System.Text.Encoding.RegisterProvider(
    System.Text.CodePagesEncodingProvider.Instance
);

// =====================================================
// IAR
// =====================================================

builder.Services.AddDistributedMemoryCache();

builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});


builder.Services.AddScoped<QueryAttachmentStorageService>();

var app = builder.Build();


// =====================================================
// MIDDLEWARE
// =====================================================

app.UseMiddleware<LegacyUrlMiddleware>();

app.UseDefaultFiles();

app.UseStaticFiles();


// =====================================================
// SWAGGER
// =====================================================

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}


// =====================================================
// HTTPS
// =====================================================

app.UseHttpsRedirection();

// Added: enable Session before controller execution IAR
app.UseSession();
// =====================================================
// AUTHENTICATION
// IMPORTANT: Authentication MUST come before Authorization
// =====================================================

app.UseAuthentication();

app.UseAuthorization();


// =====================================================
// CONTROLLERS
// =====================================================

app.MapControllers();


app.Run();