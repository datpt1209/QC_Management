-- Run in the QC Management database after DeviceStatusMigration.sql.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF COL_LENGTH('dbo.Device','Manufacturer') IS NULL ALTER TABLE dbo.Device ADD Manufacturer nvarchar(150) NULL;
IF COL_LENGTH('dbo.Device','ModelName') IS NULL ALTER TABLE dbo.Device ADD ModelName nvarchar(150) NULL;
IF COL_LENGTH('dbo.Device','SerialNumber') IS NULL ALTER TABLE dbo.Device ADD SerialNumber nvarchar(100) NULL;
IF COL_LENGTH('dbo.Device','CountryOfOrigin') IS NULL ALTER TABLE dbo.Device ADD CountryOfOrigin nvarchar(100) NULL;
IF COL_LENGTH('dbo.Device','AssetNumber') IS NULL ALTER TABLE dbo.Device ADD AssetNumber nvarchar(100) NULL;
IF COL_LENGTH('dbo.Device','Location') IS NULL ALTER TABLE dbo.Device ADD Location nvarchar(150) NULL;
IF COL_LENGTH('dbo.Device','Supplier') IS NULL ALTER TABLE dbo.Device ADD Supplier nvarchar(150) NULL;
IF COL_LENGTH('dbo.Device','ServiceContact') IS NULL ALTER TABLE dbo.Device ADD ServiceContact nvarchar(150) NULL;
IF COL_LENGTH('dbo.Device','IpAddress') IS NULL ALTER TABLE dbo.Device ADD IpAddress nvarchar(100) NULL;
IF COL_LENGTH('dbo.Device','DeviceNotes') IS NULL ALTER TABLE dbo.Device ADD DeviceNotes nvarchar(1000) NULL;
IF COL_LENGTH('dbo.Device','ManufactureYear') IS NULL ALTER TABLE dbo.Device ADD ManufactureYear int NULL;
IF COL_LENGTH('dbo.Device','InstallationDate') IS NULL ALTER TABLE dbo.Device ADD InstallationDate date NULL;
IF COL_LENGTH('dbo.Device','WarrantyEndDate') IS NULL ALTER TABLE dbo.Device ADD WarrantyEndDate date NULL;
COMMIT TRANSACTION;
