using ArronInsurance.Api.Master.DTOs;
using Dapper;
using Microsoft.Data.SqlClient;
using System.Data;

namespace ArronInsurance.Api.Master.Services;

public class UserMasterService : IUserMasterService
{
    private readonly IConfiguration _configuration;

    public UserMasterService(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    private string ConnectionString =>
        _configuration.GetConnectionString("InsuranceDb")
        ?? throw new InvalidOperationException("InsuranceDb is not configured.");

    public async Task<List<LocationDto>> GetLocationsAsync()
    {
        var result = new List<LocationDto>();

        await using var con = new SqlConnection(ConnectionString);
        await using var cmd = new SqlCommand("C358413_imguru.SP_Get_Location_Master", con)
        {
            CommandType = CommandType.StoredProcedure
        };

        await con.OpenAsync();
        await using var reader = await cmd.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            result.Add(new LocationDto
            {
                //LocationId = GetInt(reader, "PK_LocationID", "LocationID", "pk_LocationID"),
                LocationId = GetInt(
    reader,
    "PK_LocatioID",
    "PK_LocationID",
    "LocationID",
    "pk_LocationID"
),
                LocationName = GetString(reader, "Location_Name", "LocationName", "Location")
            });
        }

        return result;
    }

    public async Task<List<UserMasterListDto>> GetUsersAsync(int locationId)
    {
        var result = new List<UserMasterListDto>();

        await using var con = new SqlConnection(ConnectionString);
        await using var cmd = new SqlCommand("C358413_imguru.sp_get_all_LoginDetails", con)
        {
            CommandType = CommandType.StoredProcedure
        };

        cmd.Parameters.AddWithValue("@flag", 1);
        cmd.Parameters.AddWithValue("@LocationID", locationId);

        await con.OpenAsync();
        await using var reader = await cmd.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            result.Add(new UserMasterListDto
            {
                UserId = GetInt(reader, "pk_LogInId", "LoginId", "UserId"),
                CreatedDate = GetDateString(reader, "login_Cdate", "Cdate"),
                UserName = GetString(reader, "login_UserName", "UserName", "login_FirstName"),
                JobRole = GetString(reader, "login_JobRoll", "JobRole"),
                Mobile = GetString(reader, "login_Mobile", "Mobile"),
                Email = GetString(reader, "login_Email", "Email"),
                UserTypeName = GetString(reader, "login_UserTypeName", "UserTypeName"),
                UnderAccount = GetString(reader, "UnderAcc", "UnderAccount"),
                Location = GetString(reader, "Location_Name", "Location")
            });
        }

