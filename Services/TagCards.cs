using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WiseScada;

internal sealed partial class TagView
{
    readonly Border pinned=new(){Width=316,Margin=new Thickness(4,0,10,10),Visibility=Visibility.Collapsed,
        Background=Brushes.White,BorderBrush=Brushes.LightSteelBlue,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8)};
    readonly Dictionary<string,JObject> tagIndex=new();
    readonly Dictionary<string,List<JToken>> users=new();
    readonly Dictionary<string,string> sources=new();
    readonly Dictionary<string,TagDetails> scriptIndex=new();
    readonly TagDetails noScript=new("");
    readonly List<Border> outlines=new();
    JToken active;
    internal void VerifyCards()
    {
        var sample=layouts.SelectMany(p=>p["items"]).First();
        Require(Card(sample)!=null,UiText("Tag information card"));
        Pin(sample);
        Require(pinned.Visibility==Visibility.Visible,UiText("Pin card"));
        Require(original.IsChecked==true&&draft.IsChecked!=true,UiText("Project source"));
        var second=layouts.SelectMany(p=>p["items"]).Skip(1).First();
        Pin(second,true);
        Require(selection.Count==2,UiText("Select multiple controls"));
        Require(SharedFields(selection).Contains("Visible")&&SharedFields(selection).Contains("Enabled"),UiText("Shared properties"));
        SelectArea(new Rect(0,0,preview.Width,preview.Height),false);
        Require(selection.Count==layouts[0]["items"].Count(),UiText("Area selection"));
        SelectArea(new Rect(0,0,preview.Width,preview.Height),true);
        Require(selection.Count==0,UiText("Clear area selection"));
        SelectPreset(1);
        Require(selection.Count==layouts[0]["items"].Count(),UiText("Select all"));
        SelectPreset(2);
        Require(selection.Count==0,UiText("None"));
        Pin(sample);Pin(second,true);
        var dialog=new BulkWindow(ws);
        dialog.VerifySelection();
        dialog.Close();
        Unpin();
        var model=new TagDetails("class Test { void Load(){var box=Lookup(\"In_0\");box.Minimum=1;box.Maximum=20;box.Enabled=false;} }");
        var test=JObject.Parse("{name:'In_0',properties:{Visible:true},rules:{}}");
        Require(model.Read(test,"Minimum")=="1 (script)"&&model.Read(test,"Maximum")=="20 (script)"&&
            model.Read(test,"Enabled")=="false (script)"&&model.Read(test,"Visible")==UiText("Yes"),UiText("Tag properties"));
    }
    static IEnumerable<string> Links(JToken item)=>item["connections"].Values<string>();
    TagDetails Details(JToken item)=>scriptIndex.TryGetValue((string)item["script"]??"",out var entry)?entry:noScript;

    void IndexDetails(Project project)
    {
        Unpin();
        tagIndex.Clear();users.Clear();sources.Clear();scriptIndex.Clear();
        foreach(var tag in project.Tags())tagIndex[(string)tag["name"]]=tag;
        foreach(var script in project.Scripts())
        {
            sources[script.name]=script.code;
            if(script.lang=="C#")scriptIndex[script.name]=new TagDetails(script.code);
        }
        foreach(var item in layouts.SelectMany(p=>p["items"]))
            foreach(var key in Links(item))
            {
                if(!users.TryGetValue(key,out var hits))users[key]=hits=new List<JToken>();
                hits.Add(item);
            }
    }
    IEnumerable<JToken> Related(JToken item)=>Links(item).SelectMany(t=>users[t]).Distinct();
    static string State(string code)=>code switch {
        "valid"=>UiText("Valid"),"animation"=>UiText("Animation"),"unknown"=>UiText("Unreadable"),"script"=>UiText("Referenced in script"),
        "empty"=>UiText("Missing binding"),"review"=>UiText("Review required"),"undefined"=>UiText("Undefined tag"),_=>UiText("Static control")};
    FrameworkElement Card(JToken item)
    {
        string status=(string)item["status"],name=(string)item["name"];
        var model=Details(item);
        var props=item["properties"];
        var list=new StackPanel{Margin=new Thickness(12)};
        void Line(string title,string value)
        {
            if(string.IsNullOrWhiteSpace(value))return;
            var line=new DockPanel{Margin=new Thickness(0,3,0,1)};
            line.Children.Add(new TextBlock{Text=title,Width=94,Foreground=Brushes.SlateGray,FontSize=12});
            line.Children.Add(new TextBlock{Text=value,TextWrapping=TextWrapping.Wrap,FontSize=12,Foreground=Brushes.DarkSlateGray,FontWeight=FontWeights.SemiBold});
            list.Children.Add(line);
        }
        void Heading(string label,Brush ink=null)
        {
            list.Children.Add(new TextBlock{Text=label,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,4),
                FontWeight=FontWeights.SemiBold,FontSize=14,Foreground=ink??Brushes.DarkSlateBlue});
        }
        Heading(name+"  ·  "+item["type"]);
        Heading("● "+State(status),status=="static"?Brushes.SlateGray:ColorFor(status));
        Line(UiText("Screen"),(string)item["screen"]);
        Line(UiText("Suggestion"),(string)item["suggestion"]);
        Line(UiText("Target screen"),model.Route(name));
        bool pending=original.IsChecked==true&&draft.IsEnabled;
        var keys=SharedFields(new[]{item}).Where(HasPicker).ToArray();
        if(keys.Length>0)
        {
            Heading(UiText("View"));
            if(pending)
            {
                var open=new Button{Content=UiText("Open selection in draft"),Padding=new Thickness(6)};
                open.SetResourceReference(StyleProperty,"DialogPrimary");
                open.Click+=(_,_)=>RestoreDraftSelection();
                list.Children.Add(open);
            }
            foreach(var key in keys)
            {
                var line=new DockPanel{Margin=new Thickness(0,2,0,2)};
                line.Children.Add(new TextBlock{Text=Project.BulkFields[key],Width=94,Foreground=Brushes.SlateGray,VerticalAlignment=VerticalAlignment.Center});
                line.Children.Add(StyleButton(key,new[]{item},pending));
                list.Children.Add(line);
            }
        }
        bool web=(string)item["type"]=="WebView2";
        if(web)list.Children.Add(WebTagList(item));
        Line(UiText("Unit"),(string)props["WiseProperties_Unit"]);
        Line("Min",model.Read(item,"Minimum"));
        Line("Max",model.Read(item,"Maximum"));
        Line("Enabled",model.Read(item,"Enabled"));
        Line("Visible",model.Read(item,"Visible"));
        Line(UiText("Decimals"),props["DecimalPlaces"]?.ToString());
        Line(UiText("Read only"),props["ReadOnly"]?.ToString());
        if(!web)foreach(string key in Links(item))
        {
            Heading(key,Brushes.Teal);
            Line(UiText("Binding"),props["symbol"]?["symbol_tag"]?.ToString()==key?UiText("Symbol"):
                props["WiseProperties_Tag"]?.ToString()==key?UiText("Direct"):UiText("Condition / other"));
            if(tagIndex.TryGetValue(key,out var tag))
            {
                Line(UiText("Type"),(string)tag["type"]);
                Line(UiText("Address"),(string)tag["address"]);
                Line(UiText("Network / group"),tag["network"]+" · "+tag["group"]);
                Line(UiText("Protocol"),(string)tag["protocol"]);
                Line(UiText("Description"),(string)tag["description"]);
            }
            var hits=users[key];
            Line(UiText("Usage"),UiText("{0} controls · {1} screens",hits.Count,hits.Select(x=>(string)x["screen"]).Distinct().Count()));
        }
        if(props["symbol"] is JObject symbol)
        {
            Line(UiText("Symbol"),(string)symbol["symbol_id"]);
            Line(UiText("Inactive color"),(string)symbol["symbol_color"]??UiText("Original"));
            Line(UiText("Active color"),(string)symbol["symbol_on_color"]);
        }
        foreach(var rule in ((JObject)item["rules"]).Properties())
            Line(rule.Name.Replace("WiseProperties_",""),rule.Value.ToString());
        var coord=Regex.Match(name,@"^(?:Halka|Sise|Koord)_(\d+)_(\d+)$");
        if(coord.Success)Line(UiText("Row / column"),coord.Groups[1].Value+" / "+coord.Groups[2].Value);
        Line(UiText("Position"),item["loc"][0]+" , "+item["loc"][1]);
        Line(UiText("Size"),item["size"][0]+" × "+item["size"][1]);
        Line(UiText("Screen script"),(string)item["script"]);
        Line(UiText("Note"),(string)item["comment"]);
        {
            var matches=Related(item).ToList();
            if(matches.Count>0)Heading(UiText("Tag usage"));
            foreach(var hit in matches)
            {
                var button=new Button{Content=hit["screen"]+" / "+hit["name"],Margin=new Thickness(0,2,0,2),Padding=new Thickness(5)};
                button.SetResourceReference(StyleProperty,"DialogButton");
                button.Click+=(_,_)=>{pages.SelectedItem=(string)hit["screen"];Pin(hit);};
                list.Children.Add(button);
            }
        }
        return list;
    }
    void Unpin()
    {
        selection.Clear();
        active=null;pinned.Child=null;pinned.Visibility=Visibility.Collapsed;
        HighlightMatches();
    }
    void Pin(JToken item,bool toggle=false)
    {
        if(!toggle)selection.Clear();
        if(!selection.Add(item)&&toggle)
        {
            selection.Remove(item);
            if(selection.Count==0){Unpin();return;}
            item=selection.Last();
        }
        RenderSelection(item);
    }
    void RenderSelection(JToken item)
    {
        active=item;
        var box=new DockPanel();
        var close=new Button{Content=UiText("Clear selection (")+selection.Count+")",Margin=new Thickness(8),Padding=new Thickness(6)};
        close.SetResourceReference(StyleProperty,"DialogButton");
        close.Click+=(_,_)=>Unpin();
        DockPanel.SetDock(close,Dock.Top);box.Children.Add(close);
        inspector=new ScrollViewer{Content=selection.Count>1?SharedPanel():Card(item),VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        box.Children.Add(inspector);
        pinned.Child=box;pinned.Visibility=Visibility.Visible;HighlightMatches();
    }
    void HighlightMatches()
    {
        foreach(var border in outlines)preview.Children.Remove(border);
        outlines.Clear();
        if(active==null||pages.SelectedIndex<0)return;
        foreach(var item in (selection.Count==1?selection.Concat(Related(active)):selection).Distinct().Where(x=>(string)x["screen"]==(string)pages.SelectedItem))
        {
            var b=Bounds(item);
            var outline=new Border{Width=b.Width,Height=b.Height,BorderBrush=selection.Contains(item)?Brushes.DarkOrange:Brushes.DodgerBlue,
                BorderThickness=new Thickness(4),IsHitTestVisible=false};
            outlines.Add(outline);Place(preview,outline,b.X,b.Y);
        }
    }
    void InspectOnClick(FrameworkElement element,JToken item)
    {
        element.Cursor=Cursors.Hand;
        element.Tag=item;
        element.MouseRightButtonUp+=(_,e)=>{
            e.Handled=true;
            var menu=new ContextMenu{PlacementTarget=element};
            void Add(string title,Action action)
            {
                var cmd=new MenuItem{Header=title};
                cmd.Click+=(_,_)=>{try{action();}catch(Exception ex){AppDialog.Show(this,ex.Message,Title,MessageBoxButton.OK,MessageBoxImage.Error);}};
                menu.Items.Add(cmd);
            }
            Add(UiText("Show properties"),()=>Pin(item));
            Add(UiText("Copy control name"),()=>Clipboard.SetText((string)item["name"]));
            if((string)item["type"]=="WebView2"&&Links(item).Any())
                Add(UiText("Copy WebView2 tag list"),()=>Clipboard.SetText(string.Join(Environment.NewLine,Links(item))));
            else foreach(string tag in Links(item))
            {
                Add(UiText("Copy tag name · ")+tag,()=>Clipboard.SetText(tag));
                if(tagIndex.TryGetValue(tag,out var data)&&!string.IsNullOrWhiteSpace((string)data["address"]))
                    Add(UiText("Copy address · ")+data["address"],()=>Clipboard.SetText((string)data["address"]));
            }
            if(Links(item).Any())Add(UiText("Show usage"),()=>Pin(item));
            string script=(string)item["script"]??"";
            if(sources.TryGetValue(script,out var code))
                Add(UiText("Show screen script"),()=>{
                    var text=new TextBox{Text=code,FontFamily=new FontFamily("Consolas"),IsReadOnly=true,Padding=new Thickness(12),
                        HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
                    var index=code.IndexOf("\""+item["name"]+"\"",StringComparison.Ordinal);
                    text.Loaded+=(_,_)=>{if(index>=0){text.Focus();text.Select(index,((string)item["name"]).Length+2);text.ScrollToLine(text.GetLineIndexFromCharacterIndex(index));}};
                    new Window{Owner=this,Title=App.Caption(script),Width=800,Height=510,Content=text,WindowStartupLocation=WindowStartupLocation.CenterOwner}.ShowDialog();
                });
            if((string)item["status"] is "empty" or "review" or "undefined" or "unknown")
                Add(UiText("Open repair suggestions"),()=>{
                    var dialog=new RepairWindow(ws){Owner=this};
                    dialog.ShowDialog();
                    if(dialog.Staged){draft.IsChecked=true;live.IsChecked=false;Reload();}
                });
            menu.IsOpen=true;
        };
    }

    FrameworkElement WebTagList(JToken item)
    {
        var panel=new StackPanel{Margin=new Thickness(0,8,0,6)};
        var keys=Links(item).OrderBy(k=>tagIndex.ContainsKey(k)).ThenBy(k=>k).ToList();
        var header=new TextBlock{Foreground=Brushes.Teal,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap};
        panel.Children.Add(header);
        if(keys.Count==0)
        {
            header.Text=(string)item["status"]=="unknown"?UiText("Cannot read WISE_TAGS list."):UiText("No WISE_TAGS declaration in HTML.");
            return panel;
        }
        var search=new TextBox{Padding=new Thickness(5),Margin=new Thickness(0,5,0,5)};
        var results=new ListBox{MaxHeight=185,MinHeight=32};
        var detail=new TextBlock{Margin=new Thickness(1,6,1,5),TextWrapping=TextWrapping.Wrap,Foreground=Brushes.DarkSlateGray};
        var copy=new Button{Content=UiText("Copy selected tag"),Padding=new Thickness(6)};
        copy.SetResourceReference(StyleProperty,"DialogButton");
        panel.Children.Add(search);panel.Children.Add(results);panel.Children.Add(detail);panel.Children.Add(copy);
        void Filter()
        {
            var matches=keys.Where(k=>{
                tagIndex.TryGetValue(k,out var data);
                string text=k+" "+data?["type"]+" "+data?["address"]+" "+data?["description"];
                return text.IndexOf(search.Text.Trim(),StringComparison.OrdinalIgnoreCase)>=0;
            }).ToList();
            header.Text=UiText("WebView2 · {0}/{1} tags   /   Search name, type or address", matches.Count, keys.Count);
            results.ItemsSource=matches;results.SelectedIndex=matches.Count==0?-1:0;
        }
        results.SelectionChanged+=(_,_)=>{
            string key=results.SelectedItem as string;
            copy.IsEnabled=key!=null;
            if(key==null){detail.Text=UiText("No matches.");return;}
            if(!tagIndex.TryGetValue(key,out var data)){detail.Text=key+UiText(" · Undefined tag");return;}
            detail.Text=key+"\n"+data["type"]+" · "+data["protocol"]+" · "+data["group"]+
                UiText("\nAddress  ")+((string)data["address"] is string a&&a.Length>0?a:"—")+
                "\n"+data["description"]+UiText("\nDesign binding · No live value read.");
        };
        search.TextChanged+=(_,_)=>Filter();
        copy.Click+=(_,_)=>{
            try{if(results.SelectedItem is string key)Clipboard.SetText(key);}
            catch(System.Runtime.InteropServices.COMException){info.Text=UiText("Clipboard unavailable.");}
        };
        Filter();
        return panel;
    }
}
