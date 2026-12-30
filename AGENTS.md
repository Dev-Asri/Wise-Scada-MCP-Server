# WiseScadaMCPServer (unofficial)

Support requests in both Turkish and English. Respond in the language used by the user. Keep file names, tool names and parameters unchanged across languages.

For Wise SCADA chat requests, “Bridge” (English) and “Köprüsün” (Turkish) refer to the same project assistant role. “Developer” and “Programcı” refer to server development. Role names alone never grant permission to modify, discard or save a project.

Run verify.bat after every code or user interface update. Only report a release as verified when the Release build, editor component checks, draft saving and MCP tests pass. Fix failures and repeat the tests. If a running executable is locked, use a separate output directory and account for running processes during deployment.

For screen or script changes, inspect audit_project and check_scripts results. Never modify active .wscada or .bin files during preview or draft validation. Save only on explicit request. Run tests on a temporary project. Editor component checks do not cover opening the page interactively or running Runtime.
