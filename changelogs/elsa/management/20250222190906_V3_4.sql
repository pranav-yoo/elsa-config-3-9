--liquibase formatted sql

--changeset ilworkflow:20250222190906_V3_4 splitStatements:false
--comment: Generated from EF migration 20250222190906_V3_4; see changelogs/README.md
ALTER TABLE "Elsa"."WorkflowInstances" ADD "IsExecuting" boolean NOT NULL DEFAULT FALSE;

CREATE INDEX "IX_WorkflowInstance_IsExecuting" ON "Elsa"."WorkflowInstances" ("IsExecuting");

INSERT INTO "Elsa"."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250222190906_V3_4', '10.0.9');
