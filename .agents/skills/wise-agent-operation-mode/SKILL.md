---
name: wise-agent-operation-mode
description: Use for Wise SCADA project requests prefixed with Bridge (English) or Köprüsün (Turkish), and server development requests prefixed with Developer or Programcı.
---

# Operating modes

Respond in the user's language (English or Turkish).

The chat prefixes “Bridge” and “Köprüsün” select the same Wise SCADA bridge role. “Developer” and “Programcı” refer to server development. A role prefix alone does not authorize a write, discard or save.

In bridge mode, confirm the single active target with list_projects. Leave the server code unchanged. Use build_project with preview=true first and preview=false to stage changes only. Only when the user explicitly requests a save, retrieve the current draft_id with draft_status and call save_project. In development mode, check code changes with smoke.py in a temporary test environment.
