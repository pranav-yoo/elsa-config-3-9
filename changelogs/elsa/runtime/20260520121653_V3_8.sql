--liquibase formatted sql

--changeset ilworkflow:20260520121653_V3_8 splitStatements:false
--comment: Generated from EF migration 20260520121653_V3_8; see changelogs/README.md
ALTER TABLE "Elsa"."BookmarkQueueItems" ADD "DeliveryAttempts" integer NOT NULL DEFAULT 0;

ALTER TABLE "Elsa"."BookmarkQueueItems" ADD "LastAttemptedAt" timestamp with time zone;

ALTER TABLE "Elsa"."BookmarkQueueItems" ADD "LastErrorMessage" text;

ALTER TABLE "Elsa"."BookmarkQueueItems" ADD "LastErrorType" text;

CREATE TABLE "Elsa"."BookmarkQueueDeadLetterItems" (
    "Id" text NOT NULL,
    "OriginalQueueItemId" text NOT NULL,
    "WorkflowInstanceId" text,
    "CorrelationId" text,
    "BookmarkId" text,
    "StimulusHash" text,
    "ActivityInstanceId" text,
    "ActivityTypeName" text,
    "OriginalCreatedAt" timestamp with time zone NOT NULL,
    "DeadLetteredAt" timestamp with time zone NOT NULL,
    "Reason" text NOT NULL,
    "DeliveryAttempts" integer NOT NULL,
    "LastAttemptedAt" timestamp with time zone,
    "LastErrorType" text,
    "LastErrorMessage" text,
    "CanReplay" boolean NOT NULL,
    "ReplayedAt" timestamp with time zone,
    "ReplayedQueueItemId" text,
    "SerializedOptions" text,
    "TenantId" text,
    CONSTRAINT "PK_BookmarkQueueDeadLetterItems" PRIMARY KEY ("Id")
);

CREATE INDEX "IX_BookmarkQueueDeadLetterItem_ActivityInstanceId" ON "Elsa"."BookmarkQueueDeadLetterItems" ("ActivityInstanceId");

CREATE INDEX "IX_BookmarkQueueDeadLetterItem_ActivityTypeName" ON "Elsa"."BookmarkQueueDeadLetterItems" ("ActivityTypeName");

CREATE INDEX "IX_BookmarkQueueDeadLetterItem_BookmarkId" ON "Elsa"."BookmarkQueueDeadLetterItems" ("BookmarkId");

CREATE INDEX "IX_BookmarkQueueDeadLetterItem_CorrelationId" ON "Elsa"."BookmarkQueueDeadLetterItems" ("CorrelationId");

CREATE INDEX "IX_BookmarkQueueDeadLetterItem_DeadLetteredAt" ON "Elsa"."BookmarkQueueDeadLetterItems" ("DeadLetteredAt");

CREATE UNIQUE INDEX "IX_BookmarkQueueDeadLetterItem_OriginalQueueItemId" ON "Elsa"."BookmarkQueueDeadLetterItems" ("OriginalQueueItemId");

CREATE INDEX "IX_BookmarkQueueDeadLetterItem_TenantId" ON "Elsa"."BookmarkQueueDeadLetterItems" ("TenantId");

CREATE INDEX "IX_BookmarkQueueDeadLetterItem_WorkflowInstanceId" ON "Elsa"."BookmarkQueueDeadLetterItems" ("WorkflowInstanceId");

INSERT INTO "Elsa"."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20260520121653_V3_8', '10.0.9');
