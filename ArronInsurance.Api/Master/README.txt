ARRON USER MASTER - READY TO PASTE

Folder structure:

ArronInsurance.Api
|
+-- Master
|   +-- Controllers
|   |   +-- UserMasterController.cs
|   +-- Services
|   |   +-- IUserMasterService.cs
|   |   +-- UserMasterService.cs
|   +-- DTOs
|       +-- UserDtos.cs
|
+-- wwwroot
    +-- Master
        +-- UserMaster.html
        +-- css
        |   +-- user-master.css
        +-- js
            +-- user-master.js

1. Copy the Master folder into ArronInsurance.Api.
2. Copy the wwwroot/Master folder into your existing wwwroot.
3. Add this to Program.cs:

using ArronInsurance.Api.Master.Services;

builder.Services.AddScoped<IUserMasterService, UserMasterService>();

4. Make sure Program.cs contains:

builder.Services.AddControllers();
app.MapControllers();

5. Make sure Microsoft.Data.SqlClient is installed.

6. Make sure appsettings.json contains:

"ConnectionStrings": {
  "DefaultConnection": "YOUR EXISTING SQL CONNECTION STRING"
}

7. Open:

https://localhost:54321/Master/UserMaster.html

8. Create User menu URL should be:

/Master/UserMaster.html

IMPORTANT:
The service uses the existing legacy stored procedures. The database schema is not changed.

Stored procedures used:
- SP_Get_Location_Master
- sp_get_all_LoginDetails
- sp_get_LoginDetails_byuserId
- sp_check_duplicate_login
- sp_Insert_LoginDetails
- sp_Update_LoginDetails
- sp_delete_LoginDetails

If your stored procedure parameter names differ from the legacy DBML/application, update the parameter names in UserMasterService.cs to match your database exactly.

Security note:
The legacy update flow can read the existing password when the password field is blank. This is retained here for compatibility with the existing stored procedure design. For the final production modernization, move to hashed passwords and remove plaintext password retrieval.
