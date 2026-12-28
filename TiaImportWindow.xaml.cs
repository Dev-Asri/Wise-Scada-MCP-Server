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
    bool busy,syncing;

    public int ImportedCount { get; private set; }
    public int AddedCount { get; private set; }
    public int UpdatedCount { get; private set; }
    string L(string tr,string en)=>english?en:tr;

    internal TiaImportWindow(Workspace workspace,Window owner,bool isEnglish,IEnumerable<JObject> initialSessions,int initialPid,string initialPlc)
    {
        ws=workspace;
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
        Title=L("TIA Projesinden Tagları Aktar","Import Tags from TIA Project");
        LblTitle.Text=Title;
        TxtSubHint.Text=L("Yalnızca sağdaki seçilen etiketler taslağa aktarılır","Only selected tags on the right are staged into the draft");
        LblSession.Text=L("TIA Oturumu:","TIA Session:");
        LblPlc.Text="PLC:";
        BtnScan.Content=L("↻ Tara","↻ Scan");
        BtnRead.Content=L("PLC Oku","Read PLC");
        LblSource.Text=L("Kaynak:","Source:");
        LblSearch.Text=L("Ara:","Search:");
        ChkOnlyNew.Content=L("Sadece yeni","Only new");
        ChkOnlyAccessible.Content=L("Sadece erişilebilir","Accessible only");
        BtnSelectVisible.Content=L("☑ Görünenleri Seç","☑ Select Visible");
        BtnUnselectVisible.Content=L("☐ Görünenleri Kaldır","☐ Unselect Visible");
        BtnClearSelection.Content=L("✕ Seçimi Temizle","✕ Clear Selection");
        LblLeftTitle.Text=L("Seçim Listesi","Available Tags");
        LblRightTitle.Text=L("Seçilenler (Aktarılacak)","Selected (To Import)");
        ColSelect.Header=L("Seç","Sel");
        ColTiaName.Header=L("TIA Adı","TIA Name");
        ColSource.Header=L("Kaynak","Source");
        ColAddress.Header=L("Adres","Address");
        ColTiaType.Header=L("Tip","Type");
        ColStatus.Header=L("Wise Durumu","Wise Status");
        ColWiseName.Header=L("Wise Adı","Wise Name");
        ColSelAddress.Header=L("Adres","Address");
        ColWiseType.Header=L("Tip","Type");
        ColAction.Header=L("İşlem","Action");
        BtnClose.Content=L("Kapat","Close");
        BtnImport.Content=L("Seçilenleri Taslağa Aktar","Stage Selected Tags");
        TxtStatus.Text=L("Başlamak için TIA oturumu seçip PLC Oku tıklayın.","Select a TIA session and click Read PLC to load tags.");
    }

    void AddSessionItem(JObject s)
    {
        sessions.Add(s);
        string proj=(string)s["project"]??"";
        string ver=(string)s["version"]??"";
        string label=$"[{s["pid"]}] {(string.IsNullOrEmpty(proj)?L("(Proje yok)","(No project)"):proj)}";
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
                row.ActionText=isExisting?L("Güncelle","Update"):L("Yeni","New");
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
            " | "+L("CPU donanim yuvasi","CPU hardware slot")+": "+(hw["cpu_slot"]?.ToString()??"?");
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
            TxtStatus.Text=L("Projede birden fazla PLC var; PLC seçip tekrar 'PLC Oku' tıklayın.",
                "Multiple PLCs found; choose a PLC and click Read PLC.");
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
        CmbSource.Items.Add(L("Tümü (PLC Tag + DB)","All (PLC Tags + DB)"));
        CmbSource.Items.Add(L("Sadece PLC Tagları","PLC Tags Only"));
        CmbSource.Items.Add(L("Sadece DB Alanları","DB Members Only"));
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
            ? L($"Önbellekten yüklendi: {proj} · {activePlc} ({plcCount} PLC tag, {dbCount} DB alanı)",
                $"Loaded from cache: {proj} · {activePlc} ({plcCount} PLC tags, {dbCount} DB members)")
            : L($"TIA Portal'dan okundu: {proj} · {activePlc} ({plcCount} PLC tag, {dbCount} DB alanı)",
                $"Read from TIA Portal: {proj} · {activePlc} ({plcCount} PLC tags, {dbCount} DB members)");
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
        string selDetail=selected>0?L($" ({nw} yeni, {upd} güncelleme)",$" ({nw} new, {upd} update)"):"";
        TxtCounts.Text=L($"Seçili: {selected}{selDetail} · Görünen: {visible} · Toplam: {allRows.Count}",
            $"Selected: {selected}{selDetail} · Visible: {visible} · Total: {allRows.Count}");
        LblRightCount.Text=selected.ToString(Inv);
        BtnScan.IsEnabled=!busy;
        BtnRead.IsEnabled=!busy&&SelectedPid.HasValue;
        BtnSelectVisible.IsEnabled=!busy&&visible>0;
        BtnUnselectVisible.IsEnabled=!busy&&visible>0;
        BtnClearSelection.IsEnabled=!busy&&selected>0;
        BtnImport.IsEnabled=!busy&&selected>0;
        BtnClose.IsEnabled=!busy;
    }

    async void ScanSessions(bool autoLoadCache)
    {
        if(busy)return;
        busy=true;
        TxtStatus.Text=L("TIA Portal oturumları taranıyor...","Scanning TIA Portal sessions...");
        UpdateUi();
        try
        {
            var res=await Task.Run(()=>ws.Call("list_tia_sessions",new JObject()));
            sessions.Clear();
            CmbSessions.Items.Clear();
            CmbPlcs.Items.Clear();
            ClearRows();
            foreach(var s in res.Rows("sessions"))AddSessionItem(s);
            if(CmbSessions.Items.Count>0)CmbSessions.SelectedIndex=0;
            if(sessions.Count==0)
                TxtStatus.Text=L("Açık TIA Portal oturumu bulunamadı.","No open TIA Portal sessions found.");
            else if(autoLoadCache&&TryLoadSelectedFromCache())
                return;
            else
                TxtStatus.Text=L($"{sessions.Count} TIA oturumu bulundu. Etiketleri yüklemek için 'PLC Oku' tıklayın.",
                    $"{sessions.Count} TIA session(s) found. Click Read PLC to load tags.");
        }
        catch(Exception ex){TxtStatus.Text=ex.Message;}
        finally{busy=false;UpdateUi();}
    }

    async void ReadSelected(bool refresh)
    {
        var pid=SelectedPid;
        if(busy||!pid.HasValue)return;
        string plc=CmbPlcs.SelectedItem as string??"";
        busy=true;
        TxtStatus.Text=L("TIA Portal okunuyor (Openness onayı gerekebilir)...","Reading TIA Portal (check Openness dialog)...");
        UpdateUi();
        try
        {
            var snap=await Task.Run(()=>ws.Tia.LoadSnapshot(pid.Value,plc,refresh));
            BindSnapshot(snap.data,snap.cached);
        }
        catch(Exception ex){TxtStatus.Text=ex.Message;}
        finally{busy=false;UpdateUi();}
    }

    internal void LoadSnapshotForTest(JObject data)=>BindSnapshot(data,true);

    internal static void RenderTest(Workspace ws,Window owner,JObject sample,string pngPath)
    {
        var w=new TiaImportWindow(ws,owner,false,null,0,"");
        w.LoadSnapshotForTest(sample);
        foreach(var r in w.allRows.Where(x=>x.CanSelect).Take(2))r.Selected=true;
        Require(w.selectedRows.Count==Math.Min(2,w.allRows.Count(x=>x.CanSelect)),"Seçilenler listesi senkronize olmadı");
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
                MessageBox.Show(this,L($"Geçersiz Wise etiket adı: '{name}' (harfle başlamalı, yalnız A-Z, 0-9, _ ve en fazla 48 karakter).",
                    $"Invalid Wise tag name: '{name}' (must start with letter, only A-Z, 0-9, _, max 48 chars)."),
                    Title,MessageBoxButton.OK,MessageBoxImage.Warning);
                return;
            }
            bool isUpdate=false;
            if(existing.TryGetValue(name,out var cur))
            {
                if(string.Equals((string)cur["group"],"System",StringComparison.OrdinalIgnoreCase))
                {
                    MessageBox.Show(this,L($"Sistem etiketi güncellenemez: {name}",
                        $"System tag cannot be updated: {name}"),
                        Title,MessageBoxButton.OK,MessageBoxImage.Warning);
                    return;
                }
                isUpdate=true;
            }
            if(!batchNames.Add(name))
            {
                MessageBox.Show(this,L($"Seçilenler içinde yinelenen Wise adı var: {name}",
                    $"Duplicate Wise tag name among selected rows: {name}"),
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

        busy=true;
        TxtStatus.Text=L($"{tagObjects.Count} etiket doğrulanıyor ve taslağa aktarılıyor...",
            $"Validating and staging {tagObjects.Count} tags...");
        UpdateUi();
        try
        {
            int added=await Task.Run(()=>{
                int total=0;
                for(int i=0;i<tagObjects.Count;i+=500)
                {
                    var chunk=new JArray(tagObjects.Skip(i).Take(500));
                    var plan=new JObject{{"tags",chunk}};
                    ws.Call("build_project",new JObject{{"plan",plan},{"preview",true}});
                    ws.Call("build_project",new JObject{{"plan",plan},{"preview",false}});
                    total+=chunk.Count;
                }
                return total;
            });
            ImportedCount+=added;
            AddedCount+=newCount;
            UpdatedCount+=updateCount;
            MessageBox.Show(this,
                L($"{added} etiket taslağa işlendi ({newCount} yeni, {updateCount} güncelleme).\nAna pencereden 'Önizle' ile kontrol edip 'Kaydet' ile diske yazabilirsiniz.",
                  $"{added} tag(s) staged into the draft ({newCount} new, {updateCount} updated).\nUse Preview to inspect and Save to write to disk."),
                Title,MessageBoxButton.OK,MessageBoxImage.Information);
            DialogResult=true;
            Close();
        }
        catch(Exception ex)
        {
            TxtStatus.Text=ex.Message;
            MessageBox.Show(this,ex.Message,Title,MessageBoxButton.OK,MessageBoxImage.Error);
        }
        finally{busy=false;UpdateUi();}
    }
}
