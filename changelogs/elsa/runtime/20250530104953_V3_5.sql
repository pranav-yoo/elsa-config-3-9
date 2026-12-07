--liquibase formatted sql

--changeset ilworkflow:20250530104953_V3_5 splitStatements:false
--comment: Generated from EF migration 20250530104953_V3_5; see changelogs/README.md
ALTER TABLE "Elsa"."Triggers" ALTER COLUMN "Name" DROP NOT NULL;

ALTER TABLE "Elsa"."Bookmarks" ADD "Name" text;

ALTER TABLE "Elsa"."ActivityExecutionRecords" ADD "AggregateFaultCount" integer NOT NULL DEFAULT 0;

ALTER TABLE "Elsa"."ActivityExecutionRecords" ADD "SerializedMetadata" text;

CREATE INDEX "IX_StoredBookmark_Name" ON "Elsa"."Bookmarks" ("Name");

CREATE INDEX "IX_StoredBookmark_Name_Hash" ON "Elsa"."Bookmarks" ("Name", "Hash");

CREATE INDEX "IX_StoredBookmark_Name_Hash_WorkflowInstanceId" ON "Elsa"."Bookmarks" ("Name", "Hash", "WorkflowInstanceId");

INSERT INTO "Elsa"."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20250530104953_V3_5', '10.0.9');
