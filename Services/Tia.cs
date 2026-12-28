using System.ComponentModel;
using System.Diagnostics;
using System.Threading.Tasks;

namespace WiseScada;

internal sealed class TiaImportRow : INotifyPropertyChanged
{
    bool selected;
    string wiseName,wiseType,actionText;
    public bool Selected { get=>selected; set{if(selected!=value){selected=value;Changed(nameof(Selected));}} }
    public string WiseName { get=>wiseName; set{if(wiseName!=value){wiseName=value;Changed(nameof(WiseName));}} }
    public string WiseType { get=>wiseType; set{if(wiseType!=value){wiseType=value;Changed(nameof(WiseType));}} }
    public string ActionText { get=>actionText; set{if(actionText!=value){actionText=value;Changed(nameof(ActionText));}} }
    public string TiaName { get; set; }
    public string Source { get; set; }
    public string SourceKind { get; set; }
    public string Address { get; set; }
    public string DisplayAddress => string.IsNullOrEmpty(Address) ? "(Optimized)" : Address;
    public string TiaType { get; set; }
    public bool Accessible { get; set; }
    public bool Exists { get; set; }
    public bool IsSystem { get; set; }
    public bool MatchedByAddress { get; set; }
    public string MatchedWiseName { get; set; }
    public bool CanSelect => !IsSystem;
    public bool IsUpdate => Exists && !IsSystem;
    public string Comment { get; set; }
    public string StatusText { get; set; }
    public string StatusColor { get; set; }
    public event PropertyChangedEventHandler PropertyChanged;
    void Changed(string name)=>PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(name));
}

internal sealed class Tia(Workspace ws)
{
    readonly object cacheGate=new();
    string CachePath=>Path.Combine(ws.State,"tia-cache.json");

