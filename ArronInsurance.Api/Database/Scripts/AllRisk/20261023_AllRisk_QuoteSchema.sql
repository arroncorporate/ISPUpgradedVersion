/*
    AllRisk database deployment for products 40, 41, 42, and 50.
    Shared master/reference tables and lookup procedures must already exist.
    Review shared-procedure impact and database permissions before deployment.
    This script is not run automatically by the application.
*/

/* 00 - SHARED PREREQUISITES: EXISTING, NOT CREATED BY THIS MODULE SCRIPT
   Required tables include:
     C358413_imguru.Department_Master
     C358413_imguru.Dept_Product_Master
     C358413_imguru.EntityMigrationMaster
     C358413_imguru.Insurance_company_master
     C358413_imguru.Insurance_Company_Master_New
     C358413_imguru.PlacementSlip_master
     C358413_imguru.ServiceTax_master
     C358413_imguru.User_Login_master
   The application also uses shared lookup procedures (including entity/company,
   insurer, and intermediary lookups) which are managed outside this module script.
   Do not copy CGL quotation tables or procedures into this deployment.
*/
/* 01 - EXISTING TABLES: create the legacy AllRisk tables if absent. */
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF SCHEMA_ID(N'C358413_imguru') IS NULL
    EXEC(N'CREATE SCHEMA [C358413_imguru]');

IF OBJECT_ID(N'C358413_imguru.All_Risk_Desc_Detail_Header_Master', N'U') IS NULL
BEGIN
    CREATE TABLE [C358413_imguru].[All_Risk_Desc_Detail_Header_Master]
    (
        [PK_QuoteID] BIGINT IDENTITY(1,1) NOT NULL,
        [AllRisk_Cdate] DATETIME NOT NULL,
        [AllRisk_ClientType] NVARCHAR(50) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
        [AllRisk_InsuredName] NVARCHAR(200) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
        [AllRisk_Dob] DATETIME NOT NULL,
        [AllRisk_Address] NVARCHAR(MAX) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
        [AllRisk_IntermediatryName] NVARCHAR(MAX) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
        [AllRisk_locationAddress] NVARCHAR(MAX) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
        [AllRisk_InsurerBusiness] NVARCHAR(400) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
        [AllRisk_ModifiedDate] DATETIME NOT NULL,
        [AllRisk_TypeofPolicy] NVARCHAR(100) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
        [fk_LoginId] BIGINT NOT NULL,
        [AllRisk_Status] BIT NOT NULL,
        [AllRisk_Mobile] NVARCHAR(50) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
        [AllRisk_EmailID] NVARCHAR(100) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
        [FK_ClientID] BIGINT NULL,
        [FK_GroupID] BIGINT NULL,
        [FK_PlantID] BIGINT NULL,
        [ProductID] INT NULL,
        [FK_DeptID] INT NULL,
        [FK_ProductID] INT NULL,
        [OtherDetail] NVARCHAR(MAX) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
        [FK_LocationID] INT NULL,
        CONSTRAINT [PK_All_Risk_Desc_Detail_Header_Master]
            PRIMARY KEY CLUSTERED ([PK_QuoteID] ASC)
    );
END;

IF OBJECT_ID(N'C358413_imguru.All_Risk_Desc_Detail_Master', N'U') IS NULL
BEGIN
    CREATE TABLE [C358413_imguru].[All_Risk_Desc_Detail_Master]
    (
        [PK_QuotationId] BIGINT IDENTITY(1,1) NOT NULL,
        [AllRisk_CDate] DATETIME NOT NULL,
        [FK_QuoteId] BIGINT NOT NULL,
        [FK_InsuranceCompID] BIGINT NOT NULL,
        [AllRisk_InceptionDate] DATETIME NOT NULL,
        [AllRisk_ExpDate] DATETIME NOT NULL,
        [AllRisk_Occupancy] NVARCHAR(MAX) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
        [AllRisk_SubjectMatterInsured] NVARCHAR(MAX) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
        [AllRisk_Coverage] NVARCHAR(MAX) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
        [AllRisk_Location] NVARCHAR(MAX) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
        [AllRisk_SumInsured] DECIMAL(18,6) NOT NULL,
        [AllRisk_Net_Pre] DECIMAL(18,6) NOT NULL,
        [AllRisk_STFI_Pre] DECIMAL(18,6) NOT NULL,
        [AllRisk_EQ_Pre] DECIMAL(18,6) NOT NULL,
        [AllRisk_Terrorism_Pre] DECIMAL(18,6) NOT NULL,
        [AllRisk_ERF] DECIMAL(18,6) NULL,
        [AllRisk_PaidUpCapital] DECIMAL(18,6) NULL,
        [AllRisk_Turnover] DECIMAL(18,6) NULL,
        [AllRisk_Total_Pre] DECIMAL(18,6) NOT NULL,
        [AllRisk_STax_pre] DECIMAL(18,6) NOT NULL,
        [AllRisk_Premium_Pay] DECIMAL(18,6) NOT NULL,
        [AllRisk_Status] BIT NOT NULL,
        [Renew_Status] BIT NULL,
        [Renew_Date] DATETIME NULL,
        [AllRisk_STaxPercent] DECIMAL(18,2) NULL,
        [FK_LocationID] INT NULL,
        [Generate_Slip_Status] NVARCHAR(10) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
        CONSTRAINT [PK_All_Risk_Desc_Detail_Master]
            PRIMARY KEY CLUSTERED ([PK_QuotationId] ASC)
    );
END;

COMMIT TRANSACTION;
GO

/* 01A - ALTER EXISTING DETAIL TABLE: add policy subject matter and coverage.
   The columns are nullable to preserve existing quotation rows. New application
   saves require both values; existing rows are not backfilled by this script. */
IF COL_LENGTH(N'C358413_imguru.All_Risk_Desc_Detail_Master', N'AllRisk_SubjectMatterInsured') IS NULL
BEGIN
    ALTER TABLE [C358413_imguru].[All_Risk_Desc_Detail_Master]
        ADD [AllRisk_SubjectMatterInsured] NVARCHAR(MAX) COLLATE SQL_Latin1_General_CP1_CI_AS NULL;
