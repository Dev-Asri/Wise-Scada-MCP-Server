---
name: wise-auto-scada-design
description: Design hybrid Wise SCADA screens using the required PLC tags and DB fields from an open TIA Portal project. Supports English and Turkish requests.
---

# Hybrid screen design from TIA Portal

Respond in the user's language (English or Turkish).

1. Confirm the active Wise project with list_projects. Inspect list_networks, list_alarms, list_recipes, list_triggers, list_users and get_script. Identify the open TIA Portal project and PLC with list_tia_sessions and read_tia_project. Use search_docs for Wise properties or addressing details.

2. Analyze PLC tags and standard DBs with list_tia_tags and get_tia_db. Plan 3–6 clear pages based on process functions, such as Overview, Temperature, ManualSafety, Recipes and Alarms.

3. Import only tags actually used by the design. Use Wise Profinet addresses such as M 602.0, MW 708, I 0.0, Q 2.0, DB15.DBW0 and DB6.DBD20 with "network": "Profinet". Check list_tags for conflicts and use update=true for intentional updates. Plans can define networks (Modbus TCP, UDP, RTU, OPC UA Client or Profinet), historicals, recipes, triggers and users. Existing objects accept update=true or delete=true where supported.

4. Default to 1024×768 unless another resolution is requested. Use large resolutions such as 1920×1080 on explicit request. Resize an existing page with scale=true, width and height. Use a dark Panel for top or side navigation with Button controls. Set navigate to the destination and choose Replace Existing, Dialog, New Window or Close as navigate_mode. Keep back_color, fore_color, font_family, font_size and font_bold consistent. Use a light page, dark legible text and light menus unless another theme is requested.

5. Choose native CircularGauge, LinearGauge, NumericIndicator, Gauge, Trend and Label controls for readings and unit labels. Use Button with tag or CheckBox for controls and AlarmView for alarms. Stage equipment illustrations with add_image using name and source_path or base64. Place a PictureBox with image set to machine.png and overlay the relevant indicators and buttons. For interactive SVG and heatmaps, use WebView2 with html and tags. Listen with window.chrome.webview.addEventListener('message', e => { const data = JSON.parse(e.data); }) and send commands with window.chrome.webview.postMessage('SET|TagName|true').

6. Find native symbols with list_symbol_categories, list_symbols and search_symbols using English names such as pump, valve or blower. Inspect preview_symbol. Use add_symbol or kind=Symbol with the full symbol_id. Set symbol_color and symbol_on_color in #RRGGBB with set_symbol_style. Bind a BOOL with bind_symbol_tag. An empty symbol_tag unbinds it. Avoid extra scripts or timers.

7. Preview with build_project(preview=true). Stage with preview=false, then run audit_project and check_scripts. Leave the draft unsaved unless the user explicitly requests saving.
