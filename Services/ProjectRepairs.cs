namespace WiseScada;

internal sealed partial class Project
{
    public JObject RepairReport(bool compile,bool draft)
    {
        var audit=Audit();
        var bindings=AuditTagBindings();
        var tags=Tags().OrderBy(t=>(string)t["name"]).ToList();
        var rows=new JArray();
        var pages=Ids("Screen").ToDictionary(id=>id,id=>Screen(id));
        void Issue(string severity,string category,string reason,string advice,string screen="",string name="",
            string current="",string proposed="",string action="",int pageId=0,string type="",string property="",string tagStatus="")
        {
            var id=Hash(Utf.GetBytes(Json(new[]{category,screen,name,property,current,action,reason})));
            rows.Add(JObject.FromObject(new{id,severity,category,reason,advice,screen,name,
                current,proposed,action,pageId,type,property,tagStatus}));
        }
        var covered=new HashSet<string>();
        foreach(var x in bindings["findings"])
        {
            string state=(string)x["status"],screen=(string)x["screen"],name=(string)x["name"],
                prop=(string)x["property"],type=(string)x["type"],tag=(string)x["tag"],suggestion=(string)x["suggestion"]??"";
            if(state=="unused")
            {
                Issue("info","Tag",UiText("No static usage found."),UiText("Check dynamic scripts and system usage before deleting."),name:name,current:tag,type:type,property:prop,tagStatus:state);
                continue;
            }
            var matching=pages.Where(p=>p.Value.Name==screen).ToArray();
            int id=matching.Length==1?matching[0].Key:0;
            bool bind=id>0 && prop=="WiseProperties_Tag" && state!="unknown" &&
                type is "Label" or "NumericIndicator" or "LinearGauge" or "CircularGauge" or "ProgressBar" or "NumericUpDown" or "TextBox" or "CheckBox" or "Button";
            if(state=="undefined" && screen!="")covered.Add("control/"+screen+"/"+name+" -> tag/"+tag);
            if(bind && suggestion=="" && tag.Length>0)
            {
                var candidates=tags.Where(t=>Fits(type,(string)t["type"])).Select(t=>(string)t["name"])
                    .Where(n=>n.Equals(tag.Trim(),StringComparison.OrdinalIgnoreCase)).ToList();
                if(candidates.Count==1)suggestion=candidates[0];
            }
            string reason=state switch{
                "undefined"=>UiText("Tag not defined in project."),"empty"=>UiText("Missing tag binding."),
                "unknown"=>UiText("Cannot read binding format."),_=>UiText("Check binding requirements.")};
            if(x["reason"]!=null)reason+=" "+((string)x["reason"]).Replace("peers",UiText("Similar controls")).Replace("unit",UiText("Unit"))
                .Replace("numeric",UiText("Numeric value")).Replace("script","Script");
            string advice=bind?(suggestion!=""?UiText("Review the suggestion or choose another tag."):UiText("Choose an existing tag. Leave blank for script-managed controls.")):
                UiText("Check the tag name in the property or script. Define the correct type and address if needed.");
            if(bind && type is "TextBox" or "CheckBox" or "NumericUpDown" or "Button")
                advice+=UiText(" Writable control. Verify PLC address and command direction.");
            Issue(state is "undefined" or "empty"?"error":"warning","Tag",reason,advice,screen,name,tag,suggestion,bind?"bind":"",id,type,prop,state);
        }
        foreach(var entry in pages)
        {
            var page=entry.Value;
            var size=page.View()["properties"]["Size"] as JArray;
            if(size==null)continue;
            foreach(var c in page.Controls)
            {
                var props=c.View()["properties"];
                if(!(props["Location"] is JArray loc)||!(props["Size"] is JArray dim))continue;
                int mx=(int)size[0]-(int)dim[0],my=(int)size[1]-(int)dim[1];
                if(mx<0||my<0||(int)dim[0]<=0||(int)dim[1]<=0)continue;
                int x=Math.Max(0,Math.Min(mx,(int)loc[0])),y=Math.Max(0,Math.Min(my,(int)loc[1]));
                if(x==(int)loc[0]&&y==(int)loc[1])continue;
                covered.Add(UiText("Screen bounds control/")+page.Name+"/"+c.Name);
                Issue("warning",UiText("Position"),UiText("Control exceeds screen bounds."),UiText("Move to the nearest valid position and check overlaps in preview."),
                    page.Name,c.Name,loc[0]+", "+loc[1],x+", "+y,"move",entry.Key,c.Fields[2],"Location");
            }
        }
        foreach(string group in new[]{"errors","warnings"})
            foreach(string message in audit[group].Values<string>().Distinct().Where(m=>!covered.Contains(m)))
                Issue(group=="errors"?"error":"warning",UiText("Project"),message,message.StartsWith(UiText("Screen bounds"))?
                    UiText("Correct size and position in the designer."):UiText("Check object name, records and reference target."));
        bool? scriptsOk=null;
        if(compile)
        {
            try
            {
                var check=FullCheck();
                scriptsOk=(bool)check["ok"];
                if(scriptsOk==false)
                {
                    int before=rows.Count;
                    if(check["scripts"] is JObject scripts)
                        foreach(var s in scripts.Properties().Where(s=>(bool?)s.Value["ok"]==false))
                            Issue("error","Script",(string)s.Value["diagnostics"]??UiText("Compilation error"),UiText("Check the indicated line and data types."),name:s.Name);
                    if(check["wise_compile"]?["sections"] is JObject sections)
                        foreach(var section in sections.Properties().Where(s=>(string)s.Value["status"]=="error"))
                            Issue("error","Wise",string.Join("\n",section.Value["errors"].Values<string>()),UiText("Check section configuration and version."),name:section.Name);
                    if(before==rows.Count)Issue("error","Wise",(string)check["wise_compile"]?["error"]??UiText("Cannot verify compilation."),UiText("Check the script and Wise installation."));
                }
            }
            catch(Exception ex){scriptsOk=false;Issue("error",UiText("Compilation"),ex.Message,UiText("Review build environment and project version."));}
        }
        return JObject.FromObject(new{project=Name,version=Version,draft,fingerprint=audit["fingerprint"],scriptsOk,
            controls=bindings["control_count"],screens=pages.Count,screenNames=bindings["screens"],tags=tags.Select(t=>new{name=(string)t["name"],type=(string)t["type"],address=(string)t["address"]}),findings=rows});
    }

