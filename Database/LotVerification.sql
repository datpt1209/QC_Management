-- Run once in the QC database. Creates an append-only history, without changing existing ranges/results.
IF OBJECT_ID(N'dbo.LotVerificationRecord', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LotVerificationRecord
    (
        Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
        FileId uniqueidentifier NOT NULL,
        StepNo int NOT NULL CHECK (StepNo > 0),
        DetailId int NOT NULL,
        State int NOT NULL CHECK (State BETWEEN 0 AND 4),
        AuthorId int NOT NULL,
        Author nvarchar(255) NOT NULL,
        ActorId int NOT NULL,
        Actor nvarchar(255) NOT NULL,
        RecordedAt datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
        Reason nvarchar(max) NOT NULL,
        Payload nvarchar(max) NOT NULL,
        CONSTRAINT UQ_LotVerification_Step UNIQUE (FileId, StepNo),
        CONSTRAINT CK_LotVerification_Return CHECK (State <> 3 OR LEN(LTRIM(RTRIM(Reason))) > 0),
        CONSTRAINT FK_LotVerification_Detail FOREIGN KEY (DetailId) REFERENCES dbo.ControlInfoDetail(Id)
    );
    CREATE INDEX IX_LotVerification_Detail ON dbo.LotVerificationRecord(DetailId, Id);
END;
