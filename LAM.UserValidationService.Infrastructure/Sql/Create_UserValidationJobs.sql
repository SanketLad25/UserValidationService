USE [LAMUserValidation];
GO

IF OBJECT_ID(N'dbo.UserValidationJobs', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.UserValidationJobs
    (
        JobId NVARCHAR(64) NOT NULL CONSTRAINT PK_UserValidationJobs PRIMARY KEY,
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
        ErrorMessage NVARCHAR(4000) NULL
    );

    CREATE INDEX IX_UserValidationJobs_UvSub
        ON dbo.UserValidationJobs(UV_SUB, LastUpdatedDate DESC);
END;
GO
