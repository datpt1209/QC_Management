-- Run once before deploying the annual/monthly EQA planner. Safe to rerun.
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF COL_LENGTH('dbo.ExternalProgram', 'ProgramCode') IS NULL
    ALTER TABLE dbo.ExternalProgram ADD ProgramCode nvarchar(100) NULL;
IF COL_LENGTH('dbo.ExternalRound', 'PlanYear') IS NULL
    ALTER TABLE dbo.ExternalRound ADD PlanYear int NULL;
IF COL_LENGTH('dbo.ExternalRound', 'PlanMonth') IS NULL
    ALTER TABLE dbo.ExternalRound ADD PlanMonth int NULL;
IF COL_LENGTH('dbo.ExternalRound', 'SubmissionDeadline') IS NULL
    ALTER TABLE dbo.ExternalRound ADD SubmissionDeadline date NULL;
IF COL_LENGTH('dbo.ExternalRound', 'ExpectedReportDate') IS NULL
    ALTER TABLE dbo.ExternalRound ADD ExpectedReportDate date NULL;
IF COL_LENGTH('dbo.ExternalRound', 'PlannedRunNote') IS NULL
    ALTER TABLE dbo.ExternalRound ADD PlannedRunNote nvarchar(250) NULL;
IF COL_LENGTH('dbo.ExternalRound', 'SchedulePerformedAt') IS NULL
    ALTER TABLE dbo.ExternalRound ADD SchedulePerformedAt date NULL;
IF COL_LENGTH('dbo.ExternalRound', 'SchedulePerformedBy') IS NULL
    ALTER TABLE dbo.ExternalRound ADD SchedulePerformedBy nvarchar(500) NULL;
IF COL_LENGTH('dbo.ExternalRound', 'SubmittedAt') IS NULL
    ALTER TABLE dbo.ExternalRound ADD SubmittedAt date NULL;
IF COL_LENGTH('dbo.ExternalRound', 'PlannedRunOverride') IS NULL
    ALTER TABLE dbo.ExternalRound ADD PlannedRunOverride date NULL;
COMMIT TRANSACTION;
