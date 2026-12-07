--liquibase formatted sql

--changeset ilworkflow:20241212211805_V3_3 splitStatements:false
--comment: Generated from EF migration 20241212211805_V3_3; see changelogs/README.md
ALTER TABLE "Elsa"."WorkflowInstances" ADD "TenantId" text;

ALTER TABLE "Elsa"."WorkflowDefinitions" ADD "TenantId" text;

CREATE INDEX "IX_WorkflowInstance_TenantId" ON "Elsa"."WorkflowInstances" ("TenantId");

CREATE INDEX "IX_WorkflowDefinition_TenantId" ON "Elsa"."WorkflowDefinitions" ("TenantId");

INSERT INTO "Elsa"."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20241212211805_V3_3', '10.0.9');
