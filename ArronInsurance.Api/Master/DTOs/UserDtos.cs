using System.ComponentModel.DataAnnotations;

namespace ArronInsurance.Api.Master.DTOs;

public class UserMasterListDto
{
    public int UserId { get; set; }
    public string CreatedDate { get; set; } = "";
    public string UserName { get; set; } = "";
    public string JobRole { get; set; } = "";
    public string Mobile { get; set; } = "";
    public string Email { get; set; } = "";
    public string UserTypeName { get; set; } = "";
    public string UnderAccount { get; set; } = "";
    public string Location { get; set; } = "";
}

public class LocationDto
{
    public int LocationId { get; set; }
    public string LocationName { get; set; } = "";
}

public class UnderAccountDto
{
    public int UserId { get; set; }
    public string UserName { get; set; } = "";
    public string UserTypeName { get; set; } = "";
}

public class UserMasterRequest
{
    public int? UserId { get; set; }

    [Required]
    public string UserName { get; set; } = "";

    public string Password { get; set; } = "";
    public string FirstName { get; set; } = "";
    public string MiddleName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string Address { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Mobile { get; set; } = "";
    public string Email { get; set; } = "";
    public string Dob { get; set; } = "";
    public string Gender { get; set; } = "";
    public string Department { get; set; } = "";
    public string JobRole { get; set; } = "";
    public string JoinDate { get; set; } = "";
    public string Note { get; set; } = "";
    public string SecurityQuestion { get; set; } = "";
    public string SecurityAnswer { get; set; } = "";
    public int UserTypeId { get; set; }

    public int? InsuranceCompanyId { get; set; }
    public string UserTypeName { get; set; } = "";
    public int UnderAccountId { get; set; }
    public int LocationId { get; set; }
}

public class UserMasterResponse
{
    public bool Success { get; set; }
    public string Message { get; set; } = "";
    public int? UserId { get; set; }
}
