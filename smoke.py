import asyncio
import json
import os
import shutil
import tempfile
import sys
from pathlib import Path
from mcp import ClientSession, StdioServerParameters
from mcp.client.stdio import stdio_client


async def main(work):
    here = Path(__file__).resolve().parent
    # Exercise offline search without redistributing the editor's help files.
    docs = work / ".help" / "en"
    docs.mkdir(parents=True, exist_ok=True)
    for topic, body in (("profinet", "Profinet adapter"), ("tagtypes", "REAL and LREAL")):
        (docs / (topic + ".htm")).write_text(f"<p>{body}</p>", encoding="utf-8")
    shutil.copytree(here / ".agents" / "skills", work / ".agents" / "skills")
    fixture = work / "fixture"
    fixture.mkdir()
    src_fixture = here / "TestFixture" / "Ornek Proje"
    if not src_fixture.exists():
        src_fixture = here / "OrnekProje" / "Ornek Proje"
    for p in src_fixture.iterdir():
        if p.suffix in (".bin", ".wscada") and not p.is_symlink():
            shutil.copyfile(p, fixture / p.name)
    exe = Path(os.environ.get("WISE_TEST_EXE") or (here / "bin" / "Release" / "net48" / "WiseScadaMCPServer.exe"))
    command = str(exe)
    args = ["--stdio"]
    if "--bat" in sys.argv and not os.environ.get("WISE_TEST_EXE"):
        command, args = "cmd.exe", ["/d", "/c", str(here / "baslat.bat")]
    params = StdioServerParameters(command=command, args=args,
                                   env={"WISE_PROJECT": str(fixture), "WISE_HOME":str(work)})
    async with stdio_client(params) as streams, ClientSession(*streams) as client:
        await client.initialize()
        names = {t.name for t in (await client.list_tools()).tools}
        assert names == {'list_symbol_categories','list_symbols','search_symbols','preview_symbol','add_symbol','set_symbol_style','bind_symbol_tag',"project_info", "list_screens", "get_screen", "list_tags", "build_project",
                         "list_projects", "audit_project", "audit_tag_bindings", "suggest_project_fixes", "apply_project_fixes", "compare_projects", "dependencies",
                         "check_scripts", "check_compatibility", "backup_project", 
                         "save_project", "discard_draft", "draft_status", "list_skills", "get_project",
                         "list_tia_sessions", "read_tia_project", "list_tia_tags", "get_tia_db", "add_image",
                         "list_networks", "list_alarms", "list_recipes", "get_script", "search_docs",
                         "list_triggers", "list_users", "select_project"}

        async def call(_tool, **args):
            reply = await client.call_tool(_tool, args)
            assert not reply.isError, reply.content
            return reply.structuredContent

        base_screens = (await call("project_info"))["screens"]
        assert 1 in base_screens
        report = await call("audit_tag_bindings")
        assert report["control_count"] >= 2 and report["fingerprint"] == (await call("audit_project"))["fingerprint"]
        assert isinstance(report["findings"], list)
        tank_id = len(base_screens) + 1
        third_id = tank_id + 1
        assert (await call("list_screens"))["result"][0]["controls"] == 2
        assert (await call("get_screen", screen_id=1))["controls"][1]["properties"]["Location"] == [156, 108]
        tags = (await call("list_tags"))["result"]
        assert len(tags) >= 7
        assert len((await call("list_tags", query="bool"))["result"]) >= 2
        plan = json.loads(Path(__file__).with_name("example.json").read_bytes())
        plan["screens"][1]["controls"][0]["color_binding"]={"tag":"Pump1","on":"#15803D","off":"#B91C1C","fore_on":"#FFFFFF","fore_off":"#CCDDEE","caption_only":True}
        plan.update(startup_screen="Overview",sqlite_database="MyDatabase")
        assert (await call("build_project", plan=plan))["preview"]
        invalid = {"screens": [{"name":"Test","controls":[{"name":"X","kind":"Trend","tag":"Missing"}]}]}
        assert (await client.call_tool("build_project", {"plan":invalid,"preview":False})).isError
        def snapshot(folder):
            return {f.name:f.read_bytes() for f in folder.iterdir() if f.is_file()}
        before = snapshot(fixture)
        repair_plan = json.loads(json.dumps(plan))
        repair_plan["screens"][1]["controls"].append(
            {"name":"RepairTest","kind":"Label","text":"0","x":440,"y":350,"width":130,"height":30})
        initial = await call("build_project", plan=repair_plan, preview=False)
        audit = await call("suggest_project_fixes")
        issue = next(x for x in audit["findings"] if x["name"] == "RepairTest_0")
        assert issue["action"] == "bind" and audit["draft"]
        fix = {"fingerprint": audit["fingerprint"], "fixes":[{"id":issue["id"],"tag":"Level"}]}
        assert (await call("apply_project_fixes", **fix))["preview"]
        assert (await call("draft_status"))["draft_id"] == initial["draft_id"]
        updated = await call("apply_project_fixes", preview=False, **fix)
        assert not updated["saved"] and updated["draft_id"] != initial["draft_id"]
        assert (await client.call_tool("apply_project_fixes", dict(fix,preview=False))).isError
        repaired = (await call("get_screen", screen_id=tank_id))["controls"]
        assert next(x for x in repaired if x["name"]=="RepairTest_0")["properties"]["WiseProperties_Tag"]=="Level"
        assert snapshot(fixture) == before
        await call("discard_draft", draft_id=updated["draft_id"])
        result = await call("build_project", plan=plan, preview=False)
        assert result["project_id"] == "source" and snapshot(fixture) == before
        assert Path(result["staging"]).name == "Ornek_Proje_yedek"
        assert Path(result["staging_file"]).name == "Ornek_Proje_yedek.wscada"
        assert (work / "Ornek_Proje_yedek" / "Ornek_Proje_yedek.wscada").exists()
        assert not (work / ".dashboard" / "previews").exists()
        assert (await call("list_projects"))["pending"]
        assert not (work / "generated").exists()
        assert (await call("project_info"))["screens"] == base_screens + [tank_id]
        assert (await call("get_screen", screen_id=tank_id))["script"] == f"McpScreen{tank_id}"
        controls = (await call("get_screen", screen_id=tank_id))["controls"]
        assert all("_" in c["name"] for c in controls)
        assert controls[0]["name"] == "Title_0"
        generated=(await call("get_script",name=f"McpScreen{tank_id}"))["source"]
        assert generated.count("form.Refresh();")==1
        assert "form.VisibleChanged -= PaintFirstFrame;" in generated and "form.VisibleChanged += PaintFirstFrame;" in generated
        assert all("WiseProperties_"+k in controls[0]["properties"] for k in ("Back Color","Fore Color"))
        assert next(c for c in controls if c["name"]=="Reading_0")["properties"]["WiseProperties_Tag"]=="Level"
        assert "WiseProperties_Tag" not in controls[0]["properties"]
        assert result["verification"]["compilation"]["ok"]
        assert all(v["library_bytes"]>512 for v in result["verification"]["compilation"]["scripts"].values())
        for body, diagnostic in [
            ('t.Tick+=delegate { c.BackColor = TagRead ("Pump1"); };',"color_binding"),
            ('foreach(var c in f.Controls) c.SetBounds (0,0,10,10);',"boyutlandırma")]:
            source="public class MainClass {public void Main(){} public void Screen_Load(){"+body+"}}"
            blocked=await client.call_tool("build_project",{"plan":{"scripts":[{"name":"BadLayout","source":source}]},"preview":True})
            assert blocked.isError and diagnostic in str(blocked.content),blocked.content
        bad = {"scripts":[{"name":"Broken","source":"public class MainClass { public void Main() { int x = ; } }"}]}
        assert (await client.call_tool("build_project", {"plan":bad,"preview":False})).isError
        assert (await call("draft_status"))["draft_id"] == result["draft_id"]
        assert (await call("audit_project"))["ok"]
        check=await call("check_scripts",project_id="source")
        assert check["ok"] and len(check["wise_compile"]["sections"])==18,check["wise_compile"]
        assert "screen/Tank" in (await call("compare_projects"))["objects"]["added"]
        assert (await client.call_tool("get_project", {"project_id":"0"*32})).isError
        update = {"screens":[{"id":tank_id,"controls":[{"name":"Title","text":"Yeni"}]}]}
        second = await call("build_project", plan=update, preview=False)
        assert (await client.call_tool("save_project", {"draft_id":result["draft_id"]})).isError
        assert snapshot(fixture) == before
        record = fixture / "Screens.bin"
        record.write_bytes(before["Screens.bin"] + b"x")
        assert (await client.call_tool("save_project", {"draft_id":second["draft_id"]})).isError
        assert record.read_bytes().endswith(b"x")
        record.write_bytes(before["Screens.bin"])
        assert (await call("save_project", draft_id=second["draft_id"]))["saved"]
        assert not (await call("draft_status"))["pending"]
        assert (await call("get_screen", screen_id=tank_id))["controls"][0]["properties"]["Text"] == "Yeni"
        after = snapshot(fixture)
        assert after != before
        third = await call("build_project", plan={"tags":[{"name":"Extra","type":"INT","comment":"Addr:%MW10"}],"screens":[{"name":"Third"}]}, preview=False)
        assert (await call("project_info"))["screens"] == base_screens + [tank_id, third_id]
        assert (await client.call_tool("build_project", {"plan":{"tags":[{"name":"Extra","type":"REAL"}]},"preview":False})).isError
        assert (await client.call_tool("build_project", {"plan":{"tags":[{"name":"Now","type":"BOOL","update":True}]},"preview":False})).isError
        img_res = await call("add_image", name="demo.png", base64="iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=")
        assert img_res["staged"] and img_res["relative_path"] == "Images/demo.png"
        fourth = await call("build_project", plan={"networks":[
            {"name":"ModbusPLC","protocol":"Modbus TCP","ip":"192.168.1.50","port":"502","slave_id":1,"device":"Slave1"},
            {"name":"OpcServer","protocol":"OPC UA Client","url":"opc.tcp://127.0.0.1:4840","device":"OpcDev"}
        ],"tags":[
            {"name":"Extra","type":"UINT","address":"MW 10","network":"Profinet (Siemens)","device":"PLC_1","ip":"192.168.0.10","comment":"Updated","update":True},
            {"name":"DbTest","type":"REAL","address":"DB15.DBD0","network":"Profinet","device":"PLC_1","ip":"192.168.0.10"},
            {"name":"ModTemp","type":"INT","address":"40001","network":"ModbusPLC","historicals":[{"database":"Database","table":"Table1","column":"_ModTemp"}]},
            {"name":"OpcFlag","type":"BOOL","address":"ns=2;s=Machine.Run","network":"OpcServer"},
            {"name":"PartLabel","type":"STRING","initial":"A-10","network":"Internal"},
            {"name":"ExtraBit0","type":"BOOL","address":"Extra.BIT[0]","network":"Internal"}
        ],"alarms":[
            {"name":"BitAlarm","tag":"ExtraBit0","operator":"=","threshold":1,"message":"Bit aktif"}
        ],"recipes":[
            {"name":"DemoRecete","comment":"Test","lines":[{"description":"Deger","tag":"DbTest","minimum":0,"maximum":100,"default_value":"50"}]}
        ],"triggers":[
            {"name":"DemoTrigger","comment":"T","lines":[{"tag":"ExtraBit0","expression":"=","set":True,"functions":[{"type":"Script","parameters":["AliasCheck"]}]}]}
        ],"users":[
            {"name":"Operator","password":"secret123","level":100,"comment":"Op"}
        ],"scripts":[
            {"name":"AliasCheck","source":"using System;\npublic class MainClass { public void Main() { BOOL f = Convert.ToBoolean(TagRead(\"ExtraBit0\")); INT v = Convert.ToInt16(TagRead(\"Extra\")); var t = TagTimeStampRead(\"DbTest\"); if (f && v >= 0 && t.Ticks >= 0) TagSet(\"PartLabel\", \"OK\"); } }"}
        ],"screens":[{
            "name":"Hybrid","width":800,"height":480,"back_color":"#0F172A",
            "controls":[
                {"name":"BgCard","kind":"Panel","x":10,"y":10,"width":780,"height":60,"back_color":"#1E293B"},
                {"name":"Web","kind":"WebView2","x":10,"y":80,"width":400,"height":300,"html":"<html><body>OK</body></html>","tags":["Extra","DbTest"]},
                {"name":"Pic","kind":"PictureBox","x":420,"y":80,"width":200,"height":150,"image":"demo.png"},
                {"name":"Nav","kind":"Button","x":420,"y":240,"width":150,"height":40,"text":"Geri","navigate":"Screen","fore_color":"#FFFFFF","back_color":"#0284C7"}
            ]
        }]}, preview=False)
        extra_tags = [t for t in (await call("list_tags", query="Extra"))["result"] if t["name"] == "Extra"]
        assert len(extra_tags) == 1 and extra_tags[0]["type"] == "UINT" and extra_tags[0]["address"] == "MW 10" and extra_tags[0]["protocol"] == "Profinet"
        mod_tags = [t for t in (await call("list_tags", query="ModTemp"))["result"] if t["name"] == "ModTemp"]
        assert len(mod_tags) == 1 and mod_tags[0]["protocol"] == "Modbus TCP" and mod_tags[0]["historicals"][0]["Column"] == "_ModTemp"
        bit_tags = [t for t in (await call("list_tags", query="ExtraBit0"))["result"] if t["name"] == "ExtraBit0"]
        assert len(bit_tags) == 1 and bit_tags[0]["address"] == "Extra.BIT[0]" and bit_tags[0]["protocol"] == "Internal"
        nets = (await call("list_networks"))["result"]
        assert any(n["protocol"] == "Profinet" for n in nets)
        assert any(n["protocol"] == "Modbus TCP" and n["ip"] == "192.168.1.50" for n in nets)
        assert any(n["protocol"] == "OPC UA Client" and "opc.tcp://127.0.0.1:4840" in n["port"] for n in nets)
        alarms = (await call("list_alarms"))["result"]
        assert any(a["name"] == "BitAlarm" and a["lines"][0]["Set"] == '"true"'  for a in alarms)
        assert any(a["name"] == "HighLevel" and a["lines"][0]["Set"] == '"85"' for a in alarms)
        recipes = (await call("list_recipes"))["result"]
        assert any(r["name"] == "DemoRecete" and r["lines"][0]["Tag"] == "DbTest" for r in recipes)
        triggers = (await call("list_triggers"))["result"]
        assert any(t["name"] == "DemoTrigger" and t["lines"][0]["Functions"][0]["Type"] == "Script" for t in triggers)
        users = (await call("list_users"))["result"]
        assert any(u["name"] == "Operator" and u["level"] == 100 and u["has_password"] and "password" not in u for u in users)
        slist = (await call("get_script"))["result"]
        assert any(s["name"] == "AliasCheck" for s in slist)
        sone = await call("get_script", name="AliasCheck")
        assert "TagTimeStampRead" in sone["source"]
        nav_scr = await call("get_script", name=f"McpScreen{third_id+1}")
        web = await call("dependencies", object_key="control/Hybrid/Web_0")
        assert {e["target"] for e in web["edges"] if e["role"]=="WISE_TAGS"} == {"tag/Extra","tag/DbTest"}
        assert not any(f["name"]=="Web_0" for f in (await call("audit_tag_bindings"))["findings"])
        assert 'SCADAFunctionRun("Screen", "Screen", null, "Replace Existing", null, null)' in nav_scr["source"]
        assert "FindCtrl(form," in nav_scr["source"]
        # Verify proportional screen scaling (800x480 -> 1024x768) keeps all controls inside bounds.
        scaled = await call("build_project", plan={"screens":[{"id":third_id+1,"width":1024,"height":768,"scale":True}]}, preview=False)
        scaled_scr = await call("get_screen", screen_id=third_id+1)
        assert scaled_scr["properties"]["Size"] == [1024, 768]
        assert all(c["properties"]["Location"][0] + c["properties"]["Size"][0] <= 1024 and c["properties"]["Location"][1] + c["properties"]["Size"][1] <= 768 for c in scaled_scr["controls"])
        doc_q = await call("search_docs", query="Profinet")
        assert doc_q["available"] and any("profinet" in r["topic"].lower() for r in doc_q["results"])
        doc_t = await call("search_docs", topic="tagtypes")
        assert doc_t["available"] and "LREAL" in doc_t["text"]
        assert 1 in (await call("project_info"))["networks"]
        assert (await call("audit_project"))["ok"]
        check=await call("check_scripts",project_id="source")
        # Table1 is intentionally absent. The native check must detect this invalid historical.
        failed={k:v for k,v in check["wise_compile"]["sections"].items() if v["status"]=="error"}
        assert check["scripts_ok"] and not check["ok"] and list(failed)==["Networks"],failed
        assert len(failed["Networks"]["errors"])==1 and "ModbusPLC" in failed["Networks"]["errors"][0],failed
        # Test full CRUD update + delete across networks, tags, controls, screens, alarms, recipes, triggers, scripts, users.
        fifth = await call("build_project", plan={"networks":[
            {"name":"ModbusPLC","ip":"192.168.1.88","timeout":750,"update":True},
            {"name":"OpcServer","delete":True}
        ],"tags":[
            {"name":"ModTemp","type":"INT","historicals":[],"update":True}
        ],"screens":[
            {"id":third_id,"delete":True},
            {"id":third_id+1,"controls":[{"name":"BgCard","delete":True}]}
        ],"alarms":[
            {"name":"BitAlarm","delete":True}
        ],"recipes":[
            {"name":"DemoRecete","delete":True}
        ],"triggers":[
            {"name":"DemoTrigger","delete":True}
        ],"scripts":[
            {"name":"AliasCheck","source":"using System;\npublic class MainClass { public void Main() { TagSet(\"PartLabel\", \"V2\"); } }","update":True}
        ],"users":[
            {"name":"Operator","level":250,"update":True}
        ]}, preview=False)
        assert not any(n["name"] == "OpcServer" for n in (await call("list_networks"))["result"])
        assert any(n["name"] == "ModbusPLC" and n["ip"] == "192.168.1.88" for n in (await call("list_networks"))["result"])
        assert not (await call("list_alarms"))["result"] or not any(a["name"] == "BitAlarm" for a in (await call("list_alarms"))["result"])
        assert not any(r["name"] == "DemoRecete" for r in (await call("list_recipes"))["result"])
        assert not any(t["name"] == "DemoTrigger" for t in (await call("list_triggers"))["result"])
        assert "V2" in (await call("get_script", name="AliasCheck"))["source"]
        assert any(u["name"] == "Operator" and u["level"] == 250 and u["has_password"] for u in (await call("list_users"))["result"])
        assert (await call("audit_project"))["ok"]
        check=await call("check_scripts",project_id="source")
        assert check["ok"],check["wise_compile"]
        assert (await call("discard_draft", draft_id=fifth["draft_id"]))["discarded"]
        # Verify saving a deletion actually removes stale .bin files on disk and stays valid.
        tmp_add = await call("build_project", plan={"screens":[{"name":"TempDel"}]}, preview=False)
        assert (await call("save_project", draft_id=tmp_add["draft_id"]))["saved"]
        assert (fixture / f"Screen_{third_id}.bin").exists()
        tmp_del = await call("build_project", plan={"screens":[{"id":third_id,"delete":True}]}, preview=False)
        assert (await call("save_project", draft_id=tmp_del["draft_id"]))["saved"]
        assert not (fixture / f"Screen_{third_id}.bin").exists()
        assert (await call("audit_project"))["ok"]
        assert (await call("project_info"))["screens"] == base_screens + [tank_id]
        assert len(await call("list_skills")) == 10
        for key, uri in (await call("list_skills")).items():
            assert key in (await client.read_resource(uri)).contents[0].text
        assert (await call("check_compatibility"))["audit_ok"]
        assert (await call("get_project"))["objects"]["screen/Tank"]
        assert (await call("dependencies",object_key="tag/Level"))["edges"]
        assert (await call("backup_project"))["fingerprint"] == (await call("audit_project"))["fingerprint"]
        tia = await call("list_tia_sessions")
        assert isinstance(tia["sessions"], list) and isinstance(tia["errors"], list)
        assert (await client.call_tool("read_tia_project", {"pid": 99999999})).isError
        assert (await client.call_tool("list_tia_tags", {"pid": 99999999})).isError
        assert (await client.call_tool("get_tia_db", {"pid": 99999999, "number": 1})).isError
        sel = await call("select_project", path=str(fixture))
        assert sel["selected"] and sel["project"] == str(fixture)
        assert (await call("list_symbol_categories"))["total"]>0
        assert (await call("list_symbols",limit=1))["symbols"]
        sid=(await call("search_symbols",query="blower"))["symbols"][0]
        assert (await call("preview_symbol",symbol_id=sid))["png_base64"].startswith("iVBOR")
        ctrl=dict(screen_id=tank_id,name="Blower_0")
        assert (await call("add_symbol",**ctrl,symbol_id=sid))["preview"]
        await call("add_symbol",**ctrl,symbol_id=sid,preview=False)
        await call("set_symbol_style",**ctrl,symbol_color="#994411",preview=False)
        assert (await client.call_tool("bind_symbol_tag",dict(ctrl,symbol_tag="Level"))).isError
        last=await call("bind_symbol_tag",**ctrl,symbol_tag="Pump1",preview=False)
        obj=next(x for x in (await call("get_screen",screen_id=tank_id))["controls"] if x["name"]=="Blower_0")
        assert obj["properties"]["Image"]["image_bytes"]>100
        assert obj["properties"]["symbol"]["symbol_color"]=="#994411"
        assert "SymbolLib" in str((await call("dependencies",object_key="tag/Pump1"))["edges"])
        assert (await call("audit_project"))["ok"]
        check=await call("check_scripts",project_id="source")
        assert check["ok"],check
        await call("compare_projects")
        await call("discard_draft",draft_id=last["draft_id"])
        print(f"{len(names)} MCP tools and 10 resources OK")


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as tmp:
        asyncio.run(main(Path(tmp).resolve()))
