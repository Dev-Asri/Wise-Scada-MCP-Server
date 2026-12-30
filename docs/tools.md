# MCP tool reference

> Wise SCADA is a product of Fultek. Wise SCADA MCP Server (Unofficial) is an independent project with no official affiliation with Fultek or the Wise SCADA team. Fultek does not develop, endorse or support this project.

[README](../README.md) · [Operator guide](guide.md) · [JSON Schema](../Resources/Tools.json)

A dash means no required argument in the schema. Some operations need additional values depending on context. Check the current draft and project before any write.

| Tool | Purpose | Required | Optional |
|---|---|---|---|
| `project_info` | Inspect project metadata | — | — |
| `list_tags` | Filter tags | — | query |
| `get_screen` | Inspect controls and coordinates | screen_id | — |
| `list_screens` | Find screen IDs | — | — |
| `build_project` | Preview a plan or stage changes | plan | preview |
| `draft_status` | Read the current draft ID | — | — |
| `save_project` | Commit approved changes to disk | draft_id | — |
| `discard_draft` | Remove pending changes | draft_id | — |
| `list_projects` | Discover available projects | — | — |
| `get_project` | Read project details | — | project_id |
| `suggest_project_fixes` | Review repair proposals | — | inspect_draft, project_id |
| `apply_project_fixes` | Apply selected fixes against a fingerprint | fingerprint, fixes | project_id, preview |
| `audit_tag_bindings` | Inspect control bindings | — | project_id |
| `audit_project` | Review project findings | — | project_id |
| `dependencies` | Trace references before changes | — | project_id, object_key |
| `compare_projects` | Compare project objects | — | — |
| `check_compatibility` | Check version compatibility | — | project_id |
| `backup_project` | Create a separate backup | — | project_id |
| `check_scripts` | Check scripts without launching Runtime | project_id | — |
| `list_skills` | Discover workflow guides | — | — |
| `list_tia_sessions` | Find open TIA sessions | — | — |
| `read_tia_project` | Read PLC project data | — | pid, plc, refresh |
| `list_tia_tags` | Filter PLC tags | — | pid, plc, query, table, accessible_only, limit, refresh |
| `get_tia_db` | Inspect data block fields | — | name, number, pid, plc, query, accessible_only, limit, refresh |
| `add_image` | Import an image | name | source_path, base64 |
| `list_networks` | Inspect networks | — | — |
| `list_alarms` | Review alarm definitions | — | — |
| `list_recipes` | List recipes | — | — |
| `get_script` | Inspect script source | — | name |
| `search_docs` | Search local help | — | query, topic, limit |
| `list_triggers` | Inspect triggers | — | — |
| `list_users` | List project users | — | — |
| `select_project` | Choose a project path | path | — |
| `list_symbol_categories` | Browse symbol groups | — | — |
| `list_symbols` | List available symbols | — | category, limit, offset |
| `search_symbols` | Find symbols by keyword | query | category, limit, offset |
| `preview_symbol` | Inspect a symbol before placement | symbol_id | — |
| `add_symbol` | Place a symbol on a page | screen_id, name, symbol_id | preview, x, y, width, height, symbol_color, symbol_tag, symbol_on_color |
| `set_symbol_style` | Adjust symbol appearance | screen_id, name | preview, x, y, width, height, symbol_color, symbol_on_color |
| `bind_symbol_tag` | Connect a symbol to a tag | screen_id, name, symbol_tag | preview, symbol_on_color |
