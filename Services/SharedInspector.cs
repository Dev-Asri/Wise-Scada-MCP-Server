using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Threading.Tasks;

namespace WiseScada;

internal sealed partial class TagView
{
    ScrollViewer inspector;
    bool editing;
    static string FormatProperty(JToken value)
    {
        if(value==null||value.Type==JTokenType.Null)return "";
        if(value.Type==JTokenType.Boolean)return (bool)value?"Evet":"Hayır";
        if(value is JObject obj&&obj["binary_bytes"]!=null)return "İkili özellik";
        if(value is JArray array)return string.Join(", ",array.Values<string>());
        return value is JValue v?Convert.ToString(v.Value,Inv):value.ToString(Formatting.None);
    }
    static IEnumerable<string> SharedFields(IEnumerable<JToken> items)
    {
        var kinds=items.Select(t=>(string)t["type"]).Distinct().ToList();
        return Project.BulkFields.Keys.Where(f=>kinds.All(kind=>Project.Accepts(f,kind)));
    }
    static string[] CommonValues(IEnumerable<JToken> items,string field)=>
        items.Select(x=>FormatProperty(Project.BulkValue(x["properties"],field))).Distinct().Take(2).ToArray();

    FrameworkElement SharedPanel()
    {
        var list=new StackPanel{Margin=new Thickness(10,0,10,12)};
        void Paragraph(string text,bool heading=false)
        {
            list.Children.Add(new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(2,6,2,5),
                FontSize=heading?14:12,FontWeight=heading?FontWeights.SemiBold:FontWeights.Normal,
                Foreground=heading?Brushes.DarkSlateBlue:Brushes.SlateGray});
        }
        void Row(string title,FrameworkElement value)
        {
            var line=new DockPanel{Margin=new Thickness(0,2,0,2)};
            var text=new TextBlock{Text=title,Width=111,TextWrapping=TextWrapping.Wrap,
                VerticalAlignment=VerticalAlignment.Center,Foreground=Brushes.DarkSlateGray,Margin=new Thickness(2,0,4,0)};
            line.Children.Add(text);line.Children.Add(value);list.Children.Add(line);
        }
        Paragraph($"Ortak özellikler · {selection.Count} nesne",true);
        Paragraph(string.Join("   ·   ",selection.GroupBy(t=>(string)t["type"]).Select(g=>g.Key+" × "+g.Count())));
        bool pending=original.IsChecked==true&&draft.IsEnabled;
        if(pending)
        {
            Paragraph("Bekleyen taslağı değiştirmek için seçimi taslakta açın.");
            var switcher=new Button{Content="Seçimi taslakta aç",Padding=new Thickness(8)};
            switcher.SetResourceReference(StyleProperty,"DialogPrimary");
            switcher.Click+=(_,_)=>RestoreDraftSelection();
            list.Children.Add(switcher);
        }
        else if(draftConflict)Paragraph(ConflictText);
        if(!pending)Paragraph("Karışık alanlarda bir değer seçin veya yazın. Enter veya ✓ ile tümüne uygulayın. Sabit listeler seçiminizle uygulanır.");
        if(selection.Select(x=>(string)x["screen"]).Distinct().Count()>1)
            Paragraph("Seçim birden fazla ekran içeriyor.");
        foreach(string key in SharedFields(selection))
        {
            if(HasPicker(key))
            {
                Row(Project.BulkFields[key],StyleButton(key,selection,pending));
                continue;
            }
            var values=CommonValues(selection,key);
            bool mixed=values.Length>1;
            string value=mixed?"":values[0];
            bool flag=key is "Enabled" or "Visible" or "ReadOnly" or "FontBold" or "AutoSize";
            if(flag||key is "Tag" or "TextAlign" or "BorderStyle")
            {
                var combo=new ComboBox{MinHeight=28,Padding=new Thickness(4),IsEnabled=!pending,MaxDropDownHeight=270};
                string initial=mixed?"Karışık":value==""?"Kayıt yok":value;
                combo.Items.Add(initial);
                if(flag)
                {
                    foreach(string option in new[]{"Evet","Hayır"})if(option!=initial)combo.Items.Add(option);
                }
                else if(key is "TextAlign" or "BorderStyle")
                {
                    bool horizontal=selection.Any(x=>(string)x["type"] is "TextBox" or "NumericUpDown");
                    foreach(string option in Project.Choices(key,horizontal))if(option!=initial)combo.Items.Add(option);
                }
                else
                {
                    var types=selection.Select(t=>(string)t["type"]).Distinct().ToList();
                    foreach(var tag in tagIndex.OrderBy(x=>x.Key))
                        if(tag.Key!=initial&&types.All(type=>Project.Fits(type,(string)tag.Value["type"])))combo.Items.Add(tag.Key);
                }
                combo.SelectedIndex=0;
                combo.SelectionChanged+=(_,_)=>{
                    if(combo.SelectedIndex<=0||editing)return;
                    string next=(string)combo.SelectedItem;
                    combo.SelectedIndex=0;
                    CommitField(key,flag?(next=="Evet").ToString():next);
                };
                Row(Project.BulkFields[key],combo);
            }
            else
            {
                var box=new DockPanel{IsEnabled=!pending};
                var ok=new Button{Content="✓",MinWidth=27,Margin=new Thickness(3,0,0,0),IsEnabled=false};
                ok.SetResourceReference(StyleProperty,"DialogButton");
                DockPanel.SetDock(ok,Dock.Right);box.Children.Add(ok);
                var group=new Grid();
                var hint=new TextBlock{Text=mixed?"Karışık":"Kayıt yok",FontStyle=FontStyles.Italic,Foreground=Brushes.SlateGray,
                    Margin=new Thickness(7,0,0,0),VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false,
                    Visibility=value==""?Visibility.Visible:Visibility.Collapsed};
                void Changed(string text)
                {
                    ok.IsEnabled=mixed||text!=value;
                    hint.Visibility=Visibility.Collapsed;
                }
                if(mixed)
                {
                    var existing=selection.Select(x=>FormatProperty(Project.BulkValue(x["properties"],key)))
                        .Where(x=>x.Length>0).Distinct().ToArray();
                    var choices=new ComboBox{IsEditable=true,IsTextSearchEnabled=false,ItemsSource=existing,
                        MaxDropDownHeight=230,MinHeight=28,VerticalContentAlignment=VerticalAlignment.Center};
                    group.Children.Add(choices);
                    choices.AddHandler(TextBox.TextChangedEvent,new TextChangedEventHandler((_,_)=>Changed(choices.Text)));
                    choices.SelectionChanged+=(_,_)=>Changed(choices.Text);
                    choices.PreviewKeyDown+=(_,e)=>{
                        if(e.Key==Key.Enter&&!choices.IsDropDownOpen&&ok.IsEnabled){e.Handled=true;CommitField(key,choices.Text);}
                    };
                    ok.Click+=(_,_)=>CommitField(key,choices.Text);
                }
                else
                {
                    var edit=new TextBox{Text=value,MinHeight=28,VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(4,2,4,2)};
                    group.Children.Add(edit);
                    edit.TextChanged+=(_,_)=>Changed(edit.Text);
                    edit.KeyDown+=(_,e)=>{if(e.Key==Key.Enter&&ok.IsEnabled){e.Handled=true;CommitField(key,edit.Text);}};
                    ok.Click+=(_,_)=>CommitField(key,edit.Text);
                }
                group.Children.Add(hint);box.Children.Add(group);
                Row(Project.BulkFields[key],box);
            }
        }
        Paragraph("Tasarım değerleri gösterilir. Scriptler ve koşullar Runtime’da farklı değerler belirleyebilir.");
        var shown=new HashSet<string>(SharedFields(selection)){"Location","Size","Font","WiseProperties_Tag","symbol"};
        var common=((JObject)selection.First()["properties"]).Properties().Select(p=>p.Name)
            .Where(k=>!shown.Contains(k)&&selection.All(x=>x["properties"][k]!=null)).ToList();
        if(selection.All(x=>x["properties"]["symbol"]!=null))common.Add("symbol");
        if(common.Count>0)Paragraph("Diğer ortak bilgiler",true);
        foreach(string key in common)
        {
            var values=selection.Select(x=>key=="symbol"?(string)x["properties"]["symbol"]["symbol_id"]:
                (string)x["rules"][key]??FormatProperty(x["properties"][key])).Distinct().Take(2).ToArray();
            Row(key,new TextBlock{Text=values.Length>1?"Karışık":values[0],Foreground=Brushes.SlateGray,TextWrapping=TextWrapping.Wrap,MaxHeight=60});
        }
        return list;
    }
    void RestoreDraftSelection()
    {
        double offset=inspector?.VerticalOffset??0;
        var ids=selection.Select(x=>((string)x["screen"],(string)x["name"],(string)x["type"])).ToHashSet();
        draft.IsChecked=true;live.IsChecked=false;Reload();
        if(!previewButton.IsEnabled)return;
        foreach(var item in layouts.SelectMany(p=>p["items"]))
            if(ids.Contains(((string)item["screen"],(string)item["name"],(string)item["type"])))selection.Add(item);
        if(selection.Count!=ids.Count){Unpin();info.Text="Taslakta bazı nesneler eşleşmedi. Yeniden seçim yapın.";return;}
        if(selection.Count==0)return;
        RenderSelection(selection.Last());
        inspector.ScrollToVerticalOffset(offset);
    }
    async void CommitField(string key,string value,JObject chosenFont=null)
    {
        if(editing||selection.Count==0)return;
        try
        {

            Require(draft.IsChecked==true||!draft.IsEnabled,"Önce taslak görünümüne geçin.");
            if(key!="Text"&&key!="WiseProperties_Unit")Require(!string.IsNullOrWhiteSpace(value),"Bir değer girin.");
            if(key is "Minimum" or "Maximum" or "FontSize")value=Project.Number(value).ToString(Inv);
            var targets=selection.Where(x=>{
                var old=Project.BulkValue(x["properties"],key);
                if(chosenFont!=null&&x["properties"]["Font"] is JObject f)
                    return (string)f["family"]!=value||(float)f["size"]!=(float)chosenFont["size"]||(int)f["style"]!=(int)chosenFont["style"];
                return old==null||old.ToString()!=value;
            }).Select(x=>new{screenId=(int)x["screenId"],name=(string)x["name"],value}).ToArray();
            Require(targets.Length>0,"Seçilen nesneler zaten bu değerde.");
            var plan=JObject.FromObject(new{fingerprint,draft=draft.IsChecked==true,field=key,updates=targets});
            if(chosenFont!=null)plan["chosenFont"]=chosenFont;
            if(draftConflict)
            {
                if(MessageBox.Show(this,$"{Project.BulkFields[key]} → {value}\n{targets.Length} nesne değişecek. Orijinal proje dışarıdan değişti. Yalnızca taslağa uygulansın mı?",
                    "Taslak değişikliği",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                plan["draftOnlySource"]=Revision(ws.Disk());
            }
            editing=true;IsEnabled=false;info.Text="Değişiklikler doğrulanıyor…";
            await Task.Run(()=>ws.StageBulk(root,plan,false));
            IsEnabled=true;Staged=true;
            RestoreDraftSelection();
            if(selection.Count>0)info.Text=Project.BulkFields[key]+" · "+targets.Length+" nesne taslakta güncellendi. Orijinal program değişmedi.";
        }
        catch(Exception ex){info.Text=ex.Message;MessageBox.Show(this,ex.Message,"Ortak özellikler",MessageBoxButton.OK,MessageBoxImage.Warning);}
        finally{editing=false;IsEnabled=true;}
    }
}