    string ReaderExe()
    {
        foreach(string path in new[]{
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"WiseScada.TiaReader.exe"),
            Path.Combine(ws.Home,"TiaReader","bin","Release","net48","WiseScada.TiaReader.exe")})
            if(File.Exists(path))return path;
        throw new InvalidDataException("WiseScada.TiaReader.exe bulunamadı");
    }

    static long ProcessStamp(int pid)
    {
        Require(pid>0,"Geçersiz TIA Portal PID");
        try
        {
            using var p=Process.GetProcessById(pid);
            Require(p.ProcessName=="Siemens.Automation.Portal","TIA Portal PID bekleniyor: "+pid);
            return p.StartTime.ToUniversalTime().Ticks;
        }
        catch(ArgumentException){throw new InvalidDataException("TIA Portal oturumu bulunamadı: PID "+pid);}
    }

    JObject Exec(string arguments,int timeoutMs)
    {
        string exe=ReaderExe();
        var psi=new ProcessStartInfo(exe,arguments){
            UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardOutput=true,RedirectStandardError=true,
            StandardOutputEncoding=Utf,StandardErrorEncoding=Utf,
            WorkingDirectory=Path.GetDirectoryName(exe)};
        using var proc=Process.Start(psi)??throw new InvalidDataException("TiaReader başlatılamadı");
        var outTask=Task.Run(()=>proc.StandardOutput.ReadToEnd());
        var errTask=Task.Run(()=>proc.StandardError.ReadToEnd());
        if(!proc.WaitForExit(timeoutMs))
        {
            try{proc.Kill();}catch{}
            throw new TimeoutException("TIA Portal yanıt vermedi. Openness onay penceresini kontrol edin.");
        }
        Task.WaitAll(new Task[]{outTask,errTask},5000);
        string stdout=outTask.IsCompleted?outTask.Result:"";
        string stderr=errTask.IsCompleted?errTask.Result:"";
        if(proc.ExitCode!=0)
            throw new InvalidDataException(string.IsNullOrWhiteSpace(stderr)
                ?"TiaReader hatası (kod "+proc.ExitCode+")":stderr.Trim());
        Require(!string.IsNullOrWhiteSpace(stdout),"TiaReader boş yanıt döndürdü");
        return Parse(stdout);
    }

    public JObject ListSessions()
    {
        var byInstall=new Dictionary<string,(int pid,bool hasTitle)>(StringComparer.OrdinalIgnoreCase);
        var errors=new JArray();
        foreach(var p in Process.GetProcessesByName("Siemens.Automation.Portal"))
        {
            using(p)
            {
                try
                {
                    string dir=Path.GetDirectoryName(p.MainModule.FileName)??"";
                    if(string.IsNullOrEmpty(dir))continue;
                    bool hasTitle=!string.IsNullOrWhiteSpace(p.MainWindowTitle);
                    if(!byInstall.TryGetValue(dir,out var cur)||(hasTitle&&!cur.hasTitle))
                        byInstall[dir]=(p.Id,hasTitle);
                }
                catch(Exception ex){errors.Add("PID "+p.Id+": "+ex.Message);}
            }
        }
        var seen=new HashSet<int>();
        var sessions=new JArray();
        foreach(var entry in byInstall.Values)
        {
            try
            {
                var res=Exec(entry.pid.ToString(Inv)+" --list",15000);
                string version=(string)res["version"]??"";
                foreach(var s in res.Rows("sessions"))
                {
                    int spid=(int?)s["pid"]??0;
                    if(spid<=0||!seen.Add(spid))continue;
                    string path=(string)s["path"]??"";
                    string proj=string.IsNullOrEmpty(path)?"":Path.GetFileNameWithoutExtension(path);
                    sessions.Add(new JObject{
                        {"pid",spid},
                        {"project",proj},
                        {"path",path},
                        {"version",(string)s["version"]??version}});
                }
            }
            catch(Exception ex){errors.Add("PID "+entry.pid+": "+ex.Message);}
        }
        return new JObject{{"sessions",sessions},{"errors",errors}};
    }

    int ResolvePid(int? pid)
    {
        if(pid.HasValue)return pid.Value;
        var list=ListSessions();
        var rows=list.Rows("sessions").ToList();
        Require(rows.Count>0,"Açık TIA Portal oturumu bulunamadı");
        Require(rows.Count==1,"Birden fazla TIA Portal oturumu açık. pid parametresi belirtin.");
        return (int)rows[0]["pid"];
    }

    (JObject data,string readAt)? TryReadCache(string key)
    {
        lock(cacheGate)
        {
            if(!File.Exists(CachePath))return null;
            try
            {
                var root=Parse(File.ReadAllText(CachePath,Utf));
                var entry=root["entries"]?[key] as JObject;
                if(entry?["data"] is JObject data)return (data,(string)entry["read_at"]??"");
            }
            catch{}
            return null;
        }
    }

    void WriteCache(IEnumerable<string> keys,JObject data,string readAt)
    {
        lock(cacheGate)
        {
            try
            {
                JObject root=File.Exists(CachePath)?Parse(File.ReadAllText(CachePath,Utf)):new JObject();
                var entries=root["entries"] as JObject??new JObject();
                foreach(string k in keys.Distinct(StringComparer.Ordinal))
                    entries[k]=new JObject{{"read_at",readAt},{"data",data}};
                // Keep cache bounded to recent snapshots.
                var ordered=entries.Properties()
                    .OrderByDescending(p=>(string)p.Value["read_at"]??"",StringComparer.Ordinal)
                    .Take(8).ToList();
                var trimmed=new JObject();
                foreach(var p in ordered)trimmed[p.Name]=p.Value;
                Workspace.Atomic(CachePath,Json(new{entries=trimmed}));
            }
            catch(IOException){}
        }
    }

    public (JObject data,bool cached,string readAt) LoadSnapshot(int? pid,string plc,bool refresh)
    {
        int targetPid=ResolvePid(pid);
        long stamp=ProcessStamp(targetPid);
        string reqPlc=(plc??"").Trim();
        Require(!reqPlc.Contains('"')&&!reqPlc.Contains('\r')&&!reqPlc.Contains('\n'),"Geçersiz PLC adı");
        string reqKey=$"v2:{targetPid}:{stamp}|{reqPlc.ToLowerInvariant()}";
        if(!refresh)
        {
            var hit=TryReadCache(reqKey);
            if(hit!=null)return (hit.Value.data,true,hit.Value.readAt);
        }
        string args=string.IsNullOrEmpty(reqPlc)
            ? targetPid.ToString(Inv)
            : targetPid.ToString(Inv)+" \""+reqPlc+"\"";
        var data=Exec(args,90000);
        string now=DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ",Inv);
        var keys=new List<string>{reqKey};
        string actualPlc=(string)data["plc"];
        if(!string.IsNullOrEmpty(actualPlc))
            keys.Add($"v2:{targetPid}:{stamp}|{actualPlc.ToLowerInvariant()}");
        WriteCache(keys,data,now);
        return (data,false,now);
    }

    internal static JObject Summarize(JObject data,bool cached,string readAt)
    {
        var summary=new JObject{
            {"pid",data["pid"]},
            {"version",data["version"]??""},
            {"project",data["project"]??""},
            {"path",data["path"]??""},
            {"hardware",data["hardware"]},
            {"plcs",data["plcs"]??new JArray()},
            {"plc",data["plc"]??JValue.CreateNull()},
            {"cached",cached},
            {"read_at",readAt}};
        if(data["plc"]==null||data["plc"].Type==JTokenType.Null)return summary;
        var tags=data.Rows("tags").ToList();
        var dbs=data.Rows("dbs").ToList();
        var tables=tags.GroupBy(t=>(string)t["table"]??"",StringComparer.OrdinalIgnoreCase)
            .OrderBy(g=>g.Key,StringComparer.OrdinalIgnoreCase)
            .Select(g=>new JObject{{"table",g.Key},{"count",g.Count()}});
        var dbList=dbs.OrderBy(d=>(int?)d["number"]??0).Select(d=>new JObject{
            {"name",d["name"]},{"number",d["number"]},{"kind",d["kind"]},
            {"layout",d["layout"]},{"member_count",(d["members"] as JArray)?.Count??0}});
        summary["tag_count"]=tags.Count;
        summary["db_count"]=dbs.Count;
        summary["tag_tables"]=new JArray(tables);
        summary["dbs"]=new JArray(dbList);
        summary["errors"]=data["errors"]??new JArray();
        return summary;
    }

    internal static JObject QueryTags(JObject data,string query,string table,bool accessibleOnly,int limit,bool cached,string readAt)
    {
        Require(data["plc"]!=null&&data["plc"].Type!=JTokenType.Null,
            "Projede birden fazla PLC var veya PLC bulunamadı. plc parametresi belirtin.");
        string q=(query??"").Trim();
        string tbl=(table??"").Trim();
        int cap=Math.Max(1,Math.Min(1000,limit));
        var matched=new List<JObject>();
        foreach(var t in data.Rows("tags"))
        {
            if(accessibleOnly && (bool?)t["accessible"]==false)continue;
            if(tbl.Length>0 && !string.Equals((string)t["table"]??"",tbl,StringComparison.OrdinalIgnoreCase))continue;
            if(q.Length>0 && !ContainsAny(q,(string)t["name"],(string)t["address"],(string)t["type"],(string)t["table"]))continue;
            matched.Add(t);
        }
        var slice=matched.Take(cap).ToList();
        return new JObject{
            {"pid",data["pid"]},{"project",data["project"]??""},{"plc",data["plc"]},
            {"total",matched.Count},{"shown",slice.Count},{"truncated",matched.Count>slice.Count},
            {"cached",cached},{"read_at",readAt},{"result",new JArray(slice)}};
    }

    internal static JObject QueryDb(JObject data,string name,int? number,string query,bool accessibleOnly,int limit,bool cached,string readAt)
    {
        Require(data["plc"]!=null&&data["plc"].Type!=JTokenType.Null,
            "Projede birden fazla PLC var veya PLC bulunamadı. plc parametresi belirtin.");
        var dbs=data.Rows("dbs").ToList();
        string targetName=(name??"").Trim();
        if(targetName.Length==0&&!number.HasValue)
        {
            var list=dbs.OrderBy(d=>(int?)d["number"]??0).Select(d=>new JObject{
                {"name",d["name"]},{"number",d["number"]},{"kind",d["kind"]},
                {"layout",d["layout"]},{"member_count",(d["members"] as JArray)?.Count??0}});
            return new JObject{
                {"pid",data["pid"]},{"project",data["project"]??""},{"plc",data["plc"]},
                {"cached",cached},{"read_at",readAt},{"dbs",new JArray(list)}};
        }
        JObject db=dbs.FirstOrDefault(d=>
            (!number.HasValue||(int?)d["number"]==number.Value) &&
            (targetName.Length==0||string.Equals((string)d["name"]??"",targetName,StringComparison.OrdinalIgnoreCase)));
        Require(db!=null,"DB bulunamadı");
        string q=(query??"").Trim();
        int cap=Math.Max(1,Math.Min(1000,limit));
        var matched=new List<JObject>();
        foreach(var m in db.Rows("members"))
        {
            if(accessibleOnly && (bool?)m["accessible"]==false)continue;
            if(q.Length>0 && !ContainsAny(q,(string)m["name"],(string)m["type"],(string)m["section"],(string)m["offset"]))continue;
            matched.Add(m);
        }
        var slice=matched.Take(cap).ToList();
        return new JObject{
            {"pid",data["pid"]},{"project",data["project"]??""},{"plc",data["plc"]},
            {"name",db["name"]},{"number",db["number"]},{"kind",db["kind"]},{"layout",db["layout"]},
            {"total",matched.Count},{"shown",slice.Count},{"truncated",matched.Count>slice.Count},
            {"cached",cached},{"read_at",readAt},{"members",new JArray(slice)}};
    }

    public (JObject data,bool cached,string readAt)? TryLoadCached(int pid,string plc)
    {
        try
        {
            long stamp=ProcessStamp(pid);
            string reqPlc=(plc??"").Trim();
            string reqKey=$"v2:{pid}:{stamp}|{reqPlc.ToLowerInvariant()}";
            var hit=TryReadCache(reqKey);
            return hit==null?null:(hit.Value.data,true,hit.Value.readAt);
        }
        catch{return null;}
    }

    internal static (string type,object initial)? MapWiseType(string tiaType)
    {
        string t=(tiaType??"").Trim();
        if(t.Length==0||t.StartsWith("\"")||t.StartsWith("Array",StringComparison.OrdinalIgnoreCase)||
           t.StartsWith("String",StringComparison.OrdinalIgnoreCase)||t.StartsWith("WString",StringComparison.OrdinalIgnoreCase))
            return null;
        return t.ToLowerInvariant() switch {
            "bool"=>("BOOL",(object)false),
            "sint"=>("SINT",0),
            "byte" or "usint"=>("USINT",0),
            "int"=>("INT",0),
            "word" or "uint"=>("UINT",0),
            "dint" or "time" or "s5time" or "ltime"=>("DINT",0),
            "dword" or "udint"=>("UDINT",0),
            "real" or "lreal"=>("REAL",0.0),
            _=>null
        };
    }

    static readonly Regex TiaPlcAddrRx=new(@"^%?([IQM])([BWDL]?)\s*(\d+(?:\.\d+)?)$",RegexOptions.IgnoreCase|RegexOptions.Compiled);

    internal static string FormatWisePlcAddress(string tiaAddr)
    {
        if(string.IsNullOrWhiteSpace(tiaAddr))return "";
        var m=TiaPlcAddrRx.Match(tiaAddr.Trim());
        if(!m.Success)return tiaAddr.Trim().TrimStart('%');
        return $"{m.Groups[1].Value.ToUpperInvariant()}{m.Groups[2].Value.ToUpperInvariant()} {m.Groups[3].Value}";
    }

    internal static string FormatWiseDbAddress(int dbNum,string offset,string tiaType)
    {
        if(dbNum<=0||string.IsNullOrWhiteSpace(offset))return "";
        var parts=offset.Trim().Split('.');
        if(!int.TryParse(parts[0],NumberStyles.Integer,Inv,out int byteOff))return "";
        int bitOff=parts.Length>1&&int.TryParse(parts[1],NumberStyles.Integer,Inv,out int b)?b:0;
        return (tiaType??"").Trim().ToLowerInvariant() switch {
            "bool"=>$"DB{dbNum}.DBX{byteOff}.{bitOff}",
            "byte" or "sint" or "usint"=>$"DB{dbNum}.DBB{byteOff}",
            "int" or "uint" or "word"=>$"DB{dbNum}.DBW{byteOff}",
            "dint" or "udint" or "dword" or "real" or "lreal" or "time" or "s5time" or "ltime"=>$"DB{dbNum}.DBD{byteOff}",
            _=>""
        };
    }

    static string Transliterate(string text)
    {
        var sb=new StringBuilder(text.Length);
        foreach(char ch in text)
        {
            sb.Append(ch switch {
                'ç'=>'c','Ç'=>'C','ğ'=>'g','Ğ'=>'G','ı'=>'i','İ'=>'I',
                'ö'=>'o','Ö'=>'O','ş'=>'s','Ş'=>'S','ü'=>'u','Ü'=>'U',
                _=>ch
            });
        }
        return sb.ToString();
    }

    internal static string NormalizeBaseName(string raw)
    {
        string s=Regex.Replace(Transliterate(raw??""),@"[^A-Za-z0-9_]+","_").Trim('_');
        s=Regex.Replace(s,@"_+","_");
        if(s.Length==0||!((s[0]>='A'&&s[0]<='Z')||(s[0]>='a'&&s[0]<='z')))s="T_"+s;
        return s.Length>48?s.Substring(0,48):s;
    }

    static readonly Regex CommentAddrRx=new(@"Addr\s*:\s*([^|]+)",RegexOptions.IgnoreCase|RegexOptions.Compiled);
    static readonly Regex RawAddrRx=new(@"(?<![A-Za-z0-9_])(%?[IQM][BWDL]?\s*\d+(?:\.\d+)?|DB\d+\s*(?:\+\s*\d+(?:\.\d+)?|\.DB[XBWD]\d+(?:\.\d+)?))(?![A-Za-z0-9_])",RegexOptions.IgnoreCase|RegexOptions.Compiled);

    internal static string NormalizeAddress(string raw)
    {
        if(string.IsNullOrWhiteSpace(raw))return "";
        return Regex.Replace(raw.Trim().TrimStart('%'),@"\s+","").ToUpperInvariant();
    }

    internal static string ExtractWiseAddress(string description)
    {
        if(string.IsNullOrWhiteSpace(description))return "";
        var m=CommentAddrRx.Match(description);
        if(m.Success)return NormalizeAddress(m.Groups[1].Value);
        var r=RawAddrRx.Match(description);
        return r.Success?NormalizeAddress(r.Groups[1].Value):"";
    }

    internal static List<TiaImportRow> BuildImportRows(JObject data,IEnumerable<JObject> existingWiseTags,bool english=false)
    {
        var rows=new List<TiaImportRow>();
        if(data==null||data["plc"]==null||data["plc"].Type==JTokenType.Null)return rows;
        string proj=(string)data["project"]??"";
        string plc=(string)data["plc"]??"";

        var byName=new Dictionary<string,JObject>(StringComparer.OrdinalIgnoreCase);
        var byAddr=new Dictionary<string,JObject>(StringComparer.OrdinalIgnoreCase);
        foreach(var et in existingWiseTags??Enumerable.Empty<JObject>())
        {
            string ename=(string)et["name"]??"";
            if(ename.Length>0&&!byName.ContainsKey(ename))byName[ename]=et;
            string directAddr=NormalizeAddress((string)et["address"]??"");
            if(directAddr.Length>0&&!byAddr.ContainsKey(directAddr))byAddr[directAddr]=et;
            string descAddr=ExtractWiseAddress((string)et["description"]??"");
            if(descAddr.Length>0&&!byAddr.ContainsKey(descAddr))byAddr[descAddr]=et;
        }

        var usedInBatch=new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        string UniqueName(string baseName)
        {
            string cand=baseName;
            int n=2;
            while(!usedInBatch.Add(cand))
            {
                string suf="_"+n;
                cand=(baseName.Length>48-suf.Length?baseName.Substring(0,48-suf.Length):baseName)+suf;
                n++;
            }
            return cand;
        }

        TiaImportRow MakeRow(string tiaName,string source,string sourceKind,string addr,string tiaType,
            bool accessible,string defaultWiseName,string wiseType,string comment)
        {
            string normAddr=NormalizeAddress(addr);
            JObject addrHit=normAddr.Length>0&&byAddr.TryGetValue(normAddr,out var ah)?ah:null;
            JObject nameHit=byName.TryGetValue(defaultWiseName,out var nh)?nh:null;
            JObject hit=addrHit??nameHit;
            bool exists=hit!=null;
            bool byAddress=addrHit!=null;
            string matchedName=hit!=null?(string)hit["name"]:null;
            bool isSys=hit!=null&&string.Equals((string)hit["group"],"System",StringComparison.OrdinalIgnoreCase);
            string wiseName=exists&&!isSys?matchedName:defaultWiseName;

            string status;
            string color;
            if(isSys)
            {
                status=english?"System":"Sistem";
                color="#94A3B8";
            }
            else if(byAddress && !string.Equals(matchedName,defaultWiseName,StringComparison.OrdinalIgnoreCase))
            {
                status=(english?"Addr → ":"Adres → ")+matchedName;
                color="#0284C7";
            }
            else if(exists)
            {
                status=(english?"Wise: ":"Wise: ")+matchedName;
                color="#D97706";
            }
            else
            {
                status=english?"New":"Yeni";
                color="#059669";
            }

            return new TiaImportRow{
                TiaName=tiaName,Source=source,SourceKind=sourceKind,Address=addr,
                TiaType=tiaType,Accessible=accessible,WiseName=wiseName,WiseType=wiseType,
                Exists=exists,IsSystem=isSys,MatchedByAddress=byAddress,MatchedWiseName=matchedName,
                StatusText=status,StatusColor=color,
                ActionText=exists&&!isSys?(english?"Update":"Güncelle"):(english?"New":"Yeni"),
                Comment=comment.Length>1024?comment.Substring(0,1024):comment
            };
        }

        foreach(var t in data.Rows("tags"))
        {
            string tiaType=(string)t["type"]??"";
            var mapped=MapWiseType(tiaType);
            if(mapped==null)continue;
            string orig=(string)t["name"]??"";
            string table=(string)t["table"]??"";
            string rawAddr=(string)t["address"]??"";
            string wiseAddr=FormatWisePlcAddress(rawAddr);
            bool acc=(bool?)t["accessible"]??true;
            string wname=UniqueName(NormalizeBaseName(orig));
            string comment=$"TIA:{proj}/{plc} | Table:{table} | Addr:{wiseAddr} | Type:{tiaType} | Orig:{orig}";
            rows.Add(MakeRow(orig,"Tag · "+table,"PLC",wiseAddr,tiaType,acc,wname,mapped.Value.type,comment));
        }

        foreach(var db in data.Rows("dbs").OrderBy(d=>(int?)d["number"]??0))
        {
            string dbName=(string)db["name"]??"";
            int dbNum=(int?)db["number"]??0;
            string src=$"DB{dbNum} · {dbName}";
            foreach(var m in db.Rows("members"))
            {
                string tiaType=(string)m["type"]??"";
                var mapped=MapWiseType(tiaType);
                if(mapped==null)continue;
                string member=(string)m["name"]??"";
                string offset=(string)m["offset"]??"";
                bool acc=(bool?)m["accessible"]??true;
                string wiseAddr=FormatWiseDbAddress(dbNum,offset,tiaType);
                string wname=UniqueName(NormalizeBaseName($"DB{dbNum}_{member}"));
                string addrNote=string.IsNullOrEmpty(wiseAddr)?"Optimized":wiseAddr;
                string comment=$"TIA:{proj}/{plc} | {src} | Addr:{addrNote} | Type:{tiaType} | Orig:{dbName}.{member}";
                rows.Add(MakeRow(member,src,"DB",wiseAddr,tiaType,acc,wname,mapped.Value.type,comment));
            }
        }
        return rows;
    }

    static bool ContainsAny(string needle,params string[] fields)=>
        fields.Any(f=>!string.IsNullOrEmpty(f)&&f.IndexOf(needle,StringComparison.OrdinalIgnoreCase)>=0);

    public JObject Run(string tool,JObject a)
    {
        if(tool=="list_tia_sessions")return ListSessions();
        int? pid=(int?)a["pid"];
        string plc=(string)a["plc"]??"";
        bool refresh=(bool?)a["refresh"]??false;
        var (data,cached,readAt)=LoadSnapshot(pid,plc,refresh);
        return tool switch {
            "read_tia_project"=>Summarize(data,cached,readAt),
            "list_tia_tags"=>QueryTags(data,(string)a["query"]??"",(string)a["table"]??"",
                (bool?)a["accessible_only"]??false,(int?)a["limit"]??100,cached,readAt),
            "get_tia_db"=>QueryDb(data,(string)a["name"]??"",(int?)a["number"],(string)a["query"]??"",
                (bool?)a["accessible_only"]??false,(int?)a["limit"]??200,cached,readAt),
            _=>throw new InvalidDataException("Bilinmeyen TIA aracı")
        };
    }
}
