CREATE PROCEDURE [dbo].[Repos_RecordIds]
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
