USE [LAMUserValidation];
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
GO

IF OBJECT_ID(N'dbo.LAMDummyEmployees', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LAMDummyEmployees
    (
        UV_SUB INT NOT NULL,
        EMPID NVARCHAR(128) NOT NULL,
        DOMAIN NVARCHAR(50) NOT NULL,
        CONSTRAINT PK_LAMDummyEmployees PRIMARY KEY (UV_SUB, EMPID, DOMAIN)
    );
END;
GO

MERGE dbo.LAMDummyEmployees AS target
USING (VALUES
    (123, N'EMP001', N'EXAMPLE.COM'),
    (123, N'EMP002', N'EXAMPLE.COM'),
    (123, N'EMP003', N'EXAMPLE.NET'),
    (123, N'EMP004', N'EXAMPLE.NET'),
    (124, N'EMP101', N'EXAMPLE.COM'),
    (124, N'EMP102', N'EXAMPLE.NET'))
AS source(UV_SUB, EMPID, DOMAIN)
ON target.UV_SUB = source.UV_SUB
   AND target.EMPID = source.EMPID
   AND target.DOMAIN = source.DOMAIN
WHEN NOT MATCHED THEN
    INSERT (UV_SUB, EMPID, DOMAIN)
    VALUES (source.UV_SUB, source.EMPID, source.DOMAIN);
GO

IF OBJECT_ID(N'dbo.LAMDummyAdDomainConfiguration', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LAMDummyAdDomainConfiguration
    (
        Id INT NOT NULL,
        userid NVARCHAR(128) NOT NULL,
        password NVARCHAR(256) NOT NULL,
        ldap_port INT NOT NULL,
        domain NVARCHAR(50) NOT NULL
            CONSTRAINT PK_LAMDummyAdDomainConfiguration PRIMARY KEY,
        emprange NVARCHAR(256) NULL,
        domaininrepo NVARCHAR(256) NULL,
        iscancelled BIT NOT NULL CONSTRAINT DF_LAMDummyAd_Cancelled DEFAULT (0)
    );
END;
GO

MERGE dbo.LAMDummyAdDomainConfiguration AS target
USING (VALUES
    (1, N'dummy-service-user', N'DummyPassword!', 389,
     N'EXAMPLE.COM', N'100-999', N'DC=example,DC=com', 0),
    (2, N'dummy-service-user', N'DummyPassword!', 389,
     N'EXAMPLE.NET', N'100-999', N'DC=example,DC=net', 0))
AS source(Id, userid, password, ldap_port, domain, emprange, domaininrepo, iscancelled)
ON target.domain = source.domain
WHEN MATCHED THEN UPDATE SET
    Id = source.Id,
    userid = source.userid,
    password = source.password,
    ldap_port = source.ldap_port,
    emprange = source.emprange,
    domaininrepo = source.domaininrepo,
    iscancelled = source.iscancelled
WHEN NOT MATCHED THEN
    INSERT (Id, userid, password, ldap_port, domain, emprange, domaininrepo, iscancelled)
    VALUES (source.Id, source.userid, source.password, source.ldap_port, source.domain,
            source.emprange, source.domaininrepo, source.iscancelled);
GO

IF OBJECT_ID(N'dbo.LAMUserValidationEmployeeDetails', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.LAMUserValidationEmployeeDetails
    (
        EMPID NVARCHAR(128) NOT NULL,
        EMPEMAIL NVARCHAR(256) NULL,
        EMPGRADE NVARCHAR(50) NULL,
        EMPGROUP NVARCHAR(100) NULL,
        EMPDESIGNATION NVARCHAR(256) NULL,
        EMPDEPARTMENT NVARCHAR(256) NULL,
        RAID NVARCHAR(128) NULL,
        RANAME NVARCHAR(256) NULL,
        RAEMAIL NVARCHAR(256) NULL,
        RAGRADE NVARCHAR(50) NULL,
        RAGROUP NVARCHAR(100) NULL,
        RADESIGNATION NVARCHAR(256) NULL,
        DOMAIN NVARCHAR(50) NOT NULL,
        LastUpdatedDate DATETIME2 NOT NULL
            CONSTRAINT DF_LAMUserValidationEmployeeDetails_LastUpdated DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT PK_LAMUserValidationEmployeeDetails PRIMARY KEY (EMPID, DOMAIN)
    );

    CREATE INDEX IX_LAMUserValidationEmployeeDetails_Domain
        ON dbo.LAMUserValidationEmployeeDetails(DOMAIN, EMPID);
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_LA_GetValidUserList_New
    @UV_SUB INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT CONVERT(INT, 1) AS RunDate;

    SELECT
        EMPID AS UV_EMPID,
        DOMAIN
    FROM dbo.LAMDummyEmployees
    WHERE UV_SUB = @UV_SUB
    ORDER BY DOMAIN, EMPID;
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_LA_AuthGAL_DetailsFromDB
    @Domain VARCHAR(50)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        Id,
        userid,
        password,
        ldap_port,
        domain,
        emprange,
        domaininrepo,
        iscancelled
    FROM dbo.LAMDummyAdDomainConfiguration
    WHERE domain = @Domain
       OR domain = UPPER(@Domain);
END;
GO

CREATE OR ALTER PROCEDURE dbo.usp_LA_Insert_UV_RM_Details
    @UV_EmployeeXML NVARCHAR(MAX)
AS
BEGIN
    SET NOCOUNT ON;
    SET ANSI_NULLS ON;
    SET QUOTED_IDENTIFIER ON;
    SET ANSI_PADDING ON;

    DECLARE @doc XML;
    BEGIN TRY
        SET @doc = TRY_CONVERT(XML, @UV_EmployeeXML);
        IF @doc IS NULL
            THROW 50001, 'UV_EmployeeXML is not valid XML.', 1;

        ;WITH EmployeeData AS
        (
            SELECT
                Emp.value('(EMPID)[1]', 'NVARCHAR(128)') AS EMPID,
                Emp.value('(EMPEMAIL)[1]', 'NVARCHAR(256)') AS EMPEMAIL,
                Emp.value('(EMPGRADE)[1]', 'NVARCHAR(50)') AS EMPGRADE,
                Emp.value('(EMPGROUP)[1]', 'NVARCHAR(100)') AS EMPGROUP,
                Emp.value('(EMPDESIGNATION)[1]', 'NVARCHAR(256)') AS EMPDESIGNATION,
                Emp.value('(EMPDEPARTMENT)[1]', 'NVARCHAR(256)') AS EMPDEPARTMENT,
                Emp.value('(RAID)[1]', 'NVARCHAR(128)') AS RAID,
                Emp.value('(RANAME)[1]', 'NVARCHAR(256)') AS RANAME,
                Emp.value('(RAEMAIL)[1]', 'NVARCHAR(256)') AS RAEMAIL,
                Emp.value('(RAGRADE)[1]', 'NVARCHAR(50)') AS RAGRADE,
                Emp.value('(RAGROUP)[1]', 'NVARCHAR(100)') AS RAGROUP,
                Emp.value('(RADESIGNATION)[1]', 'NVARCHAR(256)') AS RADESIGNATION,
                Emp.value('(DOMAIN)[1]', 'NVARCHAR(50)') AS DOMAIN
            FROM @doc.nodes('/UVEmployees/Employee') AS Node(Emp)
        )
        UPDATE target SET
            EMPEMAIL = source.EMPEMAIL,
            EMPGRADE = source.EMPGRADE,
            EMPGROUP = source.EMPGROUP,
            EMPDESIGNATION = source.EMPDESIGNATION,
            EMPDEPARTMENT = source.EMPDEPARTMENT,
            RAID = source.RAID,
            RANAME = source.RANAME,
            RAEMAIL = source.RAEMAIL,
            RAGRADE = source.RAGRADE,
            RAGROUP = source.RAGROUP,
            RADESIGNATION = source.RADESIGNATION,
            LastUpdatedDate = SYSUTCDATETIME()
        FROM dbo.LAMUserValidationEmployeeDetails AS target
        JOIN EmployeeData AS source
          ON target.EMPID = source.EMPID
         AND target.DOMAIN = source.DOMAIN;

        ;WITH EmployeeData AS
        (
            SELECT
                Emp.value('(EMPID)[1]', 'NVARCHAR(128)') AS EMPID,
                Emp.value('(EMPEMAIL)[1]', 'NVARCHAR(256)') AS EMPEMAIL,
                Emp.value('(EMPGRADE)[1]', 'NVARCHAR(50)') AS EMPGRADE,
                Emp.value('(EMPGROUP)[1]', 'NVARCHAR(100)') AS EMPGROUP,
                Emp.value('(EMPDESIGNATION)[1]', 'NVARCHAR(256)') AS EMPDESIGNATION,
                Emp.value('(EMPDEPARTMENT)[1]', 'NVARCHAR(256)') AS EMPDEPARTMENT,
                Emp.value('(RAID)[1]', 'NVARCHAR(128)') AS RAID,
                Emp.value('(RANAME)[1]', 'NVARCHAR(256)') AS RANAME,
                Emp.value('(RAEMAIL)[1]', 'NVARCHAR(256)') AS RAEMAIL,
                Emp.value('(RAGRADE)[1]', 'NVARCHAR(50)') AS RAGRADE,
                Emp.value('(RAGROUP)[1]', 'NVARCHAR(100)') AS RAGROUP,
                Emp.value('(RADESIGNATION)[1]', 'NVARCHAR(256)') AS RADESIGNATION,
                Emp.value('(DOMAIN)[1]', 'NVARCHAR(50)') AS DOMAIN
            FROM @doc.nodes('/UVEmployees/Employee') AS Node(Emp)
        )
        INSERT INTO dbo.LAMUserValidationEmployeeDetails (
            EMPID, EMPEMAIL, EMPGRADE, EMPGROUP, EMPDESIGNATION, EMPDEPARTMENT,
            RAID, RANAME, RAEMAIL, RAGRADE, RAGROUP, RADESIGNATION,
            DOMAIN, LastUpdatedDate)
        SELECT
            source.EMPID, source.EMPEMAIL, source.EMPGRADE, source.EMPGROUP,
            source.EMPDESIGNATION, source.EMPDEPARTMENT, source.RAID, source.RANAME,
            source.RAEMAIL, source.RAGRADE, source.RAGROUP, source.RADESIGNATION,
            source.DOMAIN, SYSUTCDATETIME()
        FROM EmployeeData AS source
        WHERE NOT EXISTS
        (
            SELECT 1
            FROM dbo.LAMUserValidationEmployeeDetails AS target
            WHERE target.EMPID = source.EMPID
              AND target.DOMAIN = source.DOMAIN
        );
    END TRY
    BEGIN CATCH
        THROW;
    END CATCH;
END;
GO
