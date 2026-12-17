--liquibase formatted sql

--changeset ilworkflow:create-users
-- Our details for each Elsa Identity user (Elsa keeps the login: its user name is the email, plus password and role).
-- user_id is the Elsa user id. A deleted user keeps the row (is_deleted) so history can still show who acted.
CREATE TABLE il_workflow.users
(
    user_id text NOT NULL,
    tenant_id text NOT NULL,
    emp_id text NOT NULL,
    name text NOT NULL,
    email text NOT NULL,
    role_id text,
    is_deleted boolean NOT NULL DEFAULT false,
    created_at timestamp with time zone NOT NULL,
    updated_at timestamp with time zone NOT NULL,
    updated_by text,
    CONSTRAINT pk_users PRIMARY KEY (user_id)
);
-- Unique among live users only, so a deleted user's emp id and email can be given to someone new. Email is stored lowercase.
CREATE UNIQUE INDEX ix_users_tenant_id_emp_id ON il_workflow.users (tenant_id, emp_id) WHERE is_deleted = false;
CREATE UNIQUE INDEX ix_users_tenant_id_email ON il_workflow.users (tenant_id, email) WHERE is_deleted = false;
--rollback DROP TABLE il_workflow.users;

--changeset ilworkflow:users-mobile-no
-- Optional mobile number: an optional leading + and 7 to 15 digits (E.164), not unique.
ALTER TABLE il_workflow.users ADD COLUMN mobile_no text;
--rollback ALTER TABLE il_workflow.users DROP COLUMN mobile_no;
