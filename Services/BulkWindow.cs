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
    readonly CheckBox exact=new(){Content="Büyük-Küçük Harf Eşleştir"};
    readonly CheckBox writable=new(){Content="Yalnız değiştirilebilir alanlar"};
    readonly ComboBox mode=new(){Width=158,ItemsSource=new[]{"İçinde ara","Tam sözcük","Tam değer","İle başlayan","İle biten"},SelectedIndex=0};
    readonly System.Windows.Controls.Primitives.ToggleButton fieldFilter=new(){Width=175,Content="Tüm alanlar ▾",Padding=new Thickness(6,4,6,4)};
    readonly HashSet<string> selectedFields=new();
    readonly StackPanel fieldList=new();
    readonly TextBox fieldQuery=new(){Padding=new Thickness(5)};
    void UpdateFields()
    {
        fieldFilter.Content=selectedFields.Count switch{
            0=>"Tüm alanlar ▾",1=>selectedFields.First()+" ▾",_=>selectedFields.Count+" alan seçildi ▾"};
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
        panel.Children.Add(new TextBlock{Text="Alanlarda ara",Margin=new Thickness(0,0,0,5)});
        panel.Children.Add(fieldQuery);
        panel.Children.Add(new TextBlock{Text="Seçim boşsa tüm alanlar aranır.",Margin=new Thickness(0,6,0,6),Foreground=Brushes.SlateGray});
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
        ActionButton("Seçimi temizle",ResetFields);
        ActionButton("Tümünü seç",SelectAllFields);
        ActionButton("Tamam",()=>popup.IsOpen=false);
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
        Title="Bul-Değiştir  ·  "+(draft?"Taslak Program":"Orijinal Program");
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
        source.Children.Add(new TextBlock{Text="Alt seçim boşsa tüm proje aranır. Bölüm seçip öğeleri boş bırakırsanız bölümün tamamı aranır.",TextWrapping=TextWrapping.Wrap,MaxWidth=210,Margin=new Thickness(5),Foreground=Brushes.SlateGray});
        source.Children.Add(Bar(Btn("Tüm proje",()=>{foreach(var c in Boxes(branches))c.IsChecked=false;Rebuild();})));
        Step("1   Proje",source);Step("2   Proje ağacı",branches);Step("3   Sayfalar ve öğeler",nodes);
        Put(scope);
        foreach(var b in fields.Select(f=>f.Branch).Distinct()){
            var c=new CheckBox{Content=b,Margin=new Thickness(4)};
            c.Click+=(_,_)=>Rebuild();branches.Children.Add(c);
        }
        Rebuild();
        var search=Btn("Bul",Search,"DialogPrimary");search.IsDefault=true;
        BuildFields();
        Put(Bar("Bul",find,"Yeni değer",replace,search,Btn("Temizle",()=>{
            find.Clear();replace.Clear();mode.SelectedIndex=0;ResetFields();
            exact.IsChecked=writable.IsChecked=false;RefreshFields();find.Focus();
        })));
        Put(Bar("Eşleşme",mode,"Alanlar",fieldFilter,exact,writable));
        apply=Btn("Seçilenleri değiştir",Apply,"DialogConfirm");
        if(conflict||(!draft&&ws.Pending()!=null))
        {
            Title+=conflict?" · Kaynak değişti · Salt okunur":" · Bekleyen taslak var · Salt okunur";
            replace.IsEnabled=apply.IsEnabled=false;
            foreach(var f in fields)f.Set=null;
            writable.IsEnabled=false;
        }
        Put(Bar(Btn("Tümünü seç",()=>Mark(true)),Btn("Hiçbiri",()=>Mark(false)),apply));
        var wise=PreviewEditor.Button(this,ws,root);
        wise.Content="Wise SCADA’da Önizle";
        Put(Bar(Btn("Değişiklikleri Önizle",()=>Review(null),"DialogPrimary"),wise,Btn("Kapat",Close)),Dock.Bottom);
        Put(status,Dock.Bottom);
        var tick=new FrameworkElementFactory(typeof(CheckBox));
        tick.SetBinding(CheckBox.IsCheckedProperty,new Binding("Marked"){Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged});
        tick.SetBinding(IsEnabledProperty,new Binding("Editable"));
        tick.SetValue(HorizontalAlignmentProperty,HorizontalAlignment.Center);
        grid.Columns.Add(new DataGridTemplateColumn{Header="Seç",Width=45,CellTemplate=new DataTemplate{VisualTree=tick}});
        void Col(string title,string key,int width,bool star=false)=>grid.Columns.Add(new DataGridTextColumn{Header=title,Binding=new Binding(key),IsReadOnly=true,
            Width=new DataGridLength(width,star?DataGridLengthUnitType.Star:DataGridLengthUnitType.Pixel)});
        Col("Konum","Location",3,true);Col("Alan","Key",135);Col("Adet","Count",50);
        Col("Bulunan","Before",2,true);Col("Yeni değer","After",2,true);Col("Durum","State",128);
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
        if(nodes.Children.Count==0)nodes.Children.Add(new TextBlock{Text="Bölüm seçildiğinde öğeler listelenir.",Margin=new Thickness(5)});
        RefreshFields();
    }
    void Clear()
    {
        grid.ItemsSource=null;hits.Clear();
        status.Text="Bul ile eşleşmeleri ve önerilen değerleri inceleyin. Yeni değer boşsa seçilen metin silinir.";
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
    static Regex Pattern(string query,int mode,bool matchCase)
    {
        var tr=CultureInfo.GetCultureInfo("tr-TR");
        var literal=new StringBuilder();
        foreach(char ch in query)
        {
            char lower=char.ToLower(ch,tr),upper=char.ToUpper(ch,tr);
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
            status.Text=hits.Count==0?"Eşleşme bulunamadı.":"Önizlemek için değiştirilebilir satır seçin. Tek bir sonucu incelemek için çift tıklayın.";
            return;
        }
        var window=new Window{Owner=this,Title=Applied>0?"Değişiklik raporu":"Değişiklik önizlemesi · Taslağa yazılmaz",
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
        var left=Side("Önce",Brushes.Orange);
        var right=Side(Applied>0?"Taslak":"Önerilen değer",Brushes.MediumSeaGreen);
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
            position.Text=$"Alan {picker.SelectedIndex+1}/{list.Length}  ·  Eşleşme {index+1}/{h.Count}"+
                (h.Field.Set==null?"  ·  Salt okunur":h.Editable&&replace.Text==""?"  ·  Silinecek":"");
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
        Button("‹ Önceki",()=>Step(-1));Button("Sonraki ›",()=>Step(1));bar.Children.Add(position);Button("Kapat",window.Close);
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
        if(find.Text.Length==0){status.Text="Aranacak metni girin.";return;}
        var pattern=lastPattern=Pattern(find.Text,mode.SelectedIndex,exact.IsChecked==true);
        foreach(var f in ScopeFields()){
            if(selectedFields.Count>0&&!selectedFields.Contains(f.Key))continue;
            int index=-1,count=0;
            string next=pattern.Replace(f.Value,m=>{if(count++==0)index=m.Index;return replace.Text;});
            if(count==0)continue;
            hits.Add(new Hit{Field=f,Count=count,Next=next,Before=Snippet(f.Value,index),After=f.Set==null?"—":Snippet(next,index),
                State=f.Set==null?"Salt okunur":next==f.Value?"Aynı":"Önizleme"});
        }
        grid.ItemsSource=hits;
        status.Text=$"{hits.Sum(h=>h.Count)} eşleşme · {hits.Count} alan · {hits.Count(h=>h.Editable)} değiştirilebilir. Satırdaki tüm eşleşmeler birlikte değiştirilir. Tam metin için çift tıklayın.";
        Mark(true);
    }
    JObject Plan(Hit[] changes)=>JObject.FromObject(new{fingerprint=stamp,draft,replacements=changes.Select(h=>new{
        id=h.Field.Id,branch=h.Field.Branch,node=h.Field.Node,name=h.Field.Name,key=h.Field.Key,old=h.Field.Value,value=h.Next})});
    async void Apply()
    {
        var changes=hits.Where(h=>h.Editable&&h.Marked).ToArray();
        if(changes.Length==0){status.Text="Bul ile arayın ve değiştirilecek satırları seçin.";return;}
        if(MessageBox.Show(this,$"{changes.Length} alanda {changes.Sum(h=>h.Count)} eşleşme "+(replace.Text==""?"silinecek.":"değiştirilecek.")+
            " Yalnızca taslağa uygulansın mı?",Title,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        try{
            busy=true;IsEnabled=false;status.Text="Proje ve scriptler doğrulanıyor…";
            var plan=Plan(changes);
            await Task.Run(()=>ws.StageBulk(root,plan,false));
            Applied=changes.Length;
            foreach(var h in hits)h.State=h.Marked?"Değiştirildi":h.Editable?"Atlandı":h.State;
            grid.Items.Refresh();
            status.Text=$"{Applied} alan taslakta değiştirildi. Orijinal proje kaydedilmedi. Sonuçları inceledikten sonra pencereyi kapatın.";
            foreach(UIElement e in ((DockPanel)Content).Children)if(e!=grid&&DockPanel.GetDock(e)!=Dock.Bottom)e.IsEnabled=false;
            grid.Columns[0].Visibility=Visibility.Collapsed;
        }
        catch(Exception ex){status.Text=ex.Message;}
        finally{busy=false;IsEnabled=true;}
    }
    internal void VerifySelection()
    {
        const string example="EKSEN EKSENLER X EKSEN, EKSEN_1 eksen";
        Require(Pattern("EKSEN",0,false).Matches(example).Count==5&&Pattern("EKSEN",1,false).Matches(example).Count==3&&
            Pattern("EKSEN",1,true).Replace(example,"Y")=="Y EKSENLER X Y, EKSEN_1 eksen","Tam sözcük");
        Require(Pattern("ısı",2,false).IsMatch("ISI")&&Pattern("iz",2,false).IsMatch("İZ")&&
            !Pattern("iz",2,false).IsMatch("IZ")&&!Pattern("EKSEN",2,false).IsMatch("X EKSEN")&&
            Pattern("EKSEN",3,false).IsMatch(example)&&Pattern("eksen",4,true).IsMatch(example),"Arama seçenekleri");
        fieldQuery.Text="Text";
        SelectAllFields();
        Require(selectedFields.Count==fieldList.Children.Count&&Boxes(fieldList).All(c=>c.IsChecked==true),"Filtre altında tüm alanlar seçilmeli");
        ResetFields();
        var probes=new[]{"Text","ForeColor","BackColor"}.Select(k=>new Project.SearchField{Branch="Screens",Node="Test",Key=k,Value="probe_field_test"}).ToArray();
        fields.AddRange(probes);
        find.Text="probe_field_test";
        selectedFields.Add("Text");selectedFields.Add("ForeColor");UpdateFields();Search();
        Require(hits.Count==2&&hits.All(h=>selectedFields.Contains(h.Key)),"Çoklu alan filtresi");
        ResetFields();Require(hits.Count==0,"Eski sonuçlar temizlenmeli");
        Search();Require(hits.Count==3,"Tüm alanlar");
        fields.RemoveRange(fields.Count-probes.Length,probes.Length);
        Require(!fields.Any(f=>f.Branch is "Networks" or "Users"),"Ağ ve kullanıcı kayıtları arama kapsamına girmemeli.");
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
                    !keys.Contains("Text")&&!keys.Contains("Kod"),"Cihaza göre tag alanları");
                if(nodeName.Item2.StartsWith("Profinet / "))Require(keys.Contains("Adres"),"Profinet adresi");
                node.IsChecked=false;
            }
            tagsBranch.IsChecked=false;Rebuild();
        }
        var sample=fields.First(f=>f.Branch=="Screens"&&f.Key=="Nesne");
        find.Text=sample.Value;replace.Text="test";Search();
        Require(hits.Any(h=>h.Field==sample),"Proje arama");
        var branch=Boxes(branches).First(c=>(string)c.Content=="Screens");branch.IsChecked=true;Rebuild();
        Boxes(nodes).First(c=>((string,string))c.Tag==("Screens",sample.Node)).IsChecked=true;
        Search();Require(hits.Count>0&&hits.All(h=>h.Field.Branch=="Screens"&&h.Field.Node==sample.Node),"Sayfa seçimi");
        Mark(false);Require(!hits.Any(h=>h.Marked),"Seçimi temizleme");
        branch.IsChecked=false;Rebuild();
        var editable=fields.FirstOrDefault(f=>f.Set!=null&&f.Key=="Text")??fields.FirstOrDefault(f=>f.Key=="Kod");
        if(editable==null)return;
        find.Text=editable.Value.Substring(0,Math.Min(8,editable.Value.Length)).Split('\r','\n')[0];
        if(find.Text.Length==0)return;
        replace.Text="Test123";Search();
        var hit=hits.First(h=>h.Field==editable);
        Require(hit.Marked&&hit.Next!=editable.Value,"Değişiklik önizleme");
        var copy=ws.Working(ws.Disk(),ws.Pending());
        copy.ApplySearch(Plan(new[]{hit}));
        var after=copy.SearchFields();
        Require(after[editable.Id].Value==hit.Next&&after.Where(f=>f.Id!=editable.Id).All(f=>f.Value==fields[f.Id].Value),"Yalnız seçilen alan değişmeli");
        Require(Revision(ws.Working(ws.Disk(),ws.Pending()).Data)==stamp,"Kaynak korunmalı");
    }
}
