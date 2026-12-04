IF OBJECT_ID(N'dbo.ExternalReportSnapshot', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ExternalReportSnapshot
    (
        Id INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ExternalReportSnapshot PRIMARY KEY,
        ReportType NVARCHAR(50) NOT NULL,
        ProgramName NVARCHAR(250) NULL,
        RoundName NVARCHAR(200) NULL,
        DeviceName NVARCHAR(200) NULL,
        CreatedAt DATETIME2 NOT NULL,
        CreatedBy NVARCHAR(255) NULL,
        [RowCount] INT NOT NULL,
        DataJson NVARCHAR(MAX) NOT NULL
    );

    CREATE INDEX IX_ExternalReportSnapshot_CreatedAt
        ON dbo.ExternalReportSnapshot(CreatedAt DESC);

    CREATE INDEX IX_ExternalReportSnapshot_ReportType
        ON dbo.ExternalReportSnapshot(ReportType);
END;
