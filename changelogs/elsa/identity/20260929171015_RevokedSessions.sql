--liquibase formatted sql

--changeset ilworkflow:20260929171015_RevokedSessions splitStatements:false
--comment: Generated from EF migration 20260929171015_RevokedSessions; see changelogs/README.md
CREATE TABLE "Elsa"."RevokedSessions" (
    "Id" text NOT NULL,
    "RevokedAt" timestamp with time zone NOT NULL,
    "ExpiresAt" timestamp with time zone NOT NULL,
    "TenantId" text,
    CONSTRAINT "PK_RevokedSessions" PRIMARY KEY ("Id")
);

CREATE INDEX "IX_RevokedSession_ExpiresAt" ON "Elsa"."RevokedSessions" ("ExpiresAt");

INSERT INTO "Elsa"."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20260929171015_RevokedSessions', '10.0.9');
