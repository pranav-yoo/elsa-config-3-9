--liquibase formatted sql

--changeset ilworkflow:20251116182753_V3_6 splitStatements:false
--comment: Generated from EF migration 20251116182753_V3_6; see changelogs/README.md
ALTER TABLE "Elsa"."WorkflowDefinitions" ADD "OriginalSource" text;


                ALTER TABLE "Elsa"."WorkflowDefinitions"
                ALTER COLUMN "StringData"
                TYPE jsonb
                USING "StringData"::jsonb;
            

INSERT INTO "Elsa"."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20251116182753_V3_6', '10.0.9');
