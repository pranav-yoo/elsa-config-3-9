--liquibase formatted sql

--changeset ilworkflow:20260817120000_Initial splitStatements:false
--comment: Generated from EF migration 20260817120000_Initial; see changelogs/README.md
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

CREATE TABLE "Elsa"."UserTasks" (
    "Id" character varying(450) NOT NULL,
    "TenantId" character varying(450) NOT NULL,
    "WorkflowDefinitionId" character varying(450) NOT NULL,
    "WorkflowDefinitionName" character varying(500),
    "WorkflowDefinitionVersion" integer,
    "WorkflowInstanceId" character varying(450) NOT NULL,
    "WorkflowInstanceReference" character varying(500),
    "ActivityInstanceId" character varying(450) NOT NULL,
    "BookmarkId" character varying(450) NOT NULL,
    "MaterializationKey" character varying(900) NOT NULL,
    "Title" character varying(500) NOT NULL,
    "Summary" character varying(4000),
    "Reference" character varying(500),
    "TaskType" character varying(200),
    "TagsJson" text NOT NULL,
    "RequesterProvider" character varying(200),
    "RequesterType" character varying(64),
    "RequesterId" character varying(450),
    "RequesterDisplayName" character varying(500),
    "Priority" integer NOT NULL,
    "DueAt" timestamp with time zone,
    "IsOverdue" boolean NOT NULL,
    "Status" character varying(32) NOT NULL,
    "TimeoutEnabled" boolean NOT NULL,
    "CancellationEnabled" boolean NOT NULL,
    "AllowManagerExclusionOverride" boolean NOT NULL,
    "MembershipResolutionMode" character varying(32),
    "AssigneeProvider" character varying(200),
    "AssigneeType" character varying(64),
    "AssigneeId" character varying(450),
    "AssigneeDisplayName" character varying(500),
    "InstructionsJson" text NOT NULL,
    "TaskDataJson" text NOT NULL,
    "FormReferenceJson" text,
    "PinnedFormJson" text,
    "ActionsJson" text,
    "InvitationDefinitionsJson" text NOT NULL,
    "HealthIssuesJson" text NOT NULL,
    "HealthSeverity" character varying(32),
    "HealthCode" character varying(200),
    "HealthMessage" character varying(4000),
    "CompletionActionKey" character varying(200),
    "CompletionDataJson" text,
    "CompletionActorJson" text,
    "CreatedAt" timestamp with time zone NOT NULL,
    "UpdatedAt" timestamp with time zone NOT NULL,
    "AssignedAt" timestamp with time zone,
    "CompletedAt" timestamp with time zone,
    "Revision" integer NOT NULL,
    "CreatedFromBookmarkRevision" bigint,
    CONSTRAINT "PK_UserTasks" PRIMARY KEY ("Id")
);

CREATE TABLE "Elsa"."UserTaskCandidates" (
    "Id" character varying(450) NOT NULL,
    "TenantId" character varying(450) NOT NULL,
    "TaskId" character varying(450) NOT NULL,
    "Provider" character varying(200) NOT NULL,
    "ParticipantKey" character varying(800) NOT NULL,
    "ParticipantType" character varying(32) NOT NULL,
    "ParticipantId" character varying(450) NOT NULL,
    "DisplayName" character varying(500),
    "Source" character varying(32) NOT NULL,
    "SourceGroupProvider" character varying(200),
    "SourceGroupId" character varying(450),
    "CreatedAt" timestamp with time zone NOT NULL,
    "UpdatedAt" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_UserTaskCandidates" PRIMARY KEY ("Id")
);

CREATE TABLE "Elsa"."UserTaskSnapshotMembers" (
    "Id" character varying(450) NOT NULL,
    "TenantId" character varying(450) NOT NULL,
    "TaskId" character varying(450) NOT NULL,
    "Provider" character varying(200) NOT NULL,
    "ParticipantKey" character varying(800) NOT NULL,
    "ParticipantType" character varying(32) NOT NULL,
    "ParticipantId" character varying(450) NOT NULL,
    "SourceGroupProvider" character varying(200),
    "SourceGroupId" character varying(450),
    "CreatedAt" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_UserTaskSnapshotMembers" PRIMARY KEY ("Id")
);

CREATE TABLE "Elsa"."UserTaskExclusions" (
    "Id" character varying(450) NOT NULL,
    "TenantId" character varying(450) NOT NULL,
    "TaskId" character varying(450) NOT NULL,
    "Provider" character varying(200) NOT NULL,
    "ParticipantKey" character varying(800) NOT NULL,
    "ParticipantType" character varying(32) NOT NULL,
    "ParticipantId" character varying(450) NOT NULL,
    "CreatedAt" timestamp with time zone NOT NULL,
    CONSTRAINT "PK_UserTaskExclusions" PRIMARY KEY ("Id")
);

