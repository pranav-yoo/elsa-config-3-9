--liquibase formatted sql

--changeset ilworkflow:create-member_group_users
CREATE TABLE il_workflow.member_group_users
(
    group_id text NOT NULL,
    user_id text NOT NULL,
    CONSTRAINT pk_member_group_users PRIMARY KEY (group_id, user_id),
    CONSTRAINT fk_member_group_users_member_groups_group_id FOREIGN KEY (group_id)
        REFERENCES il_workflow.member_groups (id) ON DELETE CASCADE
);
-- The key starts with group_id; this makes "which groups is this user in" fast (asked on every request).
CREATE INDEX ix_member_group_users_user_id ON il_workflow.member_group_users (user_id);
--rollback DROP TABLE il_workflow.member_group_users;
