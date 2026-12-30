using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace WiseScada;

public partial class TiaImportWindow : Window
{
    static readonly string[] WiseTypes={"BOOL","SINT","USINT","INT","UINT","DINT","UDINT","REAL"};
    static readonly Regex ValidName=new(@"^[A-Za-z][A-Za-z0-9_]{0,47}$",RegexOptions.Compiled);

    readonly Workspace ws;
    readonly bool english;
    readonly List<JObject> sessions=new();
    readonly List<TiaImportRow> allRows=new();
    readonly ObservableCollection<TiaImportRow> selectedRows=new();
    Dictionary<string,JObject> existingMap=new(StringComparer.OrdinalIgnoreCase);
    ICollectionView view;
    bool busy,syncing,closed,staging;
    readonly string projectRoot;
    internal bool MatchesProject=>string.Equals(projectRoot,ws.Root,StringComparison.OrdinalIgnoreCase);

    public int ImportedCount { get; private set; }
    public int AddedCount { get; private set; }
    public int UpdatedCount { get; private set; }
    string L(string text, params object[] args) => Localized(english, text, args);

    internal TiaImportWindow(Workspace workspace,Window owner,bool isEnglish,IEnumerable<JObject> initialSessions,int initialPid,string initialPlc)
    {
        ws=workspace;
        projectRoot=ws.Root;
        Closed+=(_,_)=>closed=true;
        Closing+=(_,e)=>{if(staging)e.Cancel=true;};
        english=isEnglish;
        if(owner!=null)
            foreach(var key in owner.Resources.Keys)Resources[key]=owner.Resources[key];
        InitializeComponent();
        if(owner!=null&&owner.IsLoaded)Owner=owner;
        ColWiseType.ItemsSource=WiseTypes;
        DgSelected.ItemsSource=selectedRows;
        string curIp=ws.Current().ProfinetIp();
        if(!string.IsNullOrEmpty(curIp))TxtPlcIp.Text=curIp;
        ApplyLabels();

        if(initialSessions!=null)
        {
            foreach(var s in initialSessions)AddSessionItem(s);
            int idx=sessions.FindIndex(s=>(int?)s["pid"]==initialPid);
            if(idx>=0)CmbSessions.SelectedIndex=idx;
            else if(CmbSessions.Items.Count>0)CmbSessions.SelectedIndex=0;
        }
        if(!string.IsNullOrEmpty(initialPlc))
        {
            CmbPlcs.Items.Add(initialPlc);
            CmbPlcs.SelectedIndex=0;
        }

        CmbSessions.SelectionChanged+=(_,_)=>{
            if(busy)return;
            CmbPlcs.Items.Clear();
            ClearRows();
            TryLoadSelectedFromCache();
            UpdateUi();
        };
        BtnScan.Click+=(_,_)=>ScanSessions(false);
        BtnRead.Click+=(_,_)=>ReadSelected(true);
        CmbSource.SelectionChanged+=(_,_)=>RefreshFilter();
        TxtSearch.TextChanged+=(_,_)=>RefreshFilter();
        ChkOnlyNew.Checked+=(_,_)=>RefreshFilter();
        ChkOnlyNew.Unchecked+=(_,_)=>RefreshFilter();
        ChkOnlyAccessible.Checked+=(_,_)=>RefreshFilter();
        ChkOnlyAccessible.Unchecked+=(_,_)=>RefreshFilter();
        BtnSelectVisible.Click+=(_,_)=>SetVisibleSelection(true);
        BtnUnselectVisible.Click+=(_,_)=>SetVisibleSelection(false);
        BtnClearSelection.Click+=(_,_)=>{
            syncing=true;
            try{foreach(var r in allRows)r.Selected=false;selectedRows.Clear();}
            finally{syncing=false;}
            UpdateUi();
        };
        BtnImport.Click+=(_,_)=>ImportSelected();
        BtnClose.Click+=(_,_)=>Close();
        DgTags.PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Space&&DgTags.SelectedItems.Count>0&&!(e.OriginalSource is TextBox))
            {
                var picks=DgTags.SelectedItems.OfType<TiaImportRow>().Where(r=>r.CanSelect).ToList();
                if(picks.Count>0)
                {
                    bool target=picks.Any(r=>!r.Selected);
                    syncing=true;
                    try
                    {
                        foreach(var r in picks)
                        {
                            r.Selected=target;
                            SyncSelectedRow(r);
                        }
                    }
                    finally{syncing=false;}
                    UpdateUi();
                    e.Handled=true;
                }
            }
        };
        Loaded+=(_,_)=>{
            if(sessions.Count==0)ScanSessions(true);
            else if(!TryLoadSelectedFromCache())UpdateUi();
        };
    }

    void ApplyLabels()
    {
        Title=App.Caption(L("Import Tags from TIA Project"));
        LblTitle.Text=Title;
        TxtSubHint.Text=L("Only selected tags on the right are staged into the draft");
        LblSession.Text=L("TIA Session:");
        LblPlc.Text="PLC:";
        BtnScan.Content=L("↻ Scan");
        BtnRead.Content=L("Read PLC");
        LblSource.Text=L("Source:");
        LblSearch.Text=L("Search:");
        ChkOnlyNew.Content=L("Only new");
        ChkOnlyAccessible.Content=L("Accessible only");
        BtnSelectVisible.Content=L("☑ Select Visible");
        BtnUnselectVisible.Content=L("☐ Unselect Visible");
        BtnClearSelection.Content=L("✕ Clear Selection");
        LblLeftTitle.Text=L("Available Tags");
        LblRightTitle.Text=L("Selected (To Import)");
        ColSelect.Header=L("Sel");
        ColTiaName.Header=L("TIA Name");
        ColSource.Header=L("Source");
        ColAddress.Header=L("Address");
        ColTiaType.Header=L("Type");
        ColStatus.Header=L("Wise Status");
        ColWiseName.Header=L("Wise Name");
        ColSelAddress.Header=L("Address");
        ColWiseType.Header=L("Type");
        ColAction.Header=L("Action");
        BtnClose.Content=L("Close");
        BtnImport.Content=L("Stage Selected Tags");
        TxtStatus.Text=L("Select a TIA session and click Read PLC to load tags.");
    }

    void AddSessionItem(JObject s)
    {
        sessions.Add(s);
        string proj=(string)s["project"]??"";
        string ver=(string)s["version"]??"";
        string label=$"[{s["pid"]}] {(string.IsNullOrEmpty(proj)?L("(No project)"):proj)}";
        if(!string.IsNullOrEmpty(ver))label+=" · "+ver;
        CmbSessions.Items.Add(label);
    }

    int? SelectedPid=>CmbSessions.SelectedIndex>=0&&CmbSessions.SelectedIndex<sessions.Count
        ?(int?)sessions[CmbSessions.SelectedIndex]["pid"]:null;

    void ClearRows()
    {
        foreach(var r in allRows)r.PropertyChanged-=OnRowChanged;
        allRows.Clear();
        selectedRows.Clear();
        DgTags.ItemsSource=null;
        view=null;
        CmbSource.Items.Clear();
    }

    void SyncSelectedRow(TiaImportRow row)
    {
        if(row.Selected&&row.CanSelect)
        {
            if(!selectedRows.Contains(row))selectedRows.Add(row);
        }
        else selectedRows.Remove(row);
    }

    void OnRowChanged(object sender,PropertyChangedEventArgs e)
    {
        if(syncing)return;
        if(sender is TiaImportRow row)
        {
            if(e.PropertyName==nameof(TiaImportRow.Selected))
            {
                SyncSelectedRow(row);
                UpdateUi();
            }
            else if(e.PropertyName==nameof(TiaImportRow.WiseName))
            {
                string nm=(row.WiseName??"").Trim();
                bool isExisting=existingMap.ContainsKey(nm);
                row.ActionText=isExisting?L("Update"):L("New");
                UpdateUi();
            }
        }
    }

    void RemoveRow_Click(object sender,RoutedEventArgs e)
    {
        if(sender is FrameworkElement fe&&fe.DataContext is TiaImportRow row)
            row.Selected=false;
    }

    bool TryLoadSelectedFromCache()
    {
        var pid=SelectedPid;
        if(!pid.HasValue)return false;
        string plc=CmbPlcs.SelectedItem as string??"";
        var hit=ws.Tia.TryLoadCached(pid.Value,plc);
        if(hit==null)return false;
        BindSnapshot(hit.Value.data,true);
        return true;
    }

    void BindSnapshot(JObject data,bool fromCache)
    {
        var hw=data["hardware"] as JObject;
        TxtPlcIp.ToolTip=hw==null?null:"TIA IP: "+(string.Join(", ",hw.Rows("interfaces").Select(n=>(string)n["ip"])))+
            " | "+L("CPU hardware slot")+": "+(hw["cpu_slot"]?.ToString()??"?");
        string activePlc=(string)data["plc"]??"";
        CmbPlcs.Items.Clear();
        foreach(var p in data.Rows("plcs"))CmbPlcs.Items.Add((string)p["name"]);
        if(!string.IsNullOrEmpty(activePlc)&&CmbPlcs.Items.Contains(activePlc))
            CmbPlcs.SelectedItem=activePlc;
        else if(CmbPlcs.Items.Count>0)
            CmbPlcs.SelectedIndex=0;

        ClearRows();
        if(string.IsNullOrEmpty(activePlc))
        {
            TxtStatus.Text=L("Multiple PLCs found; choose a PLC and click Read PLC.");
            UpdateUi();
            return;
        }

        var currentTags=ws.Current().Tags();
        existingMap=currentTags.ToDictionary(t=>(string)t["name"],t=>t,StringComparer.OrdinalIgnoreCase);
        var built=Tia.BuildImportRows(data,currentTags,english);
        foreach(var r in built)
        {
            r.PropertyChanged+=OnRowChanged;
            allRows.Add(r);
        }

        CmbSource.Items.Clear();
        CmbSource.Items.Add(L("All (PLC Tags + DB)"));
        CmbSource.Items.Add(L("PLC Tags Only"));
        CmbSource.Items.Add(L("DB Members Only"));
        foreach(string src in allRows.Select(r=>r.Source).Distinct(StringComparer.OrdinalIgnoreCase))
            CmbSource.Items.Add(src);
        CmbSource.SelectedIndex=0;

        view=CollectionViewSource.GetDefaultView(allRows);
        view.Filter=MatchesFilter;
        DgTags.ItemsSource=view;
        string proj=(string)data["project"]??"";
        int plcCount=allRows.Count(r=>r.SourceKind=="PLC");
        int dbCount=allRows.Count(r=>r.SourceKind=="DB");
        TxtStatus.Text=fromCache
            ? L("Loaded from cache: {0} · {1} ({2} PLC tags, {3} DB members)", proj, activePlc, plcCount, dbCount)
            : L("Read from TIA Portal: {0} · {1} ({2} PLC tags, {3} DB members)", proj, activePlc, plcCount, dbCount);
        UpdateUi();
    }

    bool MatchesFilter(object item)
    {
        if(item is not TiaImportRow r)return false;
        if(ChkOnlyNew.IsChecked==true&&r.Exists)return false;
        if(ChkOnlyAccessible.IsChecked==true&&!r.Accessible)return false;
        int srcIdx=CmbSource.SelectedIndex;
        if(srcIdx==1&&r.SourceKind!="PLC")return false;
        if(srcIdx==2&&r.SourceKind!="DB")return false;
        if(srcIdx>2&&!string.Equals(r.Source,CmbSource.SelectedItem as string,StringComparison.OrdinalIgnoreCase))return false;
        string q=(TxtSearch.Text??"").Trim();
        if(q.Length>0)
        {
            return Contains(r.TiaName,q)||Contains(r.WiseName,q)||Contains(r.Source,q)||
                   Contains(r.Address,q)||Contains(r.TiaType,q)||Contains(r.StatusText,q);
        }
        return true;
    }

    static bool Contains(string text,string needle)=>
        !string.IsNullOrEmpty(text)&&text.IndexOf(needle,StringComparison.OrdinalIgnoreCase)>=0;

    void RefreshFilter()
    {
        view?.Refresh();
        UpdateUi();
    }

    void SetVisibleSelection(bool value)
    {
        if(view==null)return;
        syncing=true;
        try
        {
            foreach(TiaImportRow r in view)
                if(r.CanSelect){r.Selected=value;SyncSelectedRow(r);}
        }
        finally{syncing=false;}
        UpdateUi();
    }

    void UpdateUi()
    {
        int selected=selectedRows.Count;
        int upd=selectedRows.Count(r=>existingMap.ContainsKey((r.WiseName??"").Trim()));
        int nw=selected-upd;
        int visible=view==null?0:view.Cast<object>().Count();
        string selDetail=selected>0?L(" ({0} new, {1} update)", nw, upd):"";
        TxtCounts.Text=L("Selected: {0}{1} · Visible: {2} · Total: {3}", selected, selDetail, visible, allRows.Count);
        LblRightCount.Text=selected.ToString(Inv);
        BtnScan.IsEnabled=!busy;
        BtnRead.IsEnabled=!busy&&SelectedPid.HasValue;
        BtnSelectVisible.IsEnabled=!busy&&visible>0;
        BtnUnselectVisible.IsEnabled=!busy&&visible>0;
        BtnClearSelection.IsEnabled=!busy&&selected>0;
        BtnImport.IsEnabled=!busy&&selected>0;
        CmbSessions.IsEnabled=CmbPlcs.IsEnabled=!busy;
        BtnClose.IsEnabled=!staging;
    }

    async void ScanSessions(bool autoLoadCache)
    {
        if(busy)return;
        busy=true;
        TxtStatus.Text=L("Scanning TIA Portal sessions...");
        UpdateUi();
        try
        {
            var res=await Task.Run(()=>ws.Call("list_tia_sessions",new JObject()));
            if(closed||!MatchesProject)return;
            sessions.Clear();
            CmbSessions.Items.Clear();
            CmbPlcs.Items.Clear();
            ClearRows();
            foreach(var s in res.Rows("sessions"))AddSessionItem(s);
            if(CmbSessions.Items.Count>0)CmbSessions.SelectedIndex=0;
            if(sessions.Count==0)
                TxtStatus.Text=L("No open TIA Portal sessions found.");
            else if(autoLoadCache&&TryLoadSelectedFromCache())
                return;
            else
                TxtStatus.Text=L("{0} TIA session(s) found. Click Read PLC to load tags.", sessions.Count);
        }
        catch(Exception ex){if(!closed)TxtStatus.Text=ex.Message;}
        finally{busy=false;if(!closed)UpdateUi();}
    }

    async void ReadSelected(bool refresh)
    {
        var pid=SelectedPid;
        if(busy||!pid.HasValue)return;
        string plc=CmbPlcs.SelectedItem as string??"";
        await AwaitSnapshot(Task.Run(()=>ws.Tia.LoadSnapshot(pid.Value,plc,refresh)));
    }

    async Task AwaitSnapshot(Task<(JObject data,bool cached,string readAt)> pending)
    {
        busy=true;
        TxtStatus.Text=L("Reading TIA Portal (check Openness dialog)...");
        UpdateUi();
        try
        {
            var snap=await pending;
            if(closed||!MatchesProject)return;
            BindSnapshot(snap.data,snap.cached);
        }
        catch(Exception ex){if(!closed)TxtStatus.Text=ex.Message;}
        finally{busy=false;if(!closed)UpdateUi();}
    }

    internal void VerifyPendingRead(JObject sample)
    {
        var pending=new TaskCompletionSource<(JObject data,bool cached,string readAt)>();
        var read=AwaitSnapshot(pending.Task);
        Require(!read.IsCompleted&&BtnClose.IsEnabled&&!BtnScan.IsEnabled&&!CmbSessions.IsEnabled,
            "TIA permission wait must allow closing without starting a second read");
        Close();
        Require(closed,"TIA permission wait blocked closing");
        pending.SetResult((sample,false,""));
    }

    internal void LoadSnapshotForTest(JObject data)=>BindSnapshot(data,true);

    internal static void RenderTest(Workspace ws,Window owner,JObject sample,string pngPath)
    {
        var w=new TiaImportWindow(ws,owner,true,null,0,"");
        w.LoadSnapshotForTest(sample);
        foreach(var r in w.allRows.Where(x=>x.CanSelect).Take(2))r.Selected=true;
        Require(w.selectedRows.Count==Math.Min(2,w.allRows.Count(x=>x.CanSelect)),"Selected items out of sync");
        var viewEl=(FrameworkElement)w.Content;
        var size=new Size(980,540);
        viewEl.Measure(size);viewEl.Arrange(new Rect(size));viewEl.UpdateLayout();
        var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap(980,540,96,96,System.Windows.Media.PixelFormats.Pbgra32);
        bmp.Render(viewEl);
        var png=new System.Windows.Media.Imaging.PngBitmapEncoder();
        png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
        using(var f=File.Create(pngPath))png.Save(f);
        w.Close();
    }

    async void ImportSelected()
    {
        if(busy)return;
        DgSelected.CommitEdit(DataGridEditingUnit.Cell,true);
        DgSelected.CommitEdit(DataGridEditingUnit.Row,true);
        var picks=selectedRows.Where(r=>r.Selected&&r.CanSelect).ToList();
        if(picks.Count==0)return;

        var existing=ws.Current().Tags().ToDictionary(t=>(string)t["name"],t=>t,StringComparer.OrdinalIgnoreCase);
        var batchNames=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var tagObjects=new List<JObject>();
        int newCount=0,updateCount=0;
        foreach(var r in picks)
        {
            string name=(r.WiseName??"").Trim();
            if(!ValidName.IsMatch(name))
            {
                AppDialog.Show(this,L("Invalid Wise tag name: '{0}' (must start with letter, only A-Z, 0-9, _, max 48 chars).", name),
                    Title,MessageBoxButton.OK,MessageBoxImage.Warning);
                return;
            }
            bool isUpdate=false;
            if(existing.TryGetValue(name,out var cur))
            {
                if(string.Equals((string)cur["group"],"System",StringComparison.OrdinalIgnoreCase))
                {
                    AppDialog.Show(this,L("System tag cannot be updated: {0}", name),
                        Title,MessageBoxButton.OK,MessageBoxImage.Warning);
                    return;
                }
                isUpdate=true;
            }
            if(!batchNames.Add(name))
            {
                AppDialog.Show(this,L("Duplicate Wise tag name among selected rows: {0}", name),
                    Title,MessageBoxButton.OK,MessageBoxImage.Warning);
                return;
            }
            if(isUpdate)updateCount++; else newCount++;
            string wtype=WiseTypes.Contains(r.WiseType)?r.WiseType:"REAL";
            JToken init=wtype=="BOOL"?new JValue(false):wtype=="REAL"?new JValue(0.0):new JValue(0);
            string addr=(r.Address??"").Trim();
            string plcName=CmbPlcs.SelectedItem as string??"PLC_1";
            string plcIp=(TxtPlcIp.Text??"").Trim();
            var tagObj=new JObject{
                {"name",name},{"type",wtype},{"initial",init},{"address",addr},
                {"network",addr.Length>0?"Profinet":"Internal"},
                {"device",plcName},{"ip",plcIp.Length>0?plcIp:"192.168.0.1"},
                {"comment",r.Comment??""},{"update",isUpdate}};
            tagObjects.Add(tagObj);
        }

        if(!MatchesProject){Close();return;}
        if(Owner is not MainWindow panel||!panel.CanStageTia)return;
        staging=busy=true;
        panel.IsEnabled=false;
        TxtStatus.Text=L("Validating and staging {0} tags...", tagObjects.Count);
        UpdateUi();
        try
        {
            int added=await Task.Run(()=>{
                int total=0;
                for(int i=0;i<tagObjects.Count;i+=500)
                {
                    var chunk=new JArray(tagObjects.Skip(i).Take(500));
                    var plan=new JObject{{"tags",chunk}};
                    ws.Call("build_project",new JObject{{"plan",plan},{"preview",true}},projectRoot);
                    ws.Call("build_project",new JObject{{"plan",plan},{"preview",false}},projectRoot);
                    total+=chunk.Count;
                }
                return total;
            });
            ImportedCount+=added;
            AddedCount+=newCount;
            UpdatedCount+=updateCount;
            AppDialog.Show(this,
                L("{0} tag(s) staged into the draft ({1} new, {2} updated).\nUse Preview to inspect and Save to write to disk.", added, newCount, updateCount),
                Title,MessageBoxButton.OK,MessageBoxImage.Information);

        }
        catch(Exception ex)
        {
            TxtStatus.Text=ex.Message;
            AppDialog.Show(this,ex.Message,Title,MessageBoxButton.OK,MessageBoxImage.Error);
        }
        finally
        {
            panel.IsEnabled=true;
            staging=busy=false;
            if(ImportedCount>0||!MatchesProject)Close();
            else UpdateUi();
        }
    }
}
