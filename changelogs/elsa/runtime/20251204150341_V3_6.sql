--liquibase formatted sql

--changeset ilworkflow:20251204150341_V3_6 splitStatements:false
--comment: Generated from EF migration 20251204150341_V3_6; see changelogs/README.md
CREATE UNIQUE INDEX "IX_StoredTrigger_Unique_WorkflowDefinitionId_Hash_ActivityId_TenantId" ON "Elsa"."Triggers" ("WorkflowDefinitionId", "Hash", "ActivityId", "TenantId");

DROP INDEX IF EXISTS "Elsa"."IX_WorkflowExecutionLogRecord_ActivityNodeId";

DROP INDEX IF EXISTS "Elsa"."IX_ActivityExecutionRecord_ActivityNodeId";

INSERT INTO "Elsa"."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20251204150341_V3_6', '10.0.9');