END;

IF COL_LENGTH(N'C358413_imguru.All_Risk_Desc_Detail_Master', N'AllRisk_Coverage') IS NULL
BEGIN
    ALTER TABLE [C358413_imguru].[All_Risk_Desc_Detail_Master]
        ADD [AllRisk_Coverage] NVARCHAR(MAX) COLLATE SQL_Latin1_General_CP1_CI_AS NULL;
END;
GO

/* 02 - ALTER EXISTING TABLE: add stable quote-number storage and uniqueness. */
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF COL_LENGTH(N'C358413_imguru.All_Risk_Desc_Detail_Header_Master', N'AllRisk_QuoteNumber') IS NULL
BEGIN
    ALTER TABLE [C358413_imguru].[All_Risk_Desc_Detail_Header_Master]
        ADD [AllRisk_QuoteNumber] NVARCHAR(100) COLLATE SQL_Latin1_General_CP1_CI_AS NULL;
END;

COMMIT TRANSACTION;
GO

SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF NOT EXISTS
(
    SELECT 1
    FROM sys.check_constraints
    WHERE [name] = N'CK_AllRisk_Header_QuoteNumber_NotBlank'
      AND [parent_object_id] = OBJECT_ID(N'C358413_imguru.All_Risk_Desc_Detail_Header_Master')
)
BEGIN
    ALTER TABLE [C358413_imguru].[All_Risk_Desc_Detail_Header_Master]
        ADD CONSTRAINT [CK_AllRisk_Header_QuoteNumber_NotBlank]
        CHECK ([AllRisk_QuoteNumber] IS NULL OR LEN(LTRIM(RTRIM([AllRisk_QuoteNumber]))) > 0);
END;

IF NOT EXISTS
(
    SELECT 1
    FROM sys.indexes
    WHERE [name] = N'UX_AllRisk_Header_QuoteNumber'
      AND [object_id] = OBJECT_ID(N'C358413_imguru.All_Risk_Desc_Detail_Header_Master')
)
BEGIN
    CREATE UNIQUE INDEX [UX_AllRisk_Header_QuoteNumber]
        ON [C358413_imguru].[All_Risk_Desc_Detail_Header_Master] ([AllRisk_QuoteNumber])
        WHERE [AllRisk_QuoteNumber] IS NOT NULL;
END;

COMMIT TRANSACTION;
GO

/* 03 - NEW TABLES: quote-company selections and structured location rows. */
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF OBJECT_ID(N'C358413_imguru.AllRisk_Quote_Company', N'U') IS NULL
BEGIN
    CREATE TABLE [C358413_imguru].[AllRisk_Quote_Company]
    (
        [Id] BIGINT IDENTITY(1,1) NOT NULL,
        [QuoteId] BIGINT NOT NULL,
        [EntityMigrationMasterId] BIGINT NOT NULL,
        [CreatedBy] NVARCHAR(200) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
        [CreatedOn] DATETIME2(0) NOT NULL
            CONSTRAINT [DF_AllRisk_Quote_Company_CreatedOn] DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT [PK_AllRisk_Quote_Company] PRIMARY KEY CLUSTERED ([Id] ASC),
        CONSTRAINT [UQ_AllRisk_Quote_Company_Quote_Entity] UNIQUE ([QuoteId], [EntityMigrationMasterId]),
        CONSTRAINT [FK_AllRisk_Quote_Company_Quote]
            FOREIGN KEY ([QuoteId])
            REFERENCES [C358413_imguru].[All_Risk_Desc_Detail_Header_Master] ([PK_QuoteID]),
        CONSTRAINT [FK_AllRisk_Quote_Company_Entity]
            FOREIGN KEY ([EntityMigrationMasterId])
            REFERENCES [C358413_imguru].[EntityMigrationMaster] ([ID])
    );
END;

IF OBJECT_ID(N'C358413_imguru.AllRisk_Quote_Location_Detail', N'U') IS NULL
BEGIN
    CREATE TABLE [C358413_imguru].[AllRisk_Quote_Location_Detail]
    (
        [Id] BIGINT IDENTITY(1,1) NOT NULL,
        [QuoteId] BIGINT NOT NULL,
        [LocationNo] INT NOT NULL,
        [EntityMigrationMasterId] BIGINT NOT NULL,
        [TypeOfPlant] NVARCHAR(200) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
        [PaidUpCapital] DECIMAL(18,6) NULL,
        [Turnover] DECIMAL(18,6) NULL,
        [LimitOfLiability] DECIMAL(18,6) NULL,
        [AnnualTurnover] DECIMAL(18,6) NULL,
        [NetPremium] DECIMAL(18,6) NULL,
        [StfiPremium] DECIMAL(18,6) NULL,
        [EqPremium] DECIMAL(18,6) NULL,
        [Address] NVARCHAR(MAX) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
        [Configuration] NVARCHAR(MAX) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
        [CreatedBy] NVARCHAR(200) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
        [CreatedOn] DATETIME2(0) NOT NULL
            CONSTRAINT [DF_AllRisk_Quote_Location_Detail_CreatedOn] DEFAULT (SYSUTCDATETIME()),
        [ModifiedBy] NVARCHAR(200) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
        [ModifiedOn] DATETIME2(0) NULL,
        CONSTRAINT [PK_AllRisk_Quote_Location_Detail] PRIMARY KEY CLUSTERED ([Id] ASC),
        CONSTRAINT [UQ_AllRisk_Quote_Location_Detail_Quote_Location] UNIQUE ([QuoteId], [LocationNo]),
        CONSTRAINT [CK_AllRisk_Quote_Location_Detail_LocationNo] CHECK ([LocationNo] BETWEEN 1 AND 25),
        CONSTRAINT [CK_AllRisk_Quote_Location_Detail_PositiveAmounts]
            CHECK
            (
                ([PaidUpCapital] IS NULL OR [PaidUpCapital] > 0)
                AND ([Turnover] IS NULL OR [Turnover] > 0)
                AND ([LimitOfLiability] IS NULL OR [LimitOfLiability] > 0)
                AND ([AnnualTurnover] IS NULL OR [AnnualTurnover] > 0)
            ),
        CONSTRAINT [CK_AllRisk_Quote_Location_Detail_NonNegativePremiums]
            CHECK
            (
                ([NetPremium] IS NULL OR [NetPremium] >= 0)
                AND ([StfiPremium] IS NULL OR [StfiPremium] >= 0)
                AND ([EqPremium] IS NULL OR [EqPremium] >= 0)
            ),
        CONSTRAINT [FK_AllRisk_Quote_Location_Detail_QuoteEntity]
            FOREIGN KEY ([QuoteId], [EntityMigrationMasterId])
            REFERENCES [C358413_imguru].[AllRisk_Quote_Company] ([QuoteId], [EntityMigrationMasterId])
    );
