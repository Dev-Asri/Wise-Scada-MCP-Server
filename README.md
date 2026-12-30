# Wise SCADA MCP Server

> Wise SCADA is a product of Fultek. Wise SCADA MCP Server (Unofficial) is an independent project with no official affiliation with Fultek or the Wise SCADA team. Fultek does not develop, endorse or support this project.

**English** · [Türkçe](README.tr.md)

**Noncommercial use only.** [License](LICENSE) · [Türkçe](LICENSE.tr.md)

An unofficial Windows desktop app and Model Context Protocol (MCP) server for editing Wise SCADA projects. Inspect tags and screens, prepare changes in a working copy, and review the differences before saving.

**Windows x64** · **WPF / .NET Framework 4.8** · **43 MCP tools** · **10 skill resources**

[**Operator guide**](docs/guide.md) · [MCP tool reference](docs/tools.md) · [Screenshots](docs/gallery.md)

[Introduction (MP4 · 61 MB)](https://raw.githubusercontent.com/Dev-Asri/Wise-Scada-MCP-Server/main/docs/video/overview.mp4) · [Demo (MP4 · 30 MB)](https://raw.githubusercontent.com/Dev-Asri/Wise-Scada-MCP-Server/main/docs/video/demo.mp4)

[FlowChart sample](SampleProjects/FlowChart_Sample/flowchart_sample) · [HTML sample](SampleProjects/HtmlContentPreview) · [Flow video](docs/video/WiseScadaFlow.mp4)

Download the complete sample folder and open its `.wscada` file in Wise SCADA.

[![Property inspector](docs/images/7.jpg)](docs/gallery.md)


## Build and connect

Install Wise SCADA, a .NET SDK with C# 12 support, and the .NET Framework 4.8 targeting pack. The [project file](WiseScadaMCPServer.csproj) references assemblies in `%ProgramW6432%\Fultek\Wise SCADA`. Check this path first if references are missing. NuGet restores Newtonsoft.Json during the build.

Run these commands in PowerShell from the repository root. The last command requires Codex CLI.

```powershell
dotnet build WiseScadaMCPServer.csproj -c Release
$exe = (Resolve-Path .\bin\Release\net48\WiseScadaMCPServer.exe).Path
codex mcp add wise-scada -- "$exe" --stdio
```

For the desktop panel, double-click [Start.bat](Start.bat). It builds the application and launches it in automatic mode. Other MCP clients can launch the executable with `--stdio`. Keep the output files together. Python is only needed for the test client.

## Try a read-only request

> List the open projects. Show the screens and local tags in the selected project. Report missing tag bindings without changing any files.

Use `list_projects` and `project_info` to confirm the target. The panel detects open projects. To work offline, choose a folder or a `.wscada` file with `select_project`. Set `WISE_PROJECT` to pin one project. For a 1.0.x.x project, run `check_compatibility` before making changes.

## From preview to save

1. Inspect the project with `list_screens`, `get_screen`, `list_tags` and `get_script`. These tools include pending changes.
2. Adapt [example.json](Examples/example.json) for a disposable project. Pass it as the plan to `build_project` with `preview=true`. Use a screen name for a new page and its ID for edits.
3. Set `preview=false` to write the draft. The sibling `_Preview` folder persists after the panel closes. Existing `_yedek` drafts are reopened in place. Open the draft in Wise SCADA to inspect the layout.
4. Review `compare_projects`, `audit_project`, `dependencies` and `check_scripts`. Test the editor and Runtime separately in an isolated environment.
5. Only after explicit approval, get the current `draft_id` from `draft_status` and call `save_project`. Saving copies changed binaries and images to the original project. External changes can block the save. Use `discard_draft` to abandon edits or `backup_project` for a separate backup.

**Approval settings** persist in `.dashboard`. Manual confirmation waits up to 90 seconds while the panel is open. Automatic mode and a closed panel skip this prompt. Use a trusted local client and keep project files, backups and caches private.

## Design and integration

- **Native symbols.** Search for `pump`, `motor` or `tank` with `search_symbols`. Inspect the result with `preview_symbol`. Supply the full `symbol_id`, bind a BOOL with `bind_symbol_tag` and choose colors with `set_symbol_style`.
- **Project data.** Inspect networks, alarms, recipes, triggers and users. Plans support local tags, historical data, C# scripts, native controls and WebView2 content. Check actual control names in custom scripts, as the editor may append `_0`.
- **TIA Portal.** The optional TIA Openness helper reads PLC tags and DB fields from an open session. Use `list_tia_sessions`, `read_tia_project`, `list_tia_tags` and `get_tia_db`. The helper caches results in `.dashboard/tia-cache.json`.
- **Offline help.** Supply your own Wise SCADA HTML help files under `.help/tr` or `.help/en` to use `search_docs`. The test suite creates two temporary sample topics.

## Verify changes

On Windows with Wise SCADA, Python 3.12+ and uv installed, run

```powershell
uv sync --locked
.\verify.bat
```

The suite builds Release with warnings treated as errors, checks editor components, and exercises draft saving and MCP tools on a temporary fixture. Use `.\verify.bat --alternate` if the EXE is locked. The suite does not open every page interactively or run Runtime.

## Licensing

Redistribute original or modified copies only at no charge under the same terms. Sales, paid services and internal use in commercial operations are prohibited. Private changes need not be published. TIAgent portions retain their [separate license](LICENSE-TIAgent.txt). Wise SCADA and TIA Portal are separate installations.

## Start a chat with Bridge

Paste this example into an AI chat connected to Wise SCADA MCP. The Turkish equivalent is **Köprüsün**. Press F1 to search for either role name.

> Bridge. Confirm the active Wise SCADA project, then list screen names, IDs and control counts. Do not modify or save anything.

## Desktop panel

English is the default on first launch. Use **Appearance → Language** to switch to Turkish. The desktop panel remembers your choice. Run [Start.bat](Start.bat) to launch the application.

Use the diagonal arrow to enter compact mode. Double-click empty space to restore the previous size. Each view remembers its own theme. A manual approval request expands the compact panel.

Choose **F1 → MCP tools → get_screen → Send to instruction form**. Replace screen_id in the JSON with an ID from list_screens. Generate, review and copy the instruction. The form never runs the call. Schema validation cannot confirm objects exist in your project.

Help supports transfer for 43 tools, 18 design examples, 12 Flow examples, 10 skill resources and 15 workflow templates. Design includes C#, alarms, recipes, triggers and network examples. Open **Help → Flows** to preview PID, pump, motor, timer and multi-page logic with simulated inputs. Send an example to the instruction form to edit its JSON. Both languages share the [example catalog](Resources/McpExamples.json). Technical Information provides the MCP command, AI role and agent protocol.

The new TIAgent-derived portions of the main window, compact panel, instruction and help designs are covered by the [TIAgent Noncommercial License 1.0](LICENSE-TIAgent-UI.txt). The earlier MIT notice remains for legacy components.