    internal static bool Fits(string kind,string type)=>kind switch{
        "Label" or "TextBox"=>true,"CheckBox" or "Button"=>type=="BOOL",_=>IsNumericType(type)};

    public void ApplyRepairs(JObject request)
    {
        Require((string)request["fingerprint"]==Revision(Data),UiText("Report outdated. Run the audit again."));
        var fixes=request.Rows("fixes").ToList();
        Require(fixes.Count>0&&fixes.Select(x=>(string)x["id"]).Distinct().Count()==fixes.Count,UiText("Empty or duplicate selection."));
        var source=RepairReport(false,false).Rows("findings").Where(x=>(string)x["action"]!="").ToDictionary(x=>(string)x["id"]);
        var tags=Tags().ToDictionary(t=>(string)t["name"],t=>(string)t["type"]);
        var changed=new Dictionary<int,Element>();
        foreach(var fix in fixes)
        {
            Require(source.TryGetValue((string)fix["id"],out var row)&&(string)row["action"]!="",UiText("This issue requires manual repair."));
            int id=(int)row["pageId"];
            if(!changed.TryGetValue(id,out var page))changed[id]=page=Screen(id);
            var control=page.Controls.Single(c=>c.Name==(string)row["name"]);
            if((string)row["action"]=="bind")
            {
                string tag=(string)fix["tag"]??(string)row["proposed"];
                Require(tags.TryGetValue(tag,out var type)&&Fits(control.Fields[2],type),UiText("Select a valid compatible tag."));
                control.Props["WiseProperties_Tag"]=Text(tag);
            }
            else
            {
                Require(fix["tag"]==null,UiText("Position repairs cannot include a tag."));
                var xy=((string)row["proposed"]).Split(',');
                control.Props["Location"]=Geometry(control,"Location",int.Parse(xy[0]),int.Parse(xy[1]));
            }
        }
        foreach(var pair in changed)
        {
            var page=pair.Value;
            Put($"Screen_{pair.Key}.bin",w=>{w.Write(false);page.Write(w);w.Write(page.Controls.Count);foreach(var c in page.Controls)c.Write(w);});
        }
    }
}
