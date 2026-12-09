--liquibase formatted sql

--changeset ilworkflow:create-member_groups
CREATE TABLE il_workflow.member_groups
(
    id text NOT NULL,
    tenant_id text NOT NULL,
    name text NOT NULL,
    description text,
    is_deleted boolean NOT NULL,
    CONSTRAINT pk_member_groups PRIMARY KEY (id)
);
-- A name is unique among live groups only, so a deleted group's name can be used again.
CREATE UNIQUE INDEX ix_member_groups_tenant_id_name
    ON il_workflow.member_groups (tenant_id, name) WHERE is_deleted = false;
--rollback DROP TABLE il_workflow.member_groups;