END;

COMMIT TRANSACTION;
GO

/* 03A - Add per-location premium storage. Existing totals remain unchanged;
   no historical location allocation is inferred or backfilled. */
IF COL_LENGTH(N'C358413_imguru.AllRisk_Quote_Location_Detail', N'NetPremium') IS NULL
    ALTER TABLE [C358413_imguru].[AllRisk_Quote_Location_Detail]
        ADD [NetPremium] DECIMAL(18,6) NULL;
IF COL_LENGTH(N'C358413_imguru.AllRisk_Quote_Location_Detail', N'StfiPremium') IS NULL
    ALTER TABLE [C358413_imguru].[AllRisk_Quote_Location_Detail]
        ADD [StfiPremium] DECIMAL(18,6) NULL;
IF COL_LENGTH(N'C358413_imguru.AllRisk_Quote_Location_Detail', N'EqPremium') IS NULL
    ALTER TABLE [C358413_imguru].[AllRisk_Quote_Location_Detail]
        ADD [EqPremium] DECIMAL(18,6) NULL;
GO

IF NOT EXISTS
(
    SELECT 1
    FROM sys.check_constraints
    WHERE [name] = N'CK_AllRisk_Quote_Location_Detail_NonNegativePremiums'
      AND [parent_object_id] = OBJECT_ID(N'C358413_imguru.AllRisk_Quote_Location_Detail')
)
BEGIN
    ALTER TABLE [C358413_imguru].[AllRisk_Quote_Location_Detail]
        ADD CONSTRAINT [CK_AllRisk_Quote_Location_Detail_NonNegativePremiums]
        CHECK
        (
            ([NetPremium] IS NULL OR [NetPremium] >= 0)
            AND ([StfiPremium] IS NULL OR [StfiPremium] >= 0)
            AND ([EqPremium] IS NULL OR [EqPremium] >= 0)
        );
END;
GO

/* 04 - EXISTING ALLRISK PROCEDURE: SP_Check_Duplication_AllRisk */
IF OBJECT_ID(N'[C358413_imguru].[SP_Check_Duplication_AllRisk]', N'P') IS NULL
    EXEC(N'CREATE PROCEDURE [C358413_imguru].[SP_Check_Duplication_AllRisk] AS RETURN 0;');
GO
ALTER PROCEDURE [C358413_imguru].[SP_Check_Duplication_AllRisk]
@ClientType nvarchar(50),
@Name nvarchar(1000),
@TypeofPolicy nvarchar(1000),
--@Amount decimal(18,6),
@SumInsured decimal(18,6),
@CompanyID bigint,
@FromDate datetime,
@ToDate datetime
As
Begin
  select distinct AllRisk_ClientType,AllRisk_InsuredName,AllRisk_SumInsured,AllRisk_TypeofPolicy,
  Descr.AllRisk_InceptionDate,Descr.AllRisk_ExpDate,AllRisk_Premium_Pay,
  CompanyShortName as ins_companysortName,Descr.AllRisk_Cdate,PK_QuotationID,Descr.FK_QuoteID from
  All_Risk_Desc_Detail_Header_Master (nolock) as Head
  inner join All_Risk_Desc_Detail_Master (nolock) as Descr on Descr.fk_quoteId=Head.pk_QuoteId
  inner join Insurance_company_master_New as Ins on Ins.PK_CompanyID=Descr.FK_InsuranceCompID
  where Head.AllRisk_Status=1 and Descr.AllRisk_Status=1
  and AllRisk_ClientType=@ClientType and AllRisk_InsuredName=@Name
  and AllRisk_TypeofPolicy=@TypeofPolicy and AllRisk_SumInsured=@SumInsured
  and FK_InsuranceCompID=@CompanyID and AllRisk_InceptionDate between @FromDate and @ToDate
End
GO

/* 04 - EXISTING ALLRISK PROCEDURE: SP_Delete_All_Risk_Desc_Detail_Master */
IF OBJECT_ID(N'[C358413_imguru].[SP_Delete_All_Risk_Desc_Detail_Master]', N'P') IS NULL
    EXEC(N'CREATE PROCEDURE [C358413_imguru].[SP_Delete_All_Risk_Desc_Detail_Master] AS RETURN 0;');
GO
ALTER PROCEDURE [C358413_imguru].[SP_Delete_All_Risk_Desc_Detail_Master]
@PK_QuotationId bigint,
@AllRisk_Status bit
As
begin

    Update All_Risk_Desc_Detail_Master set
           AllRisk_Status=@AllRisk_Status
           where PK_QuotationId=@PK_QuotationId
End
GO

/* 04 - EXISTING ALLRISK PROCEDURE: SP_Delete_All_Risk_Desc_Header_Master */
IF OBJECT_ID(N'[C358413_imguru].[SP_Delete_All_Risk_Desc_Header_Master]', N'P') IS NULL
    EXEC(N'CREATE PROCEDURE [C358413_imguru].[SP_Delete_All_Risk_Desc_Header_Master] AS RETURN 0;');
