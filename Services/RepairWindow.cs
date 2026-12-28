using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Threading.Tasks;
using System.ComponentModel;

namespace WiseScada;

internal sealed partial class RepairWindow : Window
{
    sealed class Row : INotifyPropertyChanged
    {
        public JObject Data;
        public bool Ignored;
        public string Id=>(string)Data["id"];
        public string Screen=>(string)Data["screen"];
        public string Name=>(string)Data["name"];
        public string Current=>(string)Data["current"];
        public string BindingState=>TagStatus((string)Data["tagStatus"]);
        public string Kind=>(string)Data["type"];
        public string Property=>(string)Data["property"];
        public string Category=>(string)Data["category"];
        public string Reason=>(string)Data["reason"];
        public string Action=>(string)Data["action"];
        public bool Editable=>Action!="";
        public string Level=>(string)Data["severity"] switch{"error"=>"Hata","warning"=>"Uyarı",_=>"Bilgi"};
        public Brush Ink=>Level=="Hata"?Brushes.Firebrick:Level=="Uyarı"?Brushes.DarkGoldenrod:Brushes.SteelBlue;
        public event PropertyChangedEventHandler PropertyChanged;
        bool selected;
        string target;
        public bool Selected {get=>selected;set{selected=Editable&&value;PropertyChanged?.Invoke(this,new(nameof(Selected)));}}
        public string Target {get=>target;set{target=value;PropertyChanged?.Invoke(this,new(nameof(Target)));}}
    }

    readonly Workspace ws;
    readonly string root;
    readonly DataGrid grid=new(){AutoGenerateColumns=false,CanUserAddRows=false,CanUserDeleteRows=false,SelectionMode=DataGridSelectionMode.Single,
        HeadersVisibility=DataGridHeadersVisibility.Column,GridLinesVisibility=DataGridGridLinesVisibility.Horizontal,
        AlternatingRowBackground=Brushes.AliceBlue,RowHeight=32,HorizontalGridLinesBrush=Brushes.Gainsboro};
    readonly TextBlock summary=new(){FontSize=16,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,Margin=new Thickness(14)};
    readonly TextBlock details=new(){TextWrapping=TextWrapping.Wrap,Margin=new Thickness(6),FontSize=14};
    readonly TextBlock notice=new(){Margin=new Thickness(6),TextWrapping=TextWrapping.Wrap,Foreground=Brushes.DarkSlateBlue};
    readonly ComboBox filter=new(){MinWidth=140,ItemsSource=new[]{"Tümü","Hata","Uyarı","Bilgi","Düzeltilebilir","Yoksayılan"},SelectedIndex=0};
    readonly ComboBox tags=new(){Width=310,IsTextSearchEnabled=true,DisplayMemberPath="Title",SelectedValuePath="Name"};
    readonly Button apply=new(){Content="Seçilenleri taslağa uygula"};
    readonly Button show=new(){Content="Tasarım Ekranında Göster",ToolTip="Nesneyi açmak için satıra çift tıklayabilirsiniz."};
    readonly Button ignore=new(){Content="Yoksay"};
    readonly List<Row> rows=new();
    readonly RadioButton inspectOriginal=new(){Content="Orijinal Program",GroupName="AuditSource",IsChecked=true};
    readonly RadioButton inspectDraft=new(){Content="Taslak Program",GroupName="AuditSource"};
    JObject report;
    bool busy,updating;
    public bool Staged {get;private set;}
    Row Current=>grid.SelectedItem as Row;

