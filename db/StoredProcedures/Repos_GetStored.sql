CREATE PROCEDURE [dbo].[Repos_GetStored]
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
