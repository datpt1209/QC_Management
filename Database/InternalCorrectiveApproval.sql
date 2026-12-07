SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF COL_LENGTH('dbo.CorrectiveActions','ApprovalStatus') IS NULL
BEGIN
 ALTER TABLE dbo.CorrectiveActions ADD ApprovalStatus nvarchar(50) NOT NULL CONSTRAINT DF_IQC_ApprovalStatus DEFAULT N'Chưa gửi duyệt',
 SubmittedAt datetime2 NULL, SubmittedBy nvarchar(255) NULL,
 ApprovedAt datetime2 NULL, ApprovedBy nvarchar(255) NULL,
 ReviewedAt datetime2 NULL, ReviewedBy nvarchar(255) NULL,
 ReviewComment nvarchar(max) NULL, EffectivenessEvidence nvarchar(max) NULL;
 EXEC sp_executesql N'UPDATE c SET ApprovalStatus=N''Hoàn thành theo quy trình cũ'' FROM dbo.CorrectiveActions c JOIN dbo.InternalErrors e ON e.Id=c.InternalErrorId WHERE e.IsResolved=1 AND c.ActionCompletedAt IS NOT NULL';
END;
COMMIT TRANSACTION;