        return result;
    }


    public async Task<List<UnderAccountDto>> GetUnderAccountsAsync(int locationId)
    {
        var result = new List<UnderAccountDto>();

        await using var con = new SqlConnection(ConnectionString);

        await using var cmd = new SqlCommand(
            "C358413_imguru.sp_get_all_LoginDetails",
            con)
        {
            CommandType = CommandType.StoredProcedure,
            CommandTimeout = 120
        };

        cmd.Parameters.Add("@flag", SqlDbType.Int).Value = 1;
        cmd.Parameters.Add("@LocationID", SqlDbType.Int).Value = locationId;

        await con.OpenAsync();

        await using var reader = await cmd.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            result.Add(new UnderAccountDto
            {
                UserId = GetInt(
                    reader,
                    "pk_LogInId",
                    "LoginId",
                    "UserId"
                ),

                UserName = GetString(
                    reader,
                    "login_FirstName",
                    "UserName",
                    "login_UserName"
                ),

                UserTypeName = GetString(
                    reader,
                    "login_UserTypeName",
                    "UserTypeName"
                )
            });
        }

        return result;
    }
    //public async Task<List<UnderAccountDto>> GetUnderAccountsAsync(int locationId)
    //{
    //    var result = new List<UnderAccountDto>();

    //    await using var con = new SqlConnection(ConnectionString);
    //    await using var cmd = new SqlCommand("C358413_imguru.sp_get_all_LoginDetails", con)
    //    {
    //        CommandType = CommandType.StoredProcedure
    //    };

    //    cmd.Parameters.AddWithValue("@flag", 1);
    //    cmd.Parameters.AddWithValue("@LocationID", locationId);

    //    await con.OpenAsync();
    //    await using var reader = await cmd.ExecuteReaderAsync();

    //    while (await reader.ReadAsync())
    //    {
    //        result.Add(new UnderAccountDto
    //        {
    //            UserId = GetInt(reader, "pk_LogInId", "LoginId", "UserId"),
    //            UserName = GetString(reader, "login_FirstName", "UserName", "login_UserName"),
    //            UserTypeName = GetString(reader, "login_UserTypeName", "UserTypeName")
    //        });
    //    }

    //    return result;
    //}

    public async Task<UserMasterResponse> SaveAsync(
    UserMasterRequest request,
    int currentLoginId)
    {
        if (string.IsNullOrWhiteSpace(request.Password))
            return Fail("Password is required.");

        if (!IsStrongPassword(request.Password))
            return Fail(
                "Password must be at least 12 characters and contain upper case, lower case, number and special character.");

        if (request.UserTypeId == 7 &&
    (!request.InsuranceCompanyId.HasValue ||
     request.InsuranceCompanyId.Value <= 0))
        {
            return Fail("Please select an Insurance Company.");
        }

        var duplicate = await CheckDuplicateAsync(
            request.UserName,
            request.Email,
            0);

        if (duplicate == 1)
            return Fail("Username already exists.");

        if (duplicate == 2)
            return Fail("Email already exists.");


        await using var con = new SqlConnection(ConnectionString);

        await using var cmd = new SqlCommand(
            "C358413_imguru.sp_Insert_LoginDetails",
            con)
        {
            CommandType = CommandType.StoredProcedure
        };

        AddInsertParameters(cmd, request, request.Password);

        await con.OpenAsync();

        // Create user using existing legacy SP.
        await cmd.ExecuteNonQueryAsync();

        // Save Insurance Company mapping for UserType 7
        if (request.UserTypeId == 7)
        {
            // Get newly created LoginId
            using var getLoginIdCmd = new SqlCommand(@"
        SELECT TOP 1 pk_LogInId
        FROM C358413_imguru.User_Login_master
        WHERE login_Name = @UserName
        ORDER BY pk_LogInId DESC",
                con);

            getLoginIdCmd.Parameters.AddWithValue(
                "@UserName",
                request.UserName);

            var loginId = Convert.ToInt64(
                await getLoginIdCmd.ExecuteScalarAsync());

            // Insert Insurance Company mapping
            using var mappingCmd = new SqlCommand(@"
        INSERT INTO dbo.Insurance_Company_Login_Mapping
        (
            LoginId,
            Ins_CompanyId
        )
        VALUES
        (
            @LoginId,
            @InsuranceCompanyId
        )",
                con);

            mappingCmd.Parameters.AddWithValue("@LoginId", loginId);

            mappingCmd.Parameters.AddWithValue(
                "@InsuranceCompanyId",
                request.InsuranceCompanyId.Value);

            await mappingCmd.ExecuteNonQueryAsync();
        }

        // ------------------------------------------------------------
        // IMPORTANT:
        // A newly created user must start with ZERO permissions.
        //
        // Existing SPs are not changed.
        // Existing permission records are not copied.
        // ------------------------------------------------------------

        //await using var cleanupCmd = new SqlCommand(
        //    @"DELETE FROM C358413_imguru.User_Permission_Master
        //  WHERE UserID = (
        //      SELECT pk_LogInId
        //      FROM C358413_imguru.User_Login_master
        //      WHERE login_Name = @UserName
        //  )",
        //    con);

        //cleanupCmd.Parameters.AddWithValue(
        //    "@UserName",
        //    request.UserName);

        //await cleanupCmd.ExecuteNonQueryAsync();

        await using var cleanupCmd = new SqlCommand(
    @"
    DELETE FROM C358413_imguru.User_Permission_Master
    WHERE UserID = (
        SELECT TOP 1 pk_LogInId
        FROM C358413_imguru.User_Login_master
        WHERE login_Name = @UserName
        ORDER BY pk_LogInId DESC
    )
    ",
    con);

        cleanupCmd.Parameters.AddWithValue(
            "@UserName",
            request.UserName);

        await cleanupCmd.ExecuteNonQueryAsync();

        return new UserMasterResponse
        {
            Success = true,
            Message = "User created successfully."
        };
    }
    public async Task<UserMasterResponse> SaveAsyncOld(UserMasterRequest request, int currentLoginId)
    {
        if (string.IsNullOrWhiteSpace(request.Password))
            return Fail("Password is required.");

        if (!IsStrongPassword(request.Password))
            return Fail("Password must be at least 12 characters and contain upper case, lower case, number and special character.");

        var duplicate = await CheckDuplicateAsync(request.UserName, request.Email, 0);
        if (duplicate == 1) return Fail("Username already exists.");
        if (duplicate == 2) return Fail("Email already exists.");

        await using var con = new SqlConnection(ConnectionString);
        await using var cmd = new SqlCommand("C358413_imguru.sp_Insert_LoginDetails", con)
        {
            CommandType = CommandType.StoredProcedure
        };

        //AddInsertUpdateParameters(cmd, request, request.Password);
        AddInsertParameters(cmd, request, request.Password);
        await con.OpenAsync();
        await cmd.ExecuteNonQueryAsync();

        return new UserMasterResponse { Success = true, Message = "User created successfully." };
    }

    public async Task<UserMasterResponse> UpdateAsync(UserMasterRequest request, int currentLoginId)
    {
        if (!request.UserId.HasValue)
            return Fail("User ID is required.");

        if (request.UserTypeId == 7 &&
    (!request.InsuranceCompanyId.HasValue ||
     request.InsuranceCompanyId.Value <= 0))
        {
            return Fail("Please select an Insurance Company.");
        }

        var duplicate = await CheckDuplicateAsync(request.UserName, request.Email, request.UserId.Value);
        if (duplicate == 1) return Fail("Username already exists.");
        if (duplicate == 2) return Fail("Email already exists.");

        string password = request.Password;

        // Legacy DB behavior: blank password means keep the existing password.
        if (string.IsNullOrWhiteSpace(password))
        {
            password = await GetExistingPasswordAsync(request.UserId.Value);
            if (string.IsNullOrEmpty(password))
                return Fail("Existing password could not be read. Please enter a new password.");
        }
        else if (!IsStrongPassword(password))
        {
            return Fail("Password must be at least 12 characters and contain upper case, lower case, number and special character.");
        }

        await using var con = new SqlConnection(ConnectionString);
        await using var cmd = new SqlCommand("C358413_imguru.sp_Update_LoginDetails", con)
        {
            CommandType = CommandType.StoredProcedure
        };

        //AddInsertUpdateParameters(cmd, request, password);
        //AddUpdateParameters(cmd, request, request.Password);
        AddUpdateParameters(cmd, request, password);
        cmd.Parameters.AddWithValue("@LoginId", request.UserId.Value);

        await con.OpenAsync();
        await cmd.ExecuteNonQueryAsync();

        // Update Insurance Company mapping for UserType 7
        if (request.UserTypeId == 7)
        {
            using var mappingCmd = new SqlCommand(@"
        UPDATE dbo.Insurance_Company_Login_Mapping
        SET Ins_CompanyId = @InsuranceCompanyId
        WHERE LoginId = @LoginId;

        IF @@ROWCOUNT = 0
        BEGIN
            INSERT INTO dbo.Insurance_Company_Login_Mapping
            (
                LoginId,
                Ins_CompanyId
            )
            VALUES
            (
                @LoginId,
                @InsuranceCompanyId
            );
        END",
                con);

            mappingCmd.Parameters.AddWithValue(
                "@LoginId",
                request.UserId.Value);

            mappingCmd.Parameters.AddWithValue(
                "@InsuranceCompanyId",
                request.InsuranceCompanyId.Value);

            await mappingCmd.ExecuteNonQueryAsync();
        }
        else
        {
            // Remove mapping if user is changed to another user type
            using var mappingCmd = new SqlCommand(@"
        DELETE FROM dbo.Insurance_Company_Login_Mapping
        WHERE LoginId = @LoginId",
                con);

            mappingCmd.Parameters.AddWithValue(
                "@LoginId",
                request.UserId.Value);

            await mappingCmd.ExecuteNonQueryAsync();
        }

        return new UserMasterResponse
        {
            Success = true,
            Message = "User updated successfully.",
            UserId = request.UserId
        };
    }

    //public async Task<UserMasterResponse> DeleteAsync(int userId, int currentLoginId)
    //{
    //    await using var con = new SqlConnection(ConnectionString);
    //    await using var cmd = new SqlCommand("C358413_imguru.sp_delete_LoginDetails", con)
    //    {
    //        CommandType = CommandType.StoredProcedure
    //    };

    //    cmd.Parameters.AddWithValue("@loginId", userId);
    //    cmd.Parameters.AddWithValue("@CurrentDate", DateTime.Now);
    //    cmd.Parameters.AddWithValue("@IsDelete", false);

    //    await con.OpenAsync();
    //    await cmd.ExecuteNonQueryAsync();

    //    return new UserMasterResponse { Success = true, Message = "User deleted successfully.", UserId = userId };
    //}

    public async Task<UserMasterResponse> DeleteAsync(
    int userId,
    int currentLoginId)
    {
        await using var con =
            new SqlConnection(ConnectionString);

        await using var cmd =
            new SqlCommand(
                "C358413_imguru.sp_delete_LoginDetails",
                con)
            {
                CommandType = CommandType.StoredProcedure
            };

        // 1. User being deleted
        cmd.Parameters.AddWithValue(
            "@loginId",
            userId);

        // 2. Legacy procedure requires this date
        cmd.Parameters.AddWithValue(
            "@login_yearOfLeave",
            new DateTime(1800, 1, 1));

        // 3. Modification date
        cmd.Parameters.AddWithValue(
            "@login_lastModified",
            DateTime.Now);

        // 4. Delete/status flag
        cmd.Parameters.AddWithValue(
            "@login_status",
            false);

        await con.OpenAsync();

        await cmd.ExecuteNonQueryAsync();

        return new UserMasterResponse
        {
            Success = true,
            Message = "User deleted successfully.",
            UserId = userId
        };
    }

    public async Task<UserMasterRequest?> GetByIdAsync(int userId, int currentLoginId)
    {
        await using var con = new SqlConnection(ConnectionString);

        await using var cmd = new SqlCommand(
            "C358413_imguru.sp_get_LoginDetails_byuserId", con)
        {
            CommandType = CommandType.StoredProcedure
        };

        cmd.Parameters.AddWithValue("@userId", userId);

        await con.OpenAsync();

        await using var reader = await cmd.ExecuteReaderAsync();

        if (!await reader.ReadAsync())
            return null;

        for (int i = 0; i < reader.FieldCount; i++)
        {
            Console.WriteLine(
                $"COLUMN: {reader.GetName(i)} = " +
                $"{(reader.IsDBNull(i) ? "NULL" : reader.GetValue(i))}"
            );
        }

        var email = GetString(
            reader,
            "login_Email",
            "Email"
        );

        // Same legacy restriction
        if (email.Equals(
                "sourabh@admsystems.net",
                StringComparison.OrdinalIgnoreCase)
            && currentLoginId != 2)
        {
            return null;
        }


        int? insuranceCompanyId = null;

        if (GetInt(reader, "login_UserType", "UserTypeId") == 7)
        {
            //await reader.CloseAsync();

            //    using var mappingCmd = new SqlCommand(@"
            //SELECT TOP 1 Ins_CompanyId
            //FROM dbo.Insurance_Company_Login_Mapping
            //WHERE LoginId = @LoginId",
            //        con);

            await using var mappingCon = new SqlConnection(ConnectionString);

            using var mappingCmd = new SqlCommand(@"
    SELECT TOP 1 Ins_CompanyId
    FROM dbo.Insurance_Company_Login_Mapping
    WHERE LoginId = @LoginId",
                mappingCon);

            await mappingCon.OpenAsync();

            mappingCmd.Parameters.AddWithValue("@LoginId", userId);

            var result = await mappingCmd.ExecuteScalarAsync();

            if (result != null && result != DBNull.Value)
            {
                insuranceCompanyId = Convert.ToInt32(result);
            }
        }

        return new UserMasterRequest
        {
            UserId = userId,

            // IMPORTANT: Username is login_Name in the legacy DB
            UserName = GetString(
                reader,
                "login_Name",
                "login_UserName",
                "UserName"
            ),

            FirstName = GetString(
                reader,
                "login_FirstName",
                "FirstName"
            ),

            MiddleName = GetString(
                reader,
                "login_MidName",
                "MiddleName"
            ),

            LastName = GetString(
                reader,
                "login_LastName",
                "LastName"
            ),

            Address = GetString(
                reader,
                "login_Address",
                "Address"
            ),

            Phone = GetString(
                reader,
                "login_Phone",
                "Phone"
            ),

            Mobile = GetString(
                reader,
                "login_Mobile",
                "Mobile"
            ),

            Email = email,

            Dob = GetDateString(
                reader,
                "login_Dob",
                "login_DOB",
                "DOB"
            ),

            Gender = GetString(
                reader,
                "login_Gender",
                "Gender"
            ),

            Department = GetString(
                reader,
                "login_Department",
                "Department"
            ),

            JobRole = GetString(
                reader,
                "login_JobRoll",
                "JobRole"
            ),

            JoinDate = GetDateString(
                reader,
                "login_YearOfJoin",
                "login_JoinDate",
                "JoinDate"
            ),

            Note = GetString(
                reader,
                "login_Note",
                "Note"
            ),

            SecurityQuestion = GetString(
                reader,
                "login_SecurityQuestion",
                "SecurityQuestion"
            ),

            SecurityAnswer = GetString(
                reader,
                "login_SecurityAns",
                "login_SecurityAnswer",
                "SecurityAnswer"
            ),

            UserTypeId = GetInt(
                reader,
                "login_UserType",
                "UserTypeId"
            ),

            InsuranceCompanyId = insuranceCompanyId,

            UserTypeName = GetString(
                reader,
                "login_UserTypeName",
                "UserTypeName"
            ),

            UnderAccountId = GetInt(
                reader,
                "FK_UnderAccID",
                "UnderAcc",
                "UnderAccountId"
            ),

            LocationId = GetInt(
                reader,
                "FK_LocationID",
                "LocationID",
                "LocationId"
            )
        };
    }

    //public async Task<UserMasterRequest?> GetByIdAsync(int userId, int currentLoginId)
    //{
    //    // Existing WebForms code blocks this developer account unless current user is 2.
    //    // Keep the same business rule.
    //    await using var con = new SqlConnection(ConnectionString);
    //    await using var cmd = new SqlCommand("C358413_imguru.sp_get_LoginDetails_byuserId", con)
    //    {
    //        CommandType = CommandType.StoredProcedure
    //    };

    //    cmd.Parameters.AddWithValue("@userId", userId);

    //    await con.OpenAsync();
    //    await using var reader = await cmd.ExecuteReaderAsync();

    //    if (!await reader.ReadAsync())
    //        return null;

    //    var email = GetString(reader, "login_Email", "Email");

    //    if (email.Equals("sourabh@admsystems.net", StringComparison.OrdinalIgnoreCase) && currentLoginId != 2)
    //        return null;

    //    return new UserMasterRequest
    //    {
    //        UserId = userId,
    //        UserName = GetString(reader, "login_UserName", "UserName"),
    //        FirstName = GetString(reader, "login_FirstName", "FirstName"),
    //        MiddleName = GetString(reader, "login_MidName", "MiddleName"),
    //        LastName = GetString(reader, "login_LastName", "LastName"),
    //        Address = GetString(reader, "login_Address", "Address"),
    //        Phone = GetString(reader, "login_Phone", "Phone"),
    //        Mobile = GetString(reader, "login_Mobile", "Mobile"),
    //        Email = email,
    //        Dob = GetDateString(reader, "login_DOB", "DOB"),
    //        Gender = GetString(reader, "login_Gender", "Gender"),
    //        Department = GetString(reader, "login_Department", "Department"),
    //        JobRole = GetString(reader, "login_JobRoll", "JobRole"),
    //        JoinDate = GetDateString(reader, "login_JoinDate", "JoinDate"),
    //        Note = GetString(reader, "login_Note", "Note"),
    //        SecurityQuestion = GetString(reader, "login_SecurityQuestion", "SecurityQuestion"),
    //        SecurityAnswer = GetString(reader, "login_SecurityAnswer", "SecurityAnswer"),
    //        UserTypeId = GetInt(reader, "login_UserType", "UserTypeId"),
    //        UserTypeName = GetString(reader, "login_UserTypeName", "UserTypeName"),
    //        UnderAccountId = GetInt(reader, "UnderAcc", "UnderAccountId"),
    //        LocationId = GetInt(reader, "LocationID", "LocationId")
    //    };
    //}

    private async Task<int> CheckDuplicateAsync(
    string userName,
    string email,
    long excludeUserId)
    {
        await using var con = new SqlConnection(ConnectionString);

        const string sql = @"
        SELECT
            CASE
                WHEN EXISTS
                (
                    SELECT 1
                    FROM C358413_imguru.User_Login_master
                    WHERE login_Name = @UserName
                      AND login_status = 1
                      AND pk_LogInId <> @ExcludeUserId
                )
                THEN 1

                WHEN EXISTS
                (
                    SELECT 1
                    FROM C358413_imguru.User_Login_master
                    WHERE login_Email = @Email
                      AND login_status = 1
                      AND pk_LogInId <> @ExcludeUserId
                )
                THEN 2

                ELSE 0
            END;";

        await using var cmd = new SqlCommand(sql, con);

        cmd.Parameters.AddWithValue("@UserName", userName?.Trim() ?? "");
        cmd.Parameters.AddWithValue("@Email", email?.Trim() ?? "");
        cmd.Parameters.AddWithValue("@ExcludeUserId", excludeUserId);

        await con.OpenAsync();

        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    private async Task<int> CheckDuplicateAsyncOld(string username, string email, int loginId)
    {
        await using var con = new SqlConnection(ConnectionString);
        await using var cmd = new SqlCommand("C358413_imguru.sp_check_duplicate_login", con)
        {
            CommandType = CommandType.StoredProcedure
        };

        cmd.Parameters.AddWithValue("@UserName", username);
        cmd.Parameters.AddWithValue("@emailId", email);
        cmd.Parameters.AddWithValue("@userId", loginId);

        await con.OpenAsync();
        var value = await cmd.ExecuteScalarAsync();
        return value == null || value == DBNull.Value ? 0 : Convert.ToInt32(value);
    }

    private async Task<string> GetExistingPasswordAsync(int userId)
    {
        await using var con = new SqlConnection(ConnectionString);
        await using var cmd = new SqlCommand("C358413_imguru.sp_get_LoginDetails_byuserId", con)
        {
            CommandType = CommandType.StoredProcedure
        };

        cmd.Parameters.AddWithValue("@userId", userId);

        await con.OpenAsync();
        await using var reader = await cmd.ExecuteReaderAsync();

        return await reader.ReadAsync()
            ? GetString(reader, "login_Password", "Password")
            : "";
    }

    private static void AddInsertParameters(
    SqlCommand cmd,
    UserMasterRequest r,
    string password)
    {
        cmd.Parameters.AddWithValue("@login_Name", r.UserName);
        cmd.Parameters.AddWithValue("@login_Password", password);
        cmd.Parameters.AddWithValue("@login_Cdate", DateTime.Now);

        cmd.Parameters.AddWithValue("@login_FirstName", r.FirstName);
        cmd.Parameters.AddWithValue("@login_MidName", r.MiddleName);
        cmd.Parameters.AddWithValue("@login_LastName", r.LastName);

        cmd.Parameters.AddWithValue("@login_Address", r.Address);
        cmd.Parameters.AddWithValue("@login_Phone", r.Phone);
        cmd.Parameters.AddWithValue("@login_Mobile", r.Mobile);
        cmd.Parameters.AddWithValue("@login_Email", r.Email);

        cmd.Parameters.AddWithValue("@login_Dob", ParseDate(r.Dob));
        cmd.Parameters.AddWithValue("@login_Gender", r.Gender);
        cmd.Parameters.AddWithValue("@login_Department", r.Department);
        cmd.Parameters.AddWithValue("@login_JobRoll", r.JobRole);

        cmd.Parameters.AddWithValue(
            "@login_YearOfJoin",
            ParseDate(r.JoinDate));

        cmd.Parameters.AddWithValue(
            "@login_yearOfLeave",
            new DateTime(1800, 1, 1));

        cmd.Parameters.AddWithValue(
            "@login_salary",
            0);

        cmd.Parameters.AddWithValue(
            "@login_Note",
            r.Note);

        cmd.Parameters.AddWithValue(
            "@login_SecurityQuestion",
            r.SecurityQuestion);

        cmd.Parameters.AddWithValue(
            "@login_SecurityAns",
            r.SecurityAnswer);

        cmd.Parameters.AddWithValue(
            "@login_UserType",
            r.UserTypeId);

        cmd.Parameters.AddWithValue(
            "@login_UserTypeName",
            r.UserTypeName);

        cmd.Parameters.AddWithValue(
            "@FK_UnderAccID",
            r.UnderAccountId);

        cmd.Parameters.AddWithValue(
            "@login_lastModified",
            DateTime.Now);

        cmd.Parameters.AddWithValue(
            "@login_status",
            true);

        cmd.Parameters.AddWithValue(
            "@FK_LocationID",
            r.LocationId);
    }


    private static void AddUpdateParameters(
      SqlCommand cmd,
      UserMasterRequest r,
      string password)
    {
        cmd.Parameters.AddWithValue("@login_Name", r.UserName);
        cmd.Parameters.AddWithValue("@login_Password", password);
        cmd.Parameters.AddWithValue("@login_Cdate", DateTime.Now);

        cmd.Parameters.AddWithValue("@login_FirstName", r.FirstName);
        cmd.Parameters.AddWithValue("@login_MidName", r.MiddleName);
        cmd.Parameters.AddWithValue("@login_LastName", r.LastName);

        cmd.Parameters.AddWithValue("@login_Address", r.Address);
        cmd.Parameters.AddWithValue("@login_Phone", r.Phone);
        cmd.Parameters.AddWithValue("@login_Mobile", r.Mobile);
        cmd.Parameters.AddWithValue("@login_Email", r.Email);

        cmd.Parameters.AddWithValue("@login_Dob", ParseDate(r.Dob));
        cmd.Parameters.AddWithValue("@login_Gender", r.Gender);
        cmd.Parameters.AddWithValue("@login_Department", r.Department);
        cmd.Parameters.AddWithValue("@login_JobRoll", r.JobRole);

        cmd.Parameters.AddWithValue(
            "@login_YearOfJoin",
            ParseDate(r.JoinDate));

        cmd.Parameters.AddWithValue(
            "@login_yearOfLeave",
            new DateTime(1800, 1, 1));

        cmd.Parameters.AddWithValue(
            "@login_salary",
            0);

        cmd.Parameters.AddWithValue(
            "@login_Note",
            r.Note);

        cmd.Parameters.AddWithValue(
            "@login_SecurityQuestion",
            r.SecurityQuestion);

        cmd.Parameters.AddWithValue(
            "@login_SecurityAns",
            r.SecurityAnswer);

        cmd.Parameters.AddWithValue(
            "@login_UserType",
            r.UserTypeId);

        cmd.Parameters.AddWithValue(
            "@login_UserTypeName",
            r.UserTypeName);

        cmd.Parameters.AddWithValue(
            "@FK_UnderAccID",
            r.UnderAccountId);

        cmd.Parameters.AddWithValue(
            "@login_lastModified",
            DateTime.Now);

        cmd.Parameters.AddWithValue(
            "@login_status",
            true);

        cmd.Parameters.AddWithValue(
            "@FK_LocationID",
            r.LocationId);
    }
    private static void AddInsertUpdateParameters(SqlCommand cmd, UserMasterRequest r, string password)
    {
        cmd.Parameters.AddWithValue("@login_UserName", r.UserName);
        cmd.Parameters.AddWithValue("@login_Password", password);
        cmd.Parameters.AddWithValue("@login_Cdate", DateTime.Now);
        cmd.Parameters.AddWithValue("@login_FirstName", r.FirstName);
        cmd.Parameters.AddWithValue("@login_MidName", r.MiddleName);
        cmd.Parameters.AddWithValue("@login_LastName", r.LastName);
        cmd.Parameters.AddWithValue("@login_Address", r.Address);
        cmd.Parameters.AddWithValue("@login_Phone", r.Phone);
        cmd.Parameters.AddWithValue("@login_Mobile", r.Mobile);
        cmd.Parameters.AddWithValue("@login_Email", r.Email);
        cmd.Parameters.AddWithValue("@login_DOB", ParseDate(r.Dob));
        cmd.Parameters.AddWithValue("@login_Gender", r.Gender);
        cmd.Parameters.AddWithValue("@login_Department", r.Department);
        cmd.Parameters.AddWithValue("@login_JobRoll", r.JobRole);
        cmd.Parameters.AddWithValue("@login_JoinDate", ParseDate(r.JoinDate));
        cmd.Parameters.AddWithValue("@login_JoinDate2", ParseDate(r.JoinDate));
        cmd.Parameters.AddWithValue("@login_Status", 0);
        cmd.Parameters.AddWithValue("@login_Note", r.Note);
        cmd.Parameters.AddWithValue("@login_SecurityQuestion", r.SecurityQuestion);
        cmd.Parameters.AddWithValue("@login_SecurityAnswer", r.SecurityAnswer);
        cmd.Parameters.AddWithValue("@login_UserType", r.UserTypeId);
        cmd.Parameters.AddWithValue("@login_UserTypeName", r.UserTypeName);
        cmd.Parameters.AddWithValue("@UnderAcc", r.UnderAccountId);
        cmd.Parameters.AddWithValue("@login_ModifyDate", DateTime.Now);
        cmd.Parameters.AddWithValue("@login_IsActive", true);
        cmd.Parameters.AddWithValue("@LocationID", r.LocationId);
    }

    private static DateTime ParseDate(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return new DateTime(1800, 1, 1);

        return DateTime.TryParseExact(
            value,
            new[] { "dd/MM/yyyy", "yyyy-MM-dd", "MM/dd/yyyy" },
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None,
            out var date)
            ? date
            : new DateTime(1800, 1, 1);
    }

    private static bool IsStrongPassword(string password)
    {
        if (password.Length < 12) return false;
        if (!password.Any(char.IsUpper)) return false;
        if (!password.Any(char.IsLower)) return false;
        if (!password.Any(char.IsDigit)) return false;
        if (!password.Any(ch => !char.IsLetterOrDigit(ch))) return false;
        return true;
    }

    private static UserMasterResponse Fail(string message) =>
        new() { Success = false, Message = message };

    private static string GetString(IDataRecord r, params string[] names)
    {
        foreach (var name in names)
        {
            for (int i = 0; i < r.FieldCount; i++)
            {
                if (r.GetName(i).Equals(name, StringComparison.OrdinalIgnoreCase))
                    return r.IsDBNull(i) ? "" : Convert.ToString(r.GetValue(i)) ?? "";
            }
        }
        return "";
    }

    private static int GetInt(IDataRecord r, params string[] names)
    {
        var value = GetString(r, names);
        return int.TryParse(value, out var result) ? result : 0;
    }

    private static string GetDateString(IDataRecord r, params string[] names)
    {
        var value = GetString(r, names);
        if (DateTime.TryParse(value, out var date))
            return date.ToString("dd/MM/yyyy");
        return value;
    }


    //public async Task<List<InsCompanyDto>> GetInsuranceCompaniesAsync()
    //{
    //    using var connection = new SqlConnection(ConnectionString);

    //    const string query = @"
    //    SELECT
    //        Ins_companyId_pk AS InsCompanyId,
    //        Ins_companyName AS InsCompanyName,
    //        Ins_companySortName AS InsCompanySortName
    //    FROM C358413_imguru.Insurance_company_master
    //    WHERE Ins_companyStatus = 1
    //    ORDER BY Ins_companyName";

    //    var companies = await connection.QueryAsync<InsCompanyDto>(query);

    //    return companies.ToList();
    //}

    public async Task<List<InsCompanyDto>> GetInsuranceCompaniesAsync()
    {
        using var connection = new SqlConnection(ConnectionString);

        const string query = @"
        SELECT
            PK_CompanyID AS InsCompanyId,
            CompanyName AS InsCompanyName,
            CompanyShortName AS InsCompanySortName
        FROM C358413_imguru.Insurance_company_master_New
        WHERE CompanyStatus = 1
        ORDER BY CompanyName";

        var companies = await connection.QueryAsync<InsCompanyDto>(query);

        return companies.ToList();
    }
}
