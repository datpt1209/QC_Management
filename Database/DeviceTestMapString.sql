-- Run before deploying to databases which do not yet have the server mapping column.
IF COL_LENGTH(N'dbo.Device_Test', N'MapString') IS NULL
BEGIN
    ALTER TABLE dbo.Device_Test ADD MapString nvarchar(250) NULL;
END;
