/* Run once on QC_Managment after deploying the EQA approval update.
   Existing records are retained. */
USE QC_Managment;
GO

IF COL_LENGTH('dbo.ExternalResult', 'RunBy') IS NULL
    ALTER TABLE dbo.ExternalResult ADD RunBy NVARCHAR(255) NULL;
GO

IF COL_LENGTH('dbo.ExternalCorrectiveAction', 'ApprovalStatus') IS NULL
BEGIN
    ALTER TABLE dbo.ExternalCorrectiveAction
        ADD ApprovalStatus NVARCHAR(50) NOT NULL
            CONSTRAINT DF_ExternalCorrectiveAction_ApprovalStatus
            DEFAULT N'Chưa gửi duyệt' WITH VALUES;
END;
GO

IF COL_LENGTH('dbo.ExternalCorrectiveAction', 'ReviewComment') IS NULL
    ALTER TABLE dbo.ExternalCorrectiveAction ADD ReviewComment NVARCHAR(2000) NULL;
GO

IF COL_LENGTH('dbo.ExternalCorrectiveAction', 'ApprovedBy') IS NULL
    ALTER TABLE dbo.ExternalCorrectiveAction ADD ApprovedBy NVARCHAR(255) NULL;
GO

IF COL_LENGTH('dbo.ExternalCorrectiveAction', 'ApprovedAt') IS NULL
    ALTER TABLE dbo.ExternalCorrectiveAction ADD ApprovedAt DATETIME2 NULL;
GO

SELECT 'ExternalResult.RunBy' AS AddedColumn
WHERE COL_LENGTH('dbo.ExternalResult', 'RunBy') IS NOT NULL
UNION ALL
SELECT 'ExternalCorrectiveAction.ApprovalStatus'
WHERE COL_LENGTH('dbo.ExternalCorrectiveAction', 'ApprovalStatus') IS NOT NULL
UNION ALL
SELECT 'ExternalCorrectiveAction.ReviewComment'
WHERE COL_LENGTH('dbo.ExternalCorrectiveAction', 'ReviewComment') IS NOT NULL
UNION ALL
SELECT 'ExternalCorrectiveAction.ApprovedBy'
WHERE COL_LENGTH('dbo.ExternalCorrectiveAction', 'ApprovedBy') IS NOT NULL
UNION ALL
SELECT 'ExternalCorrectiveAction.ApprovedAt'
WHERE COL_LENGTH('dbo.ExternalCorrectiveAction', 'ApprovedAt') IS NOT NULL;