GO
ALTER PROCEDURE [C358413_imguru].[SP_Delete_All_Risk_Desc_Header_Master]
@PK_QuoteID bigint,
@AllRisk_Status bit
As
begin

    Update All_Risk_Desc_Detail_Header_Master set
           AllRisk_Status=@AllRisk_Status
           where PK_QuoteID=@PK_QuoteID
End
GO

/* 04 - EXISTING ALLRISK PROCEDURE: SP_Get_All_Risk_Desc_Detail_ByQouteID */
IF OBJECT_ID(N'[C358413_imguru].[SP_Get_All_Risk_Desc_Detail_ByQouteID]', N'P') IS NULL
    EXEC(N'CREATE PROCEDURE [C358413_imguru].[SP_Get_All_Risk_Desc_Detail_ByQouteID] AS RETURN 0;');
GO
ALTER PROCEDURE [C358413_imguru].[SP_Get_All_Risk_Desc_Detail_ByQouteID]
@PK_QuoteID bigint,
@Status bit
AS
BEGIN
 select *,
 case
  when ProductID = 0
  then
  (
  select Ins_companyName from Insurance_company_master (nolock) as Comp where Comp.Ins_companyId_pk=Descr.FK_InsuranceCompID
  )
  else
  (
  select CompanyName from Insurance_company_master_New (nolock) as Comp where Comp.PK_CompanyID=Descr.FK_InsuranceCompID
  )
  end
  as Ins_companyName
 from All_Risk_Desc_Detail_Header_Master (nolock) as Head
 inner join All_Risk_Desc_Detail_Master (nolock) as Descr on Descr.FK_QuoteID=Head.PK_QuoteID
  where Head.PK_QuoteID=@PK_QuoteID  and  Descr.AllRisk_Status=@Status
END
GO

/* 04 - EXISTING ALLRISK PROCEDURE: SP_Get_All_Risk_Desc_Detail_ForCompare */
IF OBJECT_ID(N'[C358413_imguru].[SP_Get_All_Risk_Desc_Detail_ForCompare]', N'P') IS NULL
    EXEC(N'CREATE PROCEDURE [C358413_imguru].[SP_Get_All_Risk_Desc_Detail_ForCompare] AS RETURN 0;');
GO
ALTER PROCEDURE [C358413_imguru].[SP_Get_All_Risk_Desc_Detail_ForCompare]
@QuoteID bigint,
@Status bit
As
Begin
select *,
case
  when ProductID = 0
  then
  (
  select Ins_companySortName from Insurance_company_master (nolock) as Comp where Comp.Ins_companyId_pk=Descr.FK_InsuranceCompID
  )
  else
  (
  select CompanyShortName from Insurance_company_master_New (nolock) as Comp where Comp.PK_CompanyID=Descr.FK_InsuranceCompID
  )
  end
  as Ins_companySortName
from All_Risk_Desc_Detail_Header_Master (nolock) as Head
 inner join All_Risk_Desc_Detail_Master (nolock) as Descr on Descr.FK_QuoteID=Head.PK_QuoteID
 where Descr.FK_QuoteID=@QuoteID and Descr.AllRisk_Status =@Status
end
GO

/* 04 - EXISTING ALLRISK PROCEDURE: SP_Get_All_Risk_Desc_Detail_Header_Master_ByQuoteID */
IF OBJECT_ID(N'[C358413_imguru].[SP_Get_All_Risk_Desc_Detail_Header_Master_ByQuoteID]', N'P') IS NULL
    EXEC(N'CREATE PROCEDURE [C358413_imguru].[SP_Get_All_Risk_Desc_Detail_Header_Master_ByQuoteID] AS RETURN 0;');
GO
ALTER PROCEDURE [C358413_imguru].[SP_Get_All_Risk_Desc_Detail_Header_Master_ByQuoteID]
@PK_QuoteID bigint,
@Status bit
As
begin

  Select * from  All_Risk_Desc_Detail_Header_Master where PK_QuoteID=@PK_QuoteID and AllRisk_Status=@Status
End
GO

/* 04 - EXISTING ALLRISK PROCEDURE: SP_Get_All_Risk_Desc_Detail_Header_Master_ByQuoteID_QuotationId */
IF OBJECT_ID(N'[C358413_imguru].[SP_Get_All_Risk_Desc_Detail_Header_Master_ByQuoteID_QuotationId]', N'P') IS NULL
    EXEC(N'CREATE PROCEDURE [C358413_imguru].[SP_Get_All_Risk_Desc_Detail_Header_Master_ByQuoteID_QuotationId] AS RETURN 0;');
GO
ALTER PROCEDURE [C358413_imguru].[SP_Get_All_Risk_Desc_Detail_Header_Master_ByQuoteID_QuotationId]
@PK_QuotationId bigint,
@FK_QuoteId bigint,
@Status bit
As
begin

  Select * from  All_Risk_Desc_Detail_Header_Master as Header inner join
  All_Risk_Desc_Detail_Master as Descr on Descr.FK_QuoteID=Header.PK_QuoteID
   where Descr.PK_QuotationId=@PK_QuotationId and FK_QuoteId=@FK_QuoteId and Descr.AllRisk_Status=@Status
End
GO

/* 04 - EXISTING ALLRISK PROCEDURE: SP_Insert_All_Risk_Desc_Detail_Header_Master */
IF OBJECT_ID(N'[C358413_imguru].[SP_Insert_All_Risk_Desc_Detail_Header_Master]', N'P') IS NULL
    EXEC(N'CREATE PROCEDURE [C358413_imguru].[SP_Insert_All_Risk_Desc_Detail_Header_Master] AS RETURN 0;');
