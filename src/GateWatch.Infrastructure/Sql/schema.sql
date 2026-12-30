-- GateWatch schema for SQL Server. Safe to run more than once.
IF OBJECT_ID(N'dbo.Doors', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Doors
    (
        Id         varchar(32)   NOT NULL CONSTRAINT PK_Doors PRIMARY KEY,
        Name       nvarchar(100) NOT NULL,
        Site       nvarchar(100) NOT NULL,
        Restricted bit           NOT NULL
    );

    INSERT INTO dbo.Doors (Id, Name, Site, Restricted) VALUES
        ('N-LOBBY',  N'North Lobby',       N'North Campus', 0),
        ('N-LAB',    N'North Lab',         N'North Campus', 1),
        ('N-SERVER', N'North Server Room', N'North Campus', 1),
        ('S-LOBBY',  N'South Lobby',       N'South Campus', 0),
        ('S-STORE',  N'South Storage',     N'South Campus', 1),
        ('W-DOCK',   N'Warehouse Dock',    N'Warehouse',    0),
        ('W-CAGE',   N'Warehouse Cage',    N'Warehouse',    1);
END;

IF OBJECT_ID(N'dbo.Badges', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Badges
    (
        Id         varchar(32)   NOT NULL CONSTRAINT PK_Badges PRIMARY KEY,
        Department nvarchar(100) NOT NULL,
        Active     bit           NOT NULL
    );

    -- Made-up badges: B-1001 to B-1020. The last two are disabled.
    INSERT INTO dbo.Badges (Id, Department, Active)
    SELECT CONCAT('B-', 1000 + n),
           CASE n % 4 WHEN 0 THEN N'Facilities' WHEN 1 THEN N'Engineering' WHEN 2 THEN N'Operations' ELSE N'Logistics' END,
           CASE WHEN n > 18 THEN 0 ELSE 1 END
    FROM (VALUES (1),(2),(3),(4),(5),(6),(7),(8),(9),(10),
                 (11),(12),(13),(14),(15),(16),(17),(18),(19),(20)) AS numbers(n);
END;

IF OBJECT_ID(N'dbo.AccessEvents', N'U') IS NULL
BEGIN
    -- BadgeId has no foreign key on purpose: reads from unknown badges must be kept.
    CREATE TABLE dbo.AccessEvents
    (
        Id         uniqueidentifier  NOT NULL CONSTRAINT PK_AccessEvents PRIMARY KEY NONCLUSTERED,
        BadgeId    varchar(32)       NOT NULL,
        DoorId     varchar(32)       NOT NULL CONSTRAINT FK_AccessEvents_Doors REFERENCES dbo.Doors (Id),
        OccurredAt datetimeoffset(3) NOT NULL,
        Granted    bit               NOT NULL
    );

    -- Time-ordered storage suits the dashboard, which reads recent ranges.
    CREATE CLUSTERED INDEX IX_AccessEvents_OccurredAt ON dbo.AccessEvents (OccurredAt);
    -- Covers the history lookup that the worker runs for every event.
    CREATE INDEX IX_AccessEvents_Badge_Time ON dbo.AccessEvents (BadgeId, OccurredAt DESC) INCLUDE (DoorId, Granted);
END;

IF OBJECT_ID(N'dbo.Alerts', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Alerts
    (
        Id             uniqueidentifier  NOT NULL CONSTRAINT PK_Alerts PRIMARY KEY,
        EventId        uniqueidentifier  NOT NULL CONSTRAINT FK_Alerts_AccessEvents REFERENCES dbo.AccessEvents (Id),
        [Rule]         varchar(50)       NOT NULL,
        Severity       int               NOT NULL,
        BadgeId        varchar(32)       NOT NULL,
        DoorId         varchar(32)       NOT NULL,
        Message        nvarchar(400)     NOT NULL,
        RaisedAt       datetimeoffset(3) NOT NULL,
        AcknowledgedAt datetimeoffset(3) NULL,
        AcknowledgedBy nvarchar(100)     NULL,
        CONSTRAINT UQ_Alerts_Event_Rule UNIQUE (EventId, [Rule])
    );

    -- Small index that holds only alerts still waiting for someone.
    CREATE INDEX IX_Alerts_Open ON dbo.Alerts (RaisedAt DESC) WHERE AcknowledgedAt IS NULL;
END;
