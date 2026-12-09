--liquibase formatted sql

--changeset ilworkflow:create-schema-il_workflow
CREATE SCHEMA IF NOT EXISTS il_workflow;
--rollback DROP SCHEMA il_workflow;
