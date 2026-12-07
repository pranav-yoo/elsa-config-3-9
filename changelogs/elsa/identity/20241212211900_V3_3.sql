--liquibase formatted sql

--changeset ilworkflow:20241212211900_V3_3 splitStatements:false
--comment: Generated from EF migration 20241212211900_V3_3; see changelogs/README.md
ALTER TABLE "Elsa"."Users" ADD "TenantId" text;

ALTER TABLE "Elsa"."Roles" ADD "TenantId" text;

ALTER TABLE "Elsa"."Applications" ADD "TenantId" text;

CREATE INDEX "IX_User_TenantId" ON "Elsa"."Users" ("TenantId");

CREATE INDEX "IX_Role_TenantId" ON "Elsa"."Roles" ("TenantId");

CREATE INDEX "IX_Application_TenantId" ON "Elsa"."Applications" ("TenantId");

INSERT INTO "Elsa"."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20241212211900_V3_3', '10.0.9');
