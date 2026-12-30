# Operator guide 

> Wise SCADA is a product of Fultek. Wise SCADA MCP Server (Unofficial) is an independent project with no official affiliation with Fultek or the Wise SCADA team. Fultek does not develop, endorse or support this project.
[English](guide.md) · [Türkçe](guide.tr.md)

## 1. Connect a client 
Build from the [README](../README.md). For clients that accept an mcpServers object, replace the example path with the absolute path returned by Resolve-Path. Restart the client after editing its configuration.

```json
{
  "mcpServers": {
    "wise-scada": {
      "command": "C:\\WiseMCP\\bin\\Release\\net48\\WiseScadaMCPServer.exe",
      "args": ["--stdio"]
    }
  }
}
```

Ask for list_projects, then project_info. Match both the folder and the screen IDs. If two projects have similar names, use select_project with an absolute path. Check WISE_PROJECT if the wrong target persists. Keep the panel open in manual mode when you want interactive confirmation.

## 2. Tank level exercise 
Use a disposable offline copy with no existing DemoTank screen or DemoLevel tag. Call build_project with the following arguments. This example only displays a simulated value.

```json
{
  "preview": true,
  "plan": {
    "tags": [{"name":"DemoLevel","initial":42.5}],
    "screens": [{"name":"DemoTank","width":640,"height":420,"controls":[
      {"name":"LevelBar","kind":"Gauge","x":30,"y":60,"width":580,"tag":"DemoLevel"}
    ]}]
  }
}
```

1. Check the proposed additions. Stop if an existing screen would change. To create a draft, repeat with preview set to false.
2. Locate DemoTank in list_screens. Pass its numeric ID to get_screen and verify the gauge binding. Compare the draft with the original using compare_projects.
3. Run audit_project and audit_tag_bindings. For check_scripts use the selected project_id, for example "source" in the test fixture. Review diagnostics before opening the draft in the editor.
4. To finish without saving, confirm the draft belongs to this exercise and pass its current draft_id to discard_draft. To keep the work, back up first, review the differences again and require explicit approval before save_project.

The [extended plan](../Examples/example.json) also modifies screen 1 and Button_0. Inspect their IDs first. It adds a trend, two pump buttons, a high-level alarm above 85 and a script that reads Level. Test alarm behavior and button actions separately in an isolated Runtime.

## 3. Requests to try 
> Trace every reference to Pump1 in controls, alarms and scripts. Group findings by screen and show unresolved references separately. Do not write files.

> List TIA sessions. After I choose one, compare the BOOL fields in my DB with local pump tags. Report name and type conflicts before proposing imports.

> Show pump symbol previews. Wait for my selection, then prepare a draft with Pump1 bound to the chosen symbol. Report its final control name and stop before saving.

## 4. Troubleshooting 
- **No tools appear.** Check the executable path, --stdio argument and adjacent DLLs. Run the Release build in PowerShell to see missing references.
- **Save conflict.** Preserve both copies. Identify external edits with compare_projects and repeat the review. Never reuse an old draft ID or repair fingerprint.
- **TIA session missing.** Check the open project, Openness permissions and WiseScada.TiaReader.exe in the output directory. Refresh data with read_tia_project before comparing tags.
- **Unexpected result after save.** Stop editing. Keep a copy of the affected directory. Open the backup separately and verify screens, scripts and tag bindings before deciding on restoration.

[MCP tool reference](tools.md) · [Screenshots](gallery.md)
