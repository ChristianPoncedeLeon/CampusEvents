-- CEMS Lesson 10: evidence that the runtime identity can read/write rows but cannot change the schema.
-- Run in the CEMS database as the SQL administrator. Output contains role names and booleans only.

-- 1. Role memberships: expect exactly db_datareader and db_datawriter.
SELECT r.name AS role_name
FROM sys.database_role_members AS m
JOIN sys.database_principals AS r ON r.principal_id = m.role_principal_id
JOIN sys.database_principals AS u ON u.principal_id = m.member_principal_id
WHERE u.name = N'cems_runtime'
ORDER BY r.name;

-- 2. Effective permissions evaluated as the runtime user: expect DML = 1 and schema authority = 0.
EXECUTE AS USER = N'cems_runtime';
SELECT
    HAS_PERMS_BY_NAME(N'dbo.Events', N'OBJECT', N'SELECT')        AS can_select_events,
    HAS_PERMS_BY_NAME(N'dbo.Registrations', N'OBJECT', N'INSERT') AS can_insert_registrations,
    HAS_PERMS_BY_NAME(N'dbo.Events', N'OBJECT', N'UPDATE')        AS can_update_events,
    HAS_PERMS_BY_NAME(N'dbo.Registrations', N'OBJECT', N'DELETE') AS can_delete_registrations,
    HAS_PERMS_BY_NAME(DB_NAME(), N'DATABASE', N'CREATE TABLE')    AS can_create_table,
    HAS_PERMS_BY_NAME(N'dbo', N'SCHEMA', N'ALTER')                AS can_alter_schema,
    HAS_PERMS_BY_NAME(DB_NAME(), N'DATABASE', N'ALTER ANY USER')  AS can_manage_users,
    IS_ROLEMEMBER(N'db_owner')                                    AS is_db_owner;
REVERT;

-- 3. Applied schema version: the newest row should be the latest migration in src/CampusEvents/Migrations.
SELECT TOP (1) MigrationId, ProductVersion
FROM [dbo].[__EFMigrationsHistory]
ORDER BY MigrationId DESC;
