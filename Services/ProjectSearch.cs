namespace WiseScada;

internal sealed partial class Project
{
    internal sealed class SearchField
    {
        public int Id;
        public string Branch,Node,Name,Key,Value;
        public Action<string> Set;
        public Action Save;
    }

    internal List<SearchField> SearchFields()
    {
        var rows=new List<SearchField>();
        string branch="",node="",name="";
        Action save=null;
        void Add(string key,string value,Action<string> set=null)
        {
            if(branch=="Tags"||!string.IsNullOrEmpty(value))rows.Add(new SearchField{Id=rows.Count,Branch=branch,Node=node,
                Name=name,Key=key,Value=value??"",Set=set,Save=save});
        }
        void Fields(JToken data)
        {
            foreach(var token in ((JContainer)data).Descendants().OfType<JValue>())
                if(token.Type!=JTokenType.Null&&!token.Path.EndsWith("binary_bytes"))
                    Add(token.Path,Convert.ToString(token.Value,Inv));
        }
        branch="Screens";
        var tags=Tags().ToDictionary(t=>(string)t["name"],t=>(string)t["type"]);
        foreach(int id in Ids("Screen"))
        {
            var page=Screen(id);
            save=()=>Put($"Screen_{id}.bin",w=>{
                w.Write(false);page.Write(w);w.Write(page.Controls.Count);
                foreach(var c in page.Controls)c.Write(w);
            });
            node=page.Name;name="";
            Add(UiText("Page"),node);Add("Script",page.Fields[3]);
            foreach(var c in new[]{page}.Concat(page.Controls))
            {
                bool control=c!=page;
                name=control?c.Name:"";
                if(control){Add(UiText("Control"),name);Add(UiText("Description"),c.Fields[3],v=>c.Fields[3]=v);}
                var props=(JObject)c.View()["properties"];
                foreach(var prop in props.Properties())
                {
                    string key=prop.Name;
                    if(key=="symbol"&&control&&prop.Value is JObject symbol)
                    {
                        foreach(var member in symbol.Properties()){
                            if(member.Name=="symbol_tag")
                                Add(member.Name,(string)member.Value,v=>{
                                    Require(tags.TryGetValue(v,out var kind)&&kind=="BOOL",UiText("Symbol requires a BOOL tag."));
                                    ApplySymbol(c,new JObject{{"symbol_tag",v}},tags);
                                });
                            else if(member.Value is JValue)Add(member.Name,(string)member.Value);
                        }
                        continue;
                    }
                    if(prop.Value is JContainer container){Fields(container);continue;}
                    Action<string> set=null;
                    if(prop.Value.Type==JTokenType.String)
                    {
                        if(key is "Text" or "WiseProperties_Unit" or "SvgContent")
                            set=v=>c.Props[key]=Text(v);
                        if(control&&key=="WiseProperties_Tag"&&Accepts("Tag",c.Fields[2])&&c.Fields[2]!="Symbol")
                            set=v=>{
                                Require(tags.TryGetValue(v,out var kind)&&Fits(c.Fields[2],kind),page.Name+" / "+c.Name+UiText(" · Incompatible or undefined tag ")+v);
                                c.Props[key]=Text(v);
                            };
                    }
                    Add(key,(string)prop.Value,set);
                }
            }
        }
        branch="Scripts";name="";
        foreach(int id in Ids("Script"))
        {
            var m=ReadScript(id);node=m.Symbol;save=()=>WriteScript(id,m);
            Add("Script",node);Add(UiText("Code"),m.Code,v=>m.Code=v);Add(UiText("Description"),m.Comment,v=>m.Comment=v);
        }
        foreach(int id in Ids("Network"))
        {
            var net=ReadNetwork(id);
            var checks=new List<Action>();
            save=()=>{foreach(var validate in checks)validate();WriteNetwork(id,net);};
            foreach(var d in net.Devices)
            {
                branch="Tags";node=net.Symbol+" / "+d.Symbol;
                foreach(var tag in d.Tags)
                {
                    name=tag.Symbol;
                    bool system=d.System!=0||string.Equals(d.Symbol,"System",StringComparison.OrdinalIgnoreCase);
                    bool external=id!=0;
                    bool profinet=NormalizeProtocol(net.Protocol)=="Profinet";
                    string oldType=tag.Type;
                    bool typeChanged=false,lengthChanged=false,valueChanged=false;
                    void TagField(string key,string value,Action<string> update)
                    {
                        Add(key,value,system?null:update);
                    }
                    TagField("Symbol",name,v=>{
                        Require(!string.IsNullOrWhiteSpace(v)&&v==v.Trim()&&!v.Any(char.IsControl)&&!v.Contains("/"),UiText("Invalid tag name: ")+v);
                        tag.Symbol=v;
                    });
                    if(external)TagField(UiText("Address"),tag.Address,v=>{
                        Require(!string.IsNullOrWhiteSpace(v)&&(!profinet||PlcAddressRx.IsMatch(v)),tag.Symbol+UiText(" · Invalid address: ")+v);
                        tag.Address=v;
                    });
                    TagField(UiText("Type"),tag.Type,v=>{tag.Type=v.ToUpperInvariant();typeChanged=tag.Type!=oldType;});
                    TagField("Length",tag.Length.ToString(Inv),v=>{
                        Require(ushort.TryParse(v,NumberStyles.None,Inv,out var size),tag.Symbol+UiText(" · Invalid length."));
                        tag.Length=size;lengthChanged=true;
                    });
                    TagField("Value",tag.Value,v=>{tag.Value=v;valueChanged=true;});
                    TagField("Deadband",tag.Deadband,v=>{
                        Require(v==""||Number(v)>=0,tag.Symbol+UiText(" · Deadband cannot be negative."));
                        tag.Deadband=v;
                    });
                    if(external)TagField("Write",tag.Write,v=>tag.Write=v);
                    if(net.Protocol.IndexOf("Omron",StringComparison.OrdinalIgnoreCase)>=0)
                        TagField("OmronValue",tag.OmronValue.ToString(Inv),v=>{
                            Require(ushort.TryParse(v,out var n),UiText("Invalid Omron value."));tag.OmronValue=n;
                        });
                    TagField(UiText("Description"),tag.Comment,v=>tag.Comment=v);
                    if(!string.IsNullOrWhiteSpace(tag.Historicals))
                    {
                        var history=JArray.Parse(tag.Historicals);
                        for(int h=0;h<history.Count;h++)
                        {
                            var record=history[h];
                            foreach(var k in new[]{"Database","Table","Column"})
                                if(record[k]!=null)TagField($"Historicals[{h}].{k}",(string)record[k],v=>{
                                    Require(!string.IsNullOrWhiteSpace(v),UiText("History entry cannot be empty."));
                                    record[k]=v;tag.Historicals=Json(history);
                                });
                        }
                    }
                    checks.Add(()=>{
                        if(!typeChanged&&!lengthChanged&&!valueChanged)return;
                        if(tag.Type=="STRING")
                        {
                            Require(tag.Length>0&&tag.Length>=tag.Value.Length,tag.Symbol+UiText(" · STRING length must accommodate its value."));
                            return;
                        }
                        if(typeChanged||lengthChanged)
                        {
                            var expected=FormatTagValue(new JObject{{"type",tag.Type}}).size;
                            Require(tag.Length==expected,UiText("{0} · Length must be {2} for {1}.", tag.Symbol, tag.Type, expected));
                        }
                        if(typeChanged||valueChanged)
                        {
                            JToken initial;
                            if(tag.Type=="BOOL"&&bool.TryParse(tag.Value,out var flag))initial=flag;
                            else{
                                Require(double.TryParse(tag.Value.Replace(',','.'),NumberStyles.Float,Inv,out var n),tag.Symbol+UiText(" · Invalid value."));
                                initial=n;
                            }
                            FormatTagValue(new JObject{{"type",tag.Type},{"initial",initial}});
                        }
                    });
                }
            }
        }
        name="";
        void Lines(string title,string symbol,string json,string comment,Action<string> change,Action<string> store,Action write)
        {
            branch=title;node=symbol;
            var lines=JArray.Parse(string.IsNullOrWhiteSpace(json)?"[]":json);
            save=()=>{if(lines.Count>0)store(lines.ToString(Formatting.None));write();};
            Add("Ad",node);Add(UiText("Description"),comment,change);
            foreach(var v in lines.Descendants().OfType<JValue>())
            {
                Action<string> set=null;
                if(v.Type==JTokenType.String&&v.Parent is JProperty p&&p.Name is "Text" or "Message" or "Comment" or "Description" or "Tag")
                    set=x=>v.Value=x;
                Add(v.Path,Convert.ToString(v.Value,Inv),set);
            }
        }
        foreach(int id in Ids("Alarm")){
            var a=ReadAlarm(id);Lines("Alarms",a.Symbol,a.LinesJson,a.Comment,v=>a.Comment=v,v=>a.LinesJson=v,()=>WriteAlarm(id,a));}
        foreach(int id in Ids("Recipe")){
            var a=ReadRecipe(id);Lines("Recipes",a.Symbol,a.LinesJson,a.Comment,v=>a.Comment=v,v=>a.LinesJson=v,()=>WriteRecipe(id,a));}
        foreach(int id in Ids("Trigger")){
            var a=ReadTrigger(id);Lines("Triggers",a.Symbol,a.LinesJson,a.Comment,v=>a.Comment=v,v=>a.LinesJson=v,()=>WriteTrigger(id,a));}
        return rows;
    }
    internal void ApplySearch(JObject plan)
    {
        Require(Revision(Data)==(string)plan["fingerprint"],UiText("Project changed. Refresh the view."));
        var fields=SearchFields();
        var writes=new HashSet<Action>();
        foreach(var update in plan.Rows("replacements"))
        {
            var f=fields[(int)update["id"]];
            Require(f.Set!=null&&f.Value==(string)update["old"]&&f.Key==(string)update["key"]&&
                f.Node==(string)update["node"]&&f.Name==(string)update["name"]&&f.Branch==(string)update["branch"],UiText("Match changed."));
            f.Set((string)update["value"]);writes.Add(f.Save);
        }
        foreach(var write in writes)write();
    }
}
