IF
  NOT EXISTS (
    SELECT 1
    FROM [sys].[columns]
    WHERE [name] = N'RepositoryId' AND [object_id] = OBJECT_ID(N'[dbo].[Repos]')
  )
  BEGIN
    ALTER TABLE [dbo].[Repos] ADD [RepositoryId] BIGINT NULL;
  END;
GO

CREATE OR ALTER PROCEDURE [dbo].[Repos_GetStored]
AS
BEGIN
  SET NOCOUNT ON;
  SELECT
    [Names].[Repository],
    [Repos].[RepositoryId]
  FROM (
    SELECT [Repository] FROM [dbo].[Repos]
    UNION
    SELECT [Repository] FROM [dbo].[PullRequests]
    UNION
    SELECT [Repository] FROM [dbo].[Issues]
  ) AS [Names]
  LEFT JOIN [dbo].[Repos] AS [Repos] ON [Names].[Repository] = [Repos].[Repository]
  ORDER BY [Names].[Repository];
END;
GO

CREATE OR ALTER PROCEDURE [dbo].[Repos_RecordIds]
  @repositories NVARCHAR(MAX)
AS
BEGIN
  SET NOCOUNT ON;
  -- Each entry is 'id:owner/name'; a repository name never contains ':' or ','.
  UPDATE [Repos]
  SET [RepositoryId] = [Source].[RepositoryId]
  FROM [dbo].[Repos] AS [Repos]
  INNER JOIN (
    SELECT
      TRY_CAST(
        CASE WHEN [Entry].[Separator] > 1 THEN LEFT([Entry].[Value], [Entry].[Separator] - 1) END
        AS BIGINT
      )   AS [RepositoryId],
      CASE
        WHEN [Entry].[Separator] > 1 THEN SUBSTRING([Entry].[Value], [Entry].[Separator] + 1, 450)
      END AS [Repository]
    FROM (
      SELECT
        [Trimmed].[Value],
        CHARINDEX(N':', [Trimmed].[Value]) AS [Separator]
      FROM (
        SELECT TRIM([value]) AS [Value]
        FROM STRING_SPLIT(@repositories, N',')
      ) AS [Trimmed]
    ) AS [Entry]
  ) AS [Source] ON [Repos].[Repository] = [Source].[Repository]
  WHERE [Source].[RepositoryId] IS NOT NULL
    AND (
      [Repos].[RepositoryId] IS NULL
      OR [Repos].[RepositoryId] < [Source].[RepositoryId]
      OR [Repos].[RepositoryId] > [Source].[RepositoryId]
    );
END;
GO

CREATE OR ALTER PROCEDURE [dbo].[Repos_Rename]
  @oldName NVARCHAR(450),
  @newName NVARCHAR(450),
  @repositoryId BIGINT
AS
BEGIN
  SET NOCOUNT ON;
  SET XACT_ABORT ON;
  DECLARE @PollingStateKeys TABLE ([OldKey] NVARCHAR(256) NOT NULL, [NewKey] NVARCHAR(256) NOT NULL);
  -- The event poller's keys for a repository; a GitHub owner/name is at most 140 characters, so they fit the key column.
  INSERT INTO @PollingStateKeys ([OldKey], [NewKey])
  SELECT
    CAST(N'events.repo.etag:' + @oldName AS NVARCHAR(256)) AS [OldKey],
    CAST(N'events.repo.etag:' + @newName AS NVARCHAR(256)) AS [NewKey];
  INSERT INTO @PollingStateKeys ([OldKey], [NewKey])
  SELECT
    CAST(N'events.repo.lastid:' + @oldName AS NVARCHAR(256)) AS [OldKey],
    CAST(N'events.repo.lastid:' + @newName AS NVARCHAR(256)) AS [NewKey];
  INSERT INTO @PollingStateKeys ([OldKey], [NewKey])
  SELECT
    CAST(N'events.repo.seen:' + @oldName AS NVARCHAR(256)) AS [OldKey],
    CAST(N'events.repo.seen:' + @newName AS NVARCHAR(256)) AS [NewKey];
  BEGIN TRANSACTION;
  -- The collation is case-insensitive, so a rename that only changes case finds the same rows under both names:
  -- the merge below would delete them, so it only runs for a genuinely different name and the rows are just renamed.
  IF @oldName <> @newName
    BEGIN
      -- Where both names hold the same item, the row with the newer LastUpdated wins (the new name's on a tie) and
      -- keeps its own assignees and commit authors.
      DECLARE @OldPullRequestsWin TABLE ([Id] INT NOT NULL PRIMARY KEY);
      INSERT INTO @OldPullRequestsWin ([Id])
      SELECT [Old].[Id]
      FROM [dbo].[PullRequests] AS [Old]
      INNER JOIN [dbo].[PullRequests] AS [New] ON [New].[Repository] = @newName AND [Old].[Id] = [New].[Id]
      WHERE [Old].[Repository] = @oldName AND [Old].[LastUpdated] > [New].[LastUpdated];

      DELETE FROM [New]
      FROM [dbo].[PullRequestAssignees] AS [New]
      WHERE [New].[Repository] = @newName
        AND EXISTS (
          SELECT 1 FROM @OldPullRequestsWin AS [Win]
          WHERE [Win].[Id] = [New].[Id]
        );
      DELETE FROM [New]
      FROM [dbo].[PullRequestCommitAuthors] AS [New]
      WHERE [New].[Repository] = @newName
        AND EXISTS (
          SELECT 1 FROM @OldPullRequestsWin AS [Win]
          WHERE [Win].[Id] = [New].[Id]
        );
      DELETE FROM [New]
      FROM [dbo].[PullRequests] AS [New]
      WHERE [New].[Repository] = @newName
        AND EXISTS (
          SELECT 1 FROM @OldPullRequestsWin AS [Win]
          WHERE [Win].[Id] = [New].[Id]
        );

      DELETE FROM [Old]
      FROM [dbo].[PullRequestAssignees] AS [Old]
      WHERE [Old].[Repository] = @oldName
        AND (
          EXISTS (
            SELECT 1 FROM [dbo].[PullRequests] AS [New]
            WHERE [New].[Repository] = @newName AND [New].[Id] = [Old].[Id]
          )
          OR EXISTS (
            SELECT 1 FROM [dbo].[PullRequestAssignees] AS [New]
            WHERE [New].[Repository] = @newName AND [New].[Id] = [Old].[Id]
          )
        );
      DELETE FROM [Old]
      FROM [dbo].[PullRequestCommitAuthors] AS [Old]
      WHERE [Old].[Repository] = @oldName
        AND (
          EXISTS (
            SELECT 1 FROM [dbo].[PullRequests] AS [New]
            WHERE [New].[Repository] = @newName AND [New].[Id] = [Old].[Id]
          )
          OR EXISTS (
            SELECT 1
            FROM [dbo].[PullRequestCommitAuthors] AS [New]
            WHERE [New].[Repository] = @newName AND [New].[Id] = [Old].[Id]
          )
        );
      DELETE FROM [Old]
      FROM [dbo].[PullRequests] AS [Old]
      WHERE [Old].[Repository] = @oldName
        AND EXISTS (
          SELECT 1 FROM [dbo].[PullRequests] AS [New]
          WHERE [New].[Repository] = @newName AND [New].[Id] = [Old].[Id]
        );

      DECLARE @OldIssuesWin TABLE ([Id] INT NOT NULL PRIMARY KEY);
      INSERT INTO @OldIssuesWin ([Id])
      SELECT [Old].[Id]
      FROM [dbo].[Issues] AS [Old]
      INNER JOIN [dbo].[Issues] AS [New] ON [New].[Repository] = @newName AND [Old].[Id] = [New].[Id]
      WHERE [Old].[Repository] = @oldName AND [Old].[LastUpdated] > [New].[LastUpdated];

      DELETE FROM [New]
      FROM [dbo].[IssueAssignees] AS [New]
      WHERE [New].[Repository] = @newName
        AND EXISTS (
          SELECT 1 FROM @OldIssuesWin AS [Win]
          WHERE [Win].[Id] = [New].[Id]
        );
      DELETE FROM [New]
      FROM [dbo].[Issues] AS [New]
      WHERE [New].[Repository] = @newName
        AND EXISTS (
          SELECT 1 FROM @OldIssuesWin AS [Win]
          WHERE [Win].[Id] = [New].[Id]
        );

      DELETE FROM [Old]
      FROM [dbo].[IssueAssignees] AS [Old]
      WHERE [Old].[Repository] = @oldName
        AND (
          EXISTS (
            SELECT 1 FROM [dbo].[Issues] AS [New]
            WHERE [New].[Repository] = @newName AND [New].[Id] = [Old].[Id]
          )
          OR EXISTS (
            SELECT 1 FROM [dbo].[IssueAssignees] AS [New]
            WHERE [New].[Repository] = @newName AND [New].[Id] = [Old].[Id]
          )
        );
      DELETE FROM [Old]
      FROM [dbo].[Issues] AS [Old]
      WHERE [Old].[Repository] = @oldName
        AND EXISTS (
          SELECT 1 FROM [dbo].[Issues] AS [New]
          WHERE [New].[Repository] = @newName AND [New].[Id] = [Old].[Id]
        );

      DELETE FROM [New]
      FROM [dbo].[DependencyBranches] AS [New]
      INNER JOIN [dbo].[DependencyBranches] AS [Old] ON [Old].[Repository] = @oldName AND [New].[Branch] = [Old].[Branch]
      WHERE [New].[Repository] = @newName AND [Old].[LastUpdated] > [New].[LastUpdated];
      DELETE FROM [Old]
      FROM [dbo].[DependencyBranches] AS [Old]
      WHERE [Old].[Repository] = @oldName
        AND EXISTS (
          SELECT 1 FROM [dbo].[DependencyBranches] AS [New]
          WHERE [New].[Repository] = @newName AND [New].[Branch] = [Old].[Branch]
        );

      DELETE FROM [States]
      FROM [dbo].[PollingStates] AS [States]
      WHERE EXISTS (
          SELECT 1 FROM @PollingStateKeys AS [Keys]
          INNER JOIN [dbo].[PollingStates] AS [New] ON [Keys].[NewKey] = [New].[Key]
          WHERE [Keys].[OldKey] = [States].[Key]
        );

      DELETE FROM [dbo].[Repos]
      WHERE [Repository] = @oldName
        AND EXISTS (
          SELECT 1 FROM [dbo].[Repos] AS [New]
          WHERE [New].[Repository] = @newName
        );
    END;

  -- The key columns are never updated in place: each remaining row stored under the old name is deleted and
  -- inserted again under the new name, which also works for a case-only rename because the delete runs first.
  DECLARE @MovedPullRequestAssignees TABLE ([Id] INT NOT NULL, [Login] NVARCHAR(100) NOT NULL);
  DELETE FROM [dbo].[PullRequestAssignees]
  OUTPUT [Deleted].[Id], [Deleted].[Login] INTO @MovedPullRequestAssignees ([Id], [Login])
  WHERE [Repository] = @oldName;
  INSERT INTO [dbo].[PullRequestAssignees] ([Repository], [Id], [Login])
  SELECT
    @newName AS [Repository],
    [Moved].[Id],
    [Moved].[Login]
  FROM @MovedPullRequestAssignees AS [Moved];

  DECLARE @MovedPullRequestCommitAuthors TABLE ([Id] INT NOT NULL, [Login] NVARCHAR(100) NOT NULL);
  DELETE FROM [dbo].[PullRequestCommitAuthors]
  OUTPUT [Deleted].[Id], [Deleted].[Login] INTO @MovedPullRequestCommitAuthors ([Id], [Login])
  WHERE [Repository] = @oldName;
  INSERT INTO [dbo].[PullRequestCommitAuthors] ([Repository], [Id], [Login])
  SELECT
    @newName AS [Repository],
    [Moved].[Id],
    [Moved].[Login]
  FROM @MovedPullRequestCommitAuthors AS [Moved];

  DECLARE @MovedIssueAssignees TABLE ([Id] INT NOT NULL, [Login] NVARCHAR(100) NOT NULL);
  DELETE FROM [dbo].[IssueAssignees]
  OUTPUT [Deleted].[Id], [Deleted].[Login] INTO @MovedIssueAssignees ([Id], [Login])
  WHERE [Repository] = @oldName;
  INSERT INTO [dbo].[IssueAssignees] ([Repository], [Id], [Login])
  SELECT
    @newName AS [Repository],
    [Moved].[Id],
    [Moved].[Login]
  FROM @MovedIssueAssignees AS [Moved];

  DECLARE @MovedPullRequests TABLE (
    [Id] INT NOT NULL,
    [Status] NVARCHAR(16) NOT NULL,
    [FirstSeen] DATETIMEOFFSET NOT NULL,
    [LastUpdated] DATETIMEOFFSET NOT NULL,
    [WhenClosed] DATETIMEOFFSET NULL,
    [Priority] INT NOT NULL,
    [IsOnHold] BIT NOT NULL,
    [CommentCount] INT NOT NULL,
    [ReviewDecision] NVARCHAR(MAX) NULL,
    [FailedCheckCount] INT NOT NULL,
    [FailedCheckNames] NVARCHAR(MAX) NULL,
    [FailedCheckSha] NVARCHAR(MAX) NULL,
    [Author] NVARCHAR(MAX) NULL,
    [DateStatusChanged] DATETIMEOFFSET NULL,
    [IsAdopted] BIT NOT NULL
  );
  DELETE FROM [dbo].[PullRequests]
  OUTPUT
    [Deleted].[Id], [Deleted].[Status], [Deleted].[FirstSeen], [Deleted].[LastUpdated], [Deleted].[WhenClosed],
    [Deleted].[Priority], [Deleted].[IsOnHold], [Deleted].[CommentCount], [Deleted].[ReviewDecision],
    [Deleted].[FailedCheckCount], [Deleted].[FailedCheckNames], [Deleted].[FailedCheckSha], [Deleted].[Author],
    [Deleted].[DateStatusChanged], [Deleted].[IsAdopted]
  INTO
    @MovedPullRequests (
      [Id], [Status], [FirstSeen], [LastUpdated], [WhenClosed], [Priority], [IsOnHold], [CommentCount],
      [ReviewDecision], [FailedCheckCount], [FailedCheckNames], [FailedCheckSha], [Author], [DateStatusChanged],
      [IsAdopted]
    )
  WHERE [Repository] = @oldName;
  INSERT INTO [dbo].[PullRequests] (
    [Repository], [Id], [Status], [FirstSeen], [LastUpdated], [WhenClosed], [Priority], [IsOnHold], [CommentCount],
    [ReviewDecision], [FailedCheckCount], [FailedCheckNames], [FailedCheckSha], [Author], [DateStatusChanged],
    [IsAdopted]
  )
  SELECT
    @newName AS [Repository],
    [Moved].[Id],
    [Moved].[Status],
    [Moved].[FirstSeen],
    [Moved].[LastUpdated],
    [Moved].[WhenClosed],
    [Moved].[Priority],
    [Moved].[IsOnHold],
    [Moved].[CommentCount],
    [Moved].[ReviewDecision],
    [Moved].[FailedCheckCount],
    [Moved].[FailedCheckNames],
    [Moved].[FailedCheckSha],
    [Moved].[Author],
    [Moved].[DateStatusChanged],
    [Moved].[IsAdopted]
  FROM @MovedPullRequests AS [Moved];

  DECLARE @MovedIssues TABLE (
    [Id] INT NOT NULL,
    [Status] NVARCHAR(16) NOT NULL,
    [FirstSeen] DATETIMEOFFSET NOT NULL,
    [LastUpdated] DATETIMEOFFSET NOT NULL,
    [WhenClosed] DATETIMEOFFSET NULL,
    [Priority] INT NOT NULL,
    [IsOnHold] BIT NOT NULL,
    [LinkedPrNumber] INT NULL,
    [DateStatusChanged] DATETIMEOFFSET NULL
  );
  DELETE FROM [dbo].[Issues]
  OUTPUT
    [Deleted].[Id], [Deleted].[Status], [Deleted].[FirstSeen], [Deleted].[LastUpdated], [Deleted].[WhenClosed],
    [Deleted].[Priority], [Deleted].[IsOnHold], [Deleted].[LinkedPrNumber], [Deleted].[DateStatusChanged]
  INTO
    @MovedIssues (
      [Id], [Status], [FirstSeen], [LastUpdated], [WhenClosed], [Priority], [IsOnHold], [LinkedPrNumber],
      [DateStatusChanged]
    )
  WHERE [Repository] = @oldName;
  INSERT INTO [dbo].[Issues] (
    [Repository], [Id], [Status], [FirstSeen], [LastUpdated], [WhenClosed], [Priority], [IsOnHold], [LinkedPrNumber],
    [DateStatusChanged]
  )
  SELECT
    @newName AS [Repository],
    [Moved].[Id],
    [Moved].[Status],
    [Moved].[FirstSeen],
    [Moved].[LastUpdated],
    [Moved].[WhenClosed],
    [Moved].[Priority],
    [Moved].[IsOnHold],
    [Moved].[LinkedPrNumber],
    [Moved].[DateStatusChanged]
  FROM @MovedIssues AS [Moved];

  DECLARE @MovedBranches TABLE (
    [Branch] NVARCHAR(400) NOT NULL,
    [FirstSeen] DATETIMEOFFSET NOT NULL,
    [LastChecked] DATETIMEOFFSET NULL,
    [LastUpdated] DATETIMEOFFSET NOT NULL,
    [PullRequestNumber] INT NULL,
    [DeletedAt] DATETIMEOFFSET NULL,
    [ETag] NVARCHAR(1024) NULL
  );
  DELETE FROM [dbo].[DependencyBranches]
  OUTPUT
    [Deleted].[Branch], [Deleted].[FirstSeen], [Deleted].[LastChecked], [Deleted].[LastUpdated],
    [Deleted].[PullRequestNumber], [Deleted].[DeletedAt], [Deleted].[ETag]
  INTO @MovedBranches ([Branch], [FirstSeen], [LastChecked], [LastUpdated], [PullRequestNumber], [DeletedAt], [ETag])
  WHERE [Repository] = @oldName;
  INSERT INTO [dbo].[DependencyBranches] (
    [Repository], [Branch], [FirstSeen], [LastChecked], [LastUpdated], [PullRequestNumber], [DeletedAt], [ETag]
  )
  SELECT
    @newName AS [Repository],
    [Moved].[Branch],
    [Moved].[FirstSeen],
    [Moved].[LastChecked],
    [Moved].[LastUpdated],
    [Moved].[PullRequestNumber],
    [Moved].[DeletedAt],
    [Moved].[ETag]
  FROM @MovedBranches AS [Moved];

  DECLARE @MovedStates TABLE (
    [Key] NVARCHAR(256) NOT NULL,
    [ETag] NVARCHAR(1024) NOT NULL,
    [DateCreated] DATETIMEOFFSET NOT NULL,
    [DateUpdated] DATETIMEOFFSET NOT NULL,
    [DateStateChanged] DATETIMEOFFSET NOT NULL
  );
  DELETE FROM [States]
  OUTPUT
    [Deleted].[Key], [Deleted].[ETag], [Deleted].[DateCreated], [Deleted].[DateUpdated], [Deleted].[DateStateChanged]
  INTO @MovedStates ([Key], [ETag], [DateCreated], [DateUpdated], [DateStateChanged])
  FROM [dbo].[PollingStates] AS [States]
  WHERE EXISTS (
      SELECT 1 FROM @PollingStateKeys AS [Keys]
      WHERE [Keys].[OldKey] = [States].[Key]
    );
  INSERT INTO [dbo].[PollingStates] ([Key], [ETag], [DateCreated], [DateUpdated], [DateStateChanged])
  SELECT
    [Keys].[NewKey],
    [Moved].[ETag],
    [Moved].[DateCreated],
    [Moved].[DateUpdated],
    [Moved].[DateStateChanged]
  FROM @MovedStates AS [Moved]
  INNER JOIN @PollingStateKeys AS [Keys] ON [Moved].[Key] = [Keys].[OldKey];

  DECLARE @MovedRepos TABLE (
    [IsActive] BIT NOT NULL,
    [LastUpdated] DATETIMEOFFSET NOT NULL,
    [RepositoryId] BIGINT NULL
  );
  DELETE FROM [dbo].[Repos]
  OUTPUT [Deleted].[IsActive], [Deleted].[LastUpdated], [Deleted].[RepositoryId]
  INTO @MovedRepos ([IsActive], [LastUpdated], [RepositoryId])
  WHERE [Repository] = @oldName;
  INSERT INTO [dbo].[Repos] ([Repository], [IsActive], [LastUpdated], [RepositoryId])
  SELECT
    @newName AS [Repository],
    [Moved].[IsActive],
    [Moved].[LastUpdated],
    [Moved].[RepositoryId]
  FROM @MovedRepos AS [Moved];
  UPDATE [dbo].[Repos] SET [RepositoryId] = @repositoryId
  WHERE [Repository] = @newName;
  COMMIT TRANSACTION;
END;
GO
