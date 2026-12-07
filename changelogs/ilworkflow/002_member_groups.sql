--liquibase formatted sql

--changeset ilworkflow:002_member_groups splitStatements:false
--comment: Generated from EF migration 202612020001_MemberGroups; see changelogs/README.md
DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'Application') THEN
        CREATE SCHEMA "Application";
    END IF;
END $EF$;
CREATE TABLE IF NOT EXISTS "Application"."__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL,
    CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId")
);

CREATE TABLE "Application"."MemberGroups" (
    "Id" text NOT NULL,
    "TenantId" text NOT NULL,
    "Name" text NOT NULL,
    "Description" text,
    "IsDeleted" boolean NOT NULL,
    CONSTRAINT "PK_MemberGroups" PRIMARY KEY ("Id")
);
CREATE UNIQUE INDEX "IX_MemberGroups_TenantId_Name" ON "Application"."MemberGroups" ("TenantId", "Name") WHERE "IsDeleted" = false;
CREATE TABLE "Application"."MemberGroupUsers" (
    "GroupId" text NOT NULL,
    "UserId" text NOT NULL,
    CONSTRAINT "PK_MemberGroupUsers" PRIMARY KEY ("GroupId", "UserId"),
    CONSTRAINT "FK_MemberGroupUsers_MemberGroups_GroupId" FOREIGN KEY ("GroupId") REFERENCES "Application"."MemberGroups" ("Id") ON DELETE CASCADE
);
CREATE INDEX "IX_MemberGroupUsers_UserId" ON "Application"."MemberGroupUsers" ("UserId");
INSERT INTO "Application"."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('202612020001_MemberGroups', '10.0.9');
