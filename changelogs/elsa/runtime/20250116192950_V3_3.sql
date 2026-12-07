--liquibase formatted sql

--changeset ilworkflow:20250116192950_V3_3 splitStatements:false
--comment: Generated from EF migration 20250116192950_V3_3; see changelogs/README.md
ALTER TABLE "Elsa"."KeyValuePairs" RENAME COLUMN "Key" TO "Id";

ALTER TABLE "Elsa"."Bookmarks" RENAME COLUMN "BookmarkId" TO "Id";

ALTER TABLE "Elsa"."WorkflowInboxMessages" ADD "TenantId" text;

ALTER TABLE "Elsa"."WorkflowExecutionLogRecords" ADD "TenantId" text;

ALTER TABLE "Elsa"."Triggers" ADD "TenantId" text;

ALTER TABLE "Elsa"."KeyValuePairs" ADD "TenantId" text;

ALTER TABLE "Elsa"."Bookmarks" ADD "TenantId" text;

ALTER TABLE "Elsa"."ActivityExecutionRecords" ADD "TenantId" text;

CREATE TABLE "Elsa"."BookmarkQueueItems" (
    "Id" text NOT NULL,
    "WorkflowInstanceId" text,
    "CorrelationId" text,
    "BookmarkId" text,
    "StimulusHash" text,
    "ActivityInstanceId" text,
    "ActivityTypeName" text,
    "CreatedAt" timestamp with time zone NOT NULL,
    "SerializedOptions" text,
    "TenantId" text,
    CONSTRAINT "PK_BookmarkQueueItems" PRIMARY KEY ("Id")
);

CREATE INDEX "IX_WorkflowExecutionLogRecord_TenantId" ON "Elsa"."WorkflowExecutionLogRecords" ("TenantId");

CREATE INDEX "IX_StoredTrigger_TenantId" ON "Elsa"."Triggers" ("TenantId");

CREATE INDEX "IX_SerializedKeyValuePair_TenantId" ON "Elsa"."KeyValuePairs" ("TenantId");

CREATE INDEX "IX_StoredBookmark_TenantId" ON "Elsa"."Bookmarks" ("TenantId");

CREATE INDEX "IX_ActivityExecutionRecord_TenantId" ON "Elsa"."ActivityExecutionRecords" ("TenantId");

CREATE INDEX "IX_BookmarkQueueItem_ActivityInstanceId" ON "Elsa"."BookmarkQueueItems" ("ActivityInstanceId");

CREATE INDEX "IX_BookmarkQueueItem_ActivityTypeName" ON "Elsa"."BookmarkQueueItems" ("ActivityTypeName");

CREATE INDEX "IX_BookmarkQueueItem_BookmarkId" ON "Elsa"."BookmarkQueueItems" ("BookmarkId");

CREATE INDEX "IX_BookmarkQueueItem_CorrelationId" ON "Elsa"."BookmarkQueueItems" ("CorrelationId");

CREATE INDEX "IX_BookmarkQueueItem_CreatedAt" ON "Elsa"."BookmarkQueueItems" ("CreatedAt");

CREATE INDEX "IX_BookmarkQueueItem_StimulusHash" ON "Elsa"."BookmarkQueueItems" ("StimulusHash");

CREATE INDEX "IX_BookmarkQueueItem_TenantId" ON "Elsa"."BookmarkQueueItems" ("TenantId");

CREATE INDEX "IX_BookmarkQueueItem_WorkflowInstanceId" ON "Elsa"."BookmarkQueueItems" ("WorkflowInstanceId");

INSERT INTO "Elsa"."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250116192950_V3_3', '10.0.9');