CREATE TABLE "Elsa"."UserTaskEvents" (
    "Id" character varying(450) NOT NULL,
    "TenantId" character varying(450) NOT NULL,
    "TaskId" character varying(450) NOT NULL,
    "Revision" integer NOT NULL,
    "EventType" character varying(64) NOT NULL,
    "OccurredAt" timestamp with time zone NOT NULL,
    "OperationId" character varying(450),
    "ActorProvider" character varying(200),
    "ActorType" character varying(64),
    "ActorId" character varying(450),
    "ActorJson" text,
    "Reason" character varying(4000),
    "MetadataJson" text NOT NULL,
    CONSTRAINT "PK_UserTaskEvents" PRIMARY KEY ("Id")
);

CREATE TABLE "Elsa"."UserTaskOperations" (
    "Id" character varying(450) NOT NULL,
    "TenantId" character varying(450) NOT NULL,
    "TaskId" character varying(450) NOT NULL,
    "OperationId" character varying(450) NOT NULL,
    "Kind" character varying(64) NOT NULL,
    "ExpectedRevision" integer NOT NULL,
    "RequestHash" character varying(128) NOT NULL,
    "Status" character varying(32) NOT NULL,
    "Attempts" integer NOT NULL,
    "SafeResultJson" text,
    "ProtectedPayloadJson" text,
    "ActionKey" character varying(200),
    "ErrorCode" character varying(200),
    "CreatedAt" timestamp with time zone NOT NULL,
    "UpdatedAt" timestamp with time zone NOT NULL,
    "CompletedAt" timestamp with time zone,
    CONSTRAINT "PK_UserTaskOperations" PRIMARY KEY ("Id")
);

CREATE TABLE "Elsa"."UserTaskInvitations" (
    "Id" character varying(450) NOT NULL,
    "TenantId" character varying(450) NOT NULL,
    "TaskId" character varying(450) NOT NULL,
    "SiblingGroupId" character varying(450),
    "RecipientJson" text,
    "TokenHash" character varying(256) NOT NULL,
    "VerifierProvider" character varying(200) NOT NULL,
    "AllowedActionsJson" text NOT NULL,
    "ChallengeJson" text,
    "Status" character varying(32) NOT NULL,
    "IssuedAt" timestamp with time zone NOT NULL,
    "ExpiresAt" timestamp with time zone NOT NULL,
    "VerifiedAt" timestamp with time zone,
    "ConsumedAt" timestamp with time zone,
    "RevokedAt" timestamp with time zone,
    CONSTRAINT "PK_UserTaskInvitations" PRIMARY KEY ("Id")
);

CREATE TABLE "Elsa"."UserTaskInvitationDeliveries" (
    "Id" character varying(450) NOT NULL,
    "TenantId" character varying(450) NOT NULL,
    "TaskId" character varying(450) NOT NULL,
    "InvitationId" character varying(450) NOT NULL,
    "DispatcherProvider" character varying(200) NOT NULL,
    "EncryptedToken" text NOT NULL,
    "DeliveryMetadataJson" text,
    "Status" character varying(32) NOT NULL,
    "Attempts" integer NOT NULL,
    "AvailableAt" timestamp with time zone NOT NULL,
    "ExpiresAt" timestamp with time zone NOT NULL,
    "LastErrorCode" character varying(128),
    "CreatedAt" timestamp with time zone NOT NULL,
    "DeliveredAt" timestamp with time zone,
    CONSTRAINT "PK_UserTaskInvitationDeliveries" PRIMARY KEY ("Id")
);

CREATE TABLE "Elsa"."UserTaskGuestSessions" (
    "Id" character varying(450) NOT NULL,
    "TenantId" character varying(450) NOT NULL,
    "TaskId" character varying(450) NOT NULL,
    "InvitationId" character varying(450) NOT NULL,
    "SessionTokenHash" character varying(256) NOT NULL,
    "GuestParticipantJson" text NOT NULL,
    "CapabilitiesJson" text NOT NULL,
    "IssuedAt" timestamp with time zone NOT NULL,
    "ExpiresAt" timestamp with time zone NOT NULL,
    "RevokedAt" timestamp with time zone,
    CONSTRAINT "PK_UserTaskGuestSessions" PRIMARY KEY ("Id")
);

CREATE UNIQUE INDEX "IX_UserTasks_Tenant_MaterializationKey" ON "Elsa"."UserTasks" ("TenantId", "MaterializationKey");

CREATE UNIQUE INDEX "IX_UserTasks_Tenant_BookmarkId" ON "Elsa"."UserTasks" ("TenantId", "BookmarkId");

CREATE INDEX "IX_UserTasks_Tenant_Status" ON "Elsa"."UserTasks" ("TenantId", "Status");

CREATE INDEX "IX_UserTasks_Tenant_Assignee" ON "Elsa"."UserTasks" ("TenantId", "AssigneeProvider", "AssigneeType", "AssigneeId");

CREATE INDEX "IX_UserTasks_Tenant_Priority" ON "Elsa"."UserTasks" ("TenantId", "Priority");