    public RepairWindow(Workspace workspace)
    {
        ws=workspace;root=ws.Root;
        if(ws.PanelDraft==true)inspectDraft.IsChecked=true;
        Title="Proje ve TAG Denetimi";
        Width=1090;Height=700;MinWidth=780;MinHeight=520;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        Background=Brushes.WhiteSmoke;
        var panel=new DockPanel();Content=panel;
        void Docked(UIElement item,Dock side){DockPanel.SetDock(item,side);panel.Children.Add(item);}
        WrapPanel Bar(params Control[] controls)
        {
            var bar=new WrapPanel{Margin=new Thickness(8,4,8,4)};
            foreach(var c in controls){c.Margin=new Thickness(4);c.Padding=new Thickness(10,6,10,6);bar.Children.Add(c);}
            return bar;
        }
        var refresh=new Button{Content="Tekrar denetle"};
        var export=new Button{Content="Excel için CSV"};
        foreach(var button in new[]{refresh,export,ignore})button.SetResourceReference(StyleProperty,"DialogButton");
        show.SetResourceReference(StyleProperty,"DialogPrimary");
        apply.SetResourceReference(StyleProperty,"DialogConfirm");
        Docked(new Border{Child=summary,Background=new SolidColorBrush(Color.FromRgb(24,48,76))},Dock.Top);
        var copy=new Button{Content="Kopyala"};
        copy.SetResourceReference(StyleProperty,"DialogButton");
        copy.Click+=(_,_)=>Run(()=>{Clipboard.SetText(RenderReport("\t"));return Task.CompletedTask;});
        Docked(Bar(inspectOriginal,inspectDraft,refresh,copy,export),Dock.Top);
        Docked(Bar(area,page,tagFilter,filter,countLabel),Dock.Top);
        Docked(notice,Dock.Bottom);
        Docked(Bar(tags,show,ignore,apply),Dock.Bottom);
        Docked(new ScrollViewer{Content=details,MaxHeight=110,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},Dock.Bottom);
        grid.Margin=new Thickness(12,0,12,6);panel.Children.Add(grid);
        var box=new FrameworkElementFactory(typeof(CheckBox));
        box.SetValue(HorizontalAlignmentProperty,HorizontalAlignment.Center);
        box.SetValue(VerticalAlignmentProperty,VerticalAlignment.Center);
        box.SetBinding(IsEnabledProperty,new Binding("Editable"));
        box.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty,new Binding("Selected"){Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged});
        grid.Columns.Add(new DataGridTemplateColumn{Header="Seç",Width=42,CellTemplate=new DataTemplate{VisualTree=box}});
        void Column(string label,string key,int width)
        {
            var col=new DataGridTextColumn{Header=label,Binding=new Binding(key),IsReadOnly=true,
                Width=width==0?new DataGridLength(1,DataGridLengthUnitType.Star):new DataGridLength(width)};
            if(key=="Level")
            {
                var style=new Style(typeof(TextBlock));style.Setters.Add(new Setter(TextBlock.ForegroundProperty,new Binding("Ink")));
                col.ElementStyle=style;
            }
            grid.Columns.Add(col);
        }
        Column("Durum","Level",74);Column("Alan","Category",84);Column("Ekran","Screen",120);
        Column("Nesne","Name",135);Column("Bulgu","Reason",0);Column("Mevcut","Current",125);Column("Öneri","Target",175);
        Column("TAG durumu","BindingState",145);Column("Tip","Kind",110);Column("Özellik","Property",160);
        grid.Columns.First(c=>c.Header.ToString()=="Bulgu").MinWidth=225;
        area.SelectionChanged+=(_,_)=>{
            tagFilter.IsEnabled=area.SelectedIndex<=1;
            if(area.SelectedIndex!=1)tagFilter.SelectedIndex=0;
            Display();
        };
        tagFilter.SelectionChanged+=(_,_)=>{
            if(tagFilter.SelectedIndex>0)area.SelectedIndex=1;
            Display();
        };
        page.SelectionChanged+=(_,_)=>Display();
        filter.SelectionChanged+=(_,_)=>Display();
        grid.SelectionChanged+=(_,_)=>SelectRow();
        tags.SelectionChanged+=(_,_)=>{
            if(!updating&&Current is Row row&&tags.SelectedValue is string name)
            {row.Target=name;row.Selected=true;}
        };
        ignore.Click+=(_,_)=>{if(Current is Row row){row.Selected=false;row.Ignored=!row.Ignored;Display();}};
        void ShowObject(Row row)
        {
            if(row==null||string.IsNullOrEmpty(row.Screen))return;
            Run(()=>{
            new TagView(ws,row.Screen,row.Name,(bool)report["draft"]){Owner=this}.ShowDialog();
                return Task.CompletedTask;
            });
        }
        show.Click+=(_,_)=>ShowObject(Current);
        TagView.OnRowDoubleClick<Row>(grid,ShowObject);
        inspectOriginal.Click+=(_,_)=>Run(LoadReport);
        inspectDraft.Click+=(_,_)=>Run(LoadReport);
        refresh.Click+=(_,_)=>Run(LoadReport);
        export.Click+=(_,_)=>Run(Export);
        apply.Click+=(_,_)=>Run(Apply);
        Loaded+=(_,_)=>Run(LoadReport);
        Closing+=(_,e)=>e.Cancel=busy;
    }

    async void Run(Func<Task> operation)
    {
        if(busy)return;
        try
        {
            busy=true;IsEnabled=false;
            Require(root==ws.Root,"Proje değişti. Raporu yeniden açın.");
            await operation();
        }
        catch(Exception ex){notice.Text="İşlem tamamlanamadı. "+ex.Message;MessageBox.Show(this,ex.Message,Title,MessageBoxButton.OK,MessageBoxImage.Warning);}
        finally{busy=false;IsEnabled=true;}
    }

    async Task LoadReport()
    {
        summary.Text="Proje ve scriptler denetleniyor…";
        notice.Text="Denetim sırasında proje dosyaları değiştirilmez.";
        JObject data;
        apply.IsEnabled=false;
        var args=new JObject{{"inspect_draft",inspectDraft.IsChecked==true}};
        try{data=await Task.Run(()=>ws.Call("suggest_project_fixes",args));}
        catch(Exception ex)
        {
            report=null;rows.Clear();Display();
            summary.Text="Denetim tamamlanamadı";
            details.Text=ex.Message;
            notice.Text="Proje dosyalarını ve taslağın güncelliğini kontrol edip tekrar denetleyin.";
            return;
        }
        bool conflict=(bool?)data["source_changed"]==true;
        bool hasDraft=(bool)data["has_draft"];
        bool viewingDraft=(bool)data["draft"];
        inspectDraft.IsEnabled=hasDraft;
        inspectDraft.IsChecked=viewingDraft;
        inspectOriginal.IsChecked=!viewingDraft;
        apply.IsEnabled=!conflict&&(!hasDraft||viewingDraft);
        report=data;rows.Clear();
        foreach(var entry in data.Rows("findings"))
            rows.Add(new Row{Data=entry,Target=(string)entry["proposed"]});
        summary.Text=$"{data["project"]}   ·   {data["version"]}   ·   {((bool)data["draft"]?"Taslak Program":"Orijinal Program")}   |   "+
            $"{rows.Count(x=>x.Level=="Hata")} hata    {rows.Count(x=>x.Level=="Uyarı")} uyarı    {rows.Count(x=>x.Level=="Bilgi")} bilgi";
        string previous=page.SelectedIndex>0?(string)page.SelectedItem:null;
        page.ItemsSource=new[]{"Tüm ekranlar"}.Concat(data["screenNames"].Values<string>()).ToArray();
        page.SelectedIndex=previous!=null&&page.Items.Contains(previous)?page.Items.IndexOf(previous):0;
        Display();
        notice.Text=$"{data["screens"]} ekran, {data["controls"]} nesne, {data["tags"].Count()} tag. "+
            ((bool?)data["scriptsOk"]==true?"Derleme başarılı. ":"Derleme doğrulanamadı. ")+"Runtime çalıştırılmadı."+
            (conflict?"\nKaynak proje değişti. Taslakla sürüm farkı olduğu için düzeltmeler uygulanamaz.":hasDraft&&!viewingDraft?"\nDüzeltme uygulamak için Taslak Program’ı seçin.":" Yoksayma yalnız bu rapor için geçerli.");
    }
    void Display()
    {
        var visible=rows.Where(x=>(area.SelectedIndex<=0||x.Category==areas[area.SelectedIndex])&&
            (page.SelectedIndex<=0||x.Screen==(string)page.SelectedItem)&&
            (tagFilter.SelectedIndex<=0||x.BindingState==(string)tagFilter.SelectedItem))
            .Where(x=>filter.SelectedIndex==5?x.Ignored:!x.Ignored&&
            (filter.SelectedIndex==0||x.Level==(string)filter.SelectedItem||filter.SelectedIndex==4&&x.Editable))
            .OrderBy(x=>x.Level=="Hata"?0:x.Level=="Uyarı"?1:2).ToList();
        foreach(var column in grid.Columns.Skip(8))
            column.Visibility=area.SelectedIndex==1?Visibility.Visible:Visibility.Collapsed;
        countLabel.Content=$"{visible.Count} / {rows.Count} bulgu";
        grid.ItemsSource=visible;grid.SelectedIndex=visible.Count==0?-1:0;SelectRow();
    }
    void SelectRow()
    {
        var r=Current;
        show.IsEnabled=r!=null&&r.Screen!="";
        ignore.IsEnabled=r!=null;ignore.Content=r?.Ignored==true?"Geri al":"Yoksay";
        tags.Visibility=r?.Action=="bind"?Visibility.Visible:Visibility.Collapsed;
        details.Text=r==null?"Bu filtrede bulgu yok.":$"{r.BindingState}  {r.Screen}  {r.Name}  {r.Data["type"]}  {r.Data["property"]}\n{r.Reason}\n{r.Data["advice"]}";
        updating=true;
        if(r?.Action=="bind")
        {
            tags.ItemsSource=report["tags"].Where(t=>Project.Fits((string)r.Data["type"],(string)t["type"]))
                .Select(t=>new{Name=(string)t["name"],Title=$"{t["name"]}  ·  {t["type"]}  {t["address"]}"}).ToList();
            tags.SelectedValue=r.Target;
        }
        updating=false;
    }
    async Task Apply()
    {
        var chosen=grid.Items.Cast<Row>().Where(r=>r.Selected&&!r.Ignored).ToList();
        Require(chosen.Count>0,"Düzeltmek istediğiniz satırları işaretleyin.");
        var fixes=new JArray();
        foreach(var r in chosen)
        {
            Require(!string.IsNullOrWhiteSpace(r.Target),r.Name+" için bir tag seçin.");
            var item=new JObject{{"id",r.Id}};
            if(r.Action=="bind")item["tag"]=r.Target;
            fixes.Add(item);
        }
        var args=new JObject{{"fingerprint",report["fingerprint"]},{"fixes",fixes},{"preview",true}};
        notice.Text="Seçim bellekte doğrulanıyor…";
        await Task.Run(()=>ws.Call("apply_project_fixes",args));
        var changes=string.Join("\n",chosen.Select(r=>$"{r.Screen} / {r.Name}   {(r.Current==""?"(boş)":r.Current)} → {r.Target}"));
        notice.Text="Ön kontrol başarılı. Henüz taslağa yazılmadı.";
        var confirm=new Window{Owner=this,Title="Taslak değişiklikleri",Width=610,Height=360,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var body=new DockPanel{Margin=new Thickness(14)};confirm.Content=body;
        var ok=new Button{Content="Onayla ve taslağa ekle",Padding=new Thickness(14,7,14,7),Margin=new Thickness(4)};
        var cancel=new Button{Content="Vazgeç",IsCancel=true,Margin=new Thickness(4),Padding=new Thickness(12,7,12,7)};
        ok.SetResourceReference(StyleProperty,"DialogConfirm");
        cancel.SetResourceReference(StyleProperty,"DialogButton");
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        buttons.Children.Add(cancel);buttons.Children.Add(ok);DockPanel.SetDock(buttons,Dock.Bottom);body.Children.Add(buttons);
        body.Children.Add(new TextBox{Text=$"{chosen.Count} değişiklik. Aktif proje kaydedilmeyecek.\n\n"+changes,
            IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        ok.Click+=(_,_)=>confirm.DialogResult=true;
        if(confirm.ShowDialog()!=true)return;
        args["preview"]=false;
        await Task.Run(()=>ws.Call("apply_project_fixes",args));
        Staged=true;
        inspectDraft.IsChecked=true;
        await LoadReport();
        notice.Text=chosen.Count+" değişiklik taslağa eklendi. Aktif proje kaydedilmedi. Ana pencereden önizleyebilirsiniz.";
    }
    Task Export()
    {
        var dialog=new Microsoft.Win32.SaveFileDialog{Filter="CSV (*.csv)|*.csv",FileName="ProjeDenetimi.csv"};
        if(dialog.ShowDialog(this)==true)
        {
            File.WriteAllText(dialog.FileName,RenderReport(";"),new UTF8Encoding(true));
        }
        return Task.CompletedTask;
    }
}
