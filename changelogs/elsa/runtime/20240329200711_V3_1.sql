--liquibase formatted sql

--changeset ilworkflow:20240329200711_V3_1 splitStatements:false
--comment: Generated from EF migration 20240329200711_V3_1; see changelogs/README.md
ALTER TABLE "Elsa"."ActivityExecutionRecords" ADD "SerializedActivityStateCompressionAlgorithm" text;

ALTER TABLE "Elsa"."ActivityExecutionRecords" ADD "SerializedProperties" text;

CREATE TABLE "Elsa"."KeyValuePairs" (
    "Key" text NOT NULL,
    "SerializedValue" text NOT NULL,
    CONSTRAINT "PK_KeyValuePairs" PRIMARY KEY ("Key")
);

INSERT INTO "Elsa"."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20240329200711_V3_1', '10.0.9');
