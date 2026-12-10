-- Run in the QC Management database before deploying the new application.
-- Existing devices keep their IDs and links; default status is Active.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF COL_LENGTH('dbo.Device','DeviceCode') IS NULL
    ALTER TABLE dbo.Device ADD DeviceCode nvarchar(50) NULL;
IF COL_LENGTH('dbo.Device','DeviceStatus') IS NULL
    ALTER TABLE dbo.Device ADD DeviceStatus nvarchar(20) NOT NULL CONSTRAINT DF_Device_DeviceStatus DEFAULT N'Active';
EXEC(N'UPDATE d SET DeviceCode=CONCAT(N''DEV-'', d.Id) FROM dbo.Device d WHERE d.DeviceCode IS NULL
 AND NOT EXISTS (SELECT 1 FROM dbo.Device x WHERE x.DeviceCode=CONCAT(N''DEV-'',d.Id));');
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.Device') AND name=N'UX_Device_DeviceCode')
    EXEC(N'CREATE UNIQUE INDEX UX_Device_DeviceCode ON dbo.Device(DeviceCode) WHERE DeviceCode IS NOT NULL;');
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE parent_object_id=OBJECT_ID(N'dbo.Device') AND name=N'CK_Device_DeviceStatus')
    EXEC(N'ALTER TABLE dbo.Device WITH CHECK ADD CONSTRAINT CK_Device_DeviceStatus CHECK (DeviceStatus IN (N''Active'',N''Maintenance'',N''Inactive''));');
COMMIT TRANSACTION;
