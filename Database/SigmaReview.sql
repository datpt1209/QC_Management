-- Run once in the QC database before using Six Sigma reviews.
IF OBJECT_ID(N'dbo.SigmaReview', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SigmaReview
    (
        Id int IDENTITY(1,1) NOT NULL PRIMARY KEY,
        FileId uniqueidentifier NOT NULL,
        StepNo int NOT NULL CHECK (StepNo > 0),
        Revision int NOT NULL CHECK (Revision > 0),
        State int NOT NULL CHECK (State BETWEEN 0 AND 3),
        AuthorId int NOT NULL,
        Author nvarchar(255) NOT NULL,
        ActorId int NOT NULL,
        Actor nvarchar(255) NOT NULL,
        RecordedAt datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
        Device nvarchar(512) NOT NULL,
        PeriodStart date NOT NULL,
        PeriodEnd date NOT NULL,
        Scope nvarchar(max) NOT NULL,
        Reason nvarchar(max) NOT NULL,
        Payload nvarchar(max) NOT NULL,
        CONSTRAINT UQ_SigmaReview_Step UNIQUE(FileId, StepNo),
        CONSTRAINT CK_SigmaReview_Return CHECK (State <> 3 OR LEN(LTRIM(RTRIM(Reason))) > 0)
    );
END;