GO
ALTER PROCEDURE [C358413_imguru].[SP_Insert_All_Risk_Desc_Detail_Header_Master]
@AllRisk_Cdate datetime,
@AllRisk_ClientType nvarchar(50),
@AllRisk_InsuredName nvarchar(200),
@AllRisk_Dob datetime,
@AllRisk_Address nvarchar(max),
@AllRisk_IntermediatryName nvarchar(max),
@AllRisk_locationAddress nvarchar(max),
@AllRisk_InsurerBusiness nvarchar(400),
@AllRisk_ModifiedDate datetime,
@AllRisk_TypeofPolicy nvarchar(100),
@fk_LoginId bigint,
@AllRisk_Status bit,
@AllRisk_Mobile nvarchar(50),
@AllRisk_EmailID nvarchar(100),
@FK_ClientID bigint,
@FK_GroupID bigint,
@FK_PlantID bigint,
@ProductID int,
@FK_DeptID int,
@FK_ProductID int,
@OtherDetail nvarchar(max),
@FK_LocationID int
As
begin

INSERT INTO All_Risk_Desc_Detail_Header_Master
           (AllRisk_Cdate,
           AllRisk_ClientType,
           AllRisk_InsuredName,
           AllRisk_Dob,
           AllRisk_Address,
           AllRisk_IntermediatryName,
           AllRisk_locationAddress,
           AllRisk_InsurerBusiness,
           AllRisk_ModifiedDate,
           AllRisk_TypeofPolicy,
           fk_LoginId,
           AllRisk_Status,
           AllRisk_Mobile,
           AllRisk_EmailID,
           FK_ClientID,
     FK_GroupID,
        FK_PlantID,
     ProductID,
     FK_DeptID,
     FK_ProductID,
     OtherDetail,
     FK_LocationID)
     VALUES
           (@AllRisk_Cdate,
           @AllRisk_ClientType,
           @AllRisk_InsuredName,
           @AllRisk_Dob,
           @AllRisk_Address,
           @AllRisk_IntermediatryName,
           @AllRisk_locationAddress,
           @AllRisk_InsurerBusiness,
           @AllRisk_ModifiedDate,
           @AllRisk_TypeofPolicy,
           @fk_LoginId,
           @AllRisk_Status,
           @AllRisk_Mobile,
           @AllRisk_EmailID,
           @FK_ClientID,
     @FK_GroupID,
     @FK_PlantID,
     @ProductID,
     @FK_DeptID,
     @FK_ProductID,
     @OtherDetail,
     @FK_LocationID)

      return scope_identity();
End
GO

/* 04 - EXISTING ALLRISK PROCEDURE: SP_Insert_All_Risk_Desc_Detail_Master */
IF OBJECT_ID(N'[C358413_imguru].[SP_Insert_All_Risk_Desc_Detail_Master]', N'P') IS NULL
    EXEC(N'CREATE PROCEDURE [C358413_imguru].[SP_Insert_All_Risk_Desc_Detail_Master] AS RETURN 0;');
GO
ALTER PROCEDURE [C358413_imguru].[SP_Insert_All_Risk_Desc_Detail_Master]
@AllRisk_CDate datetime,
@FK_QuoteId bigint,
@FK_InsuranceCompID bigint,
@AllRisk_InceptionDate datetime,
@AllRisk_ExpDate datetime,
@AllRisk_Occupancy nvarchar(MAX),
@AllRisk_Location nvarchar(MAX),
@AllRisk_SumInsured decimal(18, 6),
@AllRisk_Net_Pre decimal(18, 6),
@AllRisk_STFI_Pre decimal(18, 6),
@AllRisk_EQ_Pre decimal(18, 6),
@AllRisk_Terrorism_Pre decimal(18, 6),
@AllRisk_ERF decimal(18, 6),
@AllRisk_PaidUpCapital decimal(18, 6),
@AllRisk_Turnover decimal(18, 6),
@AllRisk_Total_Pre decimal(18, 6),
@AllRisk_STax_pre decimal(18, 6),
@AllRisk_Premium_Pay decimal(18, 6),
@AllRisk_Status bit,
@Renew_Status bit,
@Renew_Date datetime,
@AllRisk_STaxPercent decimal(18,2),
@FK_LocationID int,
@AllRisk_SubjectMatterInsured nvarchar(MAX) = NULL,
@AllRisk_Coverage nvarchar(MAX) = NULL
AS
BEGIN
 INSERT INTO All_Risk_Desc_Detail_Master
           (AllRisk_CDate,
   FK_QuoteId,
   FK_InsuranceCompID,
   AllRisk_InceptionDate,
   AllRisk_ExpDate,
   AllRisk_Occupancy,
   AllRisk_SubjectMatterInsured,
   AllRisk_Coverage,
   AllRisk_Location,
   AllRisk_SumInsured,
   AllRisk_Net_Pre,
   AllRisk_STFI_Pre,
   AllRisk_EQ_Pre,
   AllRisk_Terrorism_Pre,
   AllRisk_ERF,
   AllRisk_PaidUpCapital,
   AllRisk_Turnover,
   AllRisk_Total_Pre,
   AllRisk_STax_pre,
   AllRisk_Premium_Pay,
   AllRisk_Status,
   Renew_Status,
   Renew_Date,
   AllRisk_STaxPercent,
   FK_LocationID)
     VALUES
           (@AllRisk_CDate,
   @FK_QuoteId,
   @FK_InsuranceCompID,
   @AllRisk_InceptionDate,
   @AllRisk_ExpDate,
   @AllRisk_Occupancy,
   @AllRisk_SubjectMatterInsured,
   @AllRisk_Coverage,
   @AllRisk_Location,
   @AllRisk_SumInsured,
   @AllRisk_Net_Pre,
   @AllRisk_STFI_Pre,
   @AllRisk_EQ_Pre,
   @AllRisk_Terrorism_Pre,
   @AllRisk_ERF,
   @AllRisk_PaidUpCapital,
   @AllRisk_Turnover,
   @AllRisk_Total_Pre,
   @AllRisk_STax_pre,
   @AllRisk_Premium_Pay,
   @AllRisk_Status,
   @Renew_Status,
   @Renew_Date,
   @AllRisk_STaxPercent,
   @FK_LocationID)

      return scope_identity();
END


GO

/* 04 - EXISTING ALLRISK PROCEDURE: SP_Renewed_All_Risk_Quotation */
IF OBJECT_ID(N'[C358413_imguru].[SP_Renewed_All_Risk_Quotation]', N'P') IS NULL
    EXEC(N'CREATE PROCEDURE [C358413_imguru].[SP_Renewed_All_Risk_Quotation] AS RETURN 0;');