CREATE INDEX "IX_UserTasks_Tenant_DueAt" ON "Elsa"."UserTasks" ("TenantId", "DueAt");

CREATE INDEX "IX_UserTasks_Tenant_WorkflowDefinition" ON "Elsa"."UserTasks" ("TenantId", "WorkflowDefinitionId");

CREATE INDEX "IX_UserTasks_Tenant_WorkflowInstance" ON "Elsa"."UserTasks" ("TenantId", "WorkflowInstanceId");

CREATE INDEX "IX_UserTasks_Tenant_ActivityInstance" ON "Elsa"."UserTasks" ("TenantId", "ActivityInstanceId");

CREATE INDEX "IX_UserTasks_Tenant_CreatedAt" ON "Elsa"."UserTasks" ("TenantId", "CreatedAt");

CREATE INDEX "IX_UserTasks_Tenant_CompletedAt" ON "Elsa"."UserTasks" ("TenantId", "CompletedAt");

CREATE UNIQUE INDEX "IX_UserTaskCandidates_Tenant_Task_Participant" ON "Elsa"."UserTaskCandidates" ("TenantId", "TaskId", "Provider", "ParticipantType", "ParticipantId", "Source");

CREATE INDEX "IX_UserTaskCandidates_Tenant_Participant" ON "Elsa"."UserTaskCandidates" ("TenantId", "Provider", "ParticipantType", "ParticipantId");

CREATE INDEX "IX_UserTaskCandidates_Tenant_Task" ON "Elsa"."UserTaskCandidates" ("TenantId", "TaskId");

CREATE INDEX "IX_UserTaskCandidates_Tenant_Task_ParticipantKey" ON "Elsa"."UserTaskCandidates" ("TenantId", "TaskId", "ParticipantKey");

CREATE UNIQUE INDEX "IX_UserTaskSnapshotMembers_Tenant_Task_Participant" ON "Elsa"."UserTaskSnapshotMembers" ("TenantId", "TaskId", "Provider", "ParticipantType", "ParticipantId");

CREATE INDEX "IX_UserTaskSnapshotMembers_Tenant_Task_ParticipantKey" ON "Elsa"."UserTaskSnapshotMembers" ("TenantId", "TaskId", "ParticipantKey");

CREATE UNIQUE INDEX "IX_UserTaskExclusions_Tenant_Task_Participant" ON "Elsa"."UserTaskExclusions" ("TenantId", "TaskId", "Provider", "ParticipantType", "ParticipantId");

CREATE INDEX "IX_UserTaskExclusions_Tenant_Task_ParticipantKey" ON "Elsa"."UserTaskExclusions" ("TenantId", "TaskId", "ParticipantKey");

CREATE INDEX "IX_UserTaskEvents_Task_Revision" ON "Elsa"."UserTaskEvents" ("TaskId", "Revision");

CREATE INDEX "IX_UserTaskEvents_Tenant_Task_OccurredAt" ON "Elsa"."UserTaskEvents" ("TenantId", "TaskId", "OccurredAt");

CREATE UNIQUE INDEX "IX_UserTaskOperations_Tenant_Task_Operation" ON "Elsa"."UserTaskOperations" ("TenantId", "TaskId", "OperationId");

CREATE INDEX "IX_UserTaskOperations_Tenant_Status_UpdatedAt" ON "Elsa"."UserTaskOperations" ("TenantId", "Status", "UpdatedAt");

CREATE UNIQUE INDEX "IX_UserTaskInvitations_TokenHash" ON "Elsa"."UserTaskInvitations" ("TokenHash");

CREATE INDEX "IX_UserTaskInvitations_Tenant_Task_Status" ON "Elsa"."UserTaskInvitations" ("TenantId", "TaskId", "Status");

CREATE INDEX "IX_UserTaskInvitations_Tenant_Status_ExpiresAt" ON "Elsa"."UserTaskInvitations" ("TenantId", "Status", "ExpiresAt");

CREATE INDEX "IX_UserTaskInvitationDeliveries_Tenant_Status_AvailableAt" ON "Elsa"."UserTaskInvitationDeliveries" ("TenantId", "Status", "AvailableAt");

CREATE UNIQUE INDEX "IX_UserTaskInvitationDeliveries_Tenant_Invitation" ON "Elsa"."UserTaskInvitationDeliveries" ("TenantId", "InvitationId");

CREATE UNIQUE INDEX "IX_UserTaskGuestSessions_SessionTokenHash" ON "Elsa"."UserTaskGuestSessions" ("SessionTokenHash");

CREATE INDEX "IX_UserTaskGuestSessions_Tenant_Task_ExpiresAt" ON "Elsa"."UserTaskGuestSessions" ("TenantId", "TaskId", "ExpiresAt");

CREATE INDEX "IX_UserTaskGuestSessions_Tenant_Invitation" ON "Elsa"."UserTaskGuestSessions" ("TenantId", "InvitationId");

INSERT INTO "Elsa"."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20260817120000_Initial', '10.0.9');
