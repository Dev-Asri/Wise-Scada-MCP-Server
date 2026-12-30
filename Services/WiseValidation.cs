using System.Diagnostics;
using System.Reflection;
using System.Collections;

namespace WiseScada;

internal sealed partial class Project
{
    // Replace only one length-prefixed field. Preserve all other Wise settings.
    void SetConfig(JObject plan)
    {
        if((string)plan["startup_screen"] is string screen)
        {
            Require(IsAtLeast(1,0,3,0) && Ids("Screen").Any(i=>Screen(i).Name==screen),UiText("Wise 1.0.3+ startup screen not found"));
            using var r=Open("Setup.bin");
            r.ReadBoolean();r.ReadBoolean();
            int emails=r.Count();
            for(int i=0;i<emails;i++)r.ReadString();
            r.ReadString();r.ReadString();
            ReplaceConfigString("Setup.bin",r,screen);
        }
        if((string)plan["sqlite_database"] is string db)
        {
            using var r=Open("Databases.bin");
            Require(IsAtLeast(1,0,3,0) && r.ReadInt32()==1,UiText("A single SQLite definition and Wise 1.0.3+ are required"));
            r.ReadBoolean();r.ReadString();r.ReadBoolean();
            Require(r.ReadString()=="SQLite",UiText("SQLite required"));
            r.ReadString();r.ReadString();r.ReadString();r.ReadInt32();r.ReadString();
            ReplaceConfigString("Databases.bin",r,db);
        }
    }
    void ReplaceConfigString(string file,BinaryReader r,string value)
    {
        var bytes=Data[file];
        int before=(int)r.BaseStream.Position;
        r.ReadString();
        int after=(int)r.BaseStream.Position;
        Put(file,w=>{w.Write(bytes,0,before);w.Write(value);w.Write(bytes,after,(int)r.BaseStream.Length-after);});
    }

    public JObject FullCheck()
    {
        var result=JObject.FromObject(Compile());
        bool scriptOk=Ids("Script").Length==0 || (bool)result["ok"];
        result["scripts_ok"]=scriptOk;
        var native=WiseValidation.Run(this);
        result["wise_compile"]=native;
        result["ok"]=scriptOk && (bool)native["ok"];
        return result;
    }
}

internal static class WiseValidation
{
    static readonly string[] Sections="Setup Databases Emails Notifications Servers Clients MQTTClients Redundancy WebServers Networks Screens Pages Alarms Triggers Scripts Flows SoftPLCs Reports Recipes".Split(' ');
    internal static Assembly LoadWiseAssembly(out string root)
    {
        root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Fultek","Wise SCADA");
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var wiseRoot=root;
        AppDomain.CurrentDomain.AssemblyResolve+=(_,e)=>{
            string name=new AssemblyName(e.Name).Name;
            if(!seen.Add(name))return null;
            var file=Path.Combine(wiseRoot,Path.GetFileName(name)+".dll");
            return File.Exists(file)?Assembly.LoadFrom(file):null;
        };
        var asm=Assembly.LoadFrom(Path.Combine(root,"Wise SCADA.exe"));
        AppDomain.CurrentDomain.AssemblyResolve+=(_,e)=>e.Name==asm.FullName || e.Name==asm.GetName().Name ? asm : null;
        return asm;
    }

    internal static System.Version ParseVersionArg(string arg)
    {
        if(System.Version.TryParse(arg,out var v) && v.Build>=0 && v.Revision>=0)return v;
        if(int.TryParse(arg,NumberStyles.Integer,Inv,out int n))
        {
            if(n>=0x01000000)return new System.Version((n>>24)&255,(n>>16)&255,(n>>8)&255,n&255);
            return new System.Version(n/1000,(n/100)%10,(n/10)%10,n%10);
        }
        throw new InvalidDataException(UiText("Unsupported project version: ")+arg);
    }

