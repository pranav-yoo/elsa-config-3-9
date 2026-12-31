# Database changesets

Liquibase-formatted SQL for our tables (schema `il_workflow`). Run the files in number order. The API does not migrate these tables.

| File | Tables | Copy to the office? |
|---|---|---|
| `01_schema.sql` | schema `il_workflow` | Yes, unless the office already created the schema |
| `02_workflow_configurations.sql` | `workflow_configurations` | Yes |
| `03_member_groups.sql` | `member_groups` | Yes |
| `04_member_group_users.sql` | `member_group_users` | Yes |
| `05_attribute_configuration.sql` | `attribute_configurations` | **No**: the office already owns this table. Kept here only for local development. |
| `06_workflow_instances.sql` | `instance_number_counters`, `workflow_instances`, `stage_submissions`, `instance_search_index` | Yes |
| `07_dashboard_layouts.sql` | `dashboard_layouts` | Yes |
| `08_users.sql` | `users` | Yes |
| `09_restart.sql` | none: **deletes** every ticket, `workflow_master` and `attribute_configuration`, once; then every workflow and group | **Office only**, and only to start over. Skip it locally: `workflow_master` does not exist here. |

To change a table, append a new changeset to its file. Never edit a changeset that has already run.
