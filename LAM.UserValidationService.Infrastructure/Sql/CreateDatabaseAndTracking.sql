/*
Execute in a SQL Server context with CREATE DATABASE permissions.
This script is safe to execute repeatedly.
*/
IF DB_ID(N'LAMUserValidation') IS NULL
BEGIN
    CREATE DATABASE [LAMUserValidation];
END;
GO

USE [LAMUserValidation];
GO

IF OBJECT_ID(N'dbo.UserValidationJobs', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.UserValidationJobs
    (
        JobId NVARCHAR(64) NOT NULL,
        UV_SUB INT NOT NULL,
        TotalRecords INT NOT NULL CONSTRAINT DF_UserValidationJobs_Total DEFAULT (0),
        ProcessedRecords INT NOT NULL CONSTRAINT DF_UserValidationJobs_Processed DEFAULT (0),
        SuccessfulRecords INT NOT NULL CONSTRAINT DF_UserValidationJobs_Successful DEFAULT (0),
        FailedRecords INT NOT NULL CONSTRAINT DF_UserValidationJobs_Failed DEFAULT (0),
        PendingRecords INT NOT NULL CONSTRAINT DF_UserValidationJobs_Pending DEFAULT (0),
        CurrentDomain NVARCHAR(50) NULL,
        ProcessingPercentage INT NOT NULL CONSTRAINT DF_UserValidationJobs_Percentage DEFAULT (0),
        JobStatus NVARCHAR(32) NOT NULL,
        StartedDate DATETIMEOFFSET NULL,
        CompletedDate DATETIMEOFFSET NULL,
        LastUpdatedDate DATETIMEOFFSET NULL,
        ErrorMessage NVARCHAR(4000) NULL,
        CONSTRAINT PK_UserValidationJobs PRIMARY KEY (JobId),
        CONSTRAINT CK_UserValidationJobs_Percentage
            CHECK (ProcessingPercentage >= 0 AND ProcessingPercentage <= 100),
        CONSTRAINT CK_UserValidationJobs_Counters
            CHECK (
                ProcessedRecords >= 0
                AND SuccessfulRecords >= 0
                AND FailedRecords >= 0
                AND PendingRecords >= 0)
    );
END;
GO

IF COL_LENGTH(N'dbo.UserValidationJobs', N'JobId') IS NOT NULL
BEGIN
    IF NOT EXISTS (
        SELECT 1
        FROM sys.indexes
        WHERE object_id = OBJECT_ID(N'dbo.UserValidationJobs')
          AND name = N'IX_UserValidationJobs_UvSub_LastUpdated')
    BEGIN
        CREATE INDEX IX_UserValidationJobs_UvSub_LastUpdated
            ON dbo.UserValidationJobs(UV_SUB, LastUpdatedDate DESC)
            INCLUDE (JobStatus, ProcessedRecords, FailedRecords);
    END;
END;
GO

IF OBJECT_ID(N'dbo.UserValidationEmployeeFailures', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.UserValidationEmployeeFailures
    (
        FailureId BIGINT IDENTITY(1,1) NOT NULL,
        JobId NVARCHAR(64) NOT NULL,
        UV_SUB INT NOT NULL,
        EmployeeId NVARCHAR(128) NULL,
        Domain NVARCHAR(50) NULL,
        ErrorCategory NVARCHAR(64) NOT NULL,
        Reason NVARCHAR(2000) NOT NULL,
        CreatedDate DATETIME2 NOT NULL
            CONSTRAINT DF_UserValidationEmployeeFailures_Created DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT PK_UserValidationEmployeeFailures PRIMARY KEY (FailureId),
        CONSTRAINT FK_UserValidationEmployeeFailures_Jobs
            FOREIGN KEY (JobId) REFERENCES dbo.UserValidationJobs(JobId)
            ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.indexes
    WHERE object_id = OBJECT_ID(N'dbo.UserValidationEmployeeFailures')
      AND name = N'IX_UserValidationEmployeeFailures_JobId')
BEGIN
    CREATE INDEX IX_UserValidationEmployeeFailures_JobId
        ON dbo.UserValidationEmployeeFailures(JobId, CreatedDate DESC)
        INCLUDE (EmployeeId, Domain, ErrorCategory);
END;
GO
