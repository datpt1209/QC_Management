-- Run once in the QC database before opening the TEa catalog.
IF OBJECT_ID(N'dbo.TestTeaCatalog', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TestTeaCatalog (
        TestId int NOT NULL PRIMARY KEY REFERENCES dbo.Test(Id) ON DELETE CASCADE,
        Sources nvarchar(max) NOT NULL CHECK (ISJSON(Sources) = 1),
        Revision rowversion NOT NULL
    );
END;