    internal static int ResolveWiseVersion(Assembly asm,string dir,System.Version parsed)
    {
        const BindingFlags flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static;
        var loader=asm.GetType("WiseSCADA.LoadProjectClass",true);
        var readHeader=loader.GetMethod("ReadHeaderFile",flags);
        string wscada=Directory.Exists(dir)?Directory.EnumerateFiles(dir,"*.wscada").FirstOrDefault():null;
        if(readHeader!=null && wscada!=null)
        {
            int detected=(int)readHeader.Invoke(null,new object[]{wscada});
            if(detected>0)return detected;
        }
        return (parsed.Major<<24)|(parsed.Minor<<16)|(parsed.Build<<8)|parsed.Revision;
    }

    public static JObject Run(Project project)
    {
        var path=Path.Combine(Path.GetTempPath(),"WiseCompiler-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        try
        {
            foreach(var f in project.Data.Where(f=>f.Key.EndsWith(".wscada",StringComparison.OrdinalIgnoreCase) ||
                (Regex.IsMatch(f.Key,@"^[A-Za-z]+(?:_\d+)?\.bin$") && f.Key!="AiChatHistory.bin" && f.Key!="ProjectHistory.bin")))
                File.WriteAllBytes(Path.Combine(path,f.Key),f.Value);
            using var proc=Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,
                "--wise-validation "+project.Version+" \""+path+"\""){
                CreateNoWindow=true,UseShellExecute=false,RedirectStandardOutput=true,StandardOutputEncoding=Utf,WorkingDirectory=path});
            var output=proc.StandardOutput.ReadToEndAsync();
            if(!proc.WaitForExit(30000)){proc.Kill();proc.WaitForExit();throw new TimeoutException(UiText("Wise compilation check"));}
            var json=output.GetAwaiter().GetResult();
            Require(proc.ExitCode==0 && json.Length>0,UiText("Cannot start Wise validation"));
            return JObject.Parse(json);
        }
        catch(Exception ex){return new JObject{{"ok",false},{"error",ex.GetBaseException().Message}};}
        finally{Directory.Delete(path,true);}
    }

    // Separate process for the editor's static state. No Runtime or project scripts are started.
    // Read Setup.bin without invoking the interactive LoadSetup error dialog; resilient across 1.0.2.2+ and future 1.0.3.x+ versions.
    static object ReadSetup(Type type,BinaryReader r,System.Version version)
    {
        Require(version>=new System.Version(1,0,2,2),
            UiText("Setup: unsupported Wise version {0}. Supported versions are 1.0.2.2 and newer.", version));
        object value=Activator.CreateInstance(type);
        void Set(string name,object v)=>type.GetField(name)?.SetValue(value,v);
        string Text(){var v=r.ReadString();return v.Length==0?null:v;}
        string[] Strings(){int count=r.Count();return count==0?null:Enumerable.Range(0,count).Select(_=>Text()).ToArray();}
        r.ReadBoolean();Set("Authorized",r.ReadBoolean());Set("AuthorizedEmails",Strings());
        r.ReadString();r.ReadString();
        Set("StartupScreen",Text());Set("StartupPage",Text());
        r.ReadUInt16();r.ReadUInt16();
        Set("StartupScript",Text());Set("TimebasedScript",Text());
        r.ReadInt32();Set("ClosingScript",Text());
        r.Take(4+8+5);Strings();
        Set("ClientMode",r.ReadBoolean());Set("ServerAddress",Strings());
        r.ReadInt32();r.ReadInt32();
        Set("Connected",Text());Set("Fault",Text());Set("ConnectedIP",Text());
        // 1.0.2.2 ends after the first flag. 1.0.3.x+ records have additional settings before the 4-byte CRC.
        r.ReadBoolean();
        if(version>=new System.Version(1,0,3,0) && r.BaseStream.Length-r.BaseStream.Position>4)
        {
            r.ReadString();r.ReadString();r.ReadInt32();r.ReadString();r.ReadString();r.ReadBoolean();
        }
        long remaining=r.BaseStream.Length-r.BaseStream.Position;
        if(version<=new System.Version(1,0,3,3))
            Require(remaining==4,UiText("Cannot validate Setup.bin format"));
        else
            Require(remaining>=4,UiText("Cannot validate Setup.bin format"));
        return value;
    }

    internal static void Check(string dir,string versionArg)
    {
        var parsedVersion=ParseVersionArg(versionArg);
        var asm=LoadWiseAssembly(out _);
        int wiseVersion=ResolveWiseVersion(asm,dir,parsedVersion);
        var structures=asm.GetType("WiseSCADA.Structures",true);
        var loader=asm.GetType("WiseSCADA.LoadProjectClass",true);
        const BindingFlags flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static;
        FieldInfo Field(string key)=>structures.GetField(key,flags);
        var items=new Dictionary<string,List<object>>();
        var report=new JObject();
        var problems=new Dictionary<string,List<string>>();
        foreach(string section in Sections)
        {
            var errors=problems[section]=new List<string>();
            var list=items[section]=new List<object>();
            try
            {
                string stem=section=="Networks"?"Network":section;
                string file=Path.Combine(dir,stem+".bin");
                var fld=Field(section);
                if(section=="Flows" && (!File.Exists(file) || fld==null))continue;
                using var reader=new BinaryReader(File.OpenRead(file));
                if(section=="Setup")
                {
                    var setup=ReadSetup(fld.FieldType,reader,parsedVersion);
                    fld.SetValue(null,setup);list.Add(setup);continue;
                }
                if(section=="Redundancy")
                {
                    fld.SetValue(null,Activator.CreateInstance(fld.FieldType));
                    loader.GetMethod("Load"+section,flags).Invoke(null,new object[]{dir,wiseVersion});
                    var value=fld.GetValue(null);
                    if(section=="Redundancy" && !(((Array)fld.FieldType.GetField("Partners").GetValue(value))?.Length>0))continue;
                    list.Add(value);
                    continue;
                }
                int count=reader.ReadInt32();
                bool display=section=="Screens" || section=="Pages";
                if(display)count-=5;
                Require(count>=0 && count<=100000,UiText("Record count"));
                if(section=="Databases" && count==0)errors.Add(UiText("Database not defined"));
                var element=fld.FieldType.GetElementType();
                string singular=section.Substring(0,section.Length-1);
                var single=loader.GetMethod("LoadSingle"+singular,flags);
                if(count>0 && single==null)
                {
                    loader.GetMethod("Load"+section,flags).Invoke(null,new object[]{dir,wiseVersion});
                    list.AddRange(((IEnumerable)fld.GetValue(null)).Cast<object>());
                    Require(list.Count==count,UiText("Missing record"));
                    continue;
                }
                int first=display?1:0;
                var array=Array.CreateInstance(element,count+first);
                if(display){
                    Field("User"+singular+"Index").SetValue(null,first);
                    array.SetValue(Activator.CreateInstance(element),0);
                }
                for(int i=first;i<count+first;i++)
                {
                    string record=Path.Combine(dir,singular+"_"+i+".bin");
                    object[] args=section=="Networks"?new object[]{record,wiseVersion,true,null}:new object[]{record,wiseVersion};
                    var item=single.Invoke(null,args);
                    Require(item!=null,UiText("Cannot read record ")+i);
                    array.SetValue(item,i);list.Add(item);
                }
                fld.SetValue(null,array);
            }
            catch(Exception e){errors.Add(e.GetBaseException().Message);}
        }
        foreach(string section in Sections)
        {
            var errors=problems[section];
            foreach(var obj in items[section])
            {
                try
                {
                    object[] diag={null};
                    var type=obj.GetType();
                    if(!(bool)type.GetMethod("Suitability",BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public).Invoke(obj,diag))
                        errors.Add((type.GetField("Symbol")?.GetValue(obj)??section)+" "+string.Join(" ",((string[])diag[0]??Array.Empty<string>()).Where(v=>!string.IsNullOrEmpty(v))));
                }
                catch(Exception e){errors.Add(e.GetBaseException().Message);}
            }
            var count=items[section].Count;
            report[section]=JObject.FromObject(new{count,status=errors.Count>0?"error":count==0?"not_defined":"ok",errors});
        }
        using var output=new StreamWriter(Console.OpenStandardOutput(),Utf);
        output.Write(Json(new{ok=problems.Values.All(e=>e.Count==0),sections=report,scope=UiText("Wise suitability • temporary copy, no Runtime or license check")}));
    }
}
