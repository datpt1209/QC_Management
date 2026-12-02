/* Run once on the QC_Management database before using the review-close action. */
IF OBJECT_ID(N'dbo.ExternalResultReview', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ExternalResultReview
    (
        Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ExternalResultReview PRIMARY KEY,
        ExternalResultId INT NOT NULL,
        Decision NVARCHAR(50) NOT NULL CONSTRAINT DF_ExternalResultReview_Decision DEFAULT N'Đã đóng - Đạt',
        Comment NVARCHAR(2000) NOT NULL,
        ReviewedBy NVARCHAR(255) NULL,
        ReviewedAt DATETIME2 NOT NULL CONSTRAINT DF_ExternalResultReview_ReviewedAt DEFAULT SYSDATETIME(),
        CONSTRAINT FK_ExternalResultReview_ExternalResult FOREIGN KEY (ExternalResultId)
            REFERENCES dbo.ExternalResult(Id) ON DELETE NO ACTION
    );
    CREATE INDEX IX_ExternalResultReview_ExternalResultId_ReviewedAt
        ON dbo.ExternalResultReview(ExternalResultId, ReviewedAt DESC);
END;
