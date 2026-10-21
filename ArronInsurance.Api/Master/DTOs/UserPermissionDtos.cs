namespace ArronInsurance.Api.Master.UserPermission.DTOs;

public sealed class PermissionUserDto
{
    public int UserId { get; set; }
    public string UserName { get; set; } = "";
    public int LocationId { get; set; }
    public string UserTypeName { get; set; } = "";
    public string DisplayName { get; set; } = "";
}

public sealed class PermissionModuleDto
{
    public string Name { get; set; } = "";
    public string Value { get; set; } = "";
}

public sealed class PermissionRowDto
{
    public long PageId { get; set; }
    public long PageUnderId { get; set; }
    public string PageUnderName { get; set; } = "";
    public string PageName { get; set; } = "";
    public string PageUrl { get; set; } = "";
    public string Parents { get; set; } = "";
    public bool AddStatus { get; set; }
    public bool EditStatus { get; set; }
    public bool UpdateStatus { get; set; }
    public bool DeleteStatus { get; set; }
    public bool PlacementSlipStatus { get; set; }
}

public sealed class PermissionSelectionDto
{
    public long PageId { get; set; }
    public long PageUnderId { get; set; }
    public bool AddStatus { get; set; }
    public bool EditStatus { get; set; }
    public bool UpdateStatus { get; set; }
    public bool DeleteStatus { get; set; }
    public bool PlacementSlipStatus { get; set; }
}

public sealed class SaveUserPermissionRequest
{
    public int UserId { get; set; }
    public int LocationId { get; set; }
    public bool ApplyAllLocation { get; set; }
    public string Mode { get; set; } = "new";
    public List<PermissionSelectionDto> Permissions { get; set; } = new();
}
