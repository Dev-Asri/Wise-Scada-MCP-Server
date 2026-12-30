using System.Diagnostics;
namespace WiseScada;

internal sealed partial class Project
{
    public IEnumerable<(string name,string lang,string code)> Scripts()
    {
        foreach(int id in Ids("Script"))
        {
            using var r=Open($"Script_{id}.bin");
            r.ReadByte();r.ReadString();string name=r.ReadString();r.ReadByte();
            string lang=r.ReadString();r.ReadInt32();
            for(int j=0;j<5;j++)r.ReadString();
            string code=Utf.GetString(r.Take(r.ReadInt32())).TrimStart('\ufeff');
            r.Take(r.ReadInt32());r.ReadInt32();r.ReadString();r.End();
            yield return (name,lang,code);
        }
    }
    public JObject Inspect()
    {
        var objects=new JObject();var edges=new JArray();var errors=new JArray();var warnings=new JArray();
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string key,JToken obj)
        {
            if(!seen.Add(key))errors.Add(UiText("Duplicate object ")+key);
            objects[key]=obj;
        }
        void Link(string source,string target,string role)=>edges.Add(JObject.FromObject(new{source,target,role}));
        foreach(string file in Data.Keys.Where(k=>k.EndsWith(".bin"))) Open(file).Dispose();
        foreach(string prefix in new[]{"Alarm","Flow","Network","Recipe","Screen","Script","Trigger"})
        {
            string idx=prefix+(prefix=="Network"?"":"s")+".bin";
            if((prefix=="Flow"||prefix=="Recipe"||prefix=="Trigger") && !Data.ContainsKey(idx) && Ids(prefix).Length==0)continue;
            using var index=Open(idx);
            int n=index.Count()-(prefix=="Screen"?5:0);
            if(n<0||!Ids(prefix).SequenceEqual(Enumerable.Range(prefix=="Screen"?1:0,Math.Max(0,n))))
                errors.Add(prefix+UiText(" index and records do not match"));
        }
        foreach(var t in Tags())Add("tag/"+t["name"],t);
        foreach(int id in Ids("Screen"))
        {
            var page=Screen(id).View();
            string key="screen/"+page["name"];
            foreach(var c in page.Rows("controls"))
            {
                string obj="control/"+page["name"]+"/"+c["name"];
                if(((string)c["name"]).LastIndexOf('_')<=0)
                    errors.Add(obj+UiText(" — Wise SCADA control names must contain an underscore (e.g. Title_0)"));
                Add(obj,c);Link(obj,key,"parent");
                if((string)c["type"]=="WebView2")
                {
                    var declarations=WebTags(c["properties"],out bool invalid);
                    foreach(string tag in declarations)Link(obj,"tag/"+tag,"WISE_TAGS");
                    if(invalid)warnings.Add(obj+UiText(" — Cannot read WISE_TAGS list"));
                }
                if(c["properties"]["symbol"] is JObject info && !string.IsNullOrEmpty((string)info["symbol_tag"]))
                    Link(obj,"tag/"+(string)info["symbol_tag"],"SymbolLib");
                if(c["properties"]["WiseProperties_Tag"] is JValue value &&
                    value.Type==JTokenType.String && !string.IsNullOrWhiteSpace((string)value))
                    Link(obj,"tag/"+(string)value,"WiseProperties_Tag");
                if(page["properties"]["Size"] is JArray size && c["properties"]["Location"] is JArray pos &&
                    c["properties"]["Size"] is JArray dim && Enumerable.Range(0,2).Any(i=>
                    (int)pos[i]<0 || (int)dim[i]<=0 || (long)pos[i]+(long)dim[i]>(int)size[i]))
                    warnings.Add(UiText("Screen bounds ")+obj);
            }
            page.Remove("controls");Add(key,page);
            if((string)page["script"]!="")Link(key,"script/"+page["script"],"screen");
        }
        foreach(var (name,lang,code) in Scripts())
        {
            string key="script/"+name;
            Add(key,JObject.FromObject(new{language=lang,sha256=Hash(Utf.GetBytes(code))}));
            if(lang=="C#"&&!Regex.IsMatch(code,@"\bclass\s+MainClass\b"))errors.Add(key+UiText(" MainClass not found"));
            foreach(var edge in edges.Where(e=>(string)e["target"]==key && (string)e["role"]=="screen"))
            {
                var page=((string)edge["source"]).Substring("screen/".Length);
                foreach(Match use in Regex.Matches(code,@"\b(?:form\.Controls\s*\[\s*|FindCtrl\s*\(\s*form\s*,\s*)""([^""]+)"""))
                {
                    string obj="control/"+page+"/"+use.Groups[1].Value;
                    if(objects[obj]==null)errors.Add(key+" -> "+obj);
                }
            }
            string activeCode=Regex.Replace(code,@"/\*[\s\S]*?\*/|//[^\r\n]*","");
            var calls=Regex.Matches(activeCode,@"\b(TagRead|TagSet)\s*\(\s*""([^""]+)""");
            foreach(Match m in calls)Link(key,"tag/"+m.Groups[2].Value,m.Groups[1].Value);
            if(calls.Count<Regex.Matches(activeCode,@"\bTag(?:Read|Set)\s*\(").Count)warnings.Add(key+UiText(" dynamic tag reference"));
        }
        foreach(int id in Ids("Alarm"))
        {
            using var r=Open($"Alarm_{id}.bin");
            r.ReadByte();r.ReadString();string key="alarm/"+r.ReadString();
            for(int i=0;i<3;i++)r.ReadString();
            string text=r.ReadString();var lines=JArray.Parse(text==""?"[]":text);
            Add(key,lines);
            foreach(var line in lines)if(!string.IsNullOrEmpty((string)line["Tag"]))Link(key,"tag/"+line["Tag"],"alarm");
        }
        foreach(var rec in Recipes())
        {
            string key="recipe/"+(string)rec["name"];
            Add(key,rec["lines"]);
            foreach(var line in rec.Rows("lines"))if(!string.IsNullOrEmpty((string)line["Tag"]))Link(key,"tag/"+line["Tag"],"recipe");
        }
        foreach(var tr in Triggers())
        {
            string key="trigger/"+(string)tr["name"];
            Add(key,tr["lines"]);
            foreach(var line in tr.Rows("lines"))
            {
                if(!string.IsNullOrEmpty((string)line["Tag"]))Link(key,"tag/"+line["Tag"],"trigger");
                foreach(var fn in line.Rows("Functions"))
                {
                    string ftype=(string)fn["Type"]??"";
                    var prms=fn["Parameters"] as JArray;
                    string p0=prms!=null&&prms.Count>0?(string)prms[0]??"":"";
                    if(ftype=="Script"&&p0.Length>0)Link(key,"script/"+p0,"trigger_script");
                    else if(ftype=="Screen"&&p0.Length>0)Link(key,"screen/"+p0,"trigger_screen");
                    else if(ftype=="Tag"&&p0.Length>0)Link(key,"tag/"+p0,"trigger_set");
                }
            }
        }
        foreach(int id in Ids("Flow"))
        {
            var fl=ReadFlow(id);
            string key="flow/"+fl.Symbol;
            var code=ParseFlowCode(fl.CodeJson);
            Add(key,JObject.FromObject(new{
                id,name=fl.Symbol,start_at_runtime=fl.StartAtRuntime,interval=fl.Interval,
                compiled=fl.Compiled,error=fl.Error,blocks=(code["Blocks"] as JArray)?.Count??0,comment=fl.Comment}));
            if(!fl.Compiled)warnings.Add(key+UiText(" — Flow is not compiled"));
            if(!IsAtLeast(1,0,3,3))warnings.Add(key+UiText(" — Flows require Wise SCADA 1.0.3.3 or newer"));
            foreach(var (target,role) in ExtractFlowRefs(fl))Link(key,target,role);
        }
        foreach(var u in Users())Add("user/"+(string)u["name"],u);
        foreach(var edge in edges)if(objects[(string)edge["target"]]==null)errors.Add(edge["source"]+" -> "+edge["target"]);
        return new JObject{{"header",Header},{"objects",objects},{"edges",edges},{"errors",errors},{"warnings",warnings}};
    }
    public JObject Audit(bool strict=false)
    {
        var data=Inspect();
        bool ok=!data["errors"].Any();
        if(strict) Require(ok,Json(data["errors"]));
        return JObject.FromObject(new {ok,header=Header,errors=data["errors"],warnings=data["warnings"],
            fingerprint=Revision(Data),objects=((JObject)data["objects"]).Properties().Select(p=>p.Name).OrderBy(n=>n),
            plan_diff=(object)null,scope=UiText("Static checks only. Editor and Runtime were not launched.")});
    }
    public JObject ValidateUpdate()
    {
        var report=Audit(true);
        if(Ids("Script").Length>0)
        {
            var result=JObject.FromObject(Compile());
            Require((bool)result["ok"],UiText("C# compilation error: ")+Json(result["scripts"]));
            report["compilation"]=result;
        }
        var wise=WiseValidation.Run(this);
        report["wise_compile"]=wise;
        if(!(bool)wise["ok"])
        {
            report["ok"]=false;
            if(wise["sections"] is JObject sections)
            {
                foreach(var section in sections.Properties().Where(s=>(string)s.Value["status"]=="error"))
                    ((JArray)report["errors"]).Add(section.Name+" "+Json(section.Value["errors"]));
            }
            else ((JArray)report["errors"]).Add((string)wise["error"]);
        }
        return report;
    }

}
