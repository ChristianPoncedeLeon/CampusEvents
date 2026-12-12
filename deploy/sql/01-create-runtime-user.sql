-- CEMS Lesson 10: limited runtime identity for the deployed web app.
-- Run ONLY in the verified CEMS database (for example cemsdb), connected as the SQL administrator,
-- AFTER the reviewed migrations have been applied. Do not run in master.
-- Replace the placeholder privately in the query editor; never save the real password in this file,
-- in Git, in GitHub, in screenshots or in recordings.

IF DB_NAME() IN (N'master', N'tempdb', N'model', N'msdb')
    THROW 50001, 'Wrong database: connect to the CEMS application database, not a system database.', 1;

IF OBJECT_ID(N'[dbo].[__EFMigrationsHistory]') IS NULL
    THROW 50002, 'Schema not found: apply the reviewed EF Core migrations first.', 1;

IF DATABASE_PRINCIPAL_ID(N'cems_runtime') IS NULL
    CREATE USER [cems_runtime] WITH PASSWORD = N'<unique-strong-runtime-password>';

-- Read and write rows only. No db_owner, no db_ddladmin, no ALTER/CREATE/DROP, no server roles.
ALTER ROLE db_datareader ADD MEMBER [cems_runtime];
ALTER ROLE db_datawriter ADD MEMBER [cems_runtime];
