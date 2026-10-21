namespace ArronInsurance.Api.Master.DTOs;

public class EntityMigrationDto
{
    public int Id { get; set; }
    public int ListedEntityId { get; set; }
    public string ListedEntity { get; set; } = "";
    public string CoCode { get; set; } = "";
    public string EntityName { get; set; } = "";
    public string Vertical { get; set; } = "";
    public string AbexMigrationStatus { get; set; } = "";
    public string MigrationDate { get; set; } = "";   // yyyy-MM-dd or ""
    public string Servers { get; set; } = "";
    public string ListedStatus { get; set; } = "";
    public string Relationship { get; set; } = "";
    public string UploadedBy { get; set; } = "";
    public string UploadedOn { get; set; } = "";      // yyyy-MM-ddTHH:mm:ss
    public string Status { get; set; } = "";          // upload preview only: New / Duplicate / Missing
}

public class ListedEntityDto
{
    public int Id { get; set; }
    public string ListedEntity { get; set; } = "";
}

public class EntityMigrationRequest
{
    public int Id { get; set; }
    public string ListedEntityId { get; set; } = "";  // select value arrives as a string
    public string CoCode { get; set; } = "";
    public string EntityName { get; set; } = "";
    public string Vertical { get; set; } = "";
    public string AbexMigrationStatus { get; set; } = "";
    public string MigrationDate { get; set; } = "";
    public string Servers { get; set; } = "";
    public string ListedStatus { get; set; } = "";
    public string Relationship { get; set; } = "";
    public string UploadedBy { get; set; } = "";
}

public class EntityMigrationResponse
{
    public bool Success { get; set; }
    public string Message { get; set; } = "";
    public int? Id { get; set; }
    public List<string>? SkippedRows { get; set; }    // rows the bulk SP skipped, with reasons
}