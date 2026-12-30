namespace WiseScada;

internal sealed partial class Project
{
    // Only the declarative Wise tag list is authoritative. Never execute the HTML.
    internal static string[] WebTags(JToken properties,out bool malformed)
    {
        malformed=false;
        var html=properties?["SvgContent"];
        if(html?.Type!=JTokenType.String)return Array.Empty<string>();
        var document=(string)html;
        const string prefix="<!--WISE_TAGS",suffix="WISE_TAGS-->";
        int begin=document.IndexOf(prefix,StringComparison.Ordinal);
        if(begin<0)return Array.Empty<string>();
        begin+=prefix.Length;
        int end=document.IndexOf(suffix,begin,StringComparison.Ordinal);
        malformed=true;
        if(end<begin)return Array.Empty<string>();
        try
        {
            using var reader=new JsonTextReader(new StringReader(document.Substring(begin,end-begin)))
                {DateParseHandling=DateParseHandling.None,MaxDepth=2};
            var tags=JArray.Load(reader);
            if(reader.Read()||tags.Any(x=>x.Type!=JTokenType.String||string.IsNullOrWhiteSpace((string)x)))
                return Array.Empty<string>();
            malformed=false;
            return tags.Values<string>().Distinct(StringComparer.Ordinal).ToArray();
        }
        catch(JsonException){return Array.Empty<string>();}
    }
    internal static void VerifyNumericProperties()
    {
        foreach(var n in new[]{-2147483648m,2147483647m,0.125m})
        {
            var control=new Element("1","Test_0","NumericUpDown","");
            control.Props["Minimum"]=BinProp(n);
            Require((decimal)control.View()["properties"]["Minimum"]==n,UiText("Minimum field"));
        }
    }
    // Read only the known Compare string records. Never instantiate serialized project types.
    static List<string> ConditionTags(byte[] data,List<string> descriptions=null)
    {
        var result=new List<string>();
        var strings=new Dictionary<int,string>();
        using var r=new BinaryReader(new MemoryStream(data),Utf);
        var stream=r.BaseStream;
        string ReadField()
        {
            switch(r.ReadByte())
            {
                case 10:return null;
                case 9:return strings.TryGetValue(r.ReadInt32(),out var value)?value:throw new InvalidDataException();
                case 6:
                    int id=r.ReadInt32();
                    var text=r.ReadString();strings[id]=text;return text;
                default:throw new InvalidDataException();
            }
        }
        try
        {
            string raw=Encoding.GetEncoding(28591).GetString(data);
            const string marker="\u001cWiseSCADA.Structures+Compare\u0004\0\0\0\u0003Tag\nExpression\u0003Set\u0007Comment\u0001\u0001\u0001\u0001";
            int start=raw.IndexOf(marker,StringComparison.Ordinal);
            if(start<5 || data[start-5]!=5)return null;
            string metadata=raw.Substring(start-4,4);
            stream.Position=start+marker.Length+4;
            while(true)
            {
                string tag=ReadField(),op=ReadField(),set=ReadField();ReadField();
                if(tag!=null||op!=null||set!=null)
                {
                    result.Add(tag);
                    descriptions?.Add($"{tag} {op} {set}".Trim());
                }
                int next=raw.IndexOf(metadata,(int)stream.Position,StringComparison.Ordinal);
                if(next<0)break;
                if(next<9||data[next-5]!=1)return null;
                stream.Position=next+4;
            }
            return result;
        }
        catch(IOException){return null;}
        catch(InvalidDataException){return null;}
        catch(FormatException){return null;}
        catch(ArgumentException){return null;}
    }

