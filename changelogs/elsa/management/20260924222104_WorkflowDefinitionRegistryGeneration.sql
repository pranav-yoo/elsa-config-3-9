--liquibase formatted sql

--changeset ilworkflow:20260924222104_WorkflowDefinitionRegistryGeneration splitStatements:false
--comment: Generated from EF migration 20260924222104_WorkflowDefinitionRegistryGeneration; see changelogs/README.md
CREATE TABLE "Elsa"."WorkflowDefinitionRegistryGenerations" (
    "TenantId" character varying(450) NOT NULL,
    "Generation" bigint NOT NULL,
    CONSTRAINT "PK_WorkflowDefinitionRegistryGenerations" PRIMARY KEY ("TenantId")
);

INSERT INTO "Elsa"."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20260924222104_WorkflowDefinitionRegistryGeneration', '10.0.9');
