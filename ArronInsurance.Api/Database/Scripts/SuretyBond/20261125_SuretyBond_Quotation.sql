/*
    Surety Bond quotation persistence.

    Additive SQL Server deployment: creates only SuretyBond-owned tables,
    indexes, constraints, and stored procedures in C358413_imguru. It does not
    change existing product tables or shared procedures.

    Review the assumptions in Documentation/Surety-Bond-Module-Analysis.md
    before deployment, especially schema name, actor ID type, quote-number
    format, lifecycle, document types, currency, and file-storage policy.

    Deploy to a verified target database using the organization's release
    process. This script deliberately contains no USE statement.
*/
SET NOCOUNT ON;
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

    IF OBJECT_ID(N'[C358413_imguru].[SEQ_SuretyBond_QuotationId]', N'SO') IS NULL
        EXEC(N'CREATE SEQUENCE [C358413_imguru].[SEQ_SuretyBond_QuotationId]
            AS BIGINT START WITH 1 INCREMENT BY 1;');

    IF OBJECT_ID(N'[C358413_imguru].[SuretyBond_Quotation]', N'U') IS NULL
    BEGIN
        CREATE TABLE [C358413_imguru].[SuretyBond_Quotation]
        (
            [SuretyBond_QuoteId] BIGINT IDENTITY(1,1) NOT NULL,
            [SuretyBond_QuotationId] BIGINT NOT NULL
                CONSTRAINT [DF_SuretyBond_Quotation_QuotationId]
                DEFAULT (NEXT VALUE FOR [C358413_imguru].[SEQ_SuretyBond_QuotationId]),
            [SuretyBond_QuoteNumber] NVARCHAR(50) NULL,
            [SuretyBond_ProjectDetails] NVARCHAR(MAX) NULL,
            [SuretyBond_BiddingCompany] NVARCHAR(300) NULL,
            [SuretyBond_Beneficiary] NVARCHAR(300) NULL,
            [SuretyBond_RfpLoaDetails] NVARCHAR(MAX) NULL,
            [SuretyBond_BeneficiaryAddress] NVARCHAR(MAX) NULL,
            [SuretyBond_ContractValue] DECIMAL(19,4) NULL,
            [SuretyBond_ProjectTenor] NVARCHAR(100) NULL,
            [SuretyBond_TenderId] NVARCHAR(100) NULL,
            [SuretyBond_BondType] NVARCHAR(100) NULL,
            [SuretyBond_BondValue] DECIMAL(19,4) NULL,
            [SuretyBond_BondTenor] NVARCHAR(100) NULL,
            [SuretyBond_SubmissionDate] DATE NULL,
            [SuretyBond_StartDate] DATE NULL,
            [SuretyBond_EndDate] DATE NULL,
            [SuretyBond_Status] NVARCHAR(20) NOT NULL
                CONSTRAINT [DF_SuretyBond_Quotation_Status] DEFAULT (N'Draft'),
            [SuretyBond_GeneratedOn] DATETIME2(0) NULL,
            [SuretyBond_CreatedBy] BIGINT NULL,
            [SuretyBond_CreatedOn] DATETIME2(0) NOT NULL
                CONSTRAINT [DF_SuretyBond_Quotation_CreatedOn] DEFAULT (SYSUTCDATETIME()),
            [SuretyBond_ModifiedBy] BIGINT NULL,
            [SuretyBond_ModifiedOn] DATETIME2(0) NOT NULL
                CONSTRAINT [DF_SuretyBond_Quotation_ModifiedOn] DEFAULT (SYSUTCDATETIME()),
            [SuretyBond_IsDeleted] BIT NOT NULL
                CONSTRAINT [DF_SuretyBond_Quotation_IsDeleted] DEFAULT (0),
            [SuretyBond_RowVersion] ROWVERSION NOT NULL,
            CONSTRAINT [PK_SuretyBond_Quotation]
                PRIMARY KEY CLUSTERED ([SuretyBond_QuoteId]),
            CONSTRAINT [CK_SuretyBond_Quotation_Status]
                CHECK ([SuretyBond_Status] IN (N'Draft', N'Ready', N'Generated', N'Archived')),
            CONSTRAINT [CK_SuretyBond_Quotation_ContractValue]
                CHECK ([SuretyBond_ContractValue] IS NULL OR [SuretyBond_ContractValue] >= 0),
            CONSTRAINT [CK_SuretyBond_Quotation_BondValue]
                CHECK ([SuretyBond_BondValue] IS NULL OR [SuretyBond_BondValue] >= 0),
            CONSTRAINT [CK_SuretyBond_Quotation_DateRange]
                CHECK ([SuretyBond_StartDate] IS NULL OR [SuretyBond_EndDate] IS NULL
                    OR [SuretyBond_EndDate] >= [SuretyBond_StartDate])
        );
    END;

    IF COL_LENGTH(N'C358413_imguru.SuretyBond_Quotation', N'SuretyBond_QuotationId') IS NULL
        ALTER TABLE [C358413_imguru].[SuretyBond_Quotation]
            ADD [SuretyBond_QuotationId] BIGINT NOT NULL
                CONSTRAINT [DF_SuretyBond_Quotation_QuotationId]
                DEFAULT (NEXT VALUE FOR [C358413_imguru].[SEQ_SuretyBond_QuotationId]);

    IF OBJECT_ID(N'[C358413_imguru].[SuretyBond_SupportingDocument]', N'U') IS NULL
    BEGIN
        CREATE TABLE [C358413_imguru].[SuretyBond_SupportingDocument]
        (
            [SuretyBond_DocumentId] BIGINT IDENTITY(1,1) NOT NULL,
            [SuretyBond_QuoteId] BIGINT NOT NULL,
            [SuretyBond_DocumentType] NVARCHAR(40) NOT NULL,
            [SuretyBond_OriginalFileName] NVARCHAR(255) NOT NULL,
            [SuretyBond_StorageKey] NVARCHAR(500) NOT NULL,
            [SuretyBond_ContentType] NVARCHAR(150) NOT NULL,
            [SuretyBond_FileSize] BIGINT NOT NULL,
            [SuretyBond_Checksum] VARBINARY(32) NULL,
            [SuretyBond_UploadedBy] BIGINT NULL,
            [SuretyBond_UploadedOn] DATETIME2(0) NOT NULL
                CONSTRAINT [DF_SuretyBond_Document_UploadedOn] DEFAULT (SYSUTCDATETIME()),
            [SuretyBond_IsDeleted] BIT NOT NULL
                CONSTRAINT [DF_SuretyBond_Document_IsDeleted] DEFAULT (0),
            [SuretyBond_RemovedBy] BIGINT NULL,
            [SuretyBond_RemovedOn] DATETIME2(0) NULL,
            CONSTRAINT [PK_SuretyBond_SupportingDocument]
                PRIMARY KEY CLUSTERED ([SuretyBond_DocumentId]),
            CONSTRAINT [FK_SuretyBond_Document_Quotation]
                FOREIGN KEY ([SuretyBond_QuoteId])
                REFERENCES [C358413_imguru].[SuretyBond_Quotation] ([SuretyBond_QuoteId]),
            CONSTRAINT [CK_SuretyBond_Document_Type]
                CHECK ([SuretyBond_DocumentType] IN
                    (N'TenderDetails', N'Corrigendum', N'DraftBondWording', N'NFA')),
            CONSTRAINT [CK_SuretyBond_Document_FileSize]
                CHECK ([SuretyBond_FileSize] > 0),
            CONSTRAINT [UQ_SuretyBond_Document_StorageKey]
                UNIQUE ([SuretyBond_StorageKey])
        );
    END;

    IF NOT EXISTS
    (
        SELECT 1 FROM sys.indexes
        WHERE [object_id] = OBJECT_ID(N'[C358413_imguru].[SuretyBond_Quotation]')
          AND [name] = N'IX_SuretyBond_Quotation_Register'
    )
        CREATE INDEX [IX_SuretyBond_Quotation_Register]
            ON [C358413_imguru].[SuretyBond_Quotation]
                ([SuretyBond_IsDeleted], [SuretyBond_CreatedOn] DESC)
            INCLUDE ([SuretyBond_QuoteNumber], [SuretyBond_TenderId],
                     [SuretyBond_BiddingCompany], [SuretyBond_Beneficiary],
                     [SuretyBond_BondType], [SuretyBond_BondValue],
                     [SuretyBond_SubmissionDate], [SuretyBond_Status]);

    IF NOT EXISTS
    (
        SELECT 1 FROM sys.indexes
        WHERE [object_id] = OBJECT_ID(N'[C358413_imguru].[SuretyBond_Quotation]')
          AND [name] = N'UX_SuretyBond_Quotation_QuoteNumber'
    )
        CREATE UNIQUE INDEX [UX_SuretyBond_Quotation_QuoteNumber]
            ON [C358413_imguru].[SuretyBond_Quotation] ([SuretyBond_QuoteNumber])
            WHERE [SuretyBond_QuoteNumber] IS NOT NULL;

    IF NOT EXISTS
    (
        SELECT 1 FROM sys.indexes
        WHERE [object_id] = OBJECT_ID(N'[C358413_imguru].[SuretyBond_Quotation]')
          AND [name] = N'UX_SuretyBond_Quotation_QuotationId'
    )
        CREATE UNIQUE INDEX [UX_SuretyBond_Quotation_QuotationId]
            ON [C358413_imguru].[SuretyBond_Quotation] ([SuretyBond_QuotationId]);

    IF NOT EXISTS
    (
        SELECT 1 FROM sys.indexes
        WHERE [object_id] = OBJECT_ID(N'[C358413_imguru].[SuretyBond_SupportingDocument]')
          AND [name] = N'IX_SuretyBond_Document_Quote'
    )
        CREATE INDEX [IX_SuretyBond_Document_Quote]
            ON [C358413_imguru].[SuretyBond_SupportingDocument]
                ([SuretyBond_QuoteId], [SuretyBond_IsDeleted], [SuretyBond_DocumentType]);

    DECLARE @QuoteNumberPunctuation NVARCHAR(64) =
        N' !"#$%&''()*+,-./:;<=>?@[\]^_`{|}~';

    ;WITH LegacyQuotes AS
    (
        SELECT Q.[SuretyBond_QuoteId],
               Q.[SuretyBond_CreatedOn],
               COALESCE(
                   NULLIF(LEFT(UPPER(REPLACE(TRANSLATE(
                       COALESCE(Q.[SuretyBond_BiddingCompany], N''),
                       @QuoteNumberPunctuation,
                       REPLICATE(N' ', LEN(@QuoteNumberPunctuation))),
                       N' ', N'')), 10), N''),
                   N'BIDDER') AS [CompanySegment]
        FROM [C358413_imguru].[SuretyBond_Quotation] Q
        WHERE Q.[SuretyBond_QuoteNumber] =
              CONCAT(N'SB-', CONVERT(NVARCHAR(20), Q.[SuretyBond_QuoteId]))
    )
    UPDATE Q
    SET [SuretyBond_QuoteNumber] = CONCAT(
        RIGHT(CONVERT(NVARCHAR(4), YEAR(LegacyQuotes.[SuretyBond_CreatedOn])), 2),
        LegacyQuotes.[CompanySegment],
        N'SB-',
        REPLICATE(
            N'0',
            CASE WHEN LEN(CONVERT(NVARCHAR(20), Q.[SuretyBond_QuoteId])) < 6
                 THEN 6 - LEN(CONVERT(NVARCHAR(20), Q.[SuretyBond_QuoteId]))
                 ELSE 0 END),
        CONVERT(NVARCHAR(20), Q.[SuretyBond_QuoteId]))
    FROM [C358413_imguru].[SuretyBond_Quotation] Q
    INNER JOIN LegacyQuotes
        ON LegacyQuotes.[SuretyBond_QuoteId] = Q.[SuretyBond_QuoteId];

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0
        ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

CREATE OR ALTER PROCEDURE [C358413_imguru].[SP_SuretyBond_Quote_Save]
    @ProjectDetails NVARCHAR(MAX) = NULL,
    @BiddingCompany NVARCHAR(300) = NULL,
    @Beneficiary NVARCHAR(300) = NULL,
    @RfpLoaDetails NVARCHAR(MAX) = NULL,
    @BeneficiaryAddress NVARCHAR(MAX) = NULL,
    @ContractValue DECIMAL(19,4) = NULL,
    @ProjectTenor NVARCHAR(100) = NULL,
    @TenderId NVARCHAR(100) = NULL,
    @BondType NVARCHAR(100) = NULL,
    @BondValue DECIMAL(19,4) = NULL,
    @BondTenor NVARCHAR(100) = NULL,
    @SubmissionDate DATE = NULL,
    @StartDate DATE = NULL,
    @EndDate DATE = NULL,
    @ActorId BIGINT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @ContractValue < 0 OR @BondValue < 0
        THROW 51101, 'Contract Value and Bond Value must be zero or greater.', 1;
    IF @StartDate IS NOT NULL AND @EndDate IS NOT NULL AND @EndDate < @StartDate
        THROW 51102, 'Bond End Date cannot be earlier than Bond Start Date.', 1;

    DECLARE @QuoteId BIGINT;
    DECLARE @CreatedOn DATETIME2(0);
    DECLARE @QuoteNumber NVARCHAR(50);
    DECLARE @RandomSuffix INT;
    DECLARE @Attempt INT = 0;

    BEGIN TRY
        BEGIN TRANSACTION;
        INSERT INTO [C358413_imguru].[SuretyBond_Quotation]
        (
            [SuretyBond_ProjectDetails], [SuretyBond_BiddingCompany],
            [SuretyBond_Beneficiary], [SuretyBond_RfpLoaDetails],
            [SuretyBond_BeneficiaryAddress], [SuretyBond_ContractValue],
            [SuretyBond_ProjectTenor], [SuretyBond_TenderId], [SuretyBond_BondType],
            [SuretyBond_BondValue], [SuretyBond_BondTenor],
            [SuretyBond_SubmissionDate], [SuretyBond_StartDate], [SuretyBond_EndDate],
            [SuretyBond_CreatedBy], [SuretyBond_ModifiedBy]
        )
        VALUES
        (
            @ProjectDetails, @BiddingCompany, @Beneficiary, @RfpLoaDetails,
            @BeneficiaryAddress, @ContractValue, @ProjectTenor, @TenderId, @BondType,
            @BondValue, @BondTenor, @SubmissionDate, @StartDate, @EndDate,
            @ActorId, @ActorId
        );
        SET @QuoteId = CONVERT(BIGINT, SCOPE_IDENTITY());
        SELECT @CreatedOn = [SuretyBond_CreatedOn]
        FROM [C358413_imguru].[SuretyBond_Quotation]
        WHERE [SuretyBond_QuoteId] = @QuoteId;

        WHILE @Attempt < 10000 AND @QuoteNumber IS NULL
        BEGIN
            SET @Attempt += 1;
            SET @RandomSuffix = CONVERT(INT, ABS(CONVERT(BIGINT, CHECKSUM(NEWID()))) % 10000);
            SET @QuoteNumber = CONCAT(
                CONVERT(NVARCHAR(4), YEAR(@CreatedOn)),
                N'SURETYBOND',
                RIGHT(CONCAT(N'0000', CONVERT(NVARCHAR(4), @RandomSuffix)), 4));

            IF EXISTS
            (
                SELECT 1
                FROM [C358413_imguru].[SuretyBond_Quotation] WITH (UPDLOCK, HOLDLOCK)
                WHERE [SuretyBond_QuoteNumber] = @QuoteNumber
            )
                SET @QuoteNumber = NULL;
        END;

        IF @QuoteNumber IS NULL
            THROW 51103, 'Unable to generate an unused Surety Bond quote number after repeated random collisions.', 1;

        UPDATE [C358413_imguru].[SuretyBond_Quotation]
        SET [SuretyBond_QuoteNumber] = @QuoteNumber
        WHERE [SuretyBond_QuoteId] = @QuoteId;

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH;

    SELECT [SuretyBond_QuoteId] AS [QuoteId],
           [SuretyBond_QuotationId] AS [QuotationId],
           [SuretyBond_QuoteNumber] AS [QuoteNumber],
           [SuretyBond_Status] AS [Status],
           [SuretyBond_RowVersion] AS [RowVersion]
    FROM [C358413_imguru].[SuretyBond_Quotation]
    WHERE [SuretyBond_QuoteId] = @QuoteId;
END;
GO

CREATE OR ALTER PROCEDURE [C358413_imguru].[SP_SuretyBond_Quote_Update]
    @QuoteId BIGINT,
    @QuotationId BIGINT,
    @ActorId BIGINT,
    @ExpectedRowVersion BINARY(8),
    @Status NVARCHAR(20),
    @ProjectDetails NVARCHAR(MAX) = NULL,
    @BiddingCompany NVARCHAR(300) = NULL,
    @Beneficiary NVARCHAR(300) = NULL,
    @RfpLoaDetails NVARCHAR(MAX) = NULL,
    @BeneficiaryAddress NVARCHAR(MAX) = NULL,
    @ContractValue DECIMAL(19,4) = NULL,
    @ProjectTenor NVARCHAR(100) = NULL,
    @TenderId NVARCHAR(100) = NULL,
    @BondType NVARCHAR(100) = NULL,
    @BondValue DECIMAL(19,4) = NULL,
    @BondTenor NVARCHAR(100) = NULL,
    @SubmissionDate DATE = NULL,
    @StartDate DATE = NULL,
    @EndDate DATE = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @Status IS NULL OR @Status NOT IN (N'Draft', N'Ready')
        THROW 51103, 'Only Draft or Ready status can be saved through update.', 1;
    IF @ContractValue < 0 OR @BondValue < 0
        THROW 51101, 'Contract Value and Bond Value must be zero or greater.', 1;
    IF @StartDate IS NOT NULL AND @EndDate IS NOT NULL AND @EndDate < @StartDate
        THROW 51102, 'Bond End Date cannot be earlier than Bond Start Date.', 1;
    IF @Status = N'Ready' AND
       (NULLIF(LTRIM(RTRIM(@ProjectDetails)), N'') IS NULL
        OR NULLIF(LTRIM(RTRIM(@BiddingCompany)), N'') IS NULL
        OR NULLIF(LTRIM(RTRIM(@Beneficiary)), N'') IS NULL
        OR NULLIF(LTRIM(RTRIM(@RfpLoaDetails)), N'') IS NULL
        OR NULLIF(LTRIM(RTRIM(@BeneficiaryAddress)), N'') IS NULL
        OR @ContractValue IS NULL
        OR NULLIF(LTRIM(RTRIM(@ProjectTenor)), N'') IS NULL
        OR NULLIF(LTRIM(RTRIM(@TenderId)), N'') IS NULL
        OR NULLIF(LTRIM(RTRIM(@BondType)), N'') IS NULL
        OR @BondValue IS NULL
        OR NULLIF(LTRIM(RTRIM(@BondTenor)), N'') IS NULL
        OR @SubmissionDate IS NULL OR @StartDate IS NULL OR @EndDate IS NULL)
        THROW 51104, 'All RFQ fields are required before changing status to Ready.', 1;

    UPDATE [C358413_imguru].[SuretyBond_Quotation]
    SET [SuretyBond_ProjectDetails] = @ProjectDetails,
        [SuretyBond_BiddingCompany] = @BiddingCompany,
        [SuretyBond_Beneficiary] = @Beneficiary,
        [SuretyBond_RfpLoaDetails] = @RfpLoaDetails,
        [SuretyBond_BeneficiaryAddress] = @BeneficiaryAddress,
        [SuretyBond_ContractValue] = @ContractValue,
        [SuretyBond_ProjectTenor] = @ProjectTenor,
        [SuretyBond_TenderId] = @TenderId,
        [SuretyBond_BondType] = @BondType,
        [SuretyBond_BondValue] = @BondValue,
        [SuretyBond_BondTenor] = @BondTenor,
        [SuretyBond_SubmissionDate] = @SubmissionDate,
        [SuretyBond_StartDate] = @StartDate,
        [SuretyBond_EndDate] = @EndDate,
        [SuretyBond_Status] = @Status,
        [SuretyBond_GeneratedOn] = NULL,
        [SuretyBond_ModifiedBy] = @ActorId,
        [SuretyBond_ModifiedOn] = SYSUTCDATETIME()
    WHERE [SuretyBond_QuoteId] = @QuoteId
      AND [SuretyBond_QuotationId] = @QuotationId
      AND [SuretyBond_CreatedBy] = @ActorId
      AND [SuretyBond_RowVersion] = @ExpectedRowVersion
      AND [SuretyBond_IsDeleted] = 0
      AND [SuretyBond_Status] IN (N'Draft', N'Ready', N'Generated');

    IF @@ROWCOUNT = 0
    BEGIN
        IF EXISTS
        (
            SELECT 1 FROM [C358413_imguru].[SuretyBond_Quotation]
            WHERE [SuretyBond_QuoteId] = @QuoteId AND [SuretyBond_IsDeleted] = 0
        )
            THROW 51105, 'Quotation was changed or is not editable. Reload it and retry.', 1;
        THROW 51106, 'Surety Bond quotation was not found.', 1;
    END;

    SELECT [SuretyBond_QuoteId] AS [QuoteId],
           [SuretyBond_QuotationId] AS [QuotationId],
           [SuretyBond_QuoteNumber] AS [QuoteNumber],
           [SuretyBond_Status] AS [Status],
           [SuretyBond_RowVersion] AS [RowVersion]
    FROM [C358413_imguru].[SuretyBond_Quotation]
    WHERE [SuretyBond_QuoteId] = @QuoteId;
END;
GO

CREATE OR ALTER PROCEDURE [C358413_imguru].[SP_SuretyBond_Quote_GetById]
    @QuoteId BIGINT,
    @ActorId BIGINT,
    @QuotationId BIGINT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SELECT [SuretyBond_QuoteId] AS [QuoteId],
           [SuretyBond_QuotationId] AS [QuotationId],
           [SuretyBond_QuoteNumber] AS [QuoteNumber],
           [SuretyBond_ProjectDetails] AS [ProjectDetails],
           [SuretyBond_BiddingCompany] AS [BiddingCompany],
           [SuretyBond_Beneficiary] AS [Beneficiary],
           [SuretyBond_RfpLoaDetails] AS [RfpLoaDetails],
           [SuretyBond_BeneficiaryAddress] AS [BeneficiaryAddress],
           [SuretyBond_ContractValue] AS [ContractValue],
           [SuretyBond_ProjectTenor] AS [ProjectTenor],
           [SuretyBond_TenderId] AS [TenderId],
           [SuretyBond_BondType] AS [BondType],
           [SuretyBond_BondValue] AS [BondValue],
           [SuretyBond_BondTenor] AS [BondTenor],
           [SuretyBond_SubmissionDate] AS [SubmissionDate],
           [SuretyBond_StartDate] AS [StartDate],
           [SuretyBond_EndDate] AS [EndDate],
           [SuretyBond_Status] AS [Status],
           [SuretyBond_GeneratedOn] AS [GeneratedOn],
           [SuretyBond_CreatedBy] AS [CreatedBy],
           [SuretyBond_CreatedOn] AS [CreatedOn],
           [SuretyBond_ModifiedBy] AS [ModifiedBy],
           [SuretyBond_ModifiedOn] AS [ModifiedOn],
           [SuretyBond_RowVersion] AS [RowVersion]
    FROM [C358413_imguru].[SuretyBond_Quotation]
    WHERE [SuretyBond_QuoteId] = @QuoteId
      AND (@QuotationId IS NULL OR [SuretyBond_QuotationId] = @QuotationId)
      AND [SuretyBond_CreatedBy] = @ActorId
      AND [SuretyBond_IsDeleted] = 0;
END;
GO

CREATE OR ALTER PROCEDURE [C358413_imguru].[SP_SuretyBond_Quote_List]
    @ActorId BIGINT,
    @Page INT = 1,
    @PageSize INT = 20,
    @Search NVARCHAR(200) = NULL,
    @BondType NVARCHAR(100) = NULL,
    @Status NVARCHAR(20) = NULL,
    @CreatedFrom DATE = NULL,
    @CreatedTo DATE = NULL,
    @SubmissionFrom DATE = NULL,
    @SubmissionTo DATE = NULL
AS
BEGIN
    SET NOCOUNT ON;
    IF @Page < 1 OR @PageSize < 1 OR @PageSize > 200
        THROW 51107, 'Page must be positive and page size must be between 1 and 200.', 1;
    IF @CreatedFrom IS NOT NULL AND @CreatedTo IS NOT NULL AND @CreatedTo < @CreatedFrom
        THROW 51108, 'Created date range is invalid.', 1;
    IF @SubmissionFrom IS NOT NULL AND @SubmissionTo IS NOT NULL AND @SubmissionTo < @SubmissionFrom
        THROW 51109, 'Submission date range is invalid.', 1;

    DECLARE @Offset BIGINT = (CONVERT(BIGINT, @Page) - 1) * @PageSize;
    DECLARE @SearchPattern NVARCHAR(402) =
        CASE WHEN NULLIF(LTRIM(RTRIM(@Search)), N'') IS NULL THEN NULL
             ELSE N'%' + LTRIM(RTRIM(@Search)) + N'%' END;

    SELECT COUNT_BIG(1) AS [TotalCount]
    FROM [C358413_imguru].[SuretyBond_Quotation] Q
    WHERE Q.[SuretyBond_IsDeleted] = 0
      AND Q.[SuretyBond_CreatedBy] = @ActorId
      AND (@SearchPattern IS NULL
           OR Q.[SuretyBond_BiddingCompany] LIKE @SearchPattern)
      AND (@BondType IS NULL OR Q.[SuretyBond_BondType] = @BondType)
      AND (@Status IS NULL OR Q.[SuretyBond_Status] = @Status)
      AND (@CreatedFrom IS NULL OR Q.[SuretyBond_CreatedOn] >= @CreatedFrom)
      AND (@CreatedTo IS NULL OR Q.[SuretyBond_CreatedOn] < DATEADD(DAY, 1, @CreatedTo))
      AND (@SubmissionFrom IS NULL OR Q.[SuretyBond_SubmissionDate] >= @SubmissionFrom)
      AND (@SubmissionTo IS NULL OR Q.[SuretyBond_SubmissionDate] <= @SubmissionTo);

    SELECT Q.[SuretyBond_QuoteId] AS [QuoteId],
           Q.[SuretyBond_QuotationId] AS [QuotationId],
           Q.[SuretyBond_QuoteNumber] AS [QuoteNumber],
           Q.[SuretyBond_TenderId] AS [TenderId],
           Q.[SuretyBond_BiddingCompany] AS [BiddingCompany],
           Q.[SuretyBond_ContractValue] AS [ContractValue],
           Q.[SuretyBond_Beneficiary] AS [Beneficiary],
           Q.[SuretyBond_BondType] AS [BondType],
           Q.[SuretyBond_BondValue] AS [BondValue],
           Q.[SuretyBond_SubmissionDate] AS [SubmissionDate],
           Q.[SuretyBond_Status] AS [Status],
           Q.[SuretyBond_CreatedBy] AS [CreatedBy],
           Q.[SuretyBond_CreatedOn] AS [CreatedOn],
           Q.[SuretyBond_GeneratedOn] AS [GeneratedOn]
    FROM [C358413_imguru].[SuretyBond_Quotation] Q
    WHERE Q.[SuretyBond_IsDeleted] = 0
      AND Q.[SuretyBond_CreatedBy] = @ActorId
      AND (@SearchPattern IS NULL
           OR Q.[SuretyBond_BiddingCompany] LIKE @SearchPattern)
      AND (@BondType IS NULL OR Q.[SuretyBond_BondType] = @BondType)
      AND (@Status IS NULL OR Q.[SuretyBond_Status] = @Status)
      AND (@CreatedFrom IS NULL OR Q.[SuretyBond_CreatedOn] >= @CreatedFrom)
      AND (@CreatedTo IS NULL OR Q.[SuretyBond_CreatedOn] < DATEADD(DAY, 1, @CreatedTo))
      AND (@SubmissionFrom IS NULL OR Q.[SuretyBond_SubmissionDate] >= @SubmissionFrom)
      AND (@SubmissionTo IS NULL OR Q.[SuretyBond_SubmissionDate] <= @SubmissionTo)
    ORDER BY Q.[SuretyBond_CreatedOn] DESC, Q.[SuretyBond_QuoteId] DESC
    OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
END;
GO

CREATE OR ALTER PROCEDURE [C358413_imguru].[SP_SuretyBond_Quote_Archive]
    @QuoteId BIGINT,
    @ActorId BIGINT
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE [C358413_imguru].[SuretyBond_Quotation]
    SET [SuretyBond_Status] = N'Archived',
        [SuretyBond_IsDeleted] = 1,
        [SuretyBond_ModifiedBy] = @ActorId,
        [SuretyBond_ModifiedOn] = SYSUTCDATETIME()
    WHERE [SuretyBond_QuoteId] = @QuoteId
      AND [SuretyBond_CreatedBy] = @ActorId
      AND [SuretyBond_IsDeleted] = 0;
    IF @@ROWCOUNT = 0
        THROW 51106, 'Surety Bond quotation was not found or is already archived.', 1;
END;
GO

CREATE OR ALTER PROCEDURE [C358413_imguru].[SP_SuretyBond_Quote_MarkGenerated]
    @QuoteId BIGINT,
    @ActorId BIGINT
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE [C358413_imguru].[SuretyBond_Quotation]
    SET [SuretyBond_Status] = N'Generated',
        [SuretyBond_GeneratedOn] = SYSUTCDATETIME(),
        [SuretyBond_ModifiedBy] = @ActorId,
        [SuretyBond_ModifiedOn] = SYSUTCDATETIME()
    WHERE [SuretyBond_QuoteId] = @QuoteId
      AND [SuretyBond_CreatedBy] = @ActorId
      AND [SuretyBond_IsDeleted] = 0
      AND [SuretyBond_Status] IN (N'Ready', N'Generated');
    IF @@ROWCOUNT = 0
        THROW 51106, 'Surety Bond quotation was not found or cannot be generated.', 1;

    SELECT [SuretyBond_QuoteId] AS [QuoteId],
           [SuretyBond_QuotationId] AS [QuotationId],
           [SuretyBond_Status] AS [Status],
           [SuretyBond_GeneratedOn] AS [GeneratedOn],
           [SuretyBond_RowVersion] AS [RowVersion]
    FROM [C358413_imguru].[SuretyBond_Quotation]
    WHERE [SuretyBond_QuoteId] = @QuoteId;
END;
GO

CREATE OR ALTER PROCEDURE [C358413_imguru].[SP_SuretyBond_Document_Add]
    @QuoteId BIGINT,
    @DocumentType NVARCHAR(40),
    @OriginalFileName NVARCHAR(255),
    @StorageKey NVARCHAR(500),
    @ContentType NVARCHAR(150),
    @FileSize BIGINT,
    @ActorId BIGINT,
    @Checksum VARBINARY(32) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @DocumentType NOT IN (N'TenderDetails', N'Corrigendum', N'DraftBondWording', N'NFA')
        THROW 51110, 'Unsupported Surety Bond document type.', 1;
    IF NULLIF(LTRIM(RTRIM(@OriginalFileName)), N'') IS NULL
       OR NULLIF(LTRIM(RTRIM(@StorageKey)), N'') IS NULL
       OR NULLIF(LTRIM(RTRIM(@ContentType)), N'') IS NULL
       OR @FileSize <= 0
        THROW 51111, 'Document metadata is invalid.', 1;
    DECLARE @DocumentId BIGINT;
    BEGIN TRY
        BEGIN TRANSACTION;
        IF NOT EXISTS
        (
            SELECT 1
            FROM [C358413_imguru].[SuretyBond_Quotation] WITH (UPDLOCK, HOLDLOCK)
            WHERE [SuretyBond_QuoteId] = @QuoteId
              AND [SuretyBond_CreatedBy] = @ActorId
              AND [SuretyBond_IsDeleted] = 0
              AND [SuretyBond_Status] IN (N'Draft', N'Ready')
        )
            THROW 51106, 'Surety Bond quotation was not found or is archived.', 1;

        INSERT INTO [C358413_imguru].[SuretyBond_SupportingDocument]
        (
            [SuretyBond_QuoteId], [SuretyBond_DocumentType],
            [SuretyBond_OriginalFileName], [SuretyBond_StorageKey],
            [SuretyBond_ContentType], [SuretyBond_FileSize],
            [SuretyBond_Checksum], [SuretyBond_UploadedBy]
        )
        VALUES
        (
            @QuoteId, @DocumentType, @OriginalFileName, @StorageKey,
            @ContentType, @FileSize, @Checksum, @ActorId
        );
        SET @DocumentId = CONVERT(BIGINT, SCOPE_IDENTITY());
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH;

    SELECT @DocumentId AS [DocumentId],
           @QuoteId AS [QuoteId],
           @DocumentType AS [DocumentType],
           @OriginalFileName AS [OriginalFileName],
           @FileSize AS [FileSize];
END;
GO

CREATE OR ALTER PROCEDURE [C358413_imguru].[SP_SuretyBond_Document_ListByQuoteId]
    @QuoteId BIGINT,
    @ActorId BIGINT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT D.[SuretyBond_DocumentId] AS [DocumentId],
           D.[SuretyBond_QuoteId] AS [QuoteId],
           D.[SuretyBond_DocumentType] AS [DocumentType],
           D.[SuretyBond_OriginalFileName] AS [OriginalFileName],
           D.[SuretyBond_ContentType] AS [ContentType],
           D.[SuretyBond_FileSize] AS [FileSize],
           D.[SuretyBond_UploadedBy] AS [UploadedBy],
           D.[SuretyBond_UploadedOn] AS [UploadedOn]
    FROM [C358413_imguru].[SuretyBond_SupportingDocument] D
    INNER JOIN [C358413_imguru].[SuretyBond_Quotation] Q
        ON Q.[SuretyBond_QuoteId] = D.[SuretyBond_QuoteId]
    WHERE D.[SuretyBond_QuoteId] = @QuoteId
      AND D.[SuretyBond_IsDeleted] = 0
      AND Q.[SuretyBond_IsDeleted] = 0
      AND Q.[SuretyBond_CreatedBy] = @ActorId
    ORDER BY D.[SuretyBond_UploadedOn], D.[SuretyBond_DocumentId];
END;
GO

CREATE OR ALTER PROCEDURE [C358413_imguru].[SP_SuretyBond_Document_GetById]
    @QuoteId BIGINT,
    @DocumentId BIGINT,
    @ActorId BIGINT
AS
BEGIN
    SET NOCOUNT ON;
    SELECT D.[SuretyBond_DocumentId] AS [DocumentId],
           D.[SuretyBond_QuoteId] AS [QuoteId],
           D.[SuretyBond_DocumentType] AS [DocumentType],
           D.[SuretyBond_OriginalFileName] AS [OriginalFileName],
           D.[SuretyBond_StorageKey] AS [StorageKey],
           D.[SuretyBond_ContentType] AS [ContentType],
           D.[SuretyBond_FileSize] AS [FileSize],
           D.[SuretyBond_Checksum] AS [Checksum]
    FROM [C358413_imguru].[SuretyBond_SupportingDocument] D
    INNER JOIN [C358413_imguru].[SuretyBond_Quotation] Q
        ON Q.[SuretyBond_QuoteId] = D.[SuretyBond_QuoteId]
    WHERE D.[SuretyBond_QuoteId] = @QuoteId
      AND D.[SuretyBond_DocumentId] = @DocumentId
      AND D.[SuretyBond_IsDeleted] = 0
      AND Q.[SuretyBond_IsDeleted] = 0
      AND Q.[SuretyBond_CreatedBy] = @ActorId;
END;
GO

CREATE OR ALTER PROCEDURE [C358413_imguru].[SP_SuretyBond_Document_Remove]
    @QuoteId BIGINT,
    @DocumentId BIGINT,
    @ActorId BIGINT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;

        DECLARE @Status NVARCHAR(20);
        SELECT @Status = [SuretyBond_Status]
        FROM [C358413_imguru].[SuretyBond_Quotation] WITH (UPDLOCK, HOLDLOCK)
        WHERE [SuretyBond_QuoteId] = @QuoteId
          AND [SuretyBond_CreatedBy] = @ActorId
          AND [SuretyBond_IsDeleted] = 0;

        IF @Status IS NULL
            THROW 51112, 'Supporting document was not found or is already removed.', 1;

        UPDATE [C358413_imguru].[SuretyBond_SupportingDocument]
        SET [SuretyBond_IsDeleted] = 1,
            [SuretyBond_RemovedBy] = @ActorId,
            [SuretyBond_RemovedOn] = SYSUTCDATETIME()
        WHERE [SuretyBond_QuoteId] = @QuoteId
          AND [SuretyBond_DocumentId] = @DocumentId
          AND [SuretyBond_IsDeleted] = 0;

        IF @@ROWCOUNT = 0
            THROW 51112, 'Supporting document was not found or is already removed.', 1;

        IF @Status = N'Generated'
        BEGIN
            UPDATE [C358413_imguru].[SuretyBond_Quotation]
            SET [SuretyBond_Status] = N'Draft',
                [SuretyBond_GeneratedOn] = NULL,
                [SuretyBond_ModifiedBy] = @ActorId,
                [SuretyBond_ModifiedOn] = SYSUTCDATETIME()
            WHERE [SuretyBond_QuoteId] = @QuoteId;
        END;

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO
