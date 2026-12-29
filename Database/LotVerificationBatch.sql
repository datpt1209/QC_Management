-- Run once in the QC database (test on a backup first).
-- New grouped verification snapshots and device/test method catalog.
-- Does not alter existing single-range verification records, LOT ranges or IQC results.
IF OBJECT_ID(N'dbo.LotVerificationBatch', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LotVerificationBatch
    (
        Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
        FileId uniqueidentifier NOT NULL,
        StepNo int NOT NULL CHECK (StepNo > 0),
        DeviceId int NOT NULL,
        Title nvarchar(255) NOT NULL,
        BatchDate date NOT NULL,
        State int NOT NULL CHECK (State BETWEEN 0 AND 4),
        AuthorId int NOT NULL,
        Author nvarchar(255) NOT NULL,
        ActorId int NOT NULL,
        Actor nvarchar(255) NOT NULL,
        RecordedAt datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
        Reason nvarchar(max) NOT NULL,
        Payload nvarchar(max) NOT NULL,
        CONSTRAINT UQ_LotVerificationBatch_Step UNIQUE (FileId, StepNo),
        CONSTRAINT CK_LotVerificationBatch_Return CHECK (State <> 3 OR LEN(LTRIM(RTRIM(Reason))) > 0)
    );
    CREATE INDEX IX_LotVerificationBatch_Device ON dbo.LotVerificationBatch(DeviceId, Id);
END;
IF OBJECT_ID(N'dbo.QcAnalyticalMethod', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.QcAnalyticalMethod
    (
        Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
        DeviceId int NOT NULL,
        TestId int NOT NULL,
        Method nvarchar(500) NOT NULL,
        UpdatedById int NOT NULL,
        UpdatedBy nvarchar(255) NOT NULL,
        UpdatedAt datetime2 NOT NULL,
        CONSTRAINT UQ_QcAnalyticalMethod_DeviceTest UNIQUE (DeviceId, TestId),
        CONSTRAINT CK_QcAnalyticalMethod_Method CHECK (LEN(LTRIM(RTRIM(Method))) > 0),
        CONSTRAINT FK_QcAnalyticalMethod_Device FOREIGN KEY (DeviceId) REFERENCES dbo.Device(Id),
        CONSTRAINT FK_QcAnalyticalMethod_Test FOREIGN KEY (TestId) REFERENCES dbo.Test(Id)
    );
END;
