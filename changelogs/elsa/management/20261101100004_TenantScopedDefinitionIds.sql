--liquibase formatted sql

--changeset ilworkflow:20261101100004_TenantScopedDefinitionIds splitStatements:false
--comment: Generated from EF migration 20261101100004_TenantScopedDefinitionIds; see changelogs/README.md
UPDATE "Elsa"."WorkflowDefinitions"
SET "TenantId" = ''
WHERE "TenantId" IS NULL;

DROP INDEX "Elsa"."IX_WorkflowDefinition_DefinitionId_Version";

CREATE UNIQUE INDEX "IX_WorkflowDefinition_DefinitionId_TenantId_Version" ON "Elsa"."WorkflowDefinitions" ("DefinitionId", "TenantId", "Version");

INSERT INTO "Elsa"."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261101100004_TenantScopedDefinitionIds', '10.0.9');
