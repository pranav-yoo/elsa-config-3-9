--liquibase formatted sql

--changeset ilworkflow:20260731030043_V3_8 splitStatements:false
--comment: Generated from EF migration 20260731030043_V3_8; see changelogs/README.md
ALTER TABLE "Elsa"."Users" ALTER COLUMN "HashedPasswordSalt" DROP NOT NULL;

ALTER TABLE "Elsa"."Users" ALTER COLUMN "HashedPassword" DROP NOT NULL;

INSERT INTO "Elsa"."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20260731030043_V3_8', '10.0.9');
