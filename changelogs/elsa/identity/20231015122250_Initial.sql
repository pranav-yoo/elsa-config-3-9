--liquibase formatted sql

--changeset ilworkflow:20231015122250_Initial splitStatements:false
--comment: Generated from EF migration 20231015122250_Initial; see changelogs/README.md
DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'Elsa') THEN
        CREATE SCHEMA "Elsa";
    END IF;
END $EF$;
CREATE TABLE IF NOT EXISTS "Elsa"."__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL,
    CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId")
);

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'Elsa') THEN
        CREATE SCHEMA "Elsa";
    END IF;
END $EF$;

CREATE TABLE "Elsa"."Applications" (
    "Id" text NOT NULL,
    "ClientId" text NOT NULL,
    "HashedClientSecret" text NOT NULL,
    "HashedClientSecretSalt" text NOT NULL,
    "Name" text NOT NULL,
    "HashedApiKey" text NOT NULL,
    "HashedApiKeySalt" text NOT NULL,
    "Roles" text NOT NULL,
    CONSTRAINT "PK_Applications" PRIMARY KEY ("Id")
);

CREATE TABLE "Elsa"."Roles" (
    "Id" text NOT NULL,
    "Name" text NOT NULL,
    "Permissions" text NOT NULL,
    CONSTRAINT "PK_Roles" PRIMARY KEY ("Id")
);

CREATE TABLE "Elsa"."Users" (
    "Id" text NOT NULL,
    "Name" text NOT NULL,
    "HashedPassword" text NOT NULL,
    "HashedPasswordSalt" text NOT NULL,
    "Roles" text NOT NULL,
    CONSTRAINT "PK_Users" PRIMARY KEY ("Id")
);

CREATE UNIQUE INDEX "IX_Application_ClientId" ON "Elsa"."Applications" ("ClientId");

CREATE UNIQUE INDEX "IX_Application_Name" ON "Elsa"."Applications" ("Name");

CREATE UNIQUE INDEX "IX_Role_Name" ON "Elsa"."Roles" ("Name");

CREATE UNIQUE INDEX "IX_User_Name" ON "Elsa"."Users" ("Name");

INSERT INTO "Elsa"."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20231015122250_Initial', '10.0.9');