    internal static string PeerTag(string name,Dictionary<string,string> peers,HashSet<string> tags)
    {
        // Require two independent siblings agreeing on both the name and tag template.
        for(int i=0;i<name.Length;i++)
        {
            string family="XYZ".Contains(name[i])?"XYZ":char.IsDigit(name[i])?"0123456789":"";
            var votes=new Dictionary<string,int>();
            foreach(char axis in family.Where(ch=>ch!=name[i]))
            {
                string other=name.Substring(0,i)+axis+name.Substring(i+1);
                if(!peers.TryGetValue(other,out var tag)||string.IsNullOrWhiteSpace(tag))continue;
                for(int j=0;j<tag.Length;j++)
                {
                    if(tag[j]!=axis)continue;
                    var candidate=tag.Substring(0,j)+name[i]+tag.Substring(j+1);
                    if(tags.Contains(candidate))votes[candidate]=votes.TryGetValue(candidate,out int n)?n+1:1;
                }
            }
            var matches=votes.Where(x=>x.Value>=2).ToArray();
            if(matches.Length==1)return matches[0].Key;
        }
        return "";
    }

    public JObject AuditTagBindings(JArray layouts=null)
    {
        var inspection=Inspect();
        var objects=(JObject)inspection["objects"];
        var tags=new HashSet<string>(objects.Properties().Where(p=>p.Name.StartsWith("tag/")).Select(p=>p.Name.Substring(4)),StringComparer.Ordinal);
        var used=new HashSet<string>(StringComparer.Ordinal);
        var findings=new JArray();
        var screens=new List<string>();
        int controls=0;
        void Add(string status,string screen,string name,string type,string property,string tag="")
            =>findings.Add(JObject.FromObject(new{status,screen,name,type,property,tag}));
        void Check(string screen,string name,string type,string property,string tag)
        {
            if(string.IsNullOrWhiteSpace(tag))Add("empty",screen,name,type,property);
            else if(!tags.Contains(tag))Add("undefined",screen,name,type,property,tag);
            else used.Add(tag);
        }
        var scripts=Scripts().ToList();
        foreach(int id in Ids("Screen"))
        {
            var page=Screen(id);
            screens.Add(page.Name);
            var items=new JArray();
            var peers=page.Controls.Where(c=>c.Fields[2]=="Label").GroupBy(c=>c.Name)
                .Where(g=>g.Count()==1).ToDictionary(g=>g.Key,g=>(string)g.First().View()["properties"]["WiseProperties_Tag"]);
            var script=(string)objects["screen/"+page.Name]["script"];
            var code=scripts.FirstOrDefault(s=>s.name==script).code??"";
            foreach(var control in page.Controls)
            {
                controls++;
                var view=control.View();
                string name=control.Name,type=(string)view["type"];
                var props=(JObject)view["properties"];
                int start=findings.Count;
                bool direct=false,animated=false;
                var links=new HashSet<string>();
                var rulesByName=layouts==null?null:new JObject();
                foreach(var prop in props.Properties().Where(p=>p.Name.StartsWith("WiseProperties_",StringComparison.Ordinal)))
                {
                    if(prop.Name.EndsWith("Tag",StringComparison.OrdinalIgnoreCase))
                    {
                        direct|=prop.Name=="WiseProperties_Tag";
                        if(prop.Value.Type is JTokenType.Null or JTokenType.String)
                        {
                            Check(page.Name,name,type,prop.Name,(string)prop.Value);
                            if(!string.IsNullOrWhiteSpace((string)prop.Value))links.Add((string)prop.Value);
                        }
                        else Add("unknown",page.Name,name,type,prop.Name);
                    }
                    else if(prop.Value is JObject binary && binary["binary_bytes"]!=null)
                    {
                        var descriptions=layouts==null?null:new List<string>();
                        var rules=ConditionTags(control.Props[prop.Name],descriptions);
                        if(descriptions?.Count>0)rulesByName[prop.Name]=string.Join("  ·  ",descriptions.Distinct());
                        if(rules==null)Add("unknown",page.Name,name,type,prop.Name);
                        else foreach(var tag in rules.Distinct())
                        {
                            animated=true;
                            Check(page.Name,name,type,prop.Name,tag);
                            if(!string.IsNullOrWhiteSpace(tag))links.Add(tag);
                        }
                    }
                }
                if(type=="WebView2")
                {
                    var webTags=WebTags(props,out bool invalid);
                    foreach(string tag in webTags)
                    {
                        Check(page.Name,name,type,"WISE_TAGS",tag);
                        links.Add(tag);
                    }
                    if(invalid)Add("unknown",page.Name,name,type,"WISE_TAGS");
                }
                if(type=="Symbol")
                {
                    string tag=(string)props["symbol"]?["symbol_tag"];
                    if(string.IsNullOrWhiteSpace(tag))Add("review",page.Name,name,type,"symbol_tag");
                    else {Check(page.Name,name,type,"symbol_tag",tag);links.Add(tag);}
                }
                if(!direct && type is "NumericUpDown" or "ProgressBar" or "CircularGauge" or "LinearGauge" or "NumericIndicator" or "CheckBox" or "TextBox")
                    Add("review",page.Name,name,type,"WiseProperties_Tag");
                bool scripted=code.Contains("\""+name+"\"");
                if(type=="Label" && string.IsNullOrWhiteSpace((string)props["WiseProperties_Tag"]))
                {
                    string suggestion=PeerTag(name,peers,tags);
                    bool unit=!string.IsNullOrWhiteSpace((string)props["WiseProperties_Unit"]);
                    bool numeric=Regex.IsMatch(((string)props["Text"]??"").Trim(),@"^[+-]?\d+(?:[.,]\d+)?$");
                    if(unit||numeric||suggestion!="")
                    {
                        var issue=findings.Skip(start).FirstOrDefault(x=>(string)x["property"]=="WiseProperties_Tag");
                        if(issue==null)
                        {
                            Add(!scripted&&(unit||suggestion!="")?"empty":"review",page.Name,name,type,"WiseProperties_Tag");
                            issue=findings.Last;
                        }
                        issue["suggestion"]=suggestion;
                        issue["reason"]=string.Join(", ",new[]{unit?"unit":null,numeric?"numeric":null,
                            suggestion!=""?"peers":null,scripted?"script":null}.Where(x=>x!=null));
                    }
                }
                if(layouts!=null && props["Location"] is JArray loc && props["Size"] is JArray size)
                {
                    string status=findings.Skip(start).Select(x=>(string)x["status"]).OrderBy(x=>x is "empty" or "undefined"?0:1).FirstOrDefault()
                        ??(animated?"animation":links.Count>0?"valid":scripted?"script":"static");
                    items.Add(JObject.FromObject(new{name,type,loc,size,status,text=(string)props["Text"]??"",
                        screen=page.Name,screenId=id,script,scripted,connections=links.ToArray(),rules=rulesByName,
                        properties=props,comment=(string)view["comment"],
                        tag=string.Join(" / ",links),suggestion=(string)findings.Skip(start).FirstOrDefault()?["suggestion"]??""}));
                }
            }
            if(layouts!=null)layouts.Add(new JObject{{"name",page.Name},{"items",items},{"size",page.View()["properties"]["Size"]}});
        }
        foreach(var edge in inspection["edges"])
        {
            string source=(string)edge["source"],target=(string)edge["target"];
            if(source.StartsWith("control/")||!target.StartsWith("tag/"))continue;
            int split=source.IndexOf('/');
            Check("",source.Substring(split+1),source.Substring(0,split),(string)edge["role"],target.Substring(4));
        }
        foreach(string tag in tags.Except(used).OrderBy(t=>t))Add("unused","",tag,"tag","",tag);
        return JObject.FromObject(new{project=Header["project"],fingerprint=Revision(Data),screens,control_count=controls,
            tag_count=tags.Count,findings,warnings=inspection["warnings"],errors=inspection["errors"],
            scope="Static references only. Dynamic calls and unsupported binary properties may hide tag usage."});
    }
}