GO
ALTER PROCEDURE [C358413_imguru].[SP_Renewed_All_Risk_Quotation]
@QuotationId bigint,
@QuoteId bigint,
@Renew_Date datetime
As
Begin
 Update All_Risk_Desc_Detail_Master set
 Renew_Date=@Renew_Date,
 Renew_Status=1
 where PK_QuotationId=@QuotationId and FK_QuoteId=@QuoteId
End
GO

/* 04 - EXISTING ALLRISK PROCEDURE: SP_Update_All_Risk_Desc_Detail_Header_Master */
IF OBJECT_ID(N'[C358413_imguru].[SP_Update_All_Risk_Desc_Detail_Header_Master]', N'P') IS NULL
    EXEC(N'CREATE PROCEDURE [C358413_imguru].[SP_Update_All_Risk_Desc_Detail_Header_Master] AS RETURN 0;');
GO
ALTER PROCEDURE [C358413_imguru].[SP_Update_All_Risk_Desc_Detail_Header_Master]
@PK_QuoteID bigint,
@AllRisk_Cdate datetime,
@AllRisk_ClientType nvarchar(50),
@AllRisk_InsuredName nvarchar(200),
@AllRisk_Dob datetime,
@AllRisk_Address nvarchar(max),
@AllRisk_IntermediatryName nvarchar(max),
@AllRisk_locationAddress nvarchar(max),
@AllRisk_InsurerBusiness nvarchar(400),
@AllRisk_ModifiedDate datetime,
@AllRisk_TypeofPolicy nvarchar(100),
@fk_LoginId bigint,
@AllRisk_Status bit,
@AllRisk_Mobile nvarchar(50),
@AllRisk_EmailID nvarchar(100),
@FK_ClientID bigint,
@FK_GroupID bigint,
@FK_PlantID bigint,
@ProductID int,
@FK_DeptID int,
@FK_ProductID int,
@OtherDetail nvarchar(max)
As
begin

          update All_Risk_Desc_Detail_Header_Master set
           AllRisk_Cdate=@AllRisk_Cdate,
           AllRisk_ClientType=@AllRisk_ClientType,
           AllRisk_InsuredName=@AllRisk_InsuredName,
           AllRisk_Dob=@AllRisk_Dob,
           AllRisk_Address=@AllRisk_Address,
           AllRisk_IntermediatryName=@AllRisk_IntermediatryName,
           AllRisk_locationAddress=@AllRisk_locationAddress,
           AllRisk_InsurerBusiness=@AllRisk_InsurerBusiness,
           AllRisk_ModifiedDate=@AllRisk_ModifiedDate,
           AllRisk_TypeofPolicy=@AllRisk_TypeofPolicy,
           fk_LoginId=@fk_LoginId,
           AllRisk_Status=@AllRisk_Status,
           AllRisk_Mobile=@AllRisk_Mobile,
           AllRisk_EmailID=@AllRisk_EmailID,
           FK_ClientID=@FK_ClientID,
     FK_GroupID=@FK_GroupID,
     FK_PlantID=@FK_PlantID,
     ProductID=@ProductID,
     FK_DeptID=@FK_DeptID,
     FK_ProductID=@FK_ProductID,
     OtherDetail=@OtherDetail
           where  PK_QuoteID=@PK_QuoteID
End
GO

/* 04 - EXISTING ALLRISK PROCEDURE: SP_Update_All_Risk_Desc_Detail_Master */
IF OBJECT_ID(N'[C358413_imguru].[SP_Update_All_Risk_Desc_Detail_Master]', N'P') IS NULL
    EXEC(N'CREATE PROCEDURE [C358413_imguru].[SP_Update_All_Risk_Desc_Detail_Master] AS RETURN 0;');
GO
ALTER PROCEDURE [C358413_imguru].[SP_Update_All_Risk_Desc_Detail_Master]
@PK_QuotationId bigint,
@AllRisk_CDate datetime,
@FK_QuoteId bigint,
@FK_InsuranceCompID bigint,
@AllRisk_InceptionDate datetime,
@AllRisk_ExpDate datetime,
@AllRisk_Occupancy nvarchar(MAX),
@AllRisk_Location nvarchar(MAX),
@AllRisk_SumInsured decimal(18, 6),
@AllRisk_Net_Pre decimal(18, 6),
@AllRisk_STFI_Pre decimal(18, 6),
@AllRisk_EQ_Pre decimal(18, 6),
@AllRisk_Terrorism_Pre decimal(18, 6),
@AllRisk_ERF decimal(18, 6),
@AllRisk_PaidUpCapital decimal(18, 6),
@AllRisk_Turnover decimal(18, 6),
@AllRisk_Total_Pre decimal(18, 6),
@AllRisk_STax_pre decimal(18, 6),
@AllRisk_Premium_Pay decimal(18, 6),
@AllRisk_Status bit,
@AllRisk_STaxPercent decimal(18,2),
@Generate_Slip_Status nvarchar(10),
@AllRisk_SubjectMatterInsured nvarchar(MAX) = NULL,
@AllRisk_Coverage nvarchar(MAX) = NULL
AS
BEGIN
 Update All_Risk_Desc_Detail_Master set
            AllRisk_CDate=@AllRisk_CDate,
   FK_QuoteId=@FK_QuoteId,
   FK_InsuranceCompID=@FK_InsuranceCompID,
   AllRisk_InceptionDate=@AllRisk_InceptionDate,
   AllRisk_ExpDate=@AllRisk_ExpDate,
   AllRisk_Occupancy=@AllRisk_Occupancy,
   AllRisk_SubjectMatterInsured=@AllRisk_SubjectMatterInsured,
   AllRisk_Coverage=@AllRisk_Coverage,
   AllRisk_Location=@AllRisk_Location,
   AllRisk_SumInsured=@AllRisk_SumInsured,
   AllRisk_Net_Pre=@AllRisk_Net_Pre,
   AllRisk_STFI_Pre=@AllRisk_STFI_Pre,
   AllRisk_EQ_Pre=@AllRisk_EQ_Pre,
   AllRisk_Terrorism_Pre=@AllRisk_Terrorism_Pre,
   AllRisk_ERF=@AllRisk_ERF,
   AllRisk_PaidUpCapital=@AllRisk_PaidUpCapital,
   AllRisk_Turnover=@AllRisk_Turnover,
   AllRisk_Total_Pre=@AllRisk_Total_Pre,
   AllRisk_STax_pre=@AllRisk_STax_pre,
   AllRisk_Premium_Pay=@AllRisk_Premium_Pay,
   AllRisk_Status=@AllRisk_Status,
   AllRisk_STaxPercent=@AllRisk_STaxPercent,
   Generate_Slip_Status=@Generate_Slip_Status
   where PK_QuotationId=@PK_QuotationId
