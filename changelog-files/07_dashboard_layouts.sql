--liquibase formatted sql

--changeset ilworkflow:create-dashboard_layouts
-- The order of an attribute configuration version's dashboard attributes (for_dashboard), shared by every user.
-- Saved only once that version is ACTIVE, so it can never drift from it. No row = configuration order.
CREATE TABLE il_workflow.dashboard_layouts
(
    workflow_definition_id character varying(200) NOT NULL,
    attr_config_version_id integer NOT NULL,
    attribute_keys text[] NOT NULL,
    updated_by text NOT NULL,
    updated_at timestamp with time zone NOT NULL,
    CONSTRAINT pk_dashboard_layouts PRIMARY KEY (workflow_definition_id, attr_config_version_id)
);
--rollback DROP TABLE il_workflow.dashboard_layouts;
