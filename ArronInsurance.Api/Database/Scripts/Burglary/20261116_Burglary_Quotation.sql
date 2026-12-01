/*
    Burglary calculation API persistence.
    Creates the legacy-compatible header/calculation tables, clause lookup, API-used
    procedures, and three child tables for selected companies and structured locations.
    Existing tables and rows are preserved; the script adds missing columns/objects only.

    This script is additive and idempotent. It does not alter shared procedures,
    PL/AllRisk, Marine, compatibility settings, or remove any existing objects.
    A previous parallel-schema deployment may remain in the database unused; this
    script intentionally does not drop those objects.
*/
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;

IF SCHEMA_ID(N'C358413_imguru') IS NULL
    EXEC(N'CREATE SCHEMA [C358413_imguru]');
GO

BEGIN TRY
    BEGIN TRANSACTION;

    IF OBJECT_ID(N'[C358413_imguru].[Burglary_Risk_Desc_Header_Master]', N'U') IS NULL
    BEGIN
        CREATE TABLE [C358413_imguru].[Burglary_Risk_Desc_Header_Master]
        (
            [PK_QuoteId] BIGINT IDENTITY(1,1) NOT NULL,
            [Burglary_Cdate] DATETIME NOT NULL,
            [Burglary_InsuredName] NVARCHAR(200) NOT NULL,
            [Burglary_Dob] DATETIME NOT NULL,
            [Burglary_Address] NVARCHAR(MAX) NOT NULL,
            [Burglary_IntermediatryName] NVARCHAR(MAX) NOT NULL,
            [Burglary_locationAddress] NVARCHAR(MAX) NOT NULL,
            [Burglary_InsurerBusiness] NVARCHAR(400) NOT NULL,
            [Burglary_ModifiedDate] DATETIME NOT NULL,
            [fk_LoginId] BIGINT NOT NULL,
            [Burglary_Status] BIT NOT NULL,
            [Burglary_clientType] NVARCHAR(50) NULL,
            [Burglary_Mobile] NVARCHAR(50) NULL,
            [Burglary_EmailID] NVARCHAR(100) NULL,
            [FK_ClientID] BIGINT NULL,
            [FK_GroupID] BIGINT NULL,
            [FK_PlantID] BIGINT NULL,
            [ProductID] INT NULL,
            [OtherDetail] NVARCHAR(MAX) NULL,
            [FK_LocationID] INT NULL,
            CONSTRAINT [PK_Burglary_Risk_Desc_Header_Master]
                PRIMARY KEY CLUSTERED ([PK_QuoteId])
        );
    END;

    IF OBJECT_ID(N'[C358413_imguru].[Burglary_Risk_Desc_Calc_Master]', N'U') IS NULL
    BEGIN
        CREATE TABLE [C358413_imguru].[Burglary_Risk_Desc_Calc_Master]
        (
            [PK_QuotationId] BIGINT IDENTITY(1,1) NOT NULL,
            [Burglary_CDate] DATETIME NOT NULL,
            [FK_QuoteId] BIGINT NOT NULL,
            [FK_InsuranceCompID] BIGINT NOT NULL,
            [Burglary_InceptionDate] DATETIME NOT NULL,
            [Burglary_ExpDate] DATETIME NOT NULL,
            [Burglary_Occpation] NVARCHAR(MAX) NOT NULL,
            [Burglary_Location] NVARCHAR(MAX) NOT NULL,
            [Burglary_SumInsured] DECIMAL(18,6) NOT NULL,
            [Burglary_Rate] DECIMAL(18,6) NOT NULL,
            [Burglary_TotalPremium] DECIMAL(18,6) NOT NULL,
            [Burglary_STax] DECIMAL(18,6) NOT NULL,
            [Burglary_STax_Premium] DECIMAL(18,6) NOT NULL,
            [Burglary_Premium_Pay] DECIMAL(18,6) NOT NULL,
            [Burglary_Status] BIT NOT NULL,
            [Burglary_Floter_Rate] DECIMAL(18,6) NULL,
            [Burglary_Floter_Premium] DECIMAL(18,6) NULL,
            [Burglary_Gross_Premium] DECIMAL(18,6) NULL,
            [Burglary_LocationFile] NVARCHAR(200) NULL,
            [Burglary_SI_Title] NVARCHAR(500) NULL,
            [Renew_Status] BIT NULL,
            [Renew_Date] DATETIME NULL,
            [FK_LocationID] INT NULL,
            [Generate_Slip_Status] NVARCHAR(10) NULL,
            [Burglary_Clauses] NVARCHAR(MAX) NULL,
            [Burglary_PreviosPolicy] NVARCHAR(MAX) NULL,
            [Burglary_ShortPeriodInsur] BIGINT NULL,
            [Burglary_LocationInsured] NVARCHAR(MAX) NULL,
            [Burglary_OccupancyID] BIGINT NULL,
            [Burglary_OccupancyDetails] NVARCHAR(MAX) NULL,
            [Burglary_OccupancyRate] DECIMAL(18,0) NULL CONSTRAINT [DF_Burglary_Risk_Calc_OccupancyRate] DEFAULT (0),
            [Burglary_Other_One] NVARCHAR(MAX) NULL,
            [Burglary_Other_Two] NVARCHAR(MAX) NULL,
            [Burglary_PMAmount] DECIMAL(18,0) NULL CONSTRAINT [DF_Burglary_Risk_Calc_PMAmount] DEFAULT (0),
            [Burglary_StockAmount] DECIMAL(18,0) NULL CONSTRAINT [DF_Burglary_Risk_Calc_StockAmount] DEFAULT (0),
            [Burglary_ContentsAmount] DECIMAL(18,0) NULL CONSTRAINT [DF_Burglary_Risk_Calc_ContentsAmount] DEFAULT (0),
            [Burglary_OtherOneAmount] DECIMAL(18,0) NULL CONSTRAINT [DF_Burglary_Risk_Calc_OtherOneAmount] DEFAULT (0),
            [Burglary_OtherTwoAmount] DECIMAL(18,0) NULL CONSTRAINT [DF_Burglary_Risk_Calc_OtherTwoAmount] DEFAULT (0),
            [Burglary_Excess_Deductible] NVARCHAR(MAX) NULL,
            [Burglary_ExcessDeductible_Details] NVARCHAR(MAX) NULL,
            [Burglary_PlantAndMachinery_Desc] NVARCHAR(MAX) NULL,
            [Burglary_Stock_Desc] NVARCHAR(MAX) NULL,
            [Burglary_Content_Desc] NVARCHAR(MAX) NULL,
            [Burglary_OtherContentOne_Desc] NVARCHAR(MAX) NULL,
            [Burglary_OtherContentTwo_Desc] NVARCHAR(MAX) NULL,
            [Burglary_ClauseValue] NVARCHAR(MAX) NULL,
            [Burglary_Hypothication] NVARCHAR(MAX) NULL,
            CONSTRAINT [PK_Burglary_Risk_Desc_Calc_Master]
                PRIMARY KEY CLUSTERED ([PK_QuotationId])
        );
    END;

    IF OBJECT_ID(N'[C358413_imguru].[Burglary_Clauses_master]', N'U') IS NULL
    BEGIN
        CREATE TABLE [C358413_imguru].[Burglary_Clauses_master]
        (
            [Burglary_ClauseId] INT IDENTITY(1,1) NOT NULL,
            [Burglary_Cdate] DATETIME NOT NULL,
            [Burglary_AddonId] BIGINT NOT NULL,
            [Burglary_ClauseName] NVARCHAR(MAX) NOT NULL,
            [Burglary_Status] BIT NOT NULL,
            CONSTRAINT [PK_Burglary_Clauses_master]
                PRIMARY KEY CLUSTERED ([Burglary_ClauseId])
        );
    END;

    INSERT INTO [C358413_imguru].[Burglary_Clauses_master]
        ([Burglary_Cdate], [Burglary_AddonId], [Burglary_ClauseName], [Burglary_Status])
    SELECT GETUTCDATE(), 0, Required.[ClauseName], 1
    FROM (VALUES
        (N'First Loss Basis @25%'),
        (N'First Loss Basis @50%'),
        (N'Theft Cover'),
        (N'RSMD Cover'),
        (N'Larceny'),
        (N'Robbery Cover'),
        (N'Local/Public Authorities Clause'),
        (N'Designation of Property Clause'),
        (N'Held In Trust Clause'),
        (N'Agreed Bank Clause'),
        (N'Floater Cover'),
        (N'Declaration Clause')
    ) AS Required(ClauseName)
    WHERE NOT EXISTS
    (
        SELECT 1
        FROM [C358413_imguru].[Burglary_Clauses_master] Existing
        WHERE Existing.[Burglary_AddonId] = 0
          AND Existing.[Burglary_ClauseName] = Required.[ClauseName]
          AND Existing.[Burglary_Status] = 1
    );

    IF COL_LENGTH(N'C358413_imguru.Burglary_Risk_Desc_Header_Master', N'Burglary_ListedEntityId') IS NULL
        ALTER TABLE [C358413_imguru].[Burglary_Risk_Desc_Header_Master]
            ADD [Burglary_ListedEntityId] INT NULL;
    IF COL_LENGTH(N'C358413_imguru.Burglary_Risk_Desc_Header_Master', N'Burglary_ListedEntityName') IS NULL
        ALTER TABLE [C358413_imguru].[Burglary_Risk_Desc_Header_Master]
            ADD [Burglary_ListedEntityName] NVARCHAR(200) NULL;
    IF COL_LENGTH(N'C358413_imguru.Burglary_Risk_Desc_Header_Master', N'Burglary_QuoteNumber') IS NULL
        ALTER TABLE [C358413_imguru].[Burglary_Risk_Desc_Header_Master]
            ADD [Burglary_QuoteNumber] NVARCHAR(100) COLLATE SQL_Latin1_General_CP1_CI_AS NULL;

    EXEC sys.sp_executesql N'
        UPDATE [C358413_imguru].[Burglary_Risk_Desc_Header_Master]
        SET [Burglary_QuoteNumber] = CONCAT(N''BRG-'', CONVERT(NVARCHAR(30), [PK_QuoteId]))
        WHERE [Burglary_QuoteNumber] IS NULL
           OR LEN(LTRIM(RTRIM([Burglary_QuoteNumber]))) = 0;';

    IF NOT EXISTS
    (
        SELECT 1 FROM sys.check_constraints
        WHERE parent_object_id = OBJECT_ID(N'[C358413_imguru].[Burglary_Risk_Desc_Header_Master]')
          AND name = N'CK_Burglary_Header_QuoteNumber_NotBlank'
    )
        EXEC(N'ALTER TABLE [C358413_imguru].[Burglary_Risk_Desc_Header_Master]
            ADD CONSTRAINT [CK_Burglary_Header_QuoteNumber_NotBlank]
                CHECK ([Burglary_QuoteNumber] IS NULL OR LEN(LTRIM(RTRIM([Burglary_QuoteNumber]))) > 0)');

    IF NOT EXISTS
    (
        SELECT 1 FROM sys.indexes
        WHERE name = N'UX_Burglary_Header_QuoteNumber'
          AND object_id = OBJECT_ID(N'[C358413_imguru].[Burglary_Risk_Desc_Header_Master]')
    )
        EXEC(N'CREATE UNIQUE INDEX [UX_Burglary_Header_QuoteNumber]
            ON [C358413_imguru].[Burglary_Risk_Desc_Header_Master] ([Burglary_QuoteNumber])
            WHERE [Burglary_QuoteNumber] IS NOT NULL');

    IF COL_LENGTH(N'C358413_imguru.Burglary_Risk_Desc_Calc_Master', N'Burglary_PolicyNumber') IS NULL
        ALTER TABLE [C358413_imguru].[Burglary_Risk_Desc_Calc_Master]
            ADD [Burglary_PolicyNumber] NVARCHAR(200) NOT NULL
                CONSTRAINT [DF_Burglary_Risk_Calc_PolicyNumber] DEFAULT (N'');
    IF COL_LENGTH(N'C358413_imguru.Burglary_Risk_Desc_Calc_Master', N'Burglary_InsuranceCompanyName') IS NULL
        ALTER TABLE [C358413_imguru].[Burglary_Risk_Desc_Calc_Master]
            ADD [Burglary_InsuranceCompanyName] NVARCHAR(200) NOT NULL
                CONSTRAINT [DF_Burglary_Risk_Calc_InsuranceCompanyName] DEFAULT (N'');
    IF COL_LENGTH(N'C358413_imguru.Burglary_Risk_Desc_Calc_Master', N'Burglary_Notes') IS NULL
        ALTER TABLE [C358413_imguru].[Burglary_Risk_Desc_Calc_Master]
            ADD [Burglary_Notes] NVARCHAR(4000) NOT NULL
                CONSTRAINT [DF_Burglary_Risk_Calc_Notes] DEFAULT (N'');
    IF COL_LENGTH(N'C358413_imguru.Burglary_Risk_Desc_Calc_Master', N'Burglary_NormalExcessEnabled') IS NULL
        ALTER TABLE [C358413_imguru].[Burglary_Risk_Desc_Calc_Master]
            ADD [Burglary_NormalExcessEnabled] BIT NOT NULL
                CONSTRAINT [DF_Burglary_Risk_Calc_NormalExcessEnabled] DEFAULT (0);
    IF COL_LENGTH(N'C358413_imguru.Burglary_Risk_Desc_Calc_Master', N'Burglary_NormalExcess') IS NULL
        ALTER TABLE [C358413_imguru].[Burglary_Risk_Desc_Calc_Master]
            ADD [Burglary_NormalExcess] NVARCHAR(2000) NOT NULL
                CONSTRAINT [DF_Burglary_Risk_Calc_NormalExcess] DEFAULT (N'');
    IF COL_LENGTH(N'C358413_imguru.Burglary_Risk_Desc_Calc_Master', N'Burglary_TheftExcessEnabled') IS NULL
        ALTER TABLE [C358413_imguru].[Burglary_Risk_Desc_Calc_Master]
            ADD [Burglary_TheftExcessEnabled] BIT NOT NULL
                CONSTRAINT [DF_Burglary_Risk_Calc_TheftExcessEnabled] DEFAULT (0);
    IF COL_LENGTH(N'C358413_imguru.Burglary_Risk_Desc_Calc_Master', N'Burglary_TheftExcess') IS NULL
        ALTER TABLE [C358413_imguru].[Burglary_Risk_Desc_Calc_Master]
            ADD [Burglary_TheftExcess] NVARCHAR(2000) NOT NULL
                CONSTRAINT [DF_Burglary_Risk_Calc_TheftExcess] DEFAULT (N'');
    IF COL_LENGTH(N'C358413_imguru.Burglary_Risk_Desc_Calc_Master', N'Burglary_LocationFileName') IS NULL
        ALTER TABLE [C358413_imguru].[Burglary_Risk_Desc_Calc_Master]
            ADD [Burglary_LocationFileName] NVARCHAR(255) NULL;
    IF COL_LENGTH(N'C358413_imguru.Burglary_Risk_Desc_Calc_Master', N'Burglary_LocationStorageName') IS NULL
        ALTER TABLE [C358413_imguru].[Burglary_Risk_Desc_Calc_Master]
            ADD [Burglary_LocationStorageName] NVARCHAR(200) NULL;
    IF COL_LENGTH(N'C358413_imguru.Burglary_Risk_Desc_Calc_Master', N'Burglary_LocationFileLength') IS NULL
        ALTER TABLE [C358413_imguru].[Burglary_Risk_Desc_Calc_Master]
            ADD [Burglary_LocationFileLength] BIGINT NULL;

    IF OBJECT_ID(N'[C358413_imguru].[Burglary_LegacyQuoteCompany]', N'U') IS NULL
    BEGIN
        CREATE TABLE [C358413_imguru].[Burglary_LegacyQuoteCompany]
        (
            [Burglary_QuoteCompanyId] BIGINT IDENTITY(1,1) NOT NULL,
            [Burglary_QuoteId] BIGINT NOT NULL,
            [Burglary_QuotationId] BIGINT NOT NULL,
            [Burglary_CompanyId] BIGINT NOT NULL,
            [Burglary_EntityName] NVARCHAR(200) NOT NULL,
            [Burglary_CoCode] NVARCHAR(100) NOT NULL,
            [Burglary_SortOrder] INT NOT NULL,
            CONSTRAINT [PK_Burglary_LegacyQuoteCompany]
                PRIMARY KEY CLUSTERED ([Burglary_QuoteCompanyId]),
            CONSTRAINT [FK_Burglary_LegacyQuoteCompany_Header]
                FOREIGN KEY ([Burglary_QuoteId])
                REFERENCES [C358413_imguru].[Burglary_Risk_Desc_Header_Master] ([PK_QuoteId]),
            CONSTRAINT [FK_Burglary_LegacyQuoteCompany_Calc]
                FOREIGN KEY ([Burglary_QuotationId])
                REFERENCES [C358413_imguru].[Burglary_Risk_Desc_Calc_Master] ([PK_QuotationId]),
            CONSTRAINT [UQ_Burglary_LegacyQuoteCompany_QuoteCalcCompany]
                UNIQUE ([Burglary_QuoteId], [Burglary_QuotationId], [Burglary_CompanyId])
        );
    END;

    IF COL_LENGTH(N'C358413_imguru.Burglary_LegacyQuoteCompany', N'Burglary_QuotationId') IS NULL
    BEGIN
        IF EXISTS (SELECT 1 FROM [C358413_imguru].[Burglary_LegacyQuoteCompany])
            THROW 51012, 'Cannot scope existing Burglary company rows to a calculation without a verified mapping.', 1;
        ALTER TABLE [C358413_imguru].[Burglary_LegacyQuoteCompany]
            ADD [Burglary_QuotationId] BIGINT NOT NULL;
    END;

    IF EXISTS
    (
        SELECT 1
        FROM sys.foreign_keys FK
        WHERE FK.parent_object_id = OBJECT_ID(N'[C358413_imguru].[Burglary_LegacyLocation]')
          AND FK.name = N'FK_Burglary_LegacyLocation_Company'
          AND (SELECT COUNT(*) FROM sys.foreign_key_columns FKC WHERE FKC.constraint_object_id = FK.object_id) <> 3
    )
        ALTER TABLE [C358413_imguru].[Burglary_LegacyLocation]
            DROP CONSTRAINT [FK_Burglary_LegacyLocation_Company];

    IF EXISTS
    (
        SELECT 1 FROM sys.key_constraints
        WHERE parent_object_id = OBJECT_ID(N'[C358413_imguru].[Burglary_LegacyQuoteCompany]')
          AND name = N'UQ_Burglary_LegacyQuoteCompany_QuoteCompany'
    )
        ALTER TABLE [C358413_imguru].[Burglary_LegacyQuoteCompany]
            DROP CONSTRAINT [UQ_Burglary_LegacyQuoteCompany_QuoteCompany];

    IF NOT EXISTS
    (
        SELECT 1 FROM sys.foreign_keys
        WHERE parent_object_id = OBJECT_ID(N'[C358413_imguru].[Burglary_LegacyQuoteCompany]')
          AND name = N'FK_Burglary_LegacyQuoteCompany_Calc'
    )
        ALTER TABLE [C358413_imguru].[Burglary_LegacyQuoteCompany]
            ADD CONSTRAINT [FK_Burglary_LegacyQuoteCompany_Calc]
                FOREIGN KEY ([Burglary_QuotationId])
                REFERENCES [C358413_imguru].[Burglary_Risk_Desc_Calc_Master] ([PK_QuotationId]);

    IF NOT EXISTS
    (
        SELECT 1 FROM sys.key_constraints
        WHERE parent_object_id = OBJECT_ID(N'[C358413_imguru].[Burglary_LegacyQuoteCompany]')
          AND name = N'UQ_Burglary_LegacyQuoteCompany_QuoteCalcCompany'
    )
        ALTER TABLE [C358413_imguru].[Burglary_LegacyQuoteCompany]
            ADD CONSTRAINT [UQ_Burglary_LegacyQuoteCompany_QuoteCalcCompany]
                UNIQUE ([Burglary_QuoteId], [Burglary_QuotationId], [Burglary_CompanyId]);

    IF OBJECT_ID(N'[C358413_imguru].[Burglary_LegacyLocation]', N'U') IS NULL
    BEGIN
        CREATE TABLE [C358413_imguru].[Burglary_LegacyLocation]
        (
            [Burglary_LocationId] BIGINT IDENTITY(1,1) NOT NULL,
            [Burglary_QuoteId] BIGINT NOT NULL,
            [Burglary_QuotationId] BIGINT NOT NULL,
            [Burglary_LocationNumber] INT NOT NULL,
            [Burglary_CompanyId] BIGINT NOT NULL,
            [Burglary_CompanyName] NVARCHAR(200) NOT NULL,
            [Burglary_PremisesName] NVARCHAR(200) NOT NULL,
            [Burglary_Address] NVARCHAR(2000) NOT NULL,
            CONSTRAINT [PK_Burglary_LegacyLocation]
                PRIMARY KEY CLUSTERED ([Burglary_LocationId]),
            CONSTRAINT [FK_Burglary_LegacyLocation_Header]
                FOREIGN KEY ([Burglary_QuoteId])
                REFERENCES [C358413_imguru].[Burglary_Risk_Desc_Header_Master] ([PK_QuoteId]),
            CONSTRAINT [FK_Burglary_LegacyLocation_Calc]
                FOREIGN KEY ([Burglary_QuotationId])
                REFERENCES [C358413_imguru].[Burglary_Risk_Desc_Calc_Master] ([PK_QuotationId]),
            CONSTRAINT [FK_Burglary_LegacyLocation_Company]
                FOREIGN KEY ([Burglary_QuoteId], [Burglary_QuotationId], [Burglary_CompanyId])
                REFERENCES [C358413_imguru].[Burglary_LegacyQuoteCompany]
                    ([Burglary_QuoteId], [Burglary_QuotationId], [Burglary_CompanyId]),
            CONSTRAINT [UQ_Burglary_LegacyLocation_Number]
                UNIQUE ([Burglary_QuotationId], [Burglary_LocationNumber]),
            CONSTRAINT [CK_Burglary_LegacyLocation_Number]
                CHECK ([Burglary_LocationNumber] BETWEEN 1 AND 25)
        );
    END;

    IF NOT EXISTS
    (
        SELECT 1 FROM sys.foreign_keys
        WHERE parent_object_id = OBJECT_ID(N'[C358413_imguru].[Burglary_LegacyLocation]')
          AND name = N'FK_Burglary_LegacyLocation_Company'
    )
        ALTER TABLE [C358413_imguru].[Burglary_LegacyLocation]
            ADD CONSTRAINT [FK_Burglary_LegacyLocation_Company]
                FOREIGN KEY ([Burglary_QuoteId], [Burglary_QuotationId], [Burglary_CompanyId])
                REFERENCES [C358413_imguru].[Burglary_LegacyQuoteCompany]
                    ([Burglary_QuoteId], [Burglary_QuotationId], [Burglary_CompanyId]);

    IF OBJECT_ID(N'[C358413_imguru].[Burglary_LegacyLocationComponent]', N'U') IS NULL
    BEGIN
        CREATE TABLE [C358413_imguru].[Burglary_LegacyLocationComponent]
        (
            [Burglary_LocationComponentId] BIGINT IDENTITY(1,1) NOT NULL,
            [Burglary_LocationId] BIGINT NOT NULL,
            [Burglary_ComponentKey] NVARCHAR(20) NOT NULL,
            [Burglary_ComponentName] NVARCHAR(100) NOT NULL,
            [Burglary_Description] NVARCHAR(2000) NOT NULL,
            [Burglary_Enabled] BIT NOT NULL,
            [Burglary_Amount] DECIMAL(18,6) NOT NULL,
            CONSTRAINT [PK_Burglary_LegacyLocationComponent]
                PRIMARY KEY CLUSTERED ([Burglary_LocationComponentId]),
            CONSTRAINT [FK_Burglary_LegacyLocationComponent_Location]
                FOREIGN KEY ([Burglary_LocationId])
                REFERENCES [C358413_imguru].[Burglary_LegacyLocation] ([Burglary_LocationId]),
            CONSTRAINT [UQ_Burglary_LegacyLocationComponent_Key]
                UNIQUE ([Burglary_LocationId], [Burglary_ComponentKey]),
            CONSTRAINT [CK_Burglary_LegacyLocationComponent_Key]
                CHECK ([Burglary_ComponentKey] IN (N'pm', N'stock', N'contents', N'other')),
            CONSTRAINT [CK_Burglary_LegacyLocationComponent_Amount]
                CHECK ([Burglary_Amount] >= 0)
        );
    END;

    DECLARE @QuoteNumberPunctuation NVARCHAR(64) =
        N' !"#$%&''()*+,-./:;<=>?@[\]^_`{|}~';

    ;WITH LegacyQuotes AS
    (
        SELECT H.PK_QuoteId,
               UPPER(REPLACE(TRANSLATE(
                   COALESCE(H.Burglary_ListedEntityName, N''),
                   @QuoteNumberPunctuation,
                   REPLICATE(N' ', LEN(@QuoteNumberPunctuation))), N' ', N'')) AS EntitySegment,
               UPPER(REPLACE(TRANSLATE(
                   Company.Burglary_CoCode,
                   @QuoteNumberPunctuation,
                   REPLICATE(N' ', LEN(@QuoteNumberPunctuation))), N' ', N'')) AS CompanySegment
        FROM [C358413_imguru].[Burglary_Risk_Desc_Header_Master] H
        CROSS APPLY
        (
            SELECT TOP (1) C.Burglary_CoCode
            FROM [C358413_imguru].[Burglary_LegacyQuoteCompany] C
            WHERE C.Burglary_QuoteId = H.PK_QuoteId
            ORDER BY C.Burglary_SortOrder, C.Burglary_CompanyId
        ) Company
        WHERE H.Burglary_QuoteNumber LIKE N'BRG-%'
    )
    UPDATE H
    SET Burglary_QuoteNumber = CONCAT(
        RIGHT(CONVERT(CHAR(4), YEAR(GETUTCDATE())), 2),
        LEFT(LegacyQuotes.EntitySegment, 10),
        LEFT(LegacyQuotes.CompanySegment, 10),
        N'BRG',
        RIGHT(
            CONCAT(N'000000', CONVERT(VARCHAR(6),
                ABS(CONVERT(BIGINT, CHECKSUM(NEWID()))) % 1000000)),
            6))
    FROM [C358413_imguru].[Burglary_Risk_Desc_Header_Master] H
    INNER JOIN LegacyQuotes ON LegacyQuotes.PK_QuoteId = H.PK_QuoteId
    WHERE LEN(LegacyQuotes.EntitySegment) > 0
      AND LEN(LegacyQuotes.CompanySegment) > 0;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0
        ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

-- Procedures used by BurglaryQuotationRepository.
CREATE OR ALTER PROCEDURE [C358413_imguru].[SP_Get_Burglary_Risk_Desc_Header_Master_ByQuoteID]        
@PK_QuoteId bigint,  
@Status bit        
As                  
begin                        
 Select * from Burglary_Risk_Desc_Header_Master where Burglary_Status=@Status and PK_QuoteId=@PK_QuoteId        
End 


GO
CREATE OR ALTER PROCEDURE [C358413_imguru].[SP_Get_Burglary_Risk_Desc_Calc_Master_ByQuoteID_ByQuotationID]        
@PK_QuotationId bigint,        
@FK_QuoteId bigint,  
@Status bit     
As                  
begin                        
 Select * from Burglary_Risk_Desc_Calc_Master cm    
 inner join Burglary_Risk_Desc_Header_Master hm on hm.pk_QuoteId = cm.fk_quoteId     
 where cm.Burglary_Status=@Status and PK_QuotationId=@PK_QuotationId and FK_QuoteId=@FK_QuoteId        
End 


GO
CREATE OR ALTER PROCEDURE [C358413_imguru].[SP_Insert_Burglary_Risk_Desc_Header_Master]                     
@Burglary_Cdate datetime,                      
@Burglary_InsuredName nvarchar(200),                        
@Burglary_Dob datetime,                        
@Burglary_Address nvarchar(max),                        
@Burglary_IntermediatryName nvarchar(max),                        
@Burglary_locationAddress nvarchar(max),                        
@Burglary_InsurerBusiness nvarchar(400),                        
@Burglary_ModifiedDate datetime,                        
@fk_LoginId bigint,                        
@Burglary_Status bit,            
@Burglary_clientType nvarchar(50),            
@Burglary_Mobile nvarchar(50),              
@Burglary_EmailID nvarchar(100),          
@FK_ClientID bigint,          
@FK_GroupID bigint,          
@FK_PlantID bigint,        
@ProductID int,      
@OtherDetail nvarchar(max),  
@FK_LocationID int      
As                        
begin                        
                        
INSERT INTO Burglary_Risk_Desc_Header_Master                        
           (Burglary_Cdate,                    
           Burglary_InsuredName,                        
           Burglary_Dob,                        
           Burglary_Address,                        
           Burglary_IntermediatryName,                        
           Burglary_locationAddress,                        
           Burglary_InsurerBusiness,                        
           Burglary_ModifiedDate,                        
           fk_LoginId,                        
           Burglary_Status,            
           Burglary_clientType,            
           Burglary_Mobile,            
           Burglary_EmailID,          
           FK_ClientID,          
     FK_GroupID,          
     FK_PlantID,        
     ProductID,      
     OtherDetail,  
     FK_LocationID)                        
     VALUES                        
           (@Burglary_Cdate,                     
           @Burglary_InsuredName,                        
           @Burglary_Dob,                        
           @Burglary_Address,                        
           @Burglary_IntermediatryName,                        
           @Burglary_locationAddress,                        
           @Burglary_InsurerBusiness,                        
           @Burglary_ModifiedDate,                        
           @fk_LoginId,                        
           @Burglary_Status,            
           @Burglary_clientType,            
           @Burglary_Mobile,            
           @Burglary_EmailID,          
           @FK_ClientID,          
     @FK_GroupID,          
     @FK_PlantID,        
     @ProductID,      
     @OtherDetail,  
     @FK_LocationID)                        
                                 
      return scope_identity();                      
End 
GO
CREATE OR ALTER PROCEDURE [C358413_imguru].[SP_Update_Burglary_Risk_Desc_Header_Master]            
@PK_QuoteId bigint,               
@Burglary_InsuredName nvarchar(200),                    
@Burglary_Dob datetime,                    
@Burglary_Address nvarchar(max),                    
@Burglary_IntermediatryName nvarchar(max),                    
@Burglary_locationAddress nvarchar(max),                    
@Burglary_InsurerBusiness nvarchar(400),                    
@Burglary_ModifiedDate datetime,                    
@fk_LoginId bigint,                    
@Burglary_Status bit,        
@Burglary_clientType nvarchar(50),        
@Burglary_Mobile nvarchar(50),          
@Burglary_EmailID nvarchar(100),      
@FK_ClientID bigint,      
@FK_GroupID bigint,      
@FK_PlantID bigint,    
@ProductID int,  
@OtherDetail nvarchar(max)                      
As                    
begin                    
                    
 Update Burglary_Risk_Desc_Header_Master set                    
           Burglary_InsuredName=@Burglary_InsuredName,                    
           Burglary_Dob=@Burglary_Dob,                    
           Burglary_Address=@Burglary_Address,                    
           Burglary_IntermediatryName=@Burglary_IntermediatryName,                    
           Burglary_locationAddress=@Burglary_locationAddress,                    
           Burglary_InsurerBusiness=@Burglary_InsurerBusiness,                    
           Burglary_ModifiedDate=@Burglary_ModifiedDate,                    
           fk_LoginId=@fk_LoginId,                    
           Burglary_Status=@Burglary_Status,        
           Burglary_clientType=@Burglary_clientType,        
           Burglary_Mobile=@Burglary_Mobile,        
           Burglary_EmailID=@Burglary_EmailID,      
           FK_ClientID=@FK_ClientID,      
     FK_GroupID=@FK_GroupID,      
     FK_PlantID=@FK_PlantID,    
     ProductID=@ProductID,  
     OtherDetail=@OtherDetail      
           where PK_QuoteID=@PK_QuoteID                    
End 
GO
CREATE OR ALTER PROCEDURE [C358413_imguru].[SP_Insert_Burglary_Risk_Desc_Calc_Master]                  
@Burglary_CDate datetime,                  
@FK_QuoteId bigint,                  
@FK_InsuranceCompID bigint,                  
@Burglary_InceptionDate datetime,                  
@Burglary_ExpDate datetime,                  
@Burglary_Occpation nvarchar(MAX),                  
@Burglary_Location nvarchar(MAX),                  
@Burglary_SumInsured decimal(18, 6),                  
@Burglary_Rate decimal(18, 6),                  
@Burglary_TotalPremium decimal(18, 6),                  
@Burglary_STax decimal(18, 6),                  
@Burglary_STax_Premium decimal(18, 6),                  
@Burglary_Premium_Pay decimal(18, 6),                  
@Burglary_Status bit,              
@Burglary_Floter_Rate decimal(18, 6),              
@Burglary_Floter_Premium decimal(18, 6),              
@Burglary_Gross_Premium decimal(18, 6),            
@Burglary_LocationFile nvarchar(200),          
@Burglary_SI_Title  nvarchar(500),          
@Renew_Status bit,      
@Renew_Date datetime,  
@FK_LocationID int,
@Burglary_Clauses nvarchar(MAX) = null,
@Burglary_PreviosPolicy nvarchar(MAX) = null,
@Burglary_ShortPeriodInsur bigint = 0,
@Burglary_LocationInsured nvarchar(MAX) = null,
@Burglary_OccupancyID bigint = 0,
@Burglary_OccupancyDetails nvarchar(MAX) = null,
@Burglary_OccupancyRate decimal(18, 6),
@Burglary_Other_One nvarchar(MAX) = null,
@Burglary_Other_Two nvarchar(MAX) = null,
@Burglary_PMAmount decimal(18, 6),
@Burglary_StockAmount decimal(18, 6),
@Burglary_ContentsAmount decimal(18, 6),
@Burglary_OtherOneAmount decimal(18, 6),
@Burglary_OtherTwoAmount decimal(18, 6),
@Burglary_Excess_Deductible  nvarchar(MAX) = null,
@Burglary_ExcessDeductible_Details nvarchar(MAX) = null,
@Burglary_PlantAndMachinery_Desc nvarchar(MAX) = null,
@Burglary_Stock_Desc nvarchar(MAX) = null,
@Burglary_Content_Desc nvarchar(MAX) = null,
@Burglary_OtherContentOne_Desc nvarchar(MAX) = null,
@Burglary_OtherContentTwo_Desc nvarchar(MAX) = null,
@Burglary_ClauseValue  nvarchar(MAX) = null,
@Burglary_Hypothication  nvarchar(MAX) = null
As                            
begin                            
                            
 Insert into Burglary_Risk_Desc_Calc_Master                   
            (Burglary_CDate,                  
			FK_QuoteId,                  
			FK_InsuranceCompID,                  
			Burglary_InceptionDate,                  
			Burglary_ExpDate,                  
			Burglary_Occpation,                  
			Burglary_Location,                  
			Burglary_SumInsured,                  
			Burglary_Rate,                  
			Burglary_TotalPremium,                  
			Burglary_STax,                  
			Burglary_STax_Premium,                  
			Burglary_Premium_Pay,                  
			Burglary_Status,              
			Burglary_Floter_Rate,              
			Burglary_Floter_Premium,              
			Burglary_Gross_Premium,            
			Burglary_LocationFile,          
			Burglary_SI_Title,      
			Renew_Status,      
			Renew_Date,  
			FK_LocationID,
			Burglary_Clauses,
			Burglary_PreviosPolicy,
			Burglary_ShortPeriodInsur,
			Burglary_LocationInsured,
			Burglary_OccupancyID,
			Burglary_OccupancyDetails,
			Burglary_OccupancyRate,
			Burglary_Other_One,
			Burglary_Other_Two,
			Burglary_PMAmount,
			Burglary_StockAmount,
			Burglary_ContentsAmount,
			Burglary_OtherOneAmount,
			Burglary_OtherTwoAmount,
			Burglary_Excess_Deductible,
			Burglary_ExcessDeductible_Details,
			Burglary_PlantAndMachinery_Desc,
			Burglary_Stock_Desc,
			Burglary_Content_Desc,
			Burglary_OtherContentOne_Desc,
			Burglary_OtherContentTwo_Desc,
			Burglary_ClauseValue,
			Burglary_Hypothication)              
			values              
			(@Burglary_CDate,                  
			@FK_QuoteId,                  
			@FK_InsuranceCompID,                  
			@Burglary_InceptionDate,                  
			@Burglary_ExpDate,                  
			@Burglary_Occpation,                  
			@Burglary_Location,                  
			@Burglary_SumInsured,                  
			@Burglary_Rate,                  
			@Burglary_TotalPremium,                  
			@Burglary_STax,                  
			@Burglary_STax_Premium,                  
			@Burglary_Premium_Pay,                  
			@Burglary_Status,              
			@Burglary_Floter_Rate,              
			@Burglary_Floter_Premium,              
			@Burglary_Gross_Premium,            
			@Burglary_LocationFile,          
			@Burglary_SI_Title,      
			@Renew_Status,      
			@Renew_Date,  
			@FK_LocationID,
			@Burglary_Clauses,
			@Burglary_PreviosPolicy,
			@Burglary_ShortPeriodInsur,
			@Burglary_LocationInsured ,
			@Burglary_OccupancyID,
			@Burglary_OccupancyDetails,
			@Burglary_OccupancyRate,
			@Burglary_Other_One,
			@Burglary_Other_Two,
			@Burglary_PMAmount,
			@Burglary_StockAmount,
			@Burglary_ContentsAmount,
			@Burglary_OtherOneAmount,
			@Burglary_OtherTwoAmount,
			@Burglary_Excess_Deductible,
			@Burglary_ExcessDeductible_Details,
			@Burglary_PlantAndMachinery_Desc,
			@Burglary_Stock_Desc,
			@Burglary_Content_Desc,
			@Burglary_OtherContentOne_Desc,
			@Burglary_OtherContentTwo_Desc,
			@Burglary_ClauseValue,
			@Burglary_Hypothication)                 
                   
    return scope_identity();                                
End


GO
CREATE OR ALTER PROCEDURE [C358413_imguru].[SP_Update_Burglary_Risk_Desc_Calc_Master]        
@PK_QuotationId bigint,        
@FK_QuoteId bigint,        
@FK_InsuranceCompID bigint,        
@Burglary_InceptionDate datetime,        
@Burglary_ExpDate datetime,        
@Burglary_Occpation nvarchar(MAX),        
@Burglary_Location nvarchar(MAX),        
@Burglary_SumInsured decimal(18, 6),        
@Burglary_Rate decimal(18, 6),        
@Burglary_TotalPremium decimal(18, 6),        
@Burglary_STax decimal(18, 6),        
@Burglary_STax_Premium decimal(18, 6),        
@Burglary_Premium_Pay decimal(18, 6),        
@Burglary_Status bit,      
@Burglary_Floter_Rate decimal(18, 6),      
@Burglary_Floter_Premium decimal(18, 6),      
@Burglary_Gross_Premium decimal(18, 6),    
@Burglary_LocationFile nvarchar(200),  
@Burglary_SI_Title nvarchar(500),
@Generate_Slip_Status nvarchar(10),
@Burglary_Clauses nvarchar(MAX) = null,
@Burglary_PreviosPolicy nvarchar(MAX) = null,
@Burglary_ShortPeriodInsur bigint = 0,
@Burglary_LocationInsured nvarchar(MAX) = null,
@Burglary_OccupancyID bigint = 0,
@Burglary_OccupancyDetails nvarchar(MAX) = null,
@Burglary_OccupancyRate decimal(18, 6),
@Burglary_Other_One nvarchar(MAX) = null,
@Burglary_Other_Two nvarchar(MAX) = null,
@Burglary_PMAmount decimal(18, 6),
@Burglary_StockAmount decimal(18, 6),
@Burglary_ContentsAmount decimal(18, 6),
@Burglary_OtherOneAmount decimal(18, 6),
@Burglary_OtherTwoAmount decimal(18, 6),
@Burglary_Excess_Deductible  nvarchar(MAX) = null,
@Burglary_ExcessDeductible_Details nvarchar(MAX) = null,
@Burglary_PlantAndMachinery_Desc nvarchar(MAX) = null,
@Burglary_Stock_Desc nvarchar(MAX) = null,
@Burglary_Content_Desc nvarchar(MAX) = null,
@Burglary_OtherContentOne_Desc nvarchar(MAX) = null,
@Burglary_OtherContentTwo_Desc nvarchar(MAX) = null,
@Burglary_ClauseValue  nvarchar(MAX) = null,
@Burglary_Hypothication  nvarchar(MAX) = null
As                  
begin                    
           Update Burglary_Risk_Desc_Calc_Master       
           set    FK_QuoteId=@FK_QuoteId,        
      FK_InsuranceCompID=@FK_InsuranceCompID,        
      Burglary_InceptionDate=@Burglary_InceptionDate,        
      Burglary_ExpDate=@Burglary_ExpDate,        
      Burglary_Occpation=@Burglary_Occpation,        
      Burglary_Location=@Burglary_Location,        
      Burglary_SumInsured=@Burglary_SumInsured,        
      Burglary_Rate=@Burglary_Rate,        
      Burglary_TotalPremium=@Burglary_TotalPremium,        
      Burglary_STax=@Burglary_STax,        
      Burglary_STax_Premium=@Burglary_STax_Premium,        
      Burglary_Premium_Pay=@Burglary_Premium_Pay,        
      Burglary_Status=@Burglary_Status,      
      Burglary_Floter_Rate=@Burglary_Floter_Rate,      
      Burglary_Floter_Premium=@Burglary_Floter_Premium,      
      Burglary_Gross_Premium=@Burglary_Gross_Premium,    
      Burglary_LocationFile=@Burglary_LocationFile,  
      Burglary_SI_Title=@Burglary_SI_Title,
	  Generate_Slip_Status=@Generate_Slip_Status,
	  Burglary_Clauses = @Burglary_Clauses,
      Burglary_PreviosPolicy = @Burglary_PreviosPolicy,
      Burglary_ShortPeriodInsur = @Burglary_ShortPeriodInsur,
      Burglary_LocationInsured = @Burglary_LocationInsured,
      Burglary_OccupancyID = @Burglary_OccupancyID,
      Burglary_OccupancyDetails = @Burglary_OccupancyDetails,
      Burglary_OccupancyRate = @Burglary_OccupancyRate,
      Burglary_Other_One = @Burglary_Other_One,
      Burglary_Other_Two = @Burglary_Other_Two,
      Burglary_PMAmount = @Burglary_PMAmount,
      Burglary_StockAmount = @Burglary_StockAmount,
      Burglary_ContentsAmount = @Burglary_ContentsAmount,
      Burglary_OtherOneAmount = @Burglary_OtherOneAmount,
      Burglary_OtherTwoAmount = @Burglary_OtherTwoAmount,
      Burglary_Excess_Deductible = @Burglary_Excess_Deductible,
      Burglary_ExcessDeductible_Details = @Burglary_ExcessDeductible_Details,
	  Burglary_PlantAndMachinery_Desc = @Burglary_PlantAndMachinery_Desc,
	  Burglary_Stock_Desc = @Burglary_Stock_Desc,
	  Burglary_Content_Desc = @Burglary_Content_Desc,
	  Burglary_OtherContentOne_Desc = @Burglary_OtherContentOne_Desc,
	  Burglary_OtherContentTwo_Desc = @Burglary_OtherContentTwo_Desc,
	  Burglary_ClauseValue = @Burglary_ClauseValue,
	  Burglary_Hypothication = @Burglary_Hypothication
   where PK_QuotationId=@PK_QuotationId        
           
End