END


GO

/* 05 - ALTER EXISTING PROCEDURE: include quote number in list results. */
IF OBJECT_ID(N'[C358413_imguru].[SP_Get_All_Risk_Desc_Detail_Header_Master]', N'P') IS NULL
    EXEC(N'CREATE PROCEDURE [C358413_imguru].[SP_Get_All_Risk_Desc_Detail_Header_Master] AS RETURN 0;');
GO
ALTER PROCEDURE [C358413_imguru].[SP_Get_All_Risk_Desc_Detail_Header_Master]
@PK_Loginid BIGINT,
@LoginType int,
@Status bit,
@StartRow int,
@EndRow int,
@LocationID int
As
Begin
    IF @LocationID < 0
        THROW 51000, 'LocationID must be zero or a valid location ID.', 1;

    IF @LocationID = 0 AND @LoginType <> 1
        THROW 51001, 'All-location access requires an administrator login type.', 1;

------------------------ All Location Data ------------------------
if(@LocationID = 0)
begin
 if(@LoginType != 1)
  begin
    ;WITH CTE
  AS
  (
  Select Pk_loginid,login_FirstName,login_usertype,login_usertypename,FK_underAccID
  from User_Login_master as Logi
  where PK_Loginid=@PK_Loginid

  UNION ALL

  Select Logi.Pk_loginid,Logi.login_FirstName,Logi.login_usertype,Logi.login_usertypename,
  Logi.FK_underAccID
  from User_Login_master as Logi
  inner Join CTE C ON C.Pk_loginid = Logi.FK_underAccID
  )
  select * from
  (
   select distinct Dense_Rank() OVER (ORDER BY pm.AllRisk_Cdate DESC) AS Row,
   (dense_rank() over (partition by '1' order by pm.AllRisk_Cdate DESC)
    + dense_rank() over (partition by '1' order by pm.AllRisk_Cdate ASC)- 1) as TotalRow,
   pm.PK_QuoteId,pm.AllRisk_QuoteNumber,pm.AllRisk_Cdate,pm.AllRisk_InsuredName,AllRisk_Premium_Pay,Generate_Slip_Status,ProductID,Psm.ps_Cdate,Psm.ps_isTransfer,Psm.ps_isPrint,
   CTE.Pk_loginid,CTE.login_FirstName,CTE.login_usertype,CTE.login_usertypename,
   CTE.FK_underAccID from CTE
   left join All_Risk_Desc_Detail_Header_Master (nolock) pm on CTE.PK_LoginID=pm.fk_loginid
   left join All_Risk_Desc_Detail_Master (nolock) as Descr on Descr.FK_QuoteID=pm.PK_QuoteID
   OUTER APPLY (
    SELECT TOP 1 psid, ps_Cdate, ps_isTransfer,ps_isPrint
    FROM PlacementSlip_master WITH (NOLOCK)
    WHERE fk_quotationId = Descr.PK_QuotationId
    ORDER BY ps_Cdate DESC
) Psm
   where pm.AllRisk_Status=@Status and Descr.AllRisk_Status=@Status
  )  as Tbl where Row between @StartRow and @EndRow
  order by AllRisk_Cdate DESC
  end
 if(@LoginType = 1)
  begin
    ;WITH CTE
  AS
  (
  Select Pk_loginid,login_FirstName,login_usertype,login_usertypename,FK_underAccID
  from User_Login_master as Logi

  UNION ALL

  Select Logi.Pk_loginid,Logi.login_FirstName,Logi.login_usertype,Logi.login_usertypename,
  Logi.FK_underAccID
  from User_Login_master as Logi
  inner Join CTE C ON C.Pk_loginid = Logi.FK_underAccID
  )
  select * from
  (
     select distinct Dense_Rank() OVER (ORDER BY pm.AllRisk_Cdate DESC) AS Row,
   (dense_rank() over (partition by '1' order by pm.AllRisk_Cdate DESC)
    + dense_rank() over (partition by '1' order by pm.AllRisk_Cdate ASC)- 1) as TotalRow,
   pm.PK_QuoteId,pm.AllRisk_QuoteNumber,pm.AllRisk_Cdate,pm.AllRisk_InsuredName,AllRisk_Premium_Pay,Generate_Slip_Status,ProductID,Psm.ps_Cdate,Psm.ps_isTransfer,Psm.ps_isPrint,
   CTE.Pk_loginid,CTE.login_FirstName,CTE.login_usertype,CTE.login_usertypename,
   CTE.FK_underAccID from CTE
   left join All_Risk_Desc_Detail_Header_Master (nolock) pm on CTE.PK_LoginID=pm.fk_loginid
   left join All_Risk_Desc_Detail_Master (nolock) as Descr on Descr.FK_QuoteID=pm.PK_QuoteID
   OUTER APPLY (
    SELECT TOP 1 psid, ps_Cdate, ps_isTransfer,ps_isPrint
    FROM PlacementSlip_master WITH (NOLOCK)
    WHERE fk_quotationId = Descr.PK_QuotationId
    ORDER BY ps_Cdate DESC
) Psm
   where pm.AllRisk_Status=@Status and Descr.AllRisk_Status=@Status
  )  as Tbl where Row between @StartRow and @EndRow
  order by AllRisk_Cdate DESC
  end
