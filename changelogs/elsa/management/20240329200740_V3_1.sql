--liquibase formatted sql

--changeset ilworkflow:20240329200740_V3_1 splitStatements:false
--comment: Generated from EF migration 20240329200740_V3_1; see changelogs/README.md
ALTER TABLE "Elsa"."WorkflowInstances" ADD "DataCompressionAlgorithm" text;

ALTER TABLE "Elsa"."WorkflowInstances" ADD "IsSystem" boolean NOT NULL DEFAULT FALSE;

ALTER TABLE "Elsa"."WorkflowInstances" ADD "ParentWorkflowInstanceId" text;

ALTER TABLE "Elsa"."WorkflowDefinitions" ADD "IsSystem" boolean NOT NULL DEFAULT FALSE;

CREATE INDEX "IX_WorkflowInstance_IsSystem" ON "Elsa"."WorkflowInstances" ("IsSystem");

CREATE INDEX "IX_WorkflowDefinition_IsSystem" ON "Elsa"."WorkflowDefinitions" ("IsSystem");

INSERT INTO "Elsa"."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20240329200740_V3_1', '10.0.9');
