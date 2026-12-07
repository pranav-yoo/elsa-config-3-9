--liquibase formatted sql

--changeset ilworkflow:20260823231437_PerTenantIdentityUniqueness splitStatements:false
--comment: Generated from EF migration 20260823231437_PerTenantIdentityUniqueness; see changelogs/README.md
DROP INDEX "Elsa"."IX_User_Name";

DROP INDEX "Elsa"."IX_Role_Name";

DROP INDEX "Elsa"."IX_Application_ClientId";

DROP INDEX "Elsa"."IX_Application_Name";

CREATE UNIQUE INDEX "IX_User_TenantId_Name" ON "Elsa"."Users" ("TenantId", "Name");

CREATE UNIQUE INDEX "IX_Role_TenantId_Name" ON "Elsa"."Roles" ("TenantId", "Name");

CREATE UNIQUE INDEX "IX_Application_TenantId_ClientId" ON "Elsa"."Applications" ("TenantId", "ClientId");

CREATE UNIQUE INDEX "IX_Application_TenantId_Name" ON "Elsa"."Applications" ("TenantId", "Name");

INSERT INTO "Elsa"."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20260823231437_PerTenantIdentityUniqueness', '10.0.9');
