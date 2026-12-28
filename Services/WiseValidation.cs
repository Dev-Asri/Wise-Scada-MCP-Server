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
            Require(VersionInt==1030 && Ids("Screen").Any(i=>Screen(i).Name==screen),"Wise 1.0.3.0 başlangıç ekranı bulunamadı");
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
            Require(VersionInt==1030 && r.ReadInt32()==1,"Tek SQLite tanımı ve Wise 1.0.3.0 gerekli");
            r.ReadBoolean();r.ReadString();r.ReadBoolean();
            Require(r.ReadString()=="SQLite","SQLite gerekli");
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
    static readonly string[] Sections="Setup Databases Emails Notifications Servers Clients MQTTClients Redundancy WebServers Networks Screens Pages Alarms Triggers Scripts SoftPLCs Reports Recipes".Split(' ');
    public static JObject Run(Project project)
    {
        var path=Path.Combine(Path.GetTempPath(),"WiseCompiler-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        try
        {
            foreach(var f in project.Data.Where(f=>Regex.IsMatch(f.Key,@"^[A-Za-z]+(?:_\d+)?\.bin$") && f.Key!="AiChatHistory.bin" && f.Key!="ProjectHistory.bin"))
                File.WriteAllBytes(Path.Combine(path,f.Key),f.Value);
            using var proc=Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,
                "--wise-validation "+project.VersionInt+" \""+path+"\""){
                CreateNoWindow=true,UseShellExecute=false,RedirectStandardOutput=true,StandardOutputEncoding=Utf,WorkingDirectory=path});
            var output=proc.StandardOutput.ReadToEndAsync();
            if(!proc.WaitForExit(30000)){proc.Kill();proc.WaitForExit();throw new TimeoutException("Wise derleme denetimi");}
            var json=output.GetAwaiter().GetResult();
            Require(proc.ExitCode==0 && json.Length>0,"Wise denetimi başlatılamadı");
            return JObject.Parse(json);
        }
        catch(Exception ex){return new JObject{{"ok",false},{"error",ex.GetBaseException().Message}};}
        finally{Directory.Delete(path,true);}
    }

    // Separate process for the editor's static state. No Runtime or project scripts are started.
    // Read the documented project version without invoking the interactive LoadSetup error dialog.
    static object ReadSetup(Type type,BinaryReader r,int version)
    {
        Require(version is 1022 or 1030 or 1031,
            $"Setup: Wise sürüm kodu {version} desteklenmiyor. Desteklenen sürümler 1.0.2.2, 1.0.3.0 ve 1.0.3.1.");
        object value=Activator.CreateInstance(type);
        void Set(string name,object v)=>type.GetField(name).SetValue(value,v);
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
        // 1.0.2.2 ends after the first flag. The 1.0.3.x records have additional settings before the CRC.
        r.ReadBoolean();
        if(version is 1030 or 1031)
        {
            r.ReadString();r.ReadString();r.ReadInt32();r.ReadString();r.ReadString();r.ReadBoolean();
        }
        Require(r.BaseStream.Length-r.BaseStream.Position==4,"Setup.bin biçimi doğrulanamadı");
        return value;
    }

    internal static void Check(string dir,int version)
    {
        var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Fultek","Wise SCADA");
        AppDomain.CurrentDomain.AssemblyResolve+=(_,e)=>{
            var file=Path.Combine(root,Path.GetFileName(new AssemblyName(e.Name).Name)+".dll");
            return File.Exists(file)?Assembly.LoadFrom(file):null;
        };
        var asm=Assembly.LoadFrom(Path.Combine(root,"Wise SCADA.exe"));
        AppDomain.CurrentDomain.AssemblyResolve+=(_,e)=>e.Name==asm.FullName || e.Name==asm.GetName().Name ? asm : null;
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
                using var reader=new BinaryReader(File.OpenRead(file));
                var fld=Field(section);
                if(section=="Setup")
                {
                    var setup=ReadSetup(fld.FieldType,reader,version);
                    fld.SetValue(null,setup);list.Add(setup);continue;
                }
                if(section=="Redundancy")
                {
                    fld.SetValue(null,Activator.CreateInstance(fld.FieldType));
                    loader.GetMethod("Load"+section,flags).Invoke(null,new object[]{dir,version});
                    var value=fld.GetValue(null);
                    if(section=="Redundancy" && !(((Array)fld.FieldType.GetField("Partners").GetValue(value))?.Length>0))continue;
                    list.Add(value);
                    continue;
                }
                int count=reader.ReadInt32();
                bool display=section=="Screens" || section=="Pages";
                if(display)count-=5;
                Require(count>=0 && count<=100000,"Kayıt sayısı");
                if(section=="Databases" && count==0)errors.Add("Veritabanı tanımlanmamış");
                var element=fld.FieldType.GetElementType();
                string singular=section.Substring(0,section.Length-1);
                var single=loader.GetMethod("LoadSingle"+singular,flags);
                if(count>0 && single==null)
                {
                    loader.GetMethod("Load"+section,flags).Invoke(null,new object[]{dir,version});
                    list.AddRange(((IEnumerable)fld.GetValue(null)).Cast<object>());
                    Require(list.Count==count,"Eksik kayıt");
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
                    object[] args=section=="Networks"?new object[]{record,version,true,null}:new object[]{record,version};
                    var item=single.Invoke(null,args);
                    Require(item!=null,"Kayıt okunamadı "+i);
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
        output.Write(Json(new{ok=problems.Values.All(e=>e.Count==0),sections=report,scope="Wise Suitability • geçici kopya, Runtime ve lisans kontrolü yok"}));
    }
}
