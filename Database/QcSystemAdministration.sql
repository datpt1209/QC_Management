-- Run once in the QC Management application database, using an authorized SQL account.
IF OBJECT_ID(N'dbo.QcSystemSettings', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.QcSystemSettings (
      SettingKey NVARCHAR(100) NOT NULL PRIMARY KEY,
      SettingValue NVARCHAR(MAX) NOT NULL
    );
END;
IF OBJECT_ID(N'dbo.QcSystemAudit', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.QcSystemAudit (
      Id BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
      CreatedAt DATETIME2(0) NOT NULL DEFAULT SYSDATETIME(),
      UserId INT NOT NULL,
      UserName NVARCHAR(200) NOT NULL,
      ActionName NVARCHAR(100) NOT NULL,
      Detail NVARCHAR(MAX) NULL
    );
END;
