using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Threading.Tasks;

namespace WiseScada;

public partial class MainWindow : Window
{
    readonly Workspace ws;
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(350)};
    readonly Dictionary<string,object> light=new();
    readonly Dictionary<string,string> dark=new(){
        ["BgWindow"]="#101827",["BgHeader"]="#182335",["BgSubHeader"]="#1E2C40",["BgCard"]="#172338",
        ["BgSubCard"]="#253449",["BgBox"]="#101B2D",["BorderCard"]="#3E526B",["BorderHeader"]="#405570",
        ["TextMain"]="#EFF6FF",["TextMuted"]="#B8C8DE",["TextHeader"]="#EFF6FF",["TextHeaderMuted"]="#B8C8DE",["TabActiveFg"]="#38BDF8",["TextConsole"]="#7DD3FC",["DgBg"]="#162337",
        ["DgRowBg"]="#18283C",["DgAltRowBg"]="#1D3047",["DgHeaderBg"]="#223650",["DgGridLines"]="#354860",
        ["BtnToolBg"]="#263951",["BtnToolFg"]="#EFF6FF",["BtnToolBorder"]="#526D8C",
        ["BtnToolHoverBg"]="#344D69",["BtnToolHoverFg"]="#7DD3FC"};
    readonly bool test;
    readonly List<OpenWiseProject> openProjects=new();
    readonly List<OpenWiseProject> manualProjects=new();
    readonly List<JObject> tiaSessions=new();
    JObject tiaSummary;
    bool night,logging=true,connected,busy,tiaBusy,ready,userDisconnected,updatingProjects;
    bool sourceChanged;
    string draft,request,selected,tiaStatus;
    long deadline;
    DateTime heartbeat,stamp,lastProjectScan;
    string Settings=>Path.Combine(ws.State,"preferences.json");
    string Marker=>Path.Combine(ws.State,"mode");
    string L(string tr,string en)=>CmbLanguage.SelectedIndex==1?en:tr;
    readonly Func<string,List<OpenWiseProject>> discoverProjects;
    internal MainWindow(Workspace workspace,bool testing,Func<string,List<OpenWiseProject>> discover=null)
    {
        ws=workspace;test=testing;discoverProjects=discover??Workspace.DiscoverOpenProjects;
        InitializeComponent();
        foreach(string key in dark.Keys)light[key]=Resources[key];
        Restore();
        Theme(night);
        CmbProjects.SelectionChanged+=(_,_)=>{
            if(updatingProjects)return;
            int idx=CmbProjects.SelectedIndex;
            if(idx>=0&&idx<openProjects.Count)
            {
                CmbProjects.ToolTip=openProjects[idx].Dir;
                userDisconnected=false;
                ConnectSelectedProject();
                return;
            }
            Labels();
        };
        CmbPlc.SelectionChanged+=(_,_)=>{
            if(CmbPlc.SelectedItem is string s){selected=s;Detail(s);Remember();}
        };
        BtnBrowseProject.Click+=(_,_)=>BrowseProject();
        BtnRefreshTia.Click+=(_,_)=>{userDisconnected=false;ScanWiseProjects(true,true);};
        BtnConnectTia.Click+=(_,_)=>{userDisconnected=false;ConnectSelectedProject();};
        BtnDisconnectTia.Click+=(_,_)=>{
            userDisconnected=true;
            connected=false;draft=null;CmbPlc.Items.Clear();
            if(!ws.ExplicitRoot){ws.SetRoot("");ws.PersistActiveProject();}
            Labels();
        };
        CmbTiaSessions.SelectionChanged+=(_,_)=>{
            CmbTiaPlcs.Items.Clear();
            tiaSummary=null;
            Labels();
        };
        BtnTiaScan.Click+=(_,_)=>ScanTia(false);
        BtnTiaRead.Click+=(_,_)=>ReadTia(true,true);
        BtnTiaPrompt.Click+=(_,_)=>CopyTiaPrompt();
        BtnTiaImport.Click+=(_,_)=>OpenTiaImport();
        BtnPreview.Click+=(_,_)=>Preview();
        BtnFindReplace.Click+=(_,_)=>Guard(()=>{
            var dialog=new BulkWindow(ws){Owner=this};
            dialog.ShowDialog();
            if(dialog.Applied>0)Refresh();
        });
        BtnSave.Click+=(_,_)=>Execute("save_project");
        BtnReadProject.Click+=(_,_)=>Guard(()=>{
            var report=new RepairWindow(ws){Owner=this};
            report.ShowDialog();
            if(report.Staged){ws.PanelDraft=true;Refresh();}
        });
        BtnTagView.Click+=(_,_)=>Guard(()=>{
            var view=new TagView(ws,useDraft:ws.ShowDraft){Owner=this};
            view.ShowDialog();
            if(view.Staged){ws.PanelDraft=true;Refresh();}
        });
        BtnOpenRollbackWindow.Click+=(_,_)=>{
            if(MessageBox.Show(this,L("Kaydedilmemiş değişiklikler iptal edilsin mi?","Discard all unsaved changes?"),
               Title,MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes)Execute("discard_draft");
        };
        BtnThemeLight.Click+=(_,_)=>Theme(false);
        BtnThemeDark.Click+=(_,_)=>Theme(true);
        BtnToggleTopmost.Click+=(_,_)=>{Topmost=!Topmost;Labels();Remember();};
        BtnToggleBridge.Click+=(_,_)=>{logging=!logging;Labels();Remember();};
        CmbLanguage.SelectionChanged+=(_,_)=>{Labels();Remember();};
        RbImportManual.Checked+=(_,_)=>{Heartbeat();Remember();};
        RbImportAuto.Checked+=(_,_)=>{Heartbeat();Remember();};
        MainTabControl.SelectionChanged+=(_,e)=>{
            if(e.Source!=MainTabControl)return;
            Remember();
            if(ready&&!test&&MainTabControl.SelectedItem==TabItemTia)OnEnterTiaTab();
        };
        LogTabControl.SelectionChanged+=(_,e)=>{if(e.Source==LogTabControl)Remember();};
        void Guide()=>Guard(()=>new GuideWindow(this,CmbLanguage.SelectedIndex==1,ws.Root).ShowDialog());
        BtnHeaderHelp.Click+=(_,_)=>Guide();
        BtnGuide.Click+=(_,_)=>Guide();
        PreviewKeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.F1){e.Handled=true;Guide();}};
        BtnInstructions.Click+=(_,_)=>Guard(()=>new InstructionWindow(this,CmbLanguage.SelectedIndex==1,ws.Root,selected).ShowDialog());
        BtnApprovePackage.Click+=(_,_)=>Respond("yes");
        BtnRejectPackage.Click+=(_,_)=>Respond("no");
        BtnClearPackage.Click+=(_,_)=>Clear();
        MenuClearPackage.Click+=(_,_)=>Clear();
        BtnCopyPackage.Click+=(_,_)=>Copy(TxtApprovalDetails.Text);
        MenuCopyPackage.Click+=(_,_)=>Copy(TxtApprovalDetails.Text);
        BtnClearAiLogs.Click+=(_,_)=>DgSteps.Items.Clear();
        BtnCopyAiLogs.Click+=(_,_)=>Copy(string.Join(Environment.NewLine,DgSteps.Items.Cast<object>().Select(Json)));
        BtnClearTiaLogs.Click+=(_,_)=>TxtDetailedLog.Clear();
        BtnCopyTiaLogs.Click+=(_,_)=>Copy(TxtDetailedLog.Text);
        timer.Tick+=(_,_)=>Guard(Tick);
        Loaded+=(_,_)=>{
            if(!test)
            {
                Heartbeat();
                timer.Start();
                ScanWiseProjects(true,true);
                if(MainTabControl.SelectedItem==TabItemTia)OnEnterTiaTab();
            }
        };
        Closed+=(_,_)=>{
            timer.Stop();
            Remember();
            if(!test)
            {
                Guard(()=>File.Delete(Marker));
                if(!ws.ExplicitRoot)Guard(()=>{if(File.Exists(ws.ActiveProjectFile))File.Delete(ws.ActiveProjectFile);});
            }
        };
        if(test)ScanWiseProjects(true,true);Clear();ready=true;
    }
    void Guard(Action action)
    {
        try{action();}catch(Exception ex){Detail(ex.Message);LogTabControl.SelectedIndex=1;}
    }
    void Restore()
    {
        if(!File.Exists(Settings))return;
        try
        {
            var cfg=Parse(File.ReadAllText(Settings));
            night=(bool?)cfg["dark"]??false;
            logging=(bool?)cfg["logging"]??true;
            Topmost=(bool?)cfg["topmost"]??true;
            CmbLanguage.SelectedIndex=(int?)cfg["language"]==1?1:0;
            if((bool?)cfg["automatic"]==true)RbImportAuto.IsChecked=true;
            selected=(string)cfg["screen"];
            MainTabControl.SelectedIndex=Math.Max(0,Math.Min(4,(int?)cfg["tab"]??0));
            LogTabControl.SelectedIndex=(int?)cfg["logTab"]==1?1:0;
            Width=Math.Min(SystemParameters.WorkArea.Width,Math.Max(MinWidth,(double?)cfg["width"]??510));
            Height=Math.Min(SystemParameters.WorkArea.Height,Math.Max(MinHeight,(double?)cfg["height"]??730));
        }
        catch(Exception ex){Detail(ex.Message);}
    }
    void Remember()
    {
        if(!ready)return;
        try
        {
            Workspace.Atomic(Settings,Json(new{dark=night,logging,topmost=Topmost,language=CmbLanguage.SelectedIndex,
                automatic=RbImportAuto.IsChecked==true,screen=selected,tab=MainTabControl.SelectedIndex,
                logTab=LogTabControl.SelectedIndex,width=Width,height=Height}));
        }
        catch(Exception e){Detail(e.Message);}
    }
    void Theme(bool value)
    {
        night=value;
        foreach(var pair in dark)
            Resources[pair.Key]=value?new BrushConverter().ConvertFromString(pair.Value):light[pair.Key];
        LblAiLogsTitle.Foreground=LblTiaLogsTitle.Foreground=TxtAiStatus.Foreground=value?Brushes.Aquamarine:new SolidColorBrush(Color.FromRgb(14,116,176));
        TxtApprovalHeader.Foreground=value?Brushes.Gold:Brushes.SaddleBrown;
        Remember();
    }
    void Labels()
    {
        TabItemConnection.Header=L("🔗 Bağlantı","🔗 Connect");
        TabItemTia.Header=L("🔌 TIA Portal","🔌 TIA Portal");
        TabItemApproval.Header=L("🛡 Onay","🛡 Approval");
        TabItemQuickActions.Header=L("⚡ İşlemler","⚡ Actions");
        TabItemThemeLang.Header=L("🎨 Tema-Dil","🎨 Theme-Lang");
        LblOpenProjects.Text=L("Aktif proje:","Project:");LblPlc.Text=L("Ekran:","Screen:");
        LblTiaSession.Text=L("TIA Oturumu:","TIA Session:");LblTiaPlc.Text="PLC:";
        LblTiaStatus.Text=L("TIA Durum:","TIA Status:");
        BtnTiaScan.Content=L("↻ Tara","↻ Scan");
        BtnTiaRead.Content=tiaBusy?L("Okunuyor...","Reading..."):L("PLC Oku","Read PLC");
        BtnTiaPrompt.Content=L("TIA Talimatı","TIA Prompt");
        BtnTiaImport.Content=L("⇄ TIA Projesinden Tagları Aktar","⇄ Import Tags from TIA Project");
        bool hasTiaSession=CmbTiaSessions.SelectedIndex>=0&&CmbTiaSessions.SelectedIndex<tiaSessions.Count;
        BtnTiaScan.IsEnabled=!tiaBusy;
        BtnTiaRead.IsEnabled=hasTiaSession&&!tiaBusy;
        BtnTiaPrompt.IsEnabled=hasTiaSession&&!tiaBusy;
        BtnTiaImport.IsEnabled=connected&&!busy&&!tiaBusy;
        DotTiaPortal.Fill=tiaBusy?Brushes.DodgerBlue:tiaSummary!=null?Brushes.MediumSeaGreen:hasTiaSession?Brushes.Orange:Brushes.SlateGray;
        TxtTiaPortal.Text=tiaStatus??L("Oturum taranmadı (salt okunur)","Not scanned (read-only)");
        LblAiBridge.Text=L("AI Köprüsü:","AI Bridge:");LblStatus.Text=L("Durum:","Status:");
        CmbProjects.IsEnabled=BtnRefreshTia.IsEnabled=!busy;
        BtnBrowseProject.IsEnabled=!ws.ExplicitRoot&&!busy;
        BtnBrowseProject.ToolTip=L("Diskten herhangi bir Wise SCADA (.wscada) projesi seç","Browse any Wise SCADA (.wscada) project on disk");
        BtnRefreshTia.Content=L("↻ Yenile","↻ Refresh");BtnConnectTia.Content=L("Bağlan","Connect");
        BtnDisconnectTia.Content=L("Bağlantıyı Kes","Disconnect");
        BtnToggleBridge.Content=logging?L("● Günlük Açık","● Logging On"):L("○ Günlük Kapalı","○ Logging Off");
        bool hasWiseChoice=CmbProjects.SelectedIndex>=0&&CmbProjects.SelectedIndex<openProjects.Count;
        BtnConnectTia.IsEnabled=hasWiseChoice&&!busy;
        BtnDisconnectTia.IsEnabled=BtnFindReplace.IsEnabled=BtnTagView.IsEnabled=BtnReadProject.IsEnabled=BtnInstructions.IsEnabled=connected&&!busy;
        DotTiaStatus.Fill=connected?Brushes.MediumSeaGreen:hasWiseChoice?Brushes.Orange:Brushes.SlateGray;
        TxtTiaStatus.Text=connected
            ? L("Bağlı · ","Connected · ")+(CmbProjects.SelectedItem as string??"")
            : hasWiseChoice
                ? L($"{openProjects.Count} açık proje · Bağlan bekleniyor",$"{openProjects.Count} open project(s) · Click Connect")
                : L("Açık Wise SCADA projesi yok","No open Wise SCADA project");
        BtnSave.Content=L("Kaydet","Save");BtnSave.IsEnabled=connected&&draft!=null&&!busy&&ws.PanelDraft!=false&&!sourceChanged;
        DraftLabel.Text=draft==null?L("Kayıtlı","Saved"):ws.PanelDraft==false?L("Orijinal","Original"):L("Taslak","Draft");
        BtnPreview.Content=L("Önizle","Preview");
        BtnPreview.ToolTip=L($"Sabit çalışma kopyasını ({ws.BackupName}) editörde açar. Asıl proje değişmez.",$"Open fixed working copy ({ws.BackupName}) in editor. The active project is unchanged.");
        BtnPreview.IsEnabled=connected&&!busy;
        BtnOpenRollbackWindow.IsEnabled=draft!=null&&!busy&&ws.PanelDraft!=false;
        BtnOpenRollbackWindow.Content=L("Taslağı İptal Et","Discard Draft");
        BtnReadProject.Content=L("Proje ve TAG Denetimi","Project and Tag Audit");
        BtnTagView.Content=L("TAG Gözlem-Toplu Değiştirme","Tag Monitor-Bulk Edit");
        BtnFindReplace.Content=L("Bul-Değiştir","Find and Replace");
        RbImportAuto.Content=L("Onay Bekleme","Automatic");RbImportManual.Content=L("Onay Bekle","Require approval");
        TxtApprovalExplanation.Text=L("Form açıkken MCP yazma istekleri onay bekler. Otomatik modda veya panel kapalıyken bu istekler doğrudan işlenir. Kaydet işlemi aktif projeyi günceller.",
            "While open, the panel can review MCP writes. Automatic mode or closing the panel allows direct calls. Save updates the active project.");
        LblTheme.Text=L("Tema:","Theme:");LblLanguage.Text=L("Arayüz dili:","Language:");
        BtnGuide.Content=L("Yardım","Help");
        BtnThemeLight.Content=L("☀ Açık","☀ Light");BtnThemeDark.Content=L("☾ Koyu","☾ Dark");
        BtnToggleTopmost.Content=Topmost?L("✓ Üstte","✓ Pinned"):L("Üstte","Pin");BtnHeaderHelp.Content=L("? Yardım","? Help");
        LblApprovalBadge.Text=L("AI talepleri:","AI requests:");
        BtnApprovePackage.Content=L("✓ Onayla","✓ Approve");BtnRejectPackage.Content=L("✕ İptal Et","✕ Reject");
        if(request==null)TxtApprovalHeader.Text=L("Talep bekleniyor","Waiting for requests");
        BtnCopyAiLogs.Content=BtnCopyPackage.Content=BtnCopyTiaLogs.Content=MenuCopyPackage.Header=L("Kopyala","Copy");
        BtnClearAiLogs.Content=BtnClearPackage.Content=BtnClearTiaLogs.Content=MenuClearPackage.Header=L("Temizle","Clear");
        TabItemAiLog.Header=L("AI Köprüsü Logu","AI Bridge Log");TabItemTiaLog.Header=L("SCADA İşlem Günlüğü","SCADA Activity");
        BtnInstructions.Content=L("Talimat Hazırla","Create Prompt");LblAiLogsTitle.Text=L("AI iletişim günlüğü","AI activity");
        LblTiaLogsTitle.Text=L("Proje işlemleri","Project activity");
        ColTime.Header=L("ZAMAN","TIME");ColStatus.Header=L("DURUM","STATUS");ColDetails.Header=L("İŞLEM DETAYI","DETAILS");
    }
    void Detail(string message)
    {
        TxtDetailedLog.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}\r\n");
        TxtDetailedLog.ScrollToEnd();
    }
    void Copy(string message){if(!string.IsNullOrEmpty(message))Guard(()=>Clipboard.SetText(message));}
    void BrowseProject()
    {
        if(busy||ws.ExplicitRoot)return;
        var dlg=new Microsoft.Win32.OpenFileDialog{
            Title=L("Wise SCADA Projesi Seç","Select Wise SCADA Project"),
            Filter="Wise SCADA (*.wscada)|*.wscada",
            CheckFileExists=true
        };
        if(ws.HasProject&&Directory.Exists(ws.Root))dlg.InitialDirectory=ws.Root;
        if(dlg.ShowDialog(this)!=true)return;
        string file=Path.GetFullPath(dlg.FileName);
        string dir=Path.GetDirectoryName(file).TrimEnd('\\');
        if(!manualProjects.Any(p=>string.Equals(p.Dir,dir,StringComparison.OrdinalIgnoreCase)))
            manualProjects.Add(new OpenWiseProject{Pid=0,Name=Path.GetFileNameWithoutExtension(file),Dir=dir,File=file});
        userDisconnected=false;
        ScanWiseProjects(true,false);
        int idx=openProjects.FindIndex(p=>string.Equals(p.Dir,dir,StringComparison.OrdinalIgnoreCase));
        if(idx>=0){updatingProjects=true;try{CmbProjects.SelectedIndex=idx;}finally{updatingProjects=false;}}
        ConnectSelectedProject();
    }
    void ScanWiseProjects(bool forceRefresh,bool autoConnect)
    {
        lastProjectScan=DateTime.UtcNow;
        List<OpenWiseProject> found;
        if(ws.ExplicitRoot)
        {
            found=new List<OpenWiseProject>();
            if(ws.HasProject)
            {
                string wscada=Directory.EnumerateFiles(ws.Root,"*.wscada").First();
                found.Add(new OpenWiseProject{Pid=0,Name=Path.GetFileNameWithoutExtension(wscada),Dir=ws.Root,File=wscada});
            }
        }
        else
        {
            found=discoverProjects(ws.Home);
            // Only a different selection made while this panel is running can come from MCP.
            if(ready&&File.Exists(ws.ActiveProjectFile))
            {
                try
                {
                    string saved=File.ReadAllText(ws.ActiveProjectFile,Utf).Trim();
                    if(!string.Equals(saved,ws.Root,StringComparison.OrdinalIgnoreCase)&&!string.IsNullOrEmpty(saved)&&Directory.Exists(saved)&&!manualProjects.Any(p=>string.Equals(p.Dir,saved,StringComparison.OrdinalIgnoreCase))&&
                        !found.Any(p=>string.Equals(p.Dir,saved,StringComparison.OrdinalIgnoreCase)))
                    {
                        string wf=Directory.EnumerateFiles(saved,"*.wscada").FirstOrDefault();
                        if(wf!=null)manualProjects.Add(new OpenWiseProject{Pid=0,Name=Path.GetFileNameWithoutExtension(wf),Dir=saved,File=wf});
                    }
                }
                catch{}
            }
            manualProjects.RemoveAll(p=>!File.Exists(p.File)||
                found.Any(live=>string.Equals(live.Dir,p.Dir,StringComparison.OrdinalIgnoreCase))||
                (forceRefresh&&autoConnect&&found.Count>0));
            foreach(var m in manualProjects)
                if(!found.Any(p=>string.Equals(p.Dir,m.Dir,StringComparison.OrdinalIgnoreCase)))found.Add(m);
        }

        bool listChanged=found.Count!=openProjects.Count||
            Enumerable.Range(0,found.Count).Any(i=>!string.Equals(found[i].Dir,openProjects[i].Dir,StringComparison.OrdinalIgnoreCase));
        if(!listChanged&&!forceRefresh)return;

        string prevDir=CmbProjects.SelectedIndex>=0&&CmbProjects.SelectedIndex<openProjects.Count
            ? openProjects[CmbProjects.SelectedIndex].Dir : ws.Root;

        updatingProjects=true;
        try
        {
            openProjects.Clear();
            openProjects.AddRange(found);
            CmbProjects.Items.Clear();
            foreach(var p in openProjects)
            {
                string label=openProjects.Count>1?$"{p.Name}  ·  {p.Dir}":p.Name;
                CmbProjects.Items.Add(label);
            }
            if(openProjects.Count>0)
            {
                int idx=openProjects.FindIndex(p=>string.Equals(p.Dir,prevDir,StringComparison.OrdinalIgnoreCase));
                CmbProjects.SelectedIndex=idx>=0?idx:0;
                CmbProjects.ToolTip=openProjects[CmbProjects.SelectedIndex].Dir;
            }
            else CmbProjects.ToolTip=null;
        }
        finally{updatingProjects=false;}

        if(openProjects.Count==0)
        {
            connected=false;draft=null;CmbPlc.Items.Clear();
            if(!ws.ExplicitRoot){ws.SetRoot("");ws.PersistActiveProject();}
            Labels();
            return;
        }

        bool stillOpen=connected&&openProjects.Any(p=>string.Equals(p.Dir,ws.Root,StringComparison.OrdinalIgnoreCase));
        if(connected&&!stillOpen)
        {
            connected=false;draft=null;CmbPlc.Items.Clear();
            if(!ws.ExplicitRoot){ws.SetRoot("");ws.PersistActiveProject();}
        }

        if(stillOpen&&forceRefresh)Refresh();
        else if(!connected&&autoConnect&&!userDisconnected&&openProjects.Count==1)ConnectSelectedProject();
        else Labels();
    }
    void ConnectSelectedProject()
    {
        int idx=CmbProjects.SelectedIndex;
        if(idx<0||idx>=openProjects.Count)
        {
            connected=false;draft=null;CmbPlc.Items.Clear();
            Labels();
            return;
        }
        string target=openProjects[idx].Dir;
        if(!string.Equals(target,ws.Root,StringComparison.OrdinalIgnoreCase))selected=null;
        connected=false;draft=null;CmbPlc.Items.Clear();
        Guard(()=>{
            ws.SetRoot(target);
            ws.PanelDraft=null;
            if(!test&&ws.Pending()!=null)
            {
                ws.PersistActiveProject();
                var dialog=new DraftChoice(ws){Owner=this};
                if(dialog.ShowDialog()!=true){userDisconnected=true;return;}
                ws.PanelDraft=true;
            }
            Refresh();
        });
        if(!connected&&!ws.ExplicitRoot)ws.SetRoot("");
        ws.PersistActiveProject();
        Labels();
    }
    void Refresh()
    {
        if(!ws.HasProject)
        {
            connected=false;draft=null;CmbPlc.Items.Clear();
            Labels();
            return;
        }
        stamp=File.GetLastWriteTimeUtc(ws.DraftPath);
        connected=false;
        Guard(()=>{
            draft=ws.PendingDraftId();
            if(draft==null)ws.PanelDraft=null;
            sourceChanged=draft!=null&&(string)ws.Pending()["before"]!=Revision(ws.Disk());
            var project=ws.Current();
            int idx=CmbProjects.SelectedIndex;
            if(idx>=0&&idx<openProjects.Count)
            {
                updatingProjects=true;
                try
                {
                    string baseLabel=project.Name+"  ·  "+project.Version;
                    CmbProjects.Items[idx]=openProjects.Count>1?$"{baseLabel}  ({openProjects[idx].Dir})":baseLabel;
                    CmbProjects.SelectedIndex=idx;
                    CmbProjects.ToolTip=ws.Root;
                }
                finally{updatingProjects=false;}
            }
            string last=selected;
            CmbPlc.Items.Clear();
            foreach(int id in project.Ids("Screen"))CmbPlc.Items.Add($"[{id}] {project.Screen(id).Name}");
            CmbPlc.SelectedIndex=last!=null&&CmbPlc.Items.Contains(last)?CmbPlc.Items.IndexOf(last):CmbPlc.Items.Count-1;
            Detail(ws.Root);connected=true;
        });
        Labels();
    }
    async void Preview()
    {
        if(busy||!connected)return;
        busy=true;Labels();
        try
        {
            bool conflict=false;
            var path=await Task.Run(()=>ws.Preview(true,out conflict,PreviewEditor.Confirm(this)));
            if(conflict)Detail(L("Kaynak değişti. Mevcut taslak açılıyor. Kaynağa kaydetme engellendi.",
                "Source changed. Opening existing draft. Saving to source is blocked."));
            Detail(L("Önizleme · ","Preview · ")+path);
        }
        catch(Exception e){Detail(e.Message);LogTabControl.SelectedIndex=1;}
        finally{busy=false;Labels();}
    }
    internal static (int index,bool autoConnect,int openProjects) SelectAutoTiaTarget(IReadOnlyList<JObject> sessions)
    {
        if(sessions==null||sessions.Count==0)return (-1,false,0);
        var withProject=sessions.Select((s,i)=>(s,i))
            .Where(x=>!string.IsNullOrWhiteSpace((string)x.s["path"])||!string.IsNullOrWhiteSpace((string)x.s["project"]))
            .ToList();
        if(withProject.Count==1)return (withProject[0].i,true,1);
        if(withProject.Count>1)return (withProject[0].i,false,withProject.Count);
        return (0,false,0);
    }
    void OnEnterTiaTab()
    {
        if(tiaBusy||tiaSummary!=null||tiaSessions.Count>1)return;
        ScanTia(true);
    }
    async void ScanTia(bool autoConnect)
    {
        if(tiaBusy)return;
        tiaBusy=true;
        tiaStatus=L("TIA Portal oturumları taranıyor...","Scanning TIA Portal sessions...");
        Labels();
        bool shouldConnect=false;
        try
        {
            var res=await Task.Run(()=>ws.Call("list_tia_sessions",new JObject()));
            tiaSessions.Clear();
            CmbTiaSessions.Items.Clear();
            CmbTiaPlcs.Items.Clear();
            tiaSummary=null;
            foreach(var s in res.Rows("sessions"))
            {
                tiaSessions.Add(s);
                string proj=(string)s["project"];
                string ver=(string)s["version"];
                string label=$"[{s["pid"]}] {(string.IsNullOrEmpty(proj)?L("(Proje yok)","(No project)"):proj)}";
                if(!string.IsNullOrEmpty(ver))label+=" · "+ver;
                CmbTiaSessions.Items.Add(label);
            }
            var pick=SelectAutoTiaTarget(tiaSessions);
            if(pick.index>=0&&pick.index<CmbTiaSessions.Items.Count)CmbTiaSessions.SelectedIndex=pick.index;
            shouldConnect=autoConnect&&pick.autoConnect;
            if(tiaSessions.Count==0)
                tiaStatus=L("Açık TIA Portal oturumu bulunamadı","No open TIA Portal sessions found");
            else if(pick.openProjects>1)
                tiaStatus=L($"{pick.openProjects} TIA projesi açık · İlk proje seçildi (bağlanmak için 'PLC Oku' tıklayın)",
                    $"{pick.openProjects} TIA projects open · First selected (click Read PLC to connect)");
            else if(shouldConnect)
                tiaStatus=L("Tek TIA projesi bulundu, bağlanılıyor...","Single TIA project found, connecting...");
            else
                tiaStatus=L($"{tiaSessions.Count} TIA oturumu bulundu",$"{tiaSessions.Count} TIA session(s) found");
            Detail("TIA · "+tiaStatus);
            foreach(var err in res["errors"] as JArray??new JArray())
                Detail("TIA uyarısı: "+err);
        }
        catch(Exception e)
        {
            tiaStatus=e.Message;
            Detail("TIA: "+e.Message);
            LogTabControl.SelectedIndex=1;
        }
        finally{tiaBusy=false;Labels();}
        if(shouldConnect)ReadTia(false,false);
    }
    async void ReadTia(bool refresh,bool switchToLog)
    {
        if(tiaBusy||CmbTiaSessions.SelectedIndex<0||CmbTiaSessions.SelectedIndex>=tiaSessions.Count)return;
        int pid=(int)tiaSessions[CmbTiaSessions.SelectedIndex]["pid"];
        string plc=CmbTiaPlcs.SelectedItem as string;
        tiaBusy=true;
        tiaStatus=L("TIA Portal okunuyor (Openness onayı gerekebilir)...","Reading TIA Portal (check Openness dialog)...");
        Labels();
        try
        {
            var args=new JObject{{"pid",pid},{"refresh",refresh}};
            if(!string.IsNullOrEmpty(plc))args["plc"]=plc;
            var res=await Task.Run(()=>ws.Call("read_tia_project",args));
            tiaSummary=res;
            string activePlc=(string)res["plc"];
            CmbTiaPlcs.Items.Clear();
            foreach(var p in res.Rows("plcs"))CmbTiaPlcs.Items.Add((string)p["name"]);
            if(!string.IsNullOrEmpty(activePlc)&&CmbTiaPlcs.Items.Contains(activePlc))
                CmbTiaPlcs.SelectedItem=activePlc;
            else if(CmbTiaPlcs.Items.Count>0)
                CmbTiaPlcs.SelectedIndex=0;
            string proj=(string)res["project"]??"";
            if(!string.IsNullOrEmpty(activePlc))
            {
                int tags=(int?)res["tag_count"]??0;
                int dbs=(int?)res["db_count"]??0;
                tiaStatus=$"{proj} · {activePlc} · {tags} tag · {dbs} DB";
                var dbNames=string.Join(", ",res.Rows("dbs").Take(10).Select(d=>$"DB{d["number"]} {d["name"]}({d["member_count"]})"));
                Detail($"TIA OK · {tiaStatus}"+(string.IsNullOrEmpty(dbNames)?"":" · "+dbNames));
            }
            else
            {
                int count=CmbTiaPlcs.Items.Count;
                tiaStatus=L($"{proj} · {count} PLC bulundu (seçip tekrar okuyun)",$"{proj} · {count} PLC(s) found (select and read)");
                Detail("TIA · "+tiaStatus);
            }
            if(switchToLog)LogTabControl.SelectedIndex=1;
        }
        catch(Exception e)
        {
            tiaStatus=e.Message;
            Detail("TIA: "+e.Message);
            LogTabControl.SelectedIndex=1;
        }
        finally{tiaBusy=false;Labels();}
    }
    void CopyTiaPrompt()
    {
        if(CmbTiaSessions.SelectedIndex<0||CmbTiaSessions.SelectedIndex>=tiaSessions.Count)return;
        var s=tiaSessions[CmbTiaSessions.SelectedIndex];
        string pid=s["pid"]?.ToString()??"";
        string proj=(string)s["project"]??"";
        string plc=CmbTiaPlcs.SelectedItem as string??(string)tiaSummary?["plc"]??"";
        string plcPart=string.IsNullOrEmpty(plc)?"":$", PLC: {plc}";
        string text=L($"TIA Portal oturumundaki {proj} (PID {pid}{plcPart}) projesini incele, gerekli PLC tag ve DB alanlarını Profinet adresleriyle otomatik aktar ve aktif Wise SCADA projesi için hibrit (yerel kontroller + görsel/WebView2 SVG) operatör sayfalarını tasarla. Taslağa ekle, kaydetme.",
            $"Inspect TIA Portal project {proj} (PID {pid}{plcPart}), automatically import needed PLC tags and DB fields with Profinet addresses, and design hybrid operator screens (native controls + visuals/WebView2 SVG) in the active Wise SCADA project. Stage as draft, do not save.");
        Copy(text);Detail(text);LogTabControl.SelectedIndex=1;
    }
    void OpenTiaImport()
    {
        if(busy||tiaBusy||!connected)return;
        int pid=CmbTiaSessions.SelectedIndex>=0&&CmbTiaSessions.SelectedIndex<tiaSessions.Count
            ?(int)tiaSessions[CmbTiaSessions.SelectedIndex]["pid"]:0;
        string plc=CmbTiaPlcs.SelectedItem as string??(string)tiaSummary?["plc"]??"";
        var dialog=new TiaImportWindow(ws,this,CmbLanguage.SelectedIndex==1,tiaSessions,pid,plc);
        if(dialog.ShowDialog()==true&&dialog.ImportedCount>0)
        {
            Refresh();
            Detail(L($"TIA aktarımı · {dialog.ImportedCount} etiket işlendi ({dialog.AddedCount} yeni, {dialog.UpdatedCount} güncelleme)",
                $"TIA import · {dialog.ImportedCount} tag(s) staged ({dialog.AddedCount} new, {dialog.UpdatedCount} updated)"));
            LogTabControl.SelectedIndex=1;
        }
    }
    void Execute(string tool)
    {
        Guard(()=>{
            JObject args=tool=="audit_project"?new JObject():new JObject{{"draft_id",draft}};
            var result=ws.Call(tool,args);
            if(tool!="audit_project")Refresh();
            Detail(result.ToString());LogTabControl.SelectedIndex=1;
        });
    }
    void Clear()
    {
        if(request!=null)return;
        BtnApprovePackage.IsEnabled=BtnRejectPackage.IsEnabled=false;
        TxtCountdown.Visibility=Visibility.Collapsed;
        TxtApprovalDetails.Text=L("Bekleyen işlem yok.","No pending requests.");
        Labels();
    }
    void Respond(string answer)
    {
        Guard(()=>{
            if(request!=null && File.Exists(request))Workspace.Atomic(Path.ChangeExtension(request,".answer"),answer);
            request=null;Clear();
        });
    }
    void Heartbeat()
    {
        if(test)return;
        Workspace.Atomic(Marker,RbImportAuto.IsChecked==true?"auto":"manual");
        heartbeat=DateTime.UtcNow;
    }
    void Tick()
    {
        if(DateTime.UtcNow-heartbeat>TimeSpan.FromSeconds(1.5))Heartbeat();
        if(IsEnabled&&!busy&&!ws.ExplicitRoot&&DateTime.UtcNow-lastProjectScan>TimeSpan.FromSeconds(2))
            ScanWiseProjects(false,true);
        if(!busy&&connected&&ws.HasProject&&stamp!=File.GetLastWriteTimeUtc(ws.DraftPath))Refresh();
        foreach(var file in Directory.GetFiles(ws.State,"*.event").OrderBy(File.GetLastWriteTimeUtc))
        {
            var row=Parse(File.ReadAllText(file));File.Delete(file);
            if(!logging)continue;
            string status=(string)row["status"];
            DgSteps.Items.Insert(0,new{Time=DateTime.Now.ToString("HH:mm:ss"),JobText=(string)row["tool"],
                Icon=status=="error"?L("Hata","Error"):status=="start"?L("İstek","Request"):L("Tamam","Done"),
                IconColor=status=="error"?"#DC2626":status=="start"?"#0284C7":"#059669"});
            if(DgSteps.Items.Count>400)DgSteps.Items.RemoveAt(400);
        }
        long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if(request!=null && (deadline<=now||!File.Exists(request))){request=null;Clear();}
        if(request==null)
        {
            foreach(string path in Directory.GetFiles(ws.State,"*.request"))
            {
                if(File.Exists(Path.ChangeExtension(path,".answer")))continue;
                var data=Parse(File.ReadAllText(path));
                deadline=(long)data["expires"];if(deadline<=now)continue;
                request=path;
                TxtApprovalHeader.Text=(string)data["tool"];TxtApprovalDetails.Text=data["args"].ToString();
                BtnApprovePackage.IsEnabled=BtnRejectPackage.IsEnabled=true;
                TxtCountdown.Visibility=Visibility.Visible;break;
            }
        }
        if(request!=null)TxtCountdown.Text=$"{deadline-now} s";
    }
    internal void Verify()
    {
        Require(test&&connected,"Form bağlantısı başarısız");
        var view=(FrameworkElement)Content;
        var size=new Size(494,690);
        view.Measure(size);view.Arrange(new Rect(size));view.UpdateLayout();
        var bmp=new RenderTargetBitmap(494,690,96,96,PixelFormats.Pbgra32);
        bmp.Render(view);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
        using(var f=File.Create(Path.Combine(ws.State,"native.png")))png.Save(f);
        var sample=Parse(@"{""pid"":15648,""version"":""Portal V20"",""project"":""SCADALI PRESS_V20"",""path"":""D:\\SCADALI.ap20"",""plcs"":[{""name"":""PLC_1000TON1"",""device"":""S7-1200""}],""plc"":""PLC_1000TON1"",""tags"":[{""name"":""KOC ASAGI CIFT START"",""table"":""Default tag table"",""type"":""Bool"",""address"":""%M602.0"",""accessible"":true},{""name"":""BASINC"",""table"":""Default tag table"",""type"":""Word"",""address"":""%MW708"",""accessible"":true},{""name"":""EL"",""table"":""IN"",""type"":""Bool"",""address"":""%I0.0"",""accessible"":true}],""dbs"":[{""name"":""ANALOG"",""number"":15,""kind"":""GlobalDB"",""layout"":""Standard"",""members"":[{""name"":""KALIP CETVEL BOYU"",""type"":""Real"",""section"":""Static"",""offset"":""0.0"",""accessible"":true}]}],""errors"":[]}");
        TiaImportWindow.RenderTest(ws,this,sample,Path.Combine(ws.State,"tia-import.png"));
    }

    internal static void SelfTest(Workspace active)
    {
        string work=Path.Combine(Path.GetTempPath(),"WiseTest-"+Guid.NewGuid().ToString("N"));
        var ws=new Workspace(work,Path.Combine(work,"fixture"));
        Directory.CreateDirectory(ws.Root);
        try
        {
            var baseline=active.Disk();
            foreach(var pair in baseline)File.WriteAllBytes(Path.Combine(ws.Root,pair.Key),pair.Value);
            var draft=active.Pending();
            if(draft!=null)Workspace.Atomic(ws.DraftPath,Json(draft));
            var first=new MainWindow(ws,true);
            UsageNotice.Verify(work);
            Require(first.connected,"Bağlantı kurulamadı");
            Require(Project.PeerTag("ValXPos_0",new Dictionary<string,string>{{"ValYPos_0","SrvY_ActPosition"},{"ValZPos_0","SrvZ_ActPosition"}},
                new HashSet<string>{"SrvX_ActPosition"})=="SrvX_ActPosition","Tag önerisi");
            var tagView=new TagView(ws);
            Project.VerifyNumericProperties();
            tagView.VerifyCards();
            tagView.Close();
            if(draft==null)
            {
                ws.Call("build_project",new JObject{{"plan",new JObject{{"sqlite_database","MyDatabase"}}},{"preview",false}});
                var initial=ws.PendingDraftId();
                var targets=ws.Current().Screen(1).Controls.Take(2).Select(c=>new{screenId=1,name=c.Name,value="False"}).ToList();
                var edit=JObject.FromObject(new{fingerprint=initial,draft=true,field="Enabled",updates=targets});
                var split=(JObject)edit.DeepClone();
                split["updates"][0]["value"]="True";
                ws.StageBulk(ws.Root,split,false);
                var mixed=ws.Current().Screen(1).Controls.Take(2).Select(c=>(bool)c.View()["properties"]["Enabled"]).ToArray();
                Require(mixed[0]&&!mixed[1],"Karışık başlangıç değerleri");
                initial=ws.PendingDraftId();
                edit["fingerprint"]=initial;
                ws.StageBulk(ws.Root,edit,true);
                Require(ws.PendingDraftId()==initial&&Revision(ws.Disk())==Revision(baseline),"Ön kontrol kaynağı değiştirdi");
                var staged=ws.StageBulk(ws.Root,edit,false);
                Require(ws.Current().Screen(1).Controls.Take(2).All(c=>(bool?)c.View()["properties"]["Enabled"]==false),"Toplu düzenleme");
                Require(Revision(ws.Disk())==Revision(baseline),"Toplu işlem kaynağı değiştirdi");
                bool blocked=false;
                try{ws.StageBulk(ws.Root,edit,false);}catch(InvalidDataException){blocked=true;}
                Require(blocked,"Eski seçim kabul edildi");
                ws.Call("discard_draft",new JObject{{"draft_id",staged["draft_id"]}});
            }
            var auditWindow=new RepairWindow(ws);
            auditWindow.VerifyFilters();
            auditWindow.Close();
            foreach(bool english in new[]{false,true})
            {
                var guide=new GuideWindow(first,english,ws.Root);guide.Verify();guide.Close();
                var prompts=new InstructionWindow(first,english,ws.Root,"Test");
                Require(prompts.TestInstructions(),"Instruction library");
                prompts.Close();
            }
            first.Theme(true);
            first.CmbLanguage.SelectedIndex=1;
            first.RbImportAuto.IsChecked=true;
            first.Topmost=false;
            first.MainTabControl.SelectedIndex=2;
            first.LogTabControl.SelectedIndex=1;
            first.CmbPlc.SelectedIndex=0;
            first.Width=617;first.Height=740;
            first.Close();
            var second=new MainWindow(ws,true);
            Require(second.night && second.CmbLanguage.SelectedIndex==1 && second.RbImportAuto.IsChecked==true &&
                    !second.Topmost && second.MainTabControl.SelectedIndex==2 && second.LogTabControl.SelectedIndex==1 &&
                    second.CmbPlc.SelectedIndex==0 && second.Width==617,"Ayarlar geri yüklenemedi");
            second.Close();
            if(draft==null)
                ws.Call("build_project",new JObject{{"plan",new JObject{{"sqlite_database","MyDatabase"}}},{"preview",false}});
            string preview=ws.Preview(false);
            Require(File.Exists(preview)&&preview==ws.Preview(false),"Önizleme oluşturulamadı");
            Require(Path.GetFileName(preview)=="Ornek_Proje_yedek.wscada"&&Path.GetFileName(Path.GetDirectoryName(preview))=="Ornek_Proje_yedek","Yedek proje adı sabit _yedek biçiminde olmalı");
            var copy=new Workspace(work,Path.GetDirectoryName(preview));
            EditorChecks.Check(copy.Current());
            var copyBins=copy.Disk().Where(x=>x.Key.EndsWith(".bin",StringComparison.OrdinalIgnoreCase)).ToDictionary(x=>x.Key,x=>x.Value,StringComparer.OrdinalIgnoreCase);
            var curBins=ws.Current().Data.Where(x=>x.Key.EndsWith(".bin",StringComparison.OrdinalIgnoreCase)).ToDictionary(x=>x.Key,x=>x.Value,StringComparer.OrdinalIgnoreCase);
            Require(Revision(copyBins)==Revision(curBins),"Önizleme taslak ile eşleşmiyor");
            Require(Revision(ws.Disk())==Revision(baseline),"Önizleme kaynağı değiştirdi");
            var draftRevision=Revision(ws.Current().Data);
            var draftScreens=ws.Current().Ids("Screen").Length;
            var manifest=File.ReadAllText(ws.DraftPath);
            var beforePreview=Revision(copy.Disk());
            string external=Path.Combine(ws.Root,"source_external_preview_test.cs");
            Require(!File.Exists(external),"Test dosyası zaten var");
            File.WriteAllText(external,"// external update");
            var changed=Revision(ws.Disk());
            Require(ws.Preview(false,out bool conflict)==preview&&conflict,"Kaynak değişince taslak önizlenmeli");
            foreach(bool inspectDraft in new[]{false,true})
            {
                var auditView=ws.Call("suggest_project_fixes",new JObject{{"inspect_draft",inspectDraft}});
                Require((bool)auditView["source_changed"]&&(bool)auditView["draft"]==inspectDraft&&
                    (string)auditView["fingerprint"]==(inspectDraft?draftRevision:changed),"Çakışmada yanlış proje denetlendi");
            }
            var draftView=new TagView(ws);
            draftView.VerifyDraftView(draftScreens,draftRevision);
            draftView.Close();
            bool conflictBlocked=false;
            try{ws.Working(ws.Disk(),ws.Pending());}catch(InvalidDataException){conflictBlocked=true;}
            Require(conflictBlocked&&Revision(ws.Disk())==changed&&Revision(copy.Disk())==beforePreview&&
                File.ReadAllText(ws.DraftPath)==manifest,"Çakışmada kaynak ve taslak korunmalı");
            var draftBefore=(string)ws.Pending()["before"];
            var onlyDraft=JObject.FromObject(new{fingerprint=draftRevision,draft=true,draftOnlySource=changed,field="Visible",
                updates=copy.Current().Screen(1).Controls.Take(2).Select(c=>new{screenId=1,name=c.Name,value="True"})});
            ws.StageBulk(ws.Root,onlyDraft,false);
            var resultDraft=ws.ViewProject(true,out bool stillConflicted);
            Require(resultDraft.Screen(1).Controls.Take(2).All(c=>(bool?)c.View()["properties"]["Visible"]==true)&&
                stillConflicted&&(string)ws.Pending()["before"]==draftBefore&&Revision(ws.Disk())==changed,"Yalnız taslağa ortak değer uygulanmalı");
            File.Delete(external);
            var choice=new DraftChoice(ws);choice.Close();
            string archive=ws.StagingDir+"_arsiv_test";
            string prior=ws.PendingDraftId();
            ws.StartFreshDraft(archive,Revision(ws.Disk()),prior,File.ReadAllText(ws.DraftPath));
            Require(File.Exists(Path.Combine(archive,".wise-staging.json"))&&ws.PendingDraftId()==Revision(ws.Disk())&&
                Revision(ws.Disk())==Revision(baseline),"Yeni taslak kaynağı değiştirdi");
            ws.PanelDraft=false;
            Require(Revision(ws.Current().Data)==Revision(baseline),"Orijinal program seçimi");
            ws.PanelDraft=null;
            VerifyTiaHelpers(ws,second);
        }
        finally {Directory.Delete(work,true);}
    }
    static void VerifyTiaHelpers(Workspace ws,MainWindow owner)
    {
        Require(File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"WiseScada.TiaReader.exe")),
            "WiseScada.TiaReader.exe çıktı dizininde bulunamadı");
        var sample=Parse(@"{
            ""pid"":1234,""version"":""Portal V20"",""project"":""Press"",""path"":""D:\\Press.ap20"",
            ""plcs"":[{""name"":""PLC_1"",""device"":""S7-1200""}],""plc"":""PLC_1"",
            ""tags"":[
                {""name"":""BASINC"",""table"":""Default"",""type"":""Word"",""address"":""%MW10"",""accessible"":true},
                {""name"":""2_ASAMA OTO"",""table"":""Aux"",""type"":""Bool"",""address"":""%M0.0"",""accessible"":false}
            ],
            ""dbs"":[{
                ""name"":""ANALOG"",""number"":15,""kind"":""GlobalDB"",""layout"":""Standard"",
                ""members"":[
                    {""name"":""KocBasinc"",""type"":""Real"",""section"":""Static"",""offset"":""0.0"",""accessible"":true},
                    {""name"":""Timer1"",""type"":""IEC_TIMER"",""section"":""Static"",""offset"":null,""accessible"":true},
                    {""name"":""Gizli"",""type"":""Int"",""section"":""Static"",""offset"":""4.0"",""accessible"":false}
                ]
            }],""errors"":[]
        }");
        var sum=Tia.Summarize(sample,true,"2026-12-20T10:00:00Z");
        Require((int)sum["tag_count"]==2&&(int)sum["db_count"]==1&&(bool)sum["cached"],"TIA özeti hatalı");
        var tags=Tia.QueryTags(sample,"mw10","",true,10,true,"2026-12-20T10:00:00Z");
        Require((int)tags["total"]==1&&(string)tags["result"][0]["name"]=="BASINC","TIA tag süzme hatalı");
        var db=Tia.QueryDb(sample,"",15,"",true,1,true,"2026-12-20T10:00:00Z");
        Require((string)db["name"]=="ANALOG"&&(int)db["shown"]==1&&(bool)db["truncated"],"TIA DB sorgusu hatalı");
        var dbList=Tia.QueryDb(sample,"",null,"",false,10,false,"2026-12-20T10:00:00Z");
        Require((int)dbList["dbs"][0]["member_count"]==3,"TIA DB listesi hatalı");
        var existingTags=new[]{
            new JObject{{"name","PresBasinc"},{"type","UINT"},{"group","PLC_1"},{"address","MW 10"},{"description",""}},
            new JObject{{"name","Now"},{"type","BOOL"},{"group","System"},{"address",""},{"description",""}}
        };
        var rows=Tia.BuildImportRows(sample,existingTags);
        Require(rows.Count==4,"TIA aktarım satır sayısı hatalı");
        Require(rows[0].Exists&&rows[0].MatchedByAddress&&rows[0].CanSelect&&rows[0].WiseName=="PresBasinc"&&rows[0].Address=="MW 10"&&rows[0].StatusText=="Adres → PresBasinc","Adres eşleştirme hatalı");
        Require(rows[1].WiseName=="T_2_ASAMA_OTO"&&rows[1].WiseType=="BOOL"&&rows[1].Address=="M 0.0"&&!rows[1].Exists,"Tag normalleştirme hatalı");
        Require(rows.Any(r=>r.WiseName=="DB15_KocBasinc"&&r.WiseType=="REAL"&&r.Address=="DB15.DBD0"),"DB aktarım satırı hatalı");
        var dlg=new TiaImportWindow(ws,owner,false,null,0,"");
        dlg.LoadSnapshotForTest(sample);
        dlg.Close();
        // Verify Profinet + Modbus TCP + OPC UA networks, hybrid controls, recipes, alarms, triggers, historicals, users, and full CRUD via native Wise SCADA loaders.
        var pPlan=Parse(@"{""networks"":[
            {""name"":""ModbusPLC"",""protocol"":""Modbus TCP"",""ip"":""192.168.1.50"",""port"":""502"",""slave_id"":1,""device"":""Slave1""},
            {""name"":""OpcServer"",""protocol"":""OPC UA Client"",""url"":""opc.tcp://127.0.0.1:4840"",""device"":""OpcDev""}
        ],""tags"":[
            {""name"":""PlcBit"",""type"":""BOOL"",""address"":""M 602.0"",""network"":""Profinet"",""device"":""PLC_1"",""ip"":""192.168.0.10""},
            {""name"":""PlcWord"",""type"":""UINT"",""address"":""MW 708"",""network"":""Profinet"",""device"":""PLC_1"",""ip"":""192.168.0.10""},
            {""name"":""DbVal"",""type"":""REAL"",""address"":""DB15.DBD0"",""network"":""Profinet"",""device"":""PLC_1"",""ip"":""192.168.0.10""},
            {""name"":""ModTemp"",""type"":""INT"",""address"":""40001"",""network"":""ModbusPLC"",""historicals"":[{""database"":""Database"",""table"":""Table1"",""column"":""_ModTemp""}]},
            {""name"":""OpcState"",""type"":""BOOL"",""address"":""ns=2;s=Machine.Run"",""network"":""OpcServer""},
            {""name"":""PartCode"",""type"":""STRING"",""initial"":""P-100"",""network"":""Internal""},
            {""name"":""HighPrec"",""type"":""LREAL"",""initial"":12.345,""network"":""Internal""},
            {""name"":""WordBit0"",""type"":""BOOL"",""address"":""PlcWord.BIT0"",""network"":""Internal""}
        ],""alarms"":[
            {""name"":""AutoDurum"",""tag"":""PlcBit"",""operator"":""="",""threshold"":1,""message"":""Otomatik aktif"",""priority"":2}
        ],""recipes"":[
            {""name"":""PresRecete"",""comment"":""Test recetesi"",""lines"":[
                {""description"":""Basinc"",""tag"":""DbVal"",""minimum"":0,""maximum"":250.5,""default_value"":""120""},
                {""description"":""Kalip"",""tag"":""PartCode"",""default_value"":""KLP-01""}
            ]}
        ],""triggers"":[
            {""name"":""AutoTetik"",""comment"":""Test trigger"",""lines"":[
                {""tag"":""PlcBit"",""expression"":""="",""set"":true,""functions"":[{""type"":""Script"",""parameters"":[""AliasTest""]}]}
            ]}
        ],""users"":[
            {""name"":""Operator"",""password"":""op1234"",""level"":100,""comment"":""Vardiya""}
        ],""scripts"":[
            {""name"":""AliasTest"",""source"":""using System;\npublic class MainClass {\n    public void Main() {\n        BOOL b = Convert.ToBoolean(TagRead(\""PlcBit\""));\n        INT w = Convert.ToInt16(TagRead(\""PlcWord\""));\n        DateTime ts = TagTimeStampRead(\""DbVal\"");\n        if (b && w > 0 && ts.Year > 0) TagSet(\""HighPrec\"", 1.5);\n    }\n}""}
        ],""screens"":[{
            ""name"":""HibritTest"",""width"":1024,""height"":600,""back_color"":""#0F172A"",
            ""controls"":[
                {""name"":""Fan_0"",""kind"":""Symbol"",""symbol_id"":""Blowers/Blowers01_BeltDrivenBlowerWithGuard"",""symbol_tag"":""PlcBit"",""x"":800,""y"":480,""width"":96,""height"":96},
                {""name"":""Header"",""kind"":""Panel"",""x"":0,""y"":0,""width"":1024,""height"":56,""back_color"":""#1E293B""},
                {""name"":""Title"",""kind"":""Label"",""x"":16,""y"":14,""width"":300,""height"":28,""text"":""PRES SCADA"",""fore_color"":""#F8FAFC"",""back_color"":""#1E293B"",""font_family"":""Segoe UI"",""font_size"":14,""font_bold"":true},
                {""name"":""NavHome"",""kind"":""Button"",""x"":860,""y"":10,""width"":140,""height"":34,""text"":""Ana Ekran"",""navigate"":""Screen"",""back_color"":""#0284C7"",""fore_color"":""#FFFFFF""},
                {""name"":""PressMimic"",""kind"":""WebView2"",""x"":16,""y"":72,""width"":520,""height"":360,""html"":""<html><body style='background:#0f172a;color:#fff'><h3>Press</h3></body></html>"",""tags"":[""PlcBit"",""PlcWord""]},
                {""name"":""MachineImg"",""kind"":""PictureBox"",""x"":552,""y"":72,""width"":220,""height"":160,""image"":""press.png""},
                {""name"":""PressGauge"",""kind"":""CircularGauge"",""x"":552,""y"":248,""width"":160,""height"":160,""tag"":""DbVal""},
                {""name"":""PressVal"",""kind"":""Label"",""x"":730,""y"":248,""width"":160,""height"":32,""tag"":""PlcWord"",""unit"":"" bar"",""fore_color"":""#38BDF8"",""font_size"":13,""font_bold"":true},
                {""name"":""AutoChk"",""kind"":""CheckBox"",""x"":730,""y"":290,""width"":160,""height"":28,""text"":""Otomatik"",""tag"":""PlcBit"",""fore_color"":""#E2E8F0""},
                {""name"":""Alarms"",""kind"":""AlarmView"",""x"":16,""y"":448,""width"":992,""height"":136}
            ]
        }]}");
        ws.Call("add_image",new JObject{{"name","press.png"},{"base64","iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="}});
        ws.Call("build_project",new JObject{{"plan",pPlan},{"preview",false}});
        var curProj=ws.Current();
        EditorChecks.Check(curProj);
        Project.VerifySymbolDrawing();
        // Runtime must reject missing, corrupt and stale managed libraries without executing user code.
        var probeId=curProj.Ids("Script").Last();
        var model=curProj.ReadScript(probeId);
        var original=curProj.Data["Script_"+probeId+".bin"];
        foreach(var damaged in new[]{Array.Empty<byte>(),new byte[256],curProj.ReadScript(0).Extra})
        {
            model.Extra=damaged;
            curProj.WriteScript(probeId,model);
            Require(!(bool)JObject.FromObject(curProj.Compile())["ok"],"Geçersiz Runtime DLL kabul edildi");
        }
        curProj.Data["Script_"+probeId+".bin"]=original;
        // Verify CRUD updates and deletions pass native Wise SCADA checks as well.
        var updDelPlan=Parse(@"{""networks"":[
            {""name"":""ModbusPLC"",""ip"":""192.168.1.99"",""timeout"":500,""update"":true},
            {""name"":""OpcServer"",""delete"":true}
        ],""tags"":[
            {""name"":""WordBit0"",""delete"":true}
        ],""alarms"":[
            {""name"":""AutoDurum"",""tag"":""PlcBit"",""operator"":""="",""threshold"":0,""message"":""Otomatik pasif"",""update"":true}
        ],""recipes"":[
            {""name"":""PresRecete"",""delete"":true}
        ],""triggers"":[
            {""name"":""AutoTetik"",""delete"":true}
        ],""users"":[
            {""name"":""Operator"",""level"":200,""update"":true}
        ]}");
        ws.Call("build_project",new JObject{{"plan",updDelPlan},{"preview",false}});
        curProj=ws.Current();
        EditorChecks.Check(curProj);
        // Verify lossless Enables/Historicals JSON string roundtrip on Network_0.bin.
        var net0=curProj.ReadNetwork(0);
        net0.Enables="[{\"Tag\":\"PlcBit\"}]";
        net0.Devices[0].Enables="[{\"Tag\":\"PlcBit\"}]";
        net0.Devices[0].Tags[0].Historicals="[{\"Type\":\"OnChange\"}]";
        curProj.WriteNetwork(0,net0);
        var net0Back=curProj.ReadNetwork(0);
        Require(net0Back.Enables=="[{\"Tag\":\"PlcBit\"}]"&&net0Back.Devices[0].Enables=="[{\"Tag\":\"PlcBit\"}]"&&net0Back.Devices[0].Tags[0].Historicals=="[{\"Type\":\"OnChange\"}]","Enables/Historicals roundtrip hatalı");
        // Verify offline Wise SCADA documentation search.
        var docRes=JObject.FromObject(Docs.Search(ws.Home,"Profinet","",5));
        Require((bool)docRes["available"]&&docRes.Rows("results").Any(r=>((string)r["topic"]).IndexOf("profinet",StringComparison.OrdinalIgnoreCase)>=0),"Dokümantasyon araması başarısız");
        // Verify TIA tab auto-connect selection policy.
        var none=SelectAutoTiaTarget(Array.Empty<JObject>());
        Require(none.index==-1&&!none.autoConnect,"Boş TIA seçimi hatalı");
        var single=SelectAutoTiaTarget(new[]{new JObject{{"pid",100},{"project","P1"},{"path","D:\\P1.ap20"}}});
        Require(single.index==0&&single.autoConnect&&single.openProjects==1,"Tek TIA projesi otomatik bağlanmalı");
        var multi=SelectAutoTiaTarget(new[]{
            new JObject{{"pid",100},{"project","P1"},{"path","D:\\P1.ap20"}},
            new JObject{{"pid",200},{"project","P2"},{"path","D:\\P2.ap20"}}});
        Require(multi.index==0&&!multi.autoConnect&&multi.openProjects==2,"Çoklu TIA projesinde ilk seçilip bağlanmamalı");
        var emptyProj=SelectAutoTiaTarget(new[]{new JObject{{"pid",100},{"project",""},{"path",""}}});
        Require(emptyProj.index==0&&!emptyProj.autoConnect&&emptyProj.openProjects==0,"Boş TIA oturumunda bağlanmamalı");
        // Verify live Wise SCADA project title parsing & empty-root startup behavior.
        Require(Workspace.ParseWscadaPathFromText(@"Wise SCADA C:\Wise SCADA Proje\MyProje\MyProje.wscada",ws.Home)
            ==@"C:\Wise SCADA Proje\MyProje\MyProje.wscada","Wise SCADA proje yolu ayrıştırılamadı");
        Require(Workspace.ParseWscadaPathFromText("Wise SCADA",ws.Home)==null,"Boş Wise SCADA başlığı null olmalı");
        string previewFake=Path.Combine(ws.Home,".dashboard","previews","abc123","Ornek.wscada");
        Require(Workspace.ParseWscadaPathFromText("Wise SCADA "+previewFake,ws.Home)==null,"Önizleme klasörü hariç tutulmalı");
        Require(Workspace.ParseWscadaPathFromText(@"Wise SCADA D:\Projeler\Ornek_Proje_yedek\Ornek_Proje_yedek.wscada",ws.Home)==null,"_yedek klasörü hariç tutulmalı");
        Require(Workspace.SafeBackupName("Ornek Proje")=="Ornek_Proje_yedek"&&Workspace.SafeBackupName("Pres 500")=="Pres_500_yedek","Sabit _yedek adı hatalı");
        // Verify select_project works with any .wscada path on disk, and all 8 Element property kinds parse cleanly.
        var selRes=ws.Call("select_project",new JObject{{"path",ws.Root}});
        Require((bool)selRes["selected"]&&(string)selRes["project"]==ws.Root,"select_project başarısız");
        var probeBytes=Pack(w=>{
            w.Write("0");w.Write("Probe_0");w.Write("Label");w.Write("");
            w.Write(3);
            w.Write("EmptyCol");w.Write("color");w.Write("empty");
            w.Write("NullProp");w.Write("null");
            w.Write("ImgProp");w.Write("image");w.Write(4);w.Write(new byte[]{1,2,3,4});
        });
        using(var pr=new BinaryReader(new MemoryStream(probeBytes),Utf))
        {
            var el=Project.Element.Read(pr,4);
            var view=el.View();
            Require((string)view["properties"]["EmptyCol"]==""&&view["properties"]["NullProp"].Type==JTokenType.Null&&(int)view["properties"]["ImgProp"]["image_bytes"]==4,"Element özellik türleri ayrıştırılamadı");
        }
        var emptyWs=new Workspace(ws.Home,"",true);
        Require(!emptyWs.HasProject,"Boş workspace bağlı görünmemeli");
        var emptyWin=new MainWindow(emptyWs,true);
        Require(!emptyWin.connected&&emptyWin.CmbProjects.Items.Count==0,"Boş açılışta proje görünmemeli");
        emptyWin.Close();

        var switchWs=new Workspace(Path.Combine(ws.Home,"switch-test"),"",false);
        OpenWiseProject Fixture(string label)
        {
            string dir=Path.Combine(switchWs.Home,label);
            Directory.CreateDirectory(dir);
            foreach(var pair in ws.Disk())File.WriteAllBytes(Path.Combine(dir,pair.Key),pair.Value);
            return new OpenWiseProject{Pid=1,Name=label,Dir=dir,File=Directory.GetFiles(dir,"*.wscada").First()};
        }
        var aProject=Fixture("A");var bProject=Fixture("B");
        var liveProjects=new List<OpenWiseProject>{aProject};
        Workspace.Atomic(switchWs.ActiveProjectFile,bProject.Dir);
        var window=new MainWindow(switchWs,true,_=>liveProjects.ToList());
        Require(window.connected&&switchWs.Root==aProject.Dir&&window.openProjects.Count==1,"Eski proje açılışta görünmemeli");
        liveProjects.Add(bProject);window.ScanWiseProjects(true,true);
        window.CmbProjects.SelectedIndex=1;
        Require(window.connected&&switchWs.Root==bProject.Dir&&window.CmbPlc.Items.Count>0&&window.CmbPlc.SelectedIndex>=0,"Proje seçiminde ekranlar yüklenmeli");
        liveProjects.Remove(bProject);window.ScanWiseProjects(true,true);
        Require(window.openProjects.Count==1&&switchWs.Root==aProject.Dir&&window.CmbPlc.Items.Count>0,"Kapanan proje kaldırılmalı");
        liveProjects.Clear();window.ScanWiseProjects(false,true);
        Require(!window.connected&&window.openProjects.Count==0&&window.CmbPlc.Items.Count==0,"Son proje kapandı");
        window.Close();
    }
}
