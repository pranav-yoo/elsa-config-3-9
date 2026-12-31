--liquibase formatted sql

--changeset ilworkflow:restart-tickets
-- DELETES EVERY TICKET, the workflow master and the attribute configurations, once, in every database this runs on. Back up first.
-- Office only: workflow_master is the office's table, and Elsa's tables exist only after the API has started once.
TRUNCATE
  il_workflow.workflow_master, il_workflow.attribute_configuration,
  il_workflow.workflow_instances, il_workflow.stage_submissions,
  il_workflow.instance_search_index, il_workflow.instance_number_counters,
  "Elsa"."WorkflowInstances", "Elsa"."ActivityExecutionRecords", "Elsa"."WorkflowExecutionLogRecords",
  "Elsa"."Bookmarks", "Elsa"."BookmarkQueueItems", "Elsa"."BookmarkQueueDeadLetterItems", "Elsa"."WorkflowInboxMessages",
  "Elsa"."UserTasks", "Elsa"."UserTaskCandidates", "Elsa"."UserTaskEvents", "Elsa"."UserTaskExclusions",
  "Elsa"."UserTaskOperations", "Elsa"."UserTaskSnapshotMembers", "Elsa"."UserTaskInvitations",
  "Elsa"."UserTaskInvitationDeliveries", "Elsa"."UserTaskGuestSessions"
RESTART IDENTITY;
--rollback empty

--changeset Pranav:2 labels:restart-workflows
-- DELETES EVERY WORKFLOW AND GROUP too, so the dashboard is empty. Users and roles stay. Restart the API afterwards.
TRUNCATE
  il_workflow.workflow_configurations, il_workflow.dashboard_layouts,
  il_workflow.member_groups, il_workflow.member_group_users,
  "Elsa"."WorkflowDefinitions", "Elsa"."Triggers", "Elsa"."WorkflowDefinitionRegistryGenerations"
RESTART IDENTITY;
--rollback empty
