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
        public string Level=>(string)Data["severity"] switch{"error"=>UiText("Error"),"warning"=>UiText("Warning"),_=>UiText("Info")};
        public Brush Ink=>Level==UiText("Error")?Brushes.Firebrick:Level==UiText("Warning")?Brushes.DarkGoldenrod:Brushes.SteelBlue;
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
    readonly ComboBox filter=new(){MinWidth=140,ItemsSource=new[]{UiText("All"),UiText("Error"),UiText("Warning"),UiText("Info"),UiText("Repairable"),UiText("Ignored")},SelectedIndex=0};
    readonly ComboBox tags=new(){Width=310,IsTextSearchEnabled=true,DisplayMemberPath="Title",SelectedValuePath="Name"};
    readonly Button apply=new(){Content=UiText("Apply selected to draft")};
    readonly Button show=new(){Content=UiText("Show in designer"),ToolTip=UiText("Double-click a row to open the control.")};
    readonly Button ignore=new(){Content=UiText("Ignore")};
    readonly List<Row> rows=new();
    readonly RadioButton inspectOriginal=new(){Content=UiText("Original"),GroupName="AuditSource",IsChecked=true};
    readonly RadioButton inspectDraft=new(){Content=UiText("Draft"),GroupName="AuditSource"};
    JObject report;
    bool busy,updating;
    public bool Staged {get;private set;}
    Row Current=>grid.SelectedItem as Row;

    public RepairWindow(Workspace workspace)
    {
        ws=workspace;root=ws.Root;
        if(ws.PanelDraft==true)inspectDraft.IsChecked=true;
        Title=App.Caption(UiText("Project and tag audit"));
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
        var refresh=new Button{Content=UiText("Run audit again")};
        var export=new Button{Content=UiText("CSV for Excel")};
        foreach(var button in new[]{refresh,export,ignore})button.SetResourceReference(StyleProperty,"DialogButton");
        show.SetResourceReference(StyleProperty,"DialogPrimary");
        apply.SetResourceReference(StyleProperty,"DialogConfirm");
        Docked(new Border{Child=summary,Background=new SolidColorBrush(Color.FromRgb(24,48,76))},Dock.Top);
        var copy=new Button{Content=UiText("Copy")};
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
        grid.Columns.Add(new DataGridTemplateColumn{Header=UiText("Select"),Width=42,CellTemplate=new DataTemplate{VisualTree=box}});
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
        Column(UiText("Status"),"Level",74);Column(UiText("Field"),"Category",84);Column(UiText("Screen"),"Screen",120);
        Column(UiText("Control"),"Name",135);Column(UiText("Finding"),"Reason",0);Column(UiText("Current"),"Current",125);Column(UiText("Suggestion"),"Target",175);
        Column(UiText("Tag status"),"BindingState",145);Column(UiText("Type"),"Kind",110);Column(UiText("Property"),"Property",160);
        grid.Columns.First(c=>c.Header.ToString()==UiText("Finding")).MinWidth=225;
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
            Require(root==ws.Root,UiText("Project changed. Reopen the report."));
            await operation();
        }
        catch(Exception ex){notice.Text=UiText("Operation failed. ")+ex.Message;AppDialog.Show(this,ex.Message,Title,MessageBoxButton.OK,MessageBoxImage.Warning);}
        finally{busy=false;IsEnabled=true;}
    }

    async Task LoadReport()
    {
        summary.Text=UiText("Checking project and scripts…");
        notice.Text=UiText("Project files remain unchanged during the audit.");
        JObject data;
        apply.IsEnabled=false;
        var args=new JObject{{"inspect_draft",inspectDraft.IsChecked==true}};
        try{data=await Task.Run(()=>ws.Call("suggest_project_fixes",args));}
        catch(Exception ex)
        {
            report=null;rows.Clear();Display();
            summary.Text=UiText("Audit failed");
            details.Text=ex.Message;
            notice.Text=UiText("Check project files and draft freshness, then retry.");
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
        summary.Text=$"{data["project"]}   ·   {data["version"]}   ·   {((bool)data["draft"]?UiText("Draft"):UiText("Original"))}   |   "+
            UiText("{0} errors    {1} warnings    {2} notes",rows.Count(x=>x.Level==UiText("Error")),rows.Count(x=>x.Level==UiText("Warning")),rows.Count(x=>x.Level==UiText("Info")));
        notice.Text=UiText("{0} screens, {1} controls, {2} tags. ",data["screens"],data["controls"],data["tags"].Count())+
            ((bool?)data["scriptsOk"]==true?UiText("Compilation succeeded. "):UiText("Cannot verify compilation. "))+UiText("Runtime was not launched.")+
            (conflict?UiText("\nThe source changed. Resolve the draft conflict before applying fixes."):hasDraft&&!viewingDraft?UiText("\nSelect Draft to apply fixes."):UiText(" Ignored findings apply to this report only."));
    }
    void Display()
    {
        var visible=rows.Where(x=>(area.SelectedIndex<=0||x.Category==areas[area.SelectedIndex])&&
            (page.SelectedIndex<=0||x.Screen==(string)page.SelectedItem)&&
            (tagFilter.SelectedIndex<=0||x.BindingState==(string)tagFilter.SelectedItem))
            .Where(x=>filter.SelectedIndex==5?x.Ignored:!x.Ignored&&
            (filter.SelectedIndex==0||x.Level==(string)filter.SelectedItem||filter.SelectedIndex==4&&x.Editable))
            .OrderBy(x=>x.Level==UiText("Error")?0:x.Level==UiText("Warning")?1:2).ToList();
        foreach(var column in grid.Columns.Skip(8))
            column.Visibility=area.SelectedIndex==1?Visibility.Visible:Visibility.Collapsed;
        countLabel.Content=UiText("{0} / {1} findings", visible.Count, rows.Count);
        grid.ItemsSource=visible;grid.SelectedIndex=visible.Count==0?-1:0;SelectRow();
    }
    void SelectRow()
    {
        var r=Current;
        show.IsEnabled=r!=null&&r.Screen!="";
        ignore.IsEnabled=r!=null;ignore.Content=r?.Ignored==true?UiText("Undo"):UiText("Ignore");
        tags.Visibility=r?.Action=="bind"?Visibility.Visible:Visibility.Collapsed;
        details.Text=r==null?UiText("No findings match the filter."):$"{r.BindingState}  {r.Screen}  {r.Name}  {r.Data["type"]}  {r.Data["property"]}\n{r.Reason}\n{r.Data["advice"]}";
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
        Require(chosen.Count>0,UiText("Select the rows to repair."));
        var fixes=new JArray();
        foreach(var r in chosen)
        {
            Require(!string.IsNullOrWhiteSpace(r.Target),r.Name+UiText(" requires a tag."));
            var item=new JObject{{"id",r.Id}};
            if(r.Action=="bind")item["tag"]=r.Target;
            fixes.Add(item);
        }
        var args=new JObject{{"fingerprint",report["fingerprint"]},{"fixes",fixes},{"preview",true}};
        notice.Text=UiText("Validating selection in memory…");
        await Task.Run(()=>ws.Call("apply_project_fixes",args));
        var changes=string.Join("\n",chosen.Select(r=>$"{r.Screen} / {r.Name}   {(r.Current==""?UiText("(empty)"):r.Current)} → {r.Target}"));
        notice.Text=UiText("Preflight passed. No draft changes yet.");
        var confirm=new Window{Owner=this,Title=App.Caption(UiText("Draft changes")),Width=610,Height=360,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var body=new DockPanel{Margin=new Thickness(14)};confirm.Content=body;
        var ok=new Button{Content=UiText("Confirm and add to draft"),Padding=new Thickness(14,7,14,7),Margin=new Thickness(4)};
        var cancel=new Button{Content=UiText("Cancel"),IsCancel=true,Margin=new Thickness(4),Padding=new Thickness(12,7,12,7)};
        ok.SetResourceReference(StyleProperty,"DialogConfirm");
        cancel.SetResourceReference(StyleProperty,"DialogButton");
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        buttons.Children.Add(cancel);buttons.Children.Add(ok);DockPanel.SetDock(buttons,Dock.Bottom);body.Children.Add(buttons);
        body.Children.Add(new TextBox{Text=UiText("{0} changes. The active project will not be saved.\n\n", chosen.Count)+changes,
            IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        ok.Click+=(_,_)=>confirm.DialogResult=true;
        if(confirm.ShowDialog()!=true)return;
        args["preview"]=false;
        await Task.Run(()=>ws.Call("apply_project_fixes",args));
        Staged=true;
        inspectDraft.IsChecked=true;
        await LoadReport();
        notice.Text=chosen.Count+UiText(" changes added to the draft. The active project is unchanged. Preview from the main panel.");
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
