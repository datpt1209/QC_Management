/* External EQA nonconformity + corrective action
   Run once after ExternalResult and ExternalRound exist. */
use QC_Managment
IF OBJECT_ID(N'dbo.ExternalError', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ExternalError
    (
        Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ExternalError PRIMARY KEY,
        ExternalResultId INT NOT NULL,
        DetectedAt DATETIME2 NOT NULL CONSTRAINT DF_ExternalError_DetectedAt DEFAULT SYSDATETIME(),
        DetectedBy NVARCHAR(255) NULL,
        ErrorType NVARCHAR(100) NULL,
        Description NVARCHAR(2000) NULL,
        Status NVARCHAR(50) NOT NULL CONSTRAINT DF_ExternalError_Status DEFAULT N'Chờ xử lý',
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_ExternalError_CreatedAt DEFAULT SYSDATETIME(),
        CONSTRAINT FK_ExternalError_ExternalResult FOREIGN KEY (ExternalResultId)
            REFERENCES dbo.ExternalResult(Id) ON DELETE NO ACTION
    );
    CREATE UNIQUE INDEX UX_ExternalError_ExternalResultId ON dbo.ExternalError(ExternalResultId);
END;
IF OBJECT_ID(N'dbo.ExternalCorrectiveAction', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ExternalCorrectiveAction
    (
        Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ExternalCorrectiveAction PRIMARY KEY,
        ExternalErrorId INT NOT NULL,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_ExternalCorrectiveAction_CreatedAt DEFAULT SYSDATETIME(),
        CreatedBy NVARCHAR(255) NULL,
        RootCause NVARCHAR(2000) NULL,
        ImmediateCorrection NVARCHAR(2000) NULL,
        CorrectiveActionText NVARCHAR(2000) NULL,
        PreventiveAction NVARCHAR(2000) NULL,
        EffectivenessEvidence NVARCHAR(2000) NULL,
        Status NVARCHAR(50) NOT NULL CONSTRAINT DF_ExternalCorrectiveAction_Status DEFAULT N'Đang xử lý',
        ReviewedAt DATETIME2 NULL,
        ReviewedBy NVARCHAR(255) NULL,
        CONSTRAINT FK_ExternalCorrectiveAction_ExternalError FOREIGN KEY (ExternalErrorId)
            REFERENCES dbo.ExternalError(Id) ON DELETE CASCADE
    );
    CREATE INDEX IX_ExternalCorrectiveAction_ExternalErrorId ON dbo.ExternalCorrectiveAction(ExternalErrorId);
END;

SELECT name
FROM sys.tables
WHERE name IN (
    'ExternalError',
    'ExternalCorrectiveAction'
);