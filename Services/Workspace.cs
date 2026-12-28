using System.Diagnostics;
using System.Runtime.InteropServices;
namespace WiseScada;

internal sealed class OpenWiseProject
{
    public int Pid { get; set; }
    public string Name { get; set; }
    public string Dir { get; set; }
    public string File { get; set; }
}

internal sealed partial class Workspace
{
    const uint WM_GETTEXT=0x000D;
    const uint SMTO_ABORTIFHUNG=0x0002;
    delegate bool EnumProc(IntPtr hwnd,IntPtr lParam);
    [DllImport("user32.dll")]static extern bool EnumChildWindows(IntPtr parent,EnumProc callback,IntPtr lParam);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr SendMessageTimeout(IntPtr hwnd,uint msg,IntPtr wParam,StringBuilder lParam,uint flags,uint timeout,out IntPtr result);
    static readonly Regex WscadaPathRx=new(@"((?:[A-Za-z]:\\|\\\\[^<>:""|?*\r\n\\]+\\)[^<>:""|?*\r\n]+?\.wscada)",RegexOptions.IgnoreCase|RegexOptions.Compiled);

    public readonly string Home,State;
    public readonly bool ExplicitRoot;
    public string Root { get; private set; }
    public string OrigWscadaName { get; private set; }
    public string BackupName { get; private set; }
    public string StagingDir { get; private set; }
    public string StagingWscada { get; private set; }
    public string DraftPath { get; private set; }
    public string DraftImagesDir { get; private set; }
    public string LockPath { get; private set; }
    public bool HasProject => !string.IsNullOrEmpty(Root) && Directory.Exists(Root) &&
        Directory.EnumerateFiles(Root,"*.wscada").Any();
    public string ActiveProjectFile => Path.Combine(State,"active-project");
    public readonly Dictionary<string,string> Skills=new();
    public readonly Tia Tia;
    public Workspace(string home,string root,bool explicitRoot=true)
    {
        Home=Path.GetFullPath(home);
        State=Path.Combine(Home,".dashboard");
        Directory.CreateDirectory(State);
        ExplicitRoot=explicitRoot;
        SetRoot(root);
        Tia=new Tia(this);
        string folder=Path.Combine(Home,".agents","skills");
        if(Directory.Exists(folder))
            foreach(string dir in Directory.GetDirectories(folder,"wise-*"))
            {
                string file=Path.Combine(dir,"SKILL.md");
                if(File.Exists(file)) Skills[Path.GetFileName(dir)]=File.ReadAllText(file);
            }
    }
    internal static string SafeBackupName(string projectName)
    {
        string clean=Regex.Replace((projectName??"Proje").Trim(),@"\s+","_");
        clean=Regex.Replace(clean,@"[<>:""/\\|?*]","_").Trim('_');
        if(clean.Length==0)clean="Proje";
        return clean.EndsWith("_yedek",StringComparison.OrdinalIgnoreCase)?clean:clean+"_yedek";
    }
    public void SetRoot(string root)
    {
        if(string.IsNullOrWhiteSpace(root))
        {
            PanelDraft=null;
            Root="";OrigWscadaName="";BackupName="none_yedek";StagingDir="";StagingWscada="";
            DraftPath=Path.Combine(State,"none.staging.json");
            DraftImagesDir=Path.Combine(State,"none.images");
            LockPath=Path.Combine(State,"none.lock");
            return;
        }
        if(!string.Equals(Root,Path.GetFullPath(root).TrimEnd((char)92),StringComparison.OrdinalIgnoreCase))PanelDraft=null;
        Root=Path.GetFullPath(root).TrimEnd('\\');
        string wscada=Directory.Exists(Root)?Directory.EnumerateFiles(Root,"*.wscada").FirstOrDefault():null;
        OrigWscadaName=wscada!=null?Path.GetFileName(wscada):Path.GetFileName(Root)+".wscada";
        BackupName=SafeBackupName(Path.GetFileNameWithoutExtension(OrigWscadaName));
        string parent=Path.GetDirectoryName(Root);
        string cand=string.IsNullOrEmpty(parent)?Path.Combine(State,BackupName):Path.Combine(parent,BackupName);
        if(string.Equals(Path.GetFullPath(cand).TrimEnd('\\'),Root,StringComparison.OrdinalIgnoreCase))
            cand=Path.Combine(State,BackupName);
        StagingDir=Path.GetFullPath(cand).TrimEnd('\\');
        StagingWscada=Path.Combine(StagingDir,BackupName+".wscada");
        DraftPath=Path.Combine(StagingDir,".wise-staging.json");
        DraftImagesDir=Path.Combine(StagingDir,"Images");
        LockPath=Path.Combine(State,BackupName+".lock");
    }
    public void PersistActiveProject()
    {
        if(ExplicitRoot)return;
        try
        {
            if(HasProject)Atomic(ActiveProjectFile,Root);
            else if(File.Exists(ActiveProjectFile))File.Delete(ActiveProjectFile);
        }
        catch(IOException){}
    }
    public void SyncActiveFromHost()
    {
        if(ExplicitRoot)return;
        var open=DiscoverOpenProjects(Home);
        try
        {
            string marker=Path.Combine(State,"mode");
            bool panelAlive=File.Exists(marker)&&DateTime.UtcNow-File.GetLastWriteTimeUtc(marker)<TimeSpan.FromSeconds(6);
            if(panelAlive)
            {
                if(File.Exists(ActiveProjectFile))
                {
                    string saved=File.ReadAllText(ActiveProjectFile,Utf).Trim();
                    if(!string.IsNullOrEmpty(saved)&&Directory.Exists(saved)&&Directory.EnumerateFiles(saved,"*.wscada").Any())
                    {
                        SetRoot(saved);
                        return;
                    }
                }
                SetRoot("");
                return;
            }
        }
        catch(IOException){}
        if(open.Count==1)SetRoot(open[0].Dir);
        else SetRoot("");
    }
    internal static string ParseWscadaPathFromText(string text,string home,bool includeBackup=false)
    {
        if(string.IsNullOrWhiteSpace(text))return null;
        var m=WscadaPathRx.Match(text);
        if(!m.Success)return null;
        string path=m.Groups[1].Value.Trim();
        try
        {
            string full=Path.GetFullPath(path);
            if(includeBackup)return full;
            string previewRoot=Path.GetFullPath(Path.Combine(home,".dashboard","previews"))+Path.DirectorySeparatorChar;
            if(full.StartsWith(previewRoot,StringComparison.OrdinalIgnoreCase))return null;
            string fname=Path.GetFileNameWithoutExtension(full);
            string dirName=Path.GetFileName(Path.GetDirectoryName(full)?.TrimEnd('\\')??"");
            if(fname.EndsWith("_yedek",StringComparison.OrdinalIgnoreCase)||dirName.EndsWith("_yedek",StringComparison.OrdinalIgnoreCase))
                return null;
            return full;
        }
        catch{return null;}
    }
    static string ReadWindowTextSafe(IntPtr hwnd)
    {
        if(hwnd==IntPtr.Zero)return "";
        var sb=new StringBuilder(1024);
        var res=SendMessageTimeout(hwnd,WM_GETTEXT,(IntPtr)sb.Capacity,sb,SMTO_ABORTIFHUNG,100,out _);
        return res!=IntPtr.Zero?sb.ToString():"";
    }
    public static List<OpenWiseProject> DiscoverOpenProjects(string home)
    {
        var list=new List<OpenWiseProject>();
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var p in Process.GetProcessesByName("Wise SCADA"))
        {
            using(p)
            {
                try
                {
                    string found=ParseWscadaPathFromText(p.MainWindowTitle,home);
                    if(found==null && p.MainWindowHandle!=IntPtr.Zero)
                    {
                        string childFound=null;
                        EnumChildWindows(p.MainWindowHandle,(h,_)=>{
                            string txt=ReadWindowTextSafe(h);
                            string cand=ParseWscadaPathFromText(txt,home);
                            if(cand!=null){childFound=cand;return false;}
                            return true;
                        },IntPtr.Zero);
                        found=childFound;
                    }
                    if(found!=null && File.Exists(found))
                    {
                        string dir=Path.GetDirectoryName(found).TrimEnd('\\');
                        if(seen.Add(dir))
                            list.Add(new OpenWiseProject{
                                Pid=p.Id,
                                Name=Path.GetFileNameWithoutExtension(found),
                                Dir=dir,
                                File=found});
                    }
                }
                catch{}
            }
        }
        return list;
    }
    public static void Atomic(string path,string content)
    {
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            File.WriteAllText(tmp,content,Utf);
            if(File.Exists(path))File.Replace(tmp,path,null);
            else File.Move(tmp,path);
        }
        finally {if(File.Exists(tmp))File.Delete(tmp);}
    }
    public JObject Pending()=>HasProject&&File.Exists(DraftPath)?Parse(File.ReadAllText(DraftPath)):null;
    public string PendingDraftId()
    {
        var d=Pending();
        if(d==null)return null;
        try{return Revision(ReadStagingData(Disk()));}
        catch{return (string)d["after"];}
    }
    static Files ReadDirRecords(string dir,string mapWscadaTo=null)
    {
        var data=new Files(StringComparer.OrdinalIgnoreCase);long size=0;
        foreach(string file in Directory.EnumerateFiles(dir))
        {
            string name=Path.GetFileName(file);
            if(!Regex.IsMatch(name,@"(?i)(\.wscada$|\.bin$|^design\.json$|^source_.*\.cs$)"))continue;
            var info=new FileInfo(file);
            Require(!info.Attributes.HasFlag(FileAttributes.ReparsePoint) && info.Length<=16*1024*1024 &&
                    (size+=info.Length)<=128*1024*1024,"Dosya desteklenmiyor "+name);
            string key=name.EndsWith(".wscada",StringComparison.OrdinalIgnoreCase)&&!string.IsNullOrEmpty(mapWscadaTo)
                ? mapWscadaTo : name;
            data[key]=File.ReadAllBytes(file);
        }
        return data;
    }
    public Files Disk()
    {
        Require(HasProject,"Aktif Wise SCADA projesi yok. Wise SCADA'da bir proje açın veya panelden seçip bağlanın.");
        return ReadDirRecords(Root);
    }
    Files ReadStagingData(Files diskFallback)
    {
        Require(Directory.Exists(StagingDir),"Çalışma kopyası bulunamadı: "+StagingDir);
        string origWscada=diskFallback.Keys.Single(k=>k.EndsWith(".wscada",StringComparison.OrdinalIgnoreCase));
        var data=ReadDirRecords(StagingDir,origWscada);
        if(!data.ContainsKey(origWscada))data[origWscada]=diskFallback[origWscada];
        return data;
    }
    void EnsureStagingFrom(Files disk,bool forceReset=false)
    {
        if(!forceReset && File.Exists(DraftPath) && Directory.Exists(StagingDir))return;
        Directory.CreateDirectory(StagingDir);
        Require((File.GetAttributes(StagingDir)&FileAttributes.ReparsePoint)==0,"Yedek çalışma dizini geçersiz");
        string origWscada=disk.Keys.Single(k=>k.EndsWith(".wscada",StringComparison.OrdinalIgnoreCase));
        var keep=new HashSet<string>(disk.Keys.Where(k=>!k.EndsWith(".wscada",StringComparison.OrdinalIgnoreCase)),StringComparer.OrdinalIgnoreCase);
        keep.Add(Path.GetFileName(StagingWscada));
        foreach(string f in Directory.EnumerateFiles(StagingDir))
        {
            string fn=Path.GetFileName(f);
            if((fn.EndsWith(".bin",StringComparison.OrdinalIgnoreCase)||fn.EndsWith(".wscada",StringComparison.OrdinalIgnoreCase))&&!keep.Contains(fn))
                File.Delete(f);
        }
        foreach(var pair in disk)
        {
            string dest=pair.Key.Equals(origWscada,StringComparison.OrdinalIgnoreCase)
                ? StagingWscada
                : Path.Combine(StagingDir,pair.Key);
            if(!File.Exists(dest)||!File.ReadAllBytes(dest).SequenceEqual(pair.Value))
                File.WriteAllBytes(dest,pair.Value);
        }
        string rootImg=Path.Combine(Root,"Images");
        if(Directory.Exists(rootImg))
        {
            Directory.CreateDirectory(DraftImagesDir);
            foreach(string f in Directory.EnumerateFiles(rootImg))
                if((File.GetAttributes(f)&FileAttributes.ReparsePoint)==0)
                    File.Copy(f,Path.Combine(DraftImagesDir,Path.GetFileName(f)),true);
        }
    }
    void WriteStagingChanges(Files data)
    {
        Directory.CreateDirectory(StagingDir);
        string origWscada=data.Keys.Single(k=>k.EndsWith(".wscada",StringComparison.OrdinalIgnoreCase));
        var expectedBins=new HashSet<string>(data.Keys.Where(k=>k.EndsWith(".bin",StringComparison.OrdinalIgnoreCase)),StringComparer.OrdinalIgnoreCase);
        foreach(string f in Directory.EnumerateFiles(StagingDir,"*.bin"))
        {
            string fn=Path.GetFileName(f);
            if(!expectedBins.Contains(fn))File.Delete(f);
        }
        foreach(var pair in data)
        {
            string dest=pair.Key.Equals(origWscada,StringComparison.OrdinalIgnoreCase)
                ? StagingWscada
                : Path.Combine(StagingDir,pair.Key);
            if(!File.Exists(dest)||!File.ReadAllBytes(dest).SequenceEqual(pair.Value))
                File.WriteAllBytes(dest,pair.Value);
        }
    }
    public Project Working(Files disk,JObject draft,bool strict=true)
    {
        if(draft==null)return new Project(new Files(disk,StringComparer.OrdinalIgnoreCase));
        if(Revision(disk)!=(string)draft["before"])
        {
            try
            {
                var staged=ReadStagingData(disk);
                if(Changes(disk,staged).Length==0)
                {
                    if(File.Exists(DraftPath))File.Delete(DraftPath);
                    return new Project(new Files(disk,StringComparer.OrdinalIgnoreCase));
                }
            }
            catch{}
            if(strict) Require(false,"Proje dışarıdan değişti. Kaydetme durduruldu.");
            return new Project(new Files(disk,StringComparer.OrdinalIgnoreCase));
        }
        return new Project(ReadStagingData(disk));
    }
    internal Project ViewProject(bool useDraft,out bool conflict)
    {
        var disk=Disk();
        conflict=false;
        if(!useDraft)return new Project(disk);
        var draft=Pending();
        Require(draft!=null,"Taslak bulunamadı. Görünümü yenileyin.");
        Require(File.Exists(StagingWscada)&&Directory.GetFiles(StagingDir,"*.wscada").Length==1,
            "Taslak dosyası eksik veya birden fazla proje var: "+StagingDir);
        conflict=Revision(disk)!=(string)draft["before"];
        return new Project(ReadStagingData(disk));
    }
    public Project Current()=>PanelDraft.HasValue&&Pending()!=null?ViewProject(PanelDraft.Value,out _):Working(Disk(),Pending(),false);
    static readonly Regex SafeRecordRx=new(@"^(Network(?:_\d+)?|(?:Screen|Script|Alarm|Recipe|Trigger)(?:s|_\d+)|Users|Setup|Databases)\.bin$",RegexOptions.Compiled);
    static string[] Changes(Files old, Files data)
    {
        var addedOrMod=data.Keys.Where(k=>!old.TryGetValue(k,out var v)||!data[k].SequenceEqual(v));
        var removed=old.Keys.Where(k=>!data.ContainsKey(k));
        return addedOrMod.Concat(removed)
            .OrderBy(k=>k is "Network.bin" or "Screens.bin" or "Scripts.bin" or "Alarms.bin" or "Recipes.bin" or "Triggers.bin" or "Users.bin")
            .ThenBy(k=>k).ToArray();
    }

    internal JObject StageBulk(string expectedRoot,JObject plan,bool preview)
    {
        Require(HasProject&&Root==expectedRoot,"Bağlı proje değişti. Görünümü yeniden açın.");
        using var guard=new FileStream(LockPath,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        Require((Pending()!=null)==(bool)plan["draft"],"Taslak durumu değişti. Görünümü yenileyin.");
        return JObject.FromObject(Stage(plan,preview,true,true));
    }
    object Stage(JObject plan,bool preview,bool repair=false,bool bulk=false)
    {
        var old=Disk();var draft=Pending();
        bool draftOnly=bulk&&draft!=null&&plan["field"]!=null&&plan["replacements"]==null&&
            (string)plan["draftOnlySource"]==Revision(old)&&(string)draft["before"]!=Revision(old);
        if(repair&&draft!=null&&!draftOnly)Require((string)draft["before"]==Revision(old),"Kaynak proje değişti. Taslağı kontrol edin.");
        if(draftOnly)Require(File.Exists(StagingWscada)&&Directory.GetFiles(StagingDir,"*.wscada").Length==1&&
            (File.GetAttributes(StagingDir)&FileAttributes.ReparsePoint)==0&&
            string.Equals((string)draft["source"],Root,StringComparison.OrdinalIgnoreCase),"Taslak kaynağı doğrulanamadı.");
        var project=draftOnly?new Project(ReadStagingData(old)):Working(old,draft);
        string current=Revision(project.Data);
        if(bulk && plan["replacements"] is JArray)project.ApplySearch(plan);
        else if(bulk)project.ApplyBulk(plan);
        else if(repair)project.ApplyRepairs(plan);
        else
        {
            var blocking=project.Audit()["errors"].Values<string>()
                .Where(e=>!Regex.IsMatch(e,@"^script/[^/]+ -> tag/[^/]+$")).ToArray();
            Require(blocking.Length==0,Json(blocking));
            project.Apply(plan);
        }
        var verification=project.ValidateUpdate();
        if(repair)Require((bool)verification["ok"],Json(verification["errors"]));
        string id=Revision(project.Data);
        Require(id!=current,"Değişiklik yok");
        var plans=draft?["plans"]?.DeepClone() as JArray??new JArray();
        plans.Add(plan);
        Require(Revision(old)==Revision(Disk()),"Aktif proje değişti");
        if(!preview)
        {
            if(draftOnly)Require(JToken.DeepEquals(Pending(),draft)&&Revision(ReadStagingData(old))==current,"Taslak değişti. Yenileyin.");
            else if(repair)Require(Revision(Working(old,Pending()).Data)==current,"Taslak değişti. Yeniden denetleyin.");
            EnsureStagingFrom(old);
            WriteStagingChanges(project.Data);
            Atomic(DraftPath,Json(new{source=Root,staging=StagingDir,staging_file=StagingWscada,before=draftOnly?(string)draft["before"]:Revision(old),after=id,plans}));
        }
        return new{project_id="source",project=Root,staging=StagingDir,staging_file=StagingWscada,preview,saved=false,changes=Changes(old,project.Data),draft_id=id,verification};
    }
    object Save(string id)
    {
        var draft=Pending();
        Require(draft!=null,"Kaydedilecek taslak yok");
        var old=Disk();var project=Working(old,draft);
        string currentId=Revision(project.Data);
        Require(id==currentId,"Taslak değişti");
        var check=project.ValidateUpdate();
        Require((bool)check["ok"],Json(check["errors"]));
        var changed=Changes(old,project.Data);
        var done=new Stack<string>();
        string temp=Path.Combine(Path.GetDirectoryName(Root),".wise-save-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            foreach(string k in changed)
            {
                Require(SafeRecordRx.IsMatch(k),"Beklenmeyen dosya "+k);
                if(project.Data.TryGetValue(k,out var bytes))
                    File.WriteAllBytes(Path.Combine(temp,k),bytes);
            }
            Require(Revision(old)==Revision(Disk()),"Dosyalar değişti");
            foreach(string k in changed)
            {
                string path=Path.Combine(Root,k),src=Path.Combine(temp,k);
                if(!project.Data.ContainsKey(k))
                {
                    if(old.TryGetValue(k,out var previous))
                    {
                        Require(File.ReadAllBytes(path).SequenceEqual(previous),"Dosya değişti "+k);
                        File.Delete(path);
                        done.Push(k);
                    }
                }
                else if(old.TryGetValue(k,out var previous))
                {
                    Require(File.ReadAllBytes(path).SequenceEqual(previous),"Dosya değişti "+k);
                    File.Replace(src,path,null);
                    done.Push(k);
                }
                else { File.Move(src,path); done.Push(k); }
            }
            var actual=Disk();Require(Revision(actual)==currentId,"Kayıt doğrulanamadı");
            var verification=new Project(actual).Audit(true);
            var savedImages=new List<string>();
            if(Directory.Exists(DraftImagesDir))
            {
                string destImg=Path.Combine(Root,"Images");
                Directory.CreateDirectory(destImg);
                foreach(string srcImg in Directory.EnumerateFiles(DraftImagesDir))
                {
                    string fname=Path.GetFileName(srcImg);
                    string targetImg=Path.Combine(destImg,fname);
                    byte[] sb=File.ReadAllBytes(srcImg);
                    if(!File.Exists(targetImg)||!File.ReadAllBytes(targetImg).SequenceEqual(sb))
                    {
                        File.Copy(srcImg,targetImg,true);
                        savedImages.Add("Images/"+fname);
                    }
                }
            }
            File.Delete(DraftPath);
            return new{saved=true,project=Root,staging=StagingDir,changed=changed.Concat(savedImages).ToArray(),verification};
        }
        catch
        {
            var failed=new List<string>();
            foreach(string k in done)
            {
                try
                {
                    string path=Path.Combine(Root,k);
                    if(project.Data.TryGetValue(k,out var written) && (!File.Exists(path)||!File.ReadAllBytes(path).SequenceEqual(written))){failed.Add(k);continue;}
                    if(old.TryGetValue(k,out var b))
                    {
                        string src=Path.Combine(temp,k);
                        File.WriteAllBytes(src,b);
                        if(File.Exists(path))File.Replace(src,path,null);
                        else File.Move(src,path);
                    }
                    else if(File.Exists(path)) File.Delete(path);
                }
                catch{failed.Add(k);}
            }
            Require(failed.Count==0,"Geri alınamayan dosyalar: "+string.Join(", ",failed));
            throw;
        }
        finally {Directory.Delete(temp,true);}
    }

    public string Preview(bool open)=>Preview(open,out _);
    public string Preview(bool open,out bool conflict,Func<string,bool> confirm=null)
    {
        using var guard=new FileStream(LockPath,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        if(PanelDraft==false&&Pending()!=null)
        {
            var original=new Workspace(Home,Root);
            original.StagingDir=Path.Combine(State,"previews",Hash(Utf.GetBytes(Root)),BackupName);
            original.StagingWscada=Path.Combine(original.StagingDir,BackupName+".wscada");
            original.DraftImagesDir=Path.Combine(original.StagingDir,"Images");
            original.DraftPath=Path.Combine(original.StagingDir,".wise-staging.json");
            original.LockPath=Path.Combine(State,BackupName+".preview.lock");
            return original.Preview(open,out conflict,confirm);
        }
        var old=Disk();var draft=Pending();
        conflict=draft!=null&&Revision(old)!=(string)draft["before"];
        // A saved working copy is independent of subsequent changes to the source.
        Files PreviewData()
        {
            Require(File.Exists(StagingWscada)&&Directory.GetFiles(StagingDir,"*.wscada").Length==1,
                "Taslak proje dosyası eksik veya birden fazla proje var: "+StagingDir);
            return ReadDirRecords(StagingDir);
        }
        var data=draft==null?old:PreviewData();
        var revision=Revision(data);
        string token=(draft==null?"source:":"draft:")+revision;
        string BackupStamp()=>Directory.Exists(StagingDir)?Revision(ReadDirRecords(StagingDir)):"";
        string beforeClose=open?BackupStamp():"";
        if(open&&PreviewEditor.Reuse(StagingWscada,token,confirm))return StagingWscada;
        if(open)Require(beforeClose==BackupStamp(),"Yedek kapanırken dosyalar değişti. Değişiklikleri kontrol edip yeniden Önizle’ye basın.");
        var check=new Project(data).ValidateUpdate();
        Require((bool)check["ok"],Json(check["errors"]));
        if(draft==null)
        {
            Require(Pending()==null&&Revision(Disk())==revision,"Proje değişti. Önizlemeyi yenileyin.");
            EnsureStagingFrom(old,true);
        }
        else Require(Pending()!=null&&Revision(PreviewData())==revision,"Taslak değişti. Önizlemeyi yenileyin.");
        if(open)PreviewEditor.Launch(StagingWscada,token);
        return StagingWscada;
    }
    object StageImage(JObject a)
    {
        string name=((string)a["name"]??"").Trim();
        Require(Regex.IsMatch(name,@"^[A-Za-z0-9][A-Za-z0-9_.-]{0,63}\.(png|jpg|jpeg|bmp|svg)$",RegexOptions.IgnoreCase),
            "Geçersiz görsel adı (yalnız png/jpg/bmp/svg)");
        string src=(string)a["source_path"];
        string b64=(string)a["base64"];
        Require(!string.IsNullOrWhiteSpace(src)^!string.IsNullOrWhiteSpace(b64),
            "source_path veya base64 alanlarından tam biri verilmeli");
        byte[] bytes;
        if(!string.IsNullOrWhiteSpace(src))
        {
            Require(File.Exists(src),"Görsel dosyası bulunamadı: "+src);
            var info=new FileInfo(src);
            Require(!info.Attributes.HasFlag(FileAttributes.ReparsePoint)&&info.Length>0&&info.Length<=4*1024*1024,
                "Görsel dosyası geçersiz veya 4 MB sınırını aşıyor");
            bytes=File.ReadAllBytes(src);
        }
        else
        {
            bytes=Convert.FromBase64String(b64.Trim());
            Require(bytes.Length>0&&bytes.Length<=4*1024*1024,"Görsel boyutu 4 MB sınırını aşıyor");
        }
        var old=Disk();var draft=Pending();
        EnsureStagingFrom(old);
        Directory.CreateDirectory(DraftImagesDir);
        string dest=Path.Combine(DraftImagesDir,name);
        File.WriteAllBytes(dest,bytes);
        if(draft==null)
        {
            string id=Revision(ReadStagingData(old));
            Atomic(DraftPath,Json(new{source=Root,staging=StagingDir,staging_file=StagingWscada,before=Revision(old),after=id,plans=new JArray()}));
        }
        return new{staged=true,name,relative_path="Images/"+name,staging=StagingDir,bytes=bytes.Length,project=Root};
    }
    object Backup()
    {
        var data=Disk();var manifest=data.ToDictionary(k=>k.Key,k=>Hash(k.Value));
        var id=Guid.NewGuid().ToString("N");string dir=Path.Combine(Home,"backups",id);
        Directory.CreateDirectory(dir);
        foreach(var pair in data)
        {
            string path=Path.Combine(dir,pair.Key);File.WriteAllBytes(path,pair.Value);
            Require(Hash(File.ReadAllBytes(path))==manifest[pair.Key],"Yedek doğrulanamadı");
        }
        Require(Revision(data)==Revision(Disk()),"Proje değişti");
        Atomic(Path.Combine(dir,"manifest.json"),Json(manifest));
        return new{backup_id=id,fingerprint=Revision(data),files=data.Keys};
    }
    static object Diff(JObject a,JObject b)
    {
        var left=a.Properties().Select(x=>x.Name);var right=b.Properties().Select(x=>x.Name);
        return new{added=right.Except(left).OrderBy(x=>x),removed=left.Except(right).OrderBy(x=>x),
            changed=left.Intersect(right).Where(k=>!JToken.DeepEquals(a[k],b[k])).OrderBy(x=>x)};
    }
    public JObject Call(string tool,JObject args)
    {
        Schema.Check(tool,args);
        if(tool is "list_symbol_categories" or "list_symbols" or "search_symbols" or "preview_symbol")
            return Symbols.Query(tool,args);
        if(tool is "list_tia_sessions" or "read_tia_project" or "list_tia_tags" or "get_tia_db")
            return Tia.Run(tool,args);
        if(tool=="search_docs")
            return JObject.FromObject(Docs.Search(Home,(string)args["query"]??"",(string)args["topic"]??"",(int?)args["limit"]??15));
        if(!ExplicitRoot)SyncActiveFromHost();
        if(tool is "list_projects" or "list_skills" or "select_project")
            return JObject.FromObject(Run(tool,args));
        Require(HasProject,"Aktif Wise SCADA projesi yok. Wise SCADA'da bir proje açın veya panelden seçip bağlanın.");
        using var guard=new FileStream(LockPath,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        try{return JObject.FromObject(Run(tool,args));}
        catch(Exception e) when(tool=="audit_project"){return JObject.FromObject(new{ok=false,errors=new[]{e.Message}});}
    }
    object Run(string tool,JObject a)
    {
        var d=Pending();
        switch(tool)
        {
            case "list_projects":
                if(ExplicitRoot)return new{source=Root,project_id="source",live=false,pending=d!=null};
                var open=DiscoverOpenProjects(Home).Select(p=>new{p.Pid,name=p.Name,path=p.Dir}).ToList();
                return new{source=HasProject?Root:null,project_id=HasProject?"source":null,connected=HasProject,live=false,pending=d!=null,open_projects=open};
            case "select_project":
                string rawPath=((string)a["path"]??"").Trim().Trim('"');
                Require(rawPath.Length>0,"Proje klasörü veya .wscada dosya yolu gerekli");
                string targetDir=File.Exists(rawPath)&&rawPath.EndsWith(".wscada",StringComparison.OrdinalIgnoreCase)
                    ? Path.GetDirectoryName(Path.GetFullPath(rawPath))
                    : Path.GetFullPath(rawPath);
                Require(Directory.Exists(targetDir)&&Directory.EnumerateFiles(targetDir,"*.wscada").Any(),
                    "Geçerli Wise SCADA projesi (.wscada) bulunamadı: "+rawPath);
                SetRoot(targetDir);
                PersistActiveProject();
                var selProj=Current();
                return new{selected=true,project=Root,name=selProj.Name,version=selProj.Version,screens=selProj.Ids("Screen"),networks=selProj.Ids("Network")};
            case "list_skills":return Skills.Keys.ToDictionary(x=>x,x=>"wise://skills/"+x);
            case "draft_status":
                if(d==null)return new{pending=false,staging=StagingDir,staging_file=StagingWscada};
                return new{pending=true,draft_id=PendingDraftId(),staging=StagingDir,staging_file=StagingWscada,plans=d["plans"]};
            case "discard_draft":
                Require(d!=null && (string)a["draft_id"]==PendingDraftId(),"Taslak değişti");
                File.Delete(DraftPath);
                try{if(Directory.Exists(StagingDir))Directory.Delete(StagingDir,true);}catch{}
                return new{discarded=true,staging=StagingDir};
            case "add_image":return StageImage(a);
            case "add_symbol":
            case "set_symbol_style":
            case "bind_symbol_tag":
            {
                int id=(int)a["screen_id"];
                string name=(string)a["name"];
                if(!name.Contains('_'))name+="_0";
                var existing=Current().Screen(id).Controls.SingleOrDefault(c=>c.Name.Equals(name,StringComparison.OrdinalIgnoreCase));
                Require(tool=="add_symbol"?existing==null:existing?.Fields[2]=="Symbol","Sembol adı mevcut veya hedef bulunamadı");
                var item=(JObject)a.DeepClone();
                item.Remove("screen_id");
                item.Remove("preview");
                item["kind"]="Symbol";
                var plan=JObject.FromObject(new{screens=new[]{new{id,controls=new[]{item}}}});
                Schema.Check("build_project",new JObject{{"plan",plan}});
                return Stage(plan,(bool?)a["preview"]??true);
            }
            case "build_project":return Stage((JObject)a["plan"],(bool?)a["preview"]??true);
            case "apply_project_fixes":return Stage(a,(bool?)a["preview"]??true,true);
            case "save_project":return Save((string)a["draft_id"]);
            case "backup_project":return Backup();
        }
        var disk=Disk();
        if(tool=="suggest_project_fixes")
        {
            bool conflict=d!=null&&(string)d["before"]!=Revision(disk);
            bool useDraft=d!=null&&((bool?)a["inspect_draft"]??!conflict);
            var inspected=useDraft?ViewProject(true,out _):new Project(disk);
            var report=inspected.RepairReport(true,useDraft);
            report["source_changed"]=conflict;
            report["has_draft"]=d!=null;
            return report;
        }
        var p=tool=="compare_projects"&&d!=null?ViewProject(true,out _):
            PanelDraft.HasValue&&d!=null?ViewProject(PanelDraft.Value,out _):Working(disk,d,false);
        switch(tool)
        {
            case "project_info":return p.Info();
            case "list_networks":return new{result=p.Networks()};
            case "list_alarms":return new{result=p.Alarms()};
            case "list_recipes":return new{result=p.Recipes()};
            case "list_triggers":return new{result=p.Triggers()};
            case "list_users":return new{result=p.Users()};
            case "get_script":
                string sname=((string)a["name"]??"").Trim();
                var allScripts=p.Scripts().ToList();
                if(sname.Length==0)
                    return new{result=allScripts.Select((s,idx)=>new{id=idx,name=s.name,language=s.lang,lines=s.code.Split('\n').Length}).ToList()};
                var hit=allScripts.FirstOrDefault(s=>s.name.Equals(sname,StringComparison.OrdinalIgnoreCase));
                Require(hit.name!=null,"Script bulunamadı: "+sname);
                return new{name=hit.name,language=hit.lang,source=hit.code};
            case "list_tags":return new{result=p.Tags((string)a["query"]??"")};
            case "get_screen":return p.Screen((int)a["screen_id"]).View();
            case "list_screens":
                return new{result=p.Ids("Screen").Select(id=>{
                    try{var page=p.Screen(id);return JObject.FromObject(new{id,name=page.Name,controls=page.Controls.Count});}
                    catch(Exception ex){return JObject.FromObject(new{id,error=ex.Message});}
                }).ToList()};
            case "get_project":return p.Inspect();
            case "audit_project":return p.Audit();
            case "audit_tag_bindings":return p.AuditTagBindings();
            case "check_scripts":return p.FullCheck();
            case "check_compatibility":
                var report=p.Audit();
                return new{version=p.Version,template_version=p.Version,crc32=p.HasCrc,audit_ok=report["ok"],single_project=true,errors=report["errors"]};
            case "compare_projects":
                var before=new Project(disk);
                return new{objects=Diff((JObject)before.Inspect()["objects"],(JObject)p.Inspect()["objects"]),
                    files=Diff(JObject.FromObject(disk.ToDictionary(x=>x.Key,x=>Hash(x.Value))),
                               JObject.FromObject(p.Data.ToDictionary(x=>x.Key,x=>Hash(x.Value))))};
            case "dependencies":
                var info=p.Inspect();string key=(string)a["object_key"]??"";
                Require(key==""||info["objects"][key]!=null,"Nesne yok");
                return new{edges=info["edges"].Where(e=>key==""||(string)e["source"]==key||(string)e["target"]==key),
                    errors=info["errors"],warnings=info["warnings"]};
            default:throw new InvalidDataException("Bilinmeyen araç");
        }
    }
}

