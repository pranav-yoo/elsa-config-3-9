--liquibase formatted sql

--changeset ilworkflow:20260122123049_V3_7 splitStatements:false
--comment: Generated from EF migration 20260122123049_V3_7; see changelogs/README.md
ALTER TABLE "Elsa"."ActivityExecutionRecords" ADD "CallStackDepth" integer;

ALTER TABLE "Elsa"."ActivityExecutionRecords" ADD "SchedulingActivityExecutionId" text;

ALTER TABLE "Elsa"."ActivityExecutionRecords" ADD "SchedulingActivityId" text;

ALTER TABLE "Elsa"."ActivityExecutionRecords" ADD "SchedulingWorkflowInstanceId" text;

CREATE INDEX "IX_ActivityExecutionRecord_SchedulingActivityExecutionId" ON "Elsa"."ActivityExecutionRecords" ("SchedulingActivityExecutionId");

CREATE INDEX "IX_ActivityExecutionRecord_SchedulingActivityId" ON "Elsa"."ActivityExecutionRecords" ("SchedulingActivityId");

CREATE INDEX "IX_ActivityExecutionRecord_SchedulingWorkflowInstanceId" ON "Elsa"."ActivityExecutionRecords" ("SchedulingWorkflowInstanceId");

INSERT INTO "Elsa"."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20260122123049_V3_7', '10.0.9');
