using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Threading.Tasks;

namespace WiseScada;

internal sealed class BulkWindow : Window
{
    sealed class Hit
    {
        public Project.SearchField Field;
        public bool Marked {get;set;}
        public bool Editable=>Field.Set!=null&&Next!=Field.Value;
        public string Location=>Field.Branch+" / "+Field.Node+(Field.Name==""?"":" / "+Field.Name);
        public string Key=>Field.Key;
        public int Count {get;set;}
        public string Before {get;set;}
        public string After {get;set;}
        public string Next;
        public string State {get;set;}
    }
    readonly List<Project.SearchField> fields;
    readonly List<Hit> hits=new();
    readonly StackPanel branches=new(),nodes=new();
    readonly TextBox find=new(){Width=220},replace=new(){Width=220};
    readonly CheckBox exact=new(){Content=UiText("Match case")};
    readonly CheckBox writable=new(){Content=UiText("Editable fields only")};
    readonly ComboBox mode=new(){Width=158,ItemsSource=new[]{UiText("Contains"),UiText("Whole word"),UiText("Exact value"),UiText("Starts with"),UiText("Ends with")},SelectedIndex=0};
    readonly System.Windows.Controls.Primitives.ToggleButton fieldFilter=new(){Width=175,Content=UiText("All fields ▾"),Padding=new Thickness(6,4,6,4)};
    readonly HashSet<string> selectedFields=new();
    readonly StackPanel fieldList=new();
    readonly TextBox fieldQuery=new(){Padding=new Thickness(5)};
    void UpdateFields()
    {
        fieldFilter.Content=selectedFields.Count switch{
            0=>UiText("All fields ▾"),1=>selectedFields.First()+" ▾",_=>selectedFields.Count+UiText(" fields selected ▾")};
        Clear();
    }
    void ResetFields()
    {
        foreach(var c in Boxes(fieldList))c.IsChecked=false;
        selectedFields.Clear();fieldQuery.Clear();UpdateFields();
    }
    void SelectAllFields()
    {
        foreach(var c in Boxes(fieldList))
        {
            c.IsChecked=true;
            selectedFields.Add((string)c.Content);
        }
        UpdateFields();
    }
    IEnumerable<Project.SearchField> ScopeFields()
    {
        var groups=Boxes(branches).Where(c=>c.IsChecked==true).Select(c=>(string)c.Content).ToList();
        var subset=Boxes(nodes).Where(c=>c.IsChecked==true).Select(c=>((string,string))c.Tag).ToLookup(x=>x.Item1,x=>x.Item2);
        return fields.Where(f=>(groups.Count==0||groups.Contains(f.Branch))&&
            (!subset.Contains(f.Branch)||subset[f.Branch].Contains(f.Node))&&
            (writable.IsChecked!=true||f.Set!=null));
    }
    void RefreshFields()
    {
        bool all=selectedFields.Count==fieldList.Children.Count&&selectedFields.Count>0;
        fieldQuery.Clear();
        fieldList.Children.Clear();
        var keys=ScopeFields().Select(f=>f.Key).Distinct().OrderBy(k=>k).ToArray();
        selectedFields.IntersectWith(keys);
        if(all)selectedFields.UnionWith(keys);
        foreach(string key in keys){
            var c=new CheckBox{Content=key,IsChecked=selectedFields.Contains(key),Margin=new Thickness(4)};
            c.Click+=(_,_)=>{
                if(c.IsChecked==true)selectedFields.Add(key);else selectedFields.Remove(key);
                UpdateFields();
            };
            fieldList.Children.Add(c);
        }
        UpdateFields();
    }
    void BuildFields()
    {
        var panel=new StackPanel{Width=365,Margin=new Thickness(10)};
        var popup=new System.Windows.Controls.Primitives.Popup{
            PlacementTarget=fieldFilter,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom,
            StaysOpen=false,Child=new Border{Background=Brushes.White,BorderBrush=Brushes.LightSteelBlue,BorderThickness=new Thickness(1),Child=panel}};
        fieldFilter.Checked+=(_,_)=>{popup.IsOpen=true;fieldQuery.Focus();};
        popup.Closed+=(_,_)=>{fieldFilter.IsChecked=false;fieldQuery.Clear();};
        panel.PreviewKeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Escape){popup.IsOpen=false;e.Handled=true;}};
        panel.Children.Add(new TextBlock{Text=UiText("Search fields"),Margin=new Thickness(0,0,0,5)});
        panel.Children.Add(fieldQuery);
        panel.Children.Add(new TextBlock{Text=UiText("An empty selection searches all fields."),Margin=new Thickness(0,6,0,6),Foreground=Brushes.SlateGray});
        fieldQuery.TextChanged+=(_,_)=>{
            foreach(var c in Boxes(fieldList))
                c.Visibility=((string)c.Content).IndexOf(fieldQuery.Text,StringComparison.OrdinalIgnoreCase)>=0?Visibility.Visible:Visibility.Collapsed;
        };
        panel.Children.Add(new ScrollViewer{Content=fieldList,MaxHeight=240,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto});
        var actions=new System.Windows.Controls.Primitives.UniformGrid{Columns=3};
        void ActionButton(string label,Action action){
            var b=new Button{Content=label,Padding=new Thickness(5),Margin=new Thickness(2,7,2,0)};
            b.SetResourceReference(StyleProperty,"DialogButton");b.Click+=(_,_)=>action();actions.Children.Add(b);
        }
        ActionButton(UiText("Clear selection"),ResetFields);
        ActionButton(UiText("Select all"),SelectAllFields);
        ActionButton(UiText("OK"),()=>popup.IsOpen=false);
        panel.Children.Add(actions);
    }
    Regex lastPattern;
    readonly DataGrid grid=new(){AutoGenerateColumns=false,CanUserAddRows=false,CanUserDeleteRows=false,
        HeadersVisibility=DataGridHeadersVisibility.Column,AlternatingRowBackground=Brushes.AliceBlue,RowHeight=31,
        GridLinesVisibility=DataGridGridLinesVisibility.Horizontal,HorizontalGridLinesBrush=Brushes.Gainsboro};
    readonly TextBlock status=new(){Margin=new Thickness(6),TextWrapping=TextWrapping.Wrap,Foreground=Brushes.DarkSlateBlue};
    readonly Workspace ws;
    readonly string root,stamp;
    readonly bool draft;
    readonly Button apply;
    bool busy;
    public int Applied {get;private set;}
    public BulkWindow(Workspace workspace)
    {
        ws=workspace;root=ws.Root;draft=ws.ShowDraft;
        var project=ws.ViewProject(draft,out bool conflict);
        stamp=Revision(project.Data);
        fields=project.SearchFields();
        Title=App.Caption(UiText("Find and replace  ·  ")+(draft?UiText("Draft"):UiText("Original")));
        Width=Math.Min(1180,SystemParameters.WorkArea.Width);Height=Math.Min(760,SystemParameters.WorkArea.Height);
        MinWidth=770;MinHeight=540;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var panel=new DockPanel{Margin=new Thickness(14),Background=Brushes.WhiteSmoke};Content=panel;
        void Put(UIElement e,Dock d=Dock.Top){DockPanel.SetDock(e,d);panel.Children.Add(e);}
        Button Btn(string text,Action action,string style="DialogButton")
        {
            var b=new Button{Content=text,Padding=new Thickness(13,6,13,6)};
            b.SetResourceReference(StyleProperty,style);b.Click+=(_,_)=>action();return b;
        }
        WrapPanel Bar(params object[] controls)
        {
            var bar=new WrapPanel();
            foreach(var o in controls){
                var e=o as FrameworkElement??new TextBlock{Text=o.ToString(),Foreground=Brushes.DarkSlateGray};
                e.Margin=new Thickness(5);e.VerticalAlignment=VerticalAlignment.Center;
                if(e is TextBox t)t.Padding=new Thickness(6,5,6,5);
                bar.Children.Add(e);
            }
            return bar;
        }
        var scope=new Grid{Height=196};
        void Step(string title,FrameworkElement body)
        {
            scope.ColumnDefinitions.Add(new ColumnDefinition());
            var box=new GroupBox{Header=title,Margin=new Thickness(4),Padding=new Thickness(6),Background=Brushes.White,
                Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto}};
            Grid.SetColumn(box,scope.Children.Count);scope.Children.Add(box);
        }
        var source=new StackPanel();
        source.Children.Add(new RadioButton{Content=System.IO.Path.GetFileName(root),IsChecked=true,FontWeight=FontWeights.Bold,Margin=new Thickness(5)});
        source.Children.Add(new TextBlock{Text=UiText("Leave the selection empty to search the entire project. Select a section without items to search that section."),TextWrapping=TextWrapping.Wrap,MaxWidth=210,Margin=new Thickness(5),Foreground=Brushes.SlateGray});
        source.Children.Add(Bar(Btn(UiText("Entire project"),()=>{foreach(var c in Boxes(branches))c.IsChecked=false;Rebuild();})));
        Step(UiText("1   Project"),source);Step(UiText("2   Project tree"),branches);Step(UiText("3   Pages and items"),nodes);
        Put(scope);
        foreach(var b in fields.Select(f=>f.Branch).Distinct()){
            var c=new CheckBox{Content=b,Margin=new Thickness(4)};
            c.Click+=(_,_)=>Rebuild();branches.Children.Add(c);
        }
        Rebuild();
        var search=Btn(UiText("Find"),Search,"DialogPrimary");search.IsDefault=true;
        BuildFields();
        Put(Bar(UiText("Find"),find,UiText("New value"),replace,search,Btn(UiText("Clear"),()=>{
            find.Clear();replace.Clear();mode.SelectedIndex=0;ResetFields();
            exact.IsChecked=writable.IsChecked=false;RefreshFields();find.Focus();
        })));
        Put(Bar(UiText("Match"),mode,UiText("Fields"),fieldFilter,exact,writable));
        apply=Btn(UiText("Replace selected"),Apply,"DialogConfirm");
        if(conflict||(!draft&&ws.Pending()!=null))
        {
            Title+=conflict?UiText(" · Source changed · Read only"):UiText(" · Draft pending · Read only");
            replace.IsEnabled=apply.IsEnabled=false;
            foreach(var f in fields)f.Set=null;
            writable.IsEnabled=false;
        }
        Put(Bar(Btn(UiText("Select all"),()=>Mark(true)),Btn(UiText("None"),()=>Mark(false)),apply));
        var wise=PreviewEditor.Button(this,ws,root);
        wise.Content=UiText("Preview in Wise SCADA");
        Put(Bar(Btn(UiText("Preview changes"),()=>Review(null),"DialogPrimary"),wise,Btn(UiText("Close"),Close)),Dock.Bottom);
        Put(status,Dock.Bottom);
        var tick=new FrameworkElementFactory(typeof(CheckBox));
        tick.SetBinding(CheckBox.IsCheckedProperty,new Binding("Marked"){Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged});
        tick.SetBinding(IsEnabledProperty,new Binding("Editable"));
        tick.SetValue(HorizontalAlignmentProperty,HorizontalAlignment.Center);
        grid.Columns.Add(new DataGridTemplateColumn{Header=UiText("Select"),Width=45,CellTemplate=new DataTemplate{VisualTree=tick}});
        void Col(string title,string key,int width,bool star=false)=>grid.Columns.Add(new DataGridTextColumn{Header=title,Binding=new Binding(key),IsReadOnly=true,
            Width=new DataGridLength(width,star?DataGridLengthUnitType.Star:DataGridLengthUnitType.Pixel)});
        Col(UiText("Position"),"Location",3,true);Col(UiText("Field"),"Key",135);Col(UiText("Count"),"Count",50);
        Col(UiText("Found"),"Before",2,true);Col(UiText("New value"),"After",2,true);Col(UiText("Status"),"State",128);
        TagView.OnRowDoubleClick<Hit>(grid,Review);
        mode.SelectionChanged+=(_,_)=>Clear();
        writable.Click+=(_,_)=>RefreshFields();
        Put(grid);
        find.TextChanged+=(_,_)=>Clear();replace.TextChanged+=(_,_)=>Clear();
        exact.Click+=(_,_)=>Clear();
        Closing+=(_,e)=>{if(busy)e.Cancel=true;};
        Loaded+=(_,_)=>find.Focus();Clear();
    }
    static IEnumerable<CheckBox> Boxes(StackPanel panel)=>panel.Children.OfType<CheckBox>();
    void Rebuild()
    {
        var prior=Boxes(nodes).Where(c=>c.IsChecked==true).Select(c=>c.Tag).ToList();
        nodes.Children.Clear();
        foreach(var b in Boxes(branches).Where(c=>c.IsChecked==true).Select(c=>(string)c.Content)){
            foreach(var n in fields.Where(f=>f.Branch==b).Select(f=>f.Node).Distinct()){
                var c=new CheckBox{Content=b+" / "+n,Tag=(b,n),IsChecked=prior.Contains((b,n)),Margin=new Thickness(4)};
                c.Click+=(_,_)=>RefreshFields();nodes.Children.Add(c);
            }
        }
        if(nodes.Children.Count==0)nodes.Children.Add(new TextBlock{Text=UiText("Select a section to list its items."),Margin=new Thickness(5)});
        RefreshFields();
    }
    void Clear()
    {
        grid.ItemsSource=null;hits.Clear();
        status.Text=UiText("Use Find to review matches and proposed values. Leave the replacement empty to remove the matched text.");
    }
    void Mark(bool value)
    {
        foreach(var h in hits)h.Marked=value&&h.Editable;
        grid.Items.Refresh();
    }
    static string Snippet(string value,int index)
    {
        int start=Math.Max(0,index-24),length=Math.Min(120,value.Length-start);
        return (start>0?"…":"")+value.Substring(start,length).Replace("\r"," ").Replace("\n"," ")+(start+length<value.Length?"…":"");
    }
    static Regex Pattern(string query,int mode,bool matchCase,bool turkish=false)
    {
        var culture=turkish?CultureInfo.GetCultureInfo("tr-TR"):CultureInfo.InvariantCulture;
        var literal=new StringBuilder();
        foreach(char ch in query)
        {
            char lower=char.ToLower(ch,culture),upper=char.ToUpper(ch,culture);
            if(!matchCase&&lower!=upper)literal.Append('[').Append(lower).Append(upper).Append(']');
            else literal.Append(Regex.Escape(ch.ToString()));
        }
        string expression=mode switch{
            1=>@"(?<![\w\p{M}])"+literal+@"(?![\w\p{M}])",
            2=>@"\A"+literal+@"\z",3=>@"\A"+literal,4=>literal+@"\z",_=>literal.ToString()};
        return new Regex(expression,RegexOptions.CultureInvariant);
    }
    void Review(Hit single)
    {
        if(hits.Count==0&&Applied==0)Search();
        var list=single==null?hits.Where(h=>h.Marked&&h.Editable).ToArray():new[]{single};
        if(list.Length==0){
            status.Text=hits.Count==0?UiText("No matches found."):UiText("Select editable rows to preview. Double-click to inspect a single result.");
            return;
        }
        var window=new Window{Owner=this,Title=App.Caption(Applied>0?UiText("Change report"):UiText("Preview changes · Draft unchanged")),
            Width=Math.Min(990,SystemParameters.WorkArea.Width),Height=Math.Min(600,SystemParameters.WorkArea.Height),
            WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var panel=new DockPanel{Margin=new Thickness(12)};
        window.Content=panel;
        var picker=new ComboBox{ItemsSource=list.Select(h=>h.Location+"  ·  "+h.Key+"  ("+h.Count+")").ToArray(),
            MaxDropDownHeight=290,Margin=new Thickness(4),Padding=new Thickness(6)};
        DockPanel.SetDock(picker,Dock.Top);panel.Children.Add(picker);
        var bar=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(4)};
        DockPanel.SetDock(bar,Dock.Bottom);panel.Children.Add(bar);
        var position=new TextBlock{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(10)};
        var columns=new System.Windows.Controls.Primitives.UniformGrid{Rows=1};panel.Children.Add(columns);
        TextBox Side(string name,Brush color){
            var text=new TextBox{IsReadOnly=true,IsInactiveSelectionHighlightEnabled=true,SelectionBrush=color,
                SelectionOpacity=0.55,TextWrapping=TextWrapping.Wrap,Padding=new Thickness(8),VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            columns.Children.Add(new GroupBox{Header=name,Content=text,Margin=new Thickness(4)});return text;
        }
        var left=Side(UiText("Before"),Brushes.Orange);
        var right=Side(Applied>0?UiText("Draft"):UiText("Proposed value"),Brushes.MediumSeaGreen);
        int index=0;
        MatchCollection matches=null;
        void Highlight(){
            var h=list[picker.SelectedIndex];
            var m=matches[index];
            void Select(TextBox box,int start,int size){
                box.Select(start,size);
                box.UpdateLayout();
                int line=box.GetLineIndexFromCharacterIndex(Math.Min(start,box.Text.Length));
                if(line>=0)box.ScrollToLine(Math.Max(0,line-2));
            }
            Select(left,m.Index,m.Length);
            Select(right,h.Editable?m.Index+index*(replace.Text.Length-m.Length):m.Index,h.Editable?replace.Text.Length:m.Length);
            position.Text=UiText("Field {0}/{1}  ·  Match {2}/{3}", picker.SelectedIndex+1, list.Length, index+1, h.Count)+
                (h.Field.Set==null?UiText("  ·  Read only"):h.Editable&&replace.Text==""?UiText("  ·  To delete"):"");
        }
        void Step(int delta){
            if(index+delta>=0&&index+delta<matches.Count){index+=delta;Highlight();return;}
            int next=(picker.SelectedIndex+delta+list.Length)%list.Length;
            picker.SelectedIndex=next;
            index=delta>0?0:matches.Count-1;Highlight();
        }
        void Button(string label,Action click){
            var b=new Button{Content=label,Margin=new Thickness(3),Padding=new Thickness(10,5,10,5)};
            b.SetResourceReference(StyleProperty,"DialogButton");b.Click+=(_,_)=>click();bar.Children.Add(b);
        }
        Button(UiText("‹ Previous"),()=>Step(-1));Button(UiText("Next ›"),()=>Step(1));bar.Children.Add(position);Button(UiText("Close"),window.Close);
        picker.SelectionChanged+=(_,_)=>{
            var h=list[picker.SelectedIndex];index=0;
            left.Text=h.Field.Value;right.Text=h.Editable?h.Next:h.Field.Value;
            matches=lastPattern.Matches(h.Field.Value);Highlight();
        };
        window.Loaded+=(_,_)=>picker.SelectedIndex=0;
        window.ShowDialog();
    }
    void Search()
    {
        Clear();
        if(find.Text.Length==0){status.Text=UiText("Enter search text.");return;}
        var pattern=lastPattern=Pattern(find.Text,mode.SelectedIndex,exact.IsChecked==true,Turkish);
        foreach(var f in ScopeFields()){
            if(selectedFields.Count>0&&!selectedFields.Contains(f.Key))continue;
            int index=-1,count=0;
            string next=pattern.Replace(f.Value,m=>{if(count++==0)index=m.Index;return replace.Text;});
            if(count==0)continue;
            hits.Add(new Hit{Field=f,Count=count,Next=next,Before=Snippet(f.Value,index),After=f.Set==null?"—":Snippet(next,index),
                State=f.Set==null?UiText("Read only"):next==f.Value?UiText("Same"):UiText("Preview")});
        }
        grid.ItemsSource=hits;
        status.Text=UiText("{0} matches · {1} fields · {2} editable. All matches in a row change together. Double-click for full text.", hits.Sum(h=>h.Count), hits.Count, hits.Count(h=>h.Editable));
        Mark(true);
    }
    JObject Plan(Hit[] changes)=>JObject.FromObject(new{fingerprint=stamp,draft,replacements=changes.Select(h=>new{
        id=h.Field.Id,branch=h.Field.Branch,node=h.Field.Node,name=h.Field.Name,key=h.Field.Key,old=h.Field.Value,value=h.Next})});
    async void Apply()
    {
        var changes=hits.Where(h=>h.Editable&&h.Marked).ToArray();
        if(changes.Length==0){status.Text=UiText("Use Find and select rows to change.");return;}
        if(AppDialog.Show(this,UiText("{1} matches in {0} fields ", changes.Length, changes.Sum(h=>h.Count))+(replace.Text==""?UiText("will be removed."):UiText("will be replaced."))+
            UiText(" Apply to the draft only?"),Title,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        try{
            busy=true;IsEnabled=false;status.Text=UiText("Validating project and scripts…");
            var plan=Plan(changes);
            await Task.Run(()=>ws.StageBulk(root,plan,false));
            Applied=changes.Length;
            foreach(var h in hits)h.State=h.Marked?UiText("Changed"):h.Editable?UiText("Skipped"):h.State;
            grid.Items.Refresh();
            status.Text=UiText("Updated {0} fields in the draft. The original is unchanged. Review results before closing.", Applied);
            foreach(UIElement e in ((DockPanel)Content).Children)if(e!=grid&&DockPanel.GetDock(e)!=Dock.Bottom)e.IsEnabled=false;
            grid.Columns[0].Visibility=Visibility.Collapsed;
        }
        catch(Exception ex){status.Text=ex.Message;}
        finally{busy=false;IsEnabled=true;}
    }
    internal void VerifySelection()
    {
        const string example="AXIS AXISLIST X AXIS, AXIS_1 axis";
        Require(Pattern("AXIS",0,false).Matches(example).Count==5&&Pattern("AXIS",1,false).Matches(example).Count==3&&
            Pattern("AXIS",1,true).Replace(example,"Y")=="Y AXISLIST X Y, AXIS_1 axis",UiText("Whole word"));
        Require(Pattern("input",2,false).IsMatch("INPUT")&&Pattern("ısı",2,false,true).IsMatch("ISI")&&Pattern("iz",2,false,true).IsMatch("İZ")&&
            !Pattern("iz",2,false,true).IsMatch("IZ")&&!Pattern("AXIS",2,false).IsMatch("X AXIS")&&
            Pattern("AXIS",3,false).IsMatch(example)&&Pattern("axis",4,true).IsMatch(example),UiText("Search options"));
        fieldQuery.Text="Text";
        SelectAllFields();
        Require(selectedFields.Count==fieldList.Children.Count&&Boxes(fieldList).All(c=>c.IsChecked==true),UiText("Select all filtered fields"));
        ResetFields();
        var probes=new[]{"Text","ForeColor","BackColor"}.Select(k=>new Project.SearchField{Branch="Screens",Node="Test",Key=k,Value="probe_field_test"}).ToArray();
        fields.AddRange(probes);
        find.Text="probe_field_test";
        selectedFields.Add("Text");selectedFields.Add("ForeColor");UpdateFields();Search();
        Require(hits.Count==2&&hits.All(h=>selectedFields.Contains(h.Key)),UiText("Multiple field filter"));
        ResetFields();Require(hits.Count==0,UiText("Clear stale results"));
        Search();Require(hits.Count==3,UiText("All fields"));
        fields.RemoveRange(fields.Count-probes.Length,probes.Length);
        Require(!fields.Any(f=>f.Branch is "Networks" or "Users"),UiText("Exclude networks and users from search."));
        var tagsBranch=Boxes(branches).FirstOrDefault(c=>(string)c.Content=="Tags");
        if(tagsBranch!=null)
        {
            tagsBranch.IsChecked=true;Rebuild();
            foreach(var node in Boxes(nodes)){
                node.IsChecked=true;RefreshFields();
                var keys=Boxes(fieldList).Select(c=>(string)c.Content).ToArray();
                var nodeName=((string,string))node.Tag;
                var expected=fields.Where(f=>f.Branch=="Tags"&&f.Node==nodeName.Item2).Select(f=>f.Key).ToHashSet();
                Require(expected.SetEquals(keys)&&new[]{"Symbol","Length","Value"}.All(keys.Contains)&&
                    !keys.Contains("Text")&&!keys.Contains(UiText("Code")),UiText("Tag fields by device"));
                if(nodeName.Item2.StartsWith("Profinet / "))Require(keys.Contains(UiText("Address")),UiText("Profinet address"));
                node.IsChecked=false;
            }
            tagsBranch.IsChecked=false;Rebuild();
        }
        var sample=fields.First(f=>f.Branch=="Screens"&&f.Key==UiText("Control"));
        find.Text=sample.Value;replace.Text="test";Search();
        Require(hits.Any(h=>h.Field==sample),UiText("Project search"));
        var branch=Boxes(branches).First(c=>(string)c.Content=="Screens");branch.IsChecked=true;Rebuild();
        Boxes(nodes).First(c=>((string,string))c.Tag==("Screens",sample.Node)).IsChecked=true;
        Search();Require(hits.Count>0&&hits.All(h=>h.Field.Branch=="Screens"&&h.Field.Node==sample.Node),UiText("Page selection"));
        Mark(false);Require(!hits.Any(h=>h.Marked),UiText("Clear selection"));
        branch.IsChecked=false;Rebuild();
        var editable=fields.FirstOrDefault(f=>f.Set!=null&&f.Key=="Text")??fields.FirstOrDefault(f=>f.Key==UiText("Code"));
        if(editable==null)return;
        find.Text=editable.Value.Substring(0,Math.Min(8,editable.Value.Length)).Split('\r','\n')[0];
        if(find.Text.Length==0)return;
        replace.Text="Test123";Search();
        var hit=hits.First(h=>h.Field==editable);
        Require(hit.Marked&&hit.Next!=editable.Value,UiText("Preview changes"));
        var copy=ws.Working(ws.Disk(),ws.Pending());
        copy.ApplySearch(Plan(new[]{hit}));
        var after=copy.SearchFields();
        Require(after[editable.Id].Value==hit.Next&&after.Where(f=>f.Id!=editable.Id).All(f=>f.Value==fields[f.Id].Value),UiText("Only the selected field should change"));
        Require(Revision(ws.Working(ws.Disk(),ws.Pending()).Data)==stamp,UiText("Preserve the source"));
    }
}