end
------------------------ Location Wise Data ------------------------
else if(@LocationID != 0)
begin
 if(@LoginType != 1)
  begin
    ;WITH CTE
  AS
  (
  Select Pk_loginid,login_FirstName,login_usertype,login_usertypename,FK_underAccID
  from User_Login_master as Logi
  where PK_Loginid=@PK_Loginid

  UNION ALL

  Select Logi.Pk_loginid,Logi.login_FirstName,Logi.login_usertype,Logi.login_usertypename,
  Logi.FK_underAccID
  from User_Login_master as Logi
  inner Join CTE C ON C.Pk_loginid = Logi.FK_underAccID
  )
  select * from
  (
  select distinct Dense_Rank() OVER (ORDER BY pm.AllRisk_Cdate DESC) AS Row,
   (dense_rank() over (partition by '1' order by pm.AllRisk_Cdate DESC)
    + dense_rank() over (partition by '1' order by pm.AllRisk_Cdate ASC)- 1) as TotalRow,
   pm.PK_QuoteId,pm.AllRisk_QuoteNumber,pm.AllRisk_Cdate,pm.AllRisk_InsuredName,AllRisk_Premium_Pay,Generate_Slip_Status,ProductID,Psm.ps_Cdate,Psm.ps_isTransfer,Psm.ps_isPrint,
   CTE.Pk_loginid,CTE.login_FirstName,CTE.login_usertype,CTE.login_usertypename,
   CTE.FK_underAccID from CTE
   left join All_Risk_Desc_Detail_Header_Master (nolock) pm on CTE.PK_LoginID=pm.fk_loginid
   left join All_Risk_Desc_Detail_Master (nolock) as Descr on Descr.FK_QuoteID=pm.PK_QuoteID
  OUTER APPLY (
    SELECT TOP 1 psid, ps_Cdate, ps_isTransfer,ps_isPrint
    FROM PlacementSlip_master WITH (NOLOCK)
    WHERE fk_quotationId = Descr.PK_QuotationId
    ORDER BY ps_Cdate DESC
) Psm
   where pm.AllRisk_Status=@Status and Descr.AllRisk_Status=@Status and Descr.FK_LocationID=@LocationID
  )  as Tbl where Row between @StartRow and @EndRow
  order by AllRisk_Cdate DESC
  end
 if(@LoginType = 1)
  begin
    ;WITH CTE
  AS
  (
 Select Pk_loginid,login_FirstName,login_usertype,login_usertypename,FK_underAccID
  from User_Login_master as Logi

  UNION ALL

  Select Logi.Pk_loginid,Logi.login_FirstName,Logi.login_usertype,Logi.login_usertypename,
  Logi.FK_underAccID
  from User_Login_master as Logi
  inner Join CTE C ON C.Pk_loginid = Logi.FK_underAccID
  )
  select * from
  (
   select distinct Dense_Rank() OVER (ORDER BY pm.AllRisk_Cdate DESC) AS Row,
   (dense_rank() over (partition by '1' order by pm.AllRisk_Cdate DESC)
    + dense_rank() over (partition by '1' order by pm.AllRisk_Cdate ASC)- 1) as TotalRow,
   pm.PK_QuoteId,pm.AllRisk_QuoteNumber,pm.AllRisk_Cdate,pm.AllRisk_InsuredName,Generate_Slip_Status,AllRisk_Premium_Pay,ProductID,Psm.ps_Cdate,Psm.ps_isTransfer,Psm.ps_isPrint,
   CTE.Pk_loginid,CTE.login_FirstName,CTE.login_usertype,CTE.login_usertypename,
   CTE.FK_underAccID from CTE
   left join All_Risk_Desc_Detail_Header_Master (nolock) pm on CTE.PK_LoginID=pm.fk_loginid
   left join All_Risk_Desc_Detail_Master (nolock) as Descr on Descr.FK_QuoteID=pm.PK_QuoteID
  OUTER APPLY (
    SELECT TOP 1 psid, ps_Cdate, ps_isTransfer,ps_isPrint
    FROM PlacementSlip_master WITH (NOLOCK)
    WHERE fk_quotationId = Descr.PK_QuotationId
    ORDER BY ps_Cdate DESC
) Psm
   where pm.AllRisk_Status=@Status and Descr.AllRisk_Status=@Status and Descr.FK_LocationID=@LocationID
  )  as Tbl where Row between @StartRow and @EndRow
  order by AllRisk_Cdate DESC
  end
end
END

SET ANSI_NULLS ON
GO

/* 06 - EXISTING SHARED LOOKUP PROCEDURES USED BY ALLRISK.
   These shared procedures are included from the inspected database baseline.
   Review cross-product impact and deployment permissions before executing.
*/
/* Existing shared lookup procedure: SP_Get_Dept_Product_Master_New */
IF OBJECT_ID(N'[C358413_imguru].[SP_Get_Dept_Product_Master_New]', N'P') IS NULL
    EXEC(N'CREATE PROCEDURE [C358413_imguru].[SP_Get_Dept_Product_Master_New] AS RETURN 0;');
GO
ALTER PROCEDURE [C358413_imguru].[SP_Get_Dept_Product_Master_New]
AS
BEGIN
      Select * from Dept_Product_Master (nolock) as DPT
      inner join Department_Master (nolock) as DP on DP.img_DeptID=DPT.img_DeptID_FK
      where DPT.img_Status=1 and DP.img_Status=1
END
GO

/* Existing shared lookup procedure: SP_Get_ServiceTax_master */
IF OBJECT_ID(N'[C358413_imguru].[SP_Get_ServiceTax_master]', N'P') IS NULL
    EXEC(N'CREATE PROCEDURE [C358413_imguru].[SP_Get_ServiceTax_master] AS RETURN 0;');
GO
ALTER PROCEDURE [C358413_imguru].[SP_Get_ServiceTax_master]
AS
begin
     Select * from ServiceTax_master
END
GO