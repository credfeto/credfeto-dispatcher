CREATE PROCEDURE [dbo].[Repos_Rename]
  @oldName NVARCHAR(450),
  @newName NVARCHAR(450),
  @repositoryId BIGINT
AS
BEGIN
  SET NOCOUNT ON;
  SET XACT_ABORT ON;
  DECLARE @PollingStatePrefixes TABLE ([Prefix] NVARCHAR(32) NOT NULL);
  INSERT INTO @PollingStatePrefixes ([Prefix])
  VALUES (N'events.repo.etag:'), (N'events.repo.lastid:'), (N'events.repo.seen:');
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

      DELETE FROM [dbo].[PullRequestAssignees]
      WHERE [Repository] = @newName AND [Id] IN (SELECT [Id] FROM @OldPullRequestsWin);
      DELETE FROM [dbo].[PullRequestCommitAuthors]
      WHERE [Repository] = @newName AND [Id] IN (SELECT [Id] FROM @OldPullRequestsWin);
      DELETE FROM [dbo].[PullRequests]
      WHERE [Repository] = @newName AND [Id] IN (SELECT [Id] FROM @OldPullRequestsWin);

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

      DELETE FROM [dbo].[IssueAssignees]
      WHERE [Repository] = @newName AND [Id] IN (SELECT [Id] FROM @OldIssuesWin);
      DELETE FROM [dbo].[Issues]
      WHERE [Repository] = @newName AND [Id] IN (SELECT [Id] FROM @OldIssuesWin);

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
      CROSS JOIN @PollingStatePrefixes AS [Prefixes]
      INNER JOIN [dbo].[PollingStates] AS [New] ON [Prefixes].[Prefix] + @newName = [New].[Key]
      WHERE [States].[Key] = [Prefixes].[Prefix] + @oldName;

      DELETE FROM [dbo].[Repos]
      WHERE [Repository] = @oldName
        AND EXISTS (
          SELECT 1 FROM [dbo].[Repos] AS [New]
          WHERE [New].[Repository] = @newName
        );
    END;

  UPDATE [dbo].[PullRequestAssignees] SET [Repository] = @newName
  WHERE [Repository] = @oldName;
  UPDATE [dbo].[PullRequestCommitAuthors] SET [Repository] = @newName
  WHERE [Repository] = @oldName;
  UPDATE [dbo].[PullRequests] SET [Repository] = @newName
  WHERE [Repository] = @oldName;
  UPDATE [dbo].[IssueAssignees] SET [Repository] = @newName
  WHERE [Repository] = @oldName;
  UPDATE [dbo].[Issues] SET [Repository] = @newName
  WHERE [Repository] = @oldName;
  UPDATE [dbo].[DependencyBranches] SET [Repository] = @newName
  WHERE [Repository] = @oldName;
  UPDATE [States]
  SET [Key] = [Prefixes].[Prefix] + @newName
  FROM [dbo].[PollingStates] AS [States]
  CROSS JOIN @PollingStatePrefixes AS [Prefixes]
  WHERE [States].[Key] = [Prefixes].[Prefix] + @oldName;
  UPDATE [dbo].[Repos] SET [Repository] = @newName
  WHERE [Repository] = @oldName;
  UPDATE [dbo].[Repos] SET [RepositoryId] = @repositoryId
  WHERE [Repository] = @newName;
  COMMIT TRANSACTION;
END;
