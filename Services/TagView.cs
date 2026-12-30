using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Diagnostics;

namespace WiseScada;

internal sealed partial class TagView : Window
{
    readonly Workspace ws;
    readonly string root;
    readonly ComboBox pages=new(){MinWidth=150};
    readonly CheckBox names=new(){Content=UiText("Tag names"),IsChecked=true};
    readonly CheckBox errors=new(){Content=UiText("Missing / suspect only")};
    readonly CheckBox live=new(){Content=UiText("Show in editor")};
    readonly RadioButton original=new(){Content=UiText("Original"),GroupName="Source"};
    readonly RadioButton draft=new(){Content=UiText("Draft"),GroupName="Source"};
    readonly Button previewButton;
    readonly HashSet<JToken> selection=new();
    string fingerprint;
    bool draftConflict;
    static string ConflictText=>UiText("Original project changed. Shared properties can only be updated in the draft. Saving to the original is blocked.");
    internal void VerifyDraftView(int expected,string revision)
    {
        draft.IsChecked=true;
        Reload();
        Require(draftConflict&&pages.Items.Count==expected&&pages.SelectedIndex>=0&&preview.Children.Count>0&&fingerprint==revision,
            UiText("Cannot load conflicting draft screens. ")+info.Text);
        original.IsChecked=true;
        Reload();
        Require(!draftConflict&&pages.SelectedIndex>=0&&fingerprint==Revision(ws.Disk()),UiText("Cannot return to original project."));
    }
    internal bool Staged {get;private set;}
    readonly TextBlock info=new(){Margin=new Thickness(10),TextWrapping=TextWrapping.Wrap};
    readonly Canvas preview=new(){Background=Brushes.White,ClipToBounds=true};
    readonly Canvas marks=new(){ClipToBounds=true,IsHitTestVisible=false};
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(280)};
    readonly Window layer;
    JArray layouts;
    readonly EditorSurface editor=new();
    readonly string focus;
    readonly string focusPage;
    internal static void OnRowDoubleClick<T>(DataGrid grid,Action<T> open)
    {
        grid.MouseDoubleClick+=(_,e)=>{
            if(e.ChangedButton!=System.Windows.Input.MouseButton.Left)return;
            for(var node=e.OriginalSource as Visual;node!=null&&node!=grid;node=VisualTreeHelper.GetParent(node) as Visual)
            {
                if(node is CheckBox)return;
                if(node is DataGridCell cell)
                {
                    if(cell.Column is DataGridTemplateColumn||cell.DataContext is not T item)return;
                    e.Handled=true;
                    open(item);
                    return;
                }
            }
        };
    }
    string last="";
    public TagView(Workspace workspace,string screen=null,string control=null,bool useDraft=false)
    {
        focus=control;
        focusPage=screen;
        draft.IsChecked=useDraft;
        original.IsChecked=!useDraft;
        ws=workspace;root=ws.Root;
        Title=App.Caption(UiText("Tag monitor · ")+Path.GetFileName(root));
        Width=Math.Min(1250,SystemParameters.WorkArea.Width);Height=Math.Min(760,SystemParameters.WorkArea.Height);MinWidth=720;MinHeight=380;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var panel=new DockPanel{Background=Brushes.WhiteSmoke};
        var tools=new WrapPanel{Margin=new Thickness(10)};
        var refresh=new Button{Content=UiText("Refresh"),Padding=new Thickness(14,4,14,4)};
        refresh.SetResourceReference(StyleProperty,"DialogPrimary");
        previewButton=PreviewEditor.Button(this,ws,root);
        foreach(Control c in new Control[]{original,draft,pages,names,errors,live,refresh,previewButton})
        {
            c.Margin=new Thickness(5);c.VerticalAlignment=VerticalAlignment.Center;tools.Children.Add(c);
        }
        DockPanel.SetDock(tools,Dock.Top);panel.Children.Add(tools);
        DockPanel.SetDock(info,Dock.Bottom);panel.Children.Add(info);
        var legend=new WrapPanel{Margin=new Thickness(10,0,10,8)};
        foreach(var pair in new[]{("valid",UiText("Valid")),("empty",UiText("Missing / undefined")),("review",UiText("Review required")),
            ("animation",UiText("Animation")),("script",UiText("Referenced in script"))})
            legend.Children.Add(new TextBlock{Text="● "+pair.Item2,Foreground=ColorFor(pair.Item1),Margin=new Thickness(6,0,12,0)});
        var preset=new ComboBox{MinWidth=177,Margin=new Thickness(8,0,0,0),Padding=new Thickness(6,4,6,4),
            ItemsSource=new[]{UiText("Bulk selection"),UiText("Select all"),UiText("None"),"Label","TextBox",UiText("Drawings"),UiText("Script references"),UiText("Tag defined"),UiText("Tag undefined"),UiText("Invalid tag binding")},SelectedIndex=0};
        preset.SelectionChanged+=(_,_)=>{
            if(preset.SelectedIndex<=0)return;
            SelectPreset(preset.SelectedIndex);
            preset.SelectedIndex=0;
        };
        legend.Children.Add(preset);
        DockPanel.SetDock(legend,Dock.Top);panel.Children.Add(legend);
        DockPanel.SetDock(pinned,Dock.Right);panel.Children.Add(pinned);
        panel.Children.Add(new Viewbox{Child=preview,Margin=new Thickness(12),Stretch=Stretch.Uniform});
        EnableAreaSelection();
        Closing+=(_,e)=>{if(editing)e.Cancel=true;};
        Content=panel;
        layer=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,AllowsTransparency=true,
            Background=Brushes.Transparent,ShowActivated=false,ShowInTaskbar=false,Topmost=true,
            Focusable=false,IsHitTestVisible=false,Content=marks};
        layer.SourceInitialized+=(_,_)=>EditorSurface.PassThrough(new WindowInteropHelper(layer).Handle);
        Closed+=(_,_)=>{timer.Stop();layer.Close();};
        pages.SelectionChanged+=(_,_)=>Draw();
        names.Click+=(_,_)=>Draw();errors.Click+=(_,_)=>Draw();
        draft.Click+=(_,_)=>{live.IsChecked=false;Reload();};
        original.Click+=(_,_)=>Reload();
        refresh.Click+=(_,_)=>Reload();
        live.Click+=(_,_)=>{
            if(live.IsChecked==true){Reload();if(live.IsChecked==true)timer.Start();}
            else Stop();
        };
        timer.Tick+=(_,_)=>Follow();
        Reload();
        if(screen!=null)
        {
            if(pages.Items.Contains(screen))pages.SelectedItem=screen;
            else {pages.SelectedIndex=-1;info.Text=UiText("Screen not found. Refresh the audit.");}
        }
    }
    void SelectPreset(int mode)
    {
        if(editing||pages.SelectedIndex<0)return;
        selection.Clear();
        foreach(var item in layouts[pages.SelectedIndex]["items"])
        {
            string type=(string)item["type"];
            bool take=mode switch{
                1=>true,3=>type=="Label",4=>type=="TextBox",
                5=>type is "Rectangle" or "Square" or "Line" or "Polygon" or "Ellipse" or "Circle" or "Panel" or "Shape" or "RoundRectangle",
                6=>(bool?)item["scripted"]==true,
                7=>Links(item).Any()&&Links(item).All(tagIndex.ContainsKey),
                8=>!Links(item).Any(),
                9=>Links(item).Any(t=>!tagIndex.ContainsKey(t)),_=>false};
            if(take)selection.Add(item);
        }
        if(selection.Count==0)Unpin();else RenderSelection(selection.Last());
        info.Text=pages.SelectedItem+" · "+selection.Count+UiText(" controls selected.");
    }
    void Stop()
    {
        timer.Stop();layer.Hide();editor.Reset();last="";
        info.Text=UiText("Click or drag to select. Ctrl toggles items. Orange indicates selection, blue indicates a shared tag.");
    }
    void Reload()
    {
        Stop();
        try
        {
            Require(ws.Root==root,UiText("Project changed. Reopen the window."));
            var previous=pages.SelectedItem as string;
            var pending=ws.Pending();
            draft.IsEnabled=pending!=null;
            if(pending==null){draft.IsChecked=false;original.IsChecked=true;}
            live.IsEnabled=draft.IsChecked!=true;
            var project=ws.ViewProject(draft.IsChecked==true,out draftConflict);
            layouts=new JArray();
            fingerprint=(string)project.AuditTagBindings(layouts)["fingerprint"];
            IndexDetails(project);
            previewButton.IsEnabled=true;
            pages.ItemsSource=layouts.Select(x=>(string)x["name"]).ToArray();
            pages.SelectedIndex=layouts.Count==0?-1:Math.Max(0,pages.Items.IndexOf(previous??""));
            Draw();
            if(live.IsChecked==true){info.Text=UiText("Switch to Wise SCADA design view. Refresh after saving.");timer.Start();}
        }
        catch(Exception ex){timer.Stop();live.IsChecked=false;previewButton.IsEnabled=false;Unpin();pages.ItemsSource=null;preview.Children.Clear();info.Text=ex.Message;}
    }
    static Brush ColorFor(string status)=>status switch{
        "valid"=>Brushes.SeaGreen,"animation"=>Brushes.DarkViolet,"script"=>Brushes.RoyalBlue,
        "review" or "unknown"=>Brushes.DarkGoldenrod,_=>Brushes.Firebrick};
    static Rect Bounds(JToken item)=>new((int)item["loc"][0],(int)item["loc"][1],
        Math.Max(1,(int)item["size"][0]),Math.Max(1,(int)item["size"][1]));
    static void Place(Canvas target,FrameworkElement element,double x,double y)
    {
        Canvas.SetLeft(element,x);Canvas.SetTop(element,y);target.Children.Add(element);
    }
    void Badge(Canvas target,JToken item,Rect box)
    {
        string status=(string)item["status"],tag=(string)item["tag"];
        if(status=="static"||errors.IsChecked==true && status is "valid" or "script" or "animation")return;
        var label=status switch{
            "empty"=>UiText("NO TAG"),"review"=>UiText("Control"),"unknown"=>"?","script"=>"Script",
            "undefined"=>"! "+tag,_=>tag};
        if((string)item["type"]=="WebView2"&&Links(item).Any())
            label="WebView2 · "+Links(item).Count()+" tag"+(status=="undefined"?UiText(" · Undefined binding"):"");
        var badge=new Border{Background=ColorFor(status),CornerRadius=new CornerRadius(6),
            BorderBrush=Brushes.White,BorderThickness=new Thickness(1)};
        if(target==preview)InspectOnClick(badge,item);
        if(names.IsChecked==true)
        {
            badge.MaxWidth=Math.Max(30,box.Width);
            badge.Child=new TextBlock{Text=label,FontSize=12,Foreground=Brushes.White,Padding=new Thickness(5,1,5,1),TextTrimming=TextTrimming.CharacterEllipsis};
        }
        else badge.Width=badge.Height=13;
        badge.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        Place(target,badge,Math.Max(box.Left,box.Right-badge.DesiredSize.Width),box.Top);
    }
    static Brush PreviewBrush(JToken token,Brush fallback)
    {
        if(token?.Type!=JTokenType.String)return fallback;
        string color=(string)token;
        if(!Regex.IsMatch(color,@"^#(?:[0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})$"))return fallback;
        var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }
    void Draw()
    {
        last="";preview.Children.Clear();
        if(pages.SelectedIndex<0||layouts==null)return;
        var page=layouts[pages.SelectedIndex];
        var items=page["items"];
        var size=page["size"] as JArray;
        preview.Width=Math.Max(1,size==null?items.Select(x=>Bounds(x).Right).DefaultIfEmpty(800).Max():(double)size[0]);
        preview.Height=Math.Max(1,size==null?items.Select(x=>Bounds(x).Bottom).DefaultIfEmpty(600).Max():(double)size[1]);
        foreach(var item in items)
        {
            var b=Bounds(item);
            var props=item["properties"];
            string align=props["TextAlign"]?.ToString()??"Center";
            var caption=new TextBlock{Text=(string)item["text"],TextTrimming=TextTrimming.CharacterEllipsis,
                VerticalAlignment=align.StartsWith("Top")?VerticalAlignment.Top:align.StartsWith("Bottom")?VerticalAlignment.Bottom:VerticalAlignment.Center,
                TextAlignment=align.EndsWith("Left")?TextAlignment.Left:align.EndsWith("Right")?TextAlignment.Right:TextAlignment.Center,
                Foreground=PreviewBrush(props["ForeColor"],Brushes.DarkSlateGray)};
            if(props["Font"] is JObject font)
            {
                caption.FontSize=Math.Max(1,Math.Min(160,(double)font["size"]*4/3));
                int effects=(int)font["style"];
                if((effects&2)!=0)caption.FontStyle=FontStyles.Italic;
                if((effects&12)!=0)
                {
                    var lines=new TextDecorationCollection();
                    if((effects&4)!=0)lines.Add(TextDecorations.Underline[0]);
                    if((effects&8)!=0)lines.Add(TextDecorations.Strikethrough[0]);
                    caption.TextDecorations=lines;
                }
                caption.FontWeight=((int)font["style"]&1)!=0?FontWeights.Bold:FontWeights.Normal;
                if(!string.IsNullOrWhiteSpace((string)font["family"]))caption.FontFamily=new FontFamily((string)font["family"]);
            }
            var shape=new Border{Width=b.Width,Height=b.Height,ClipToBounds=true,
                Background=PreviewBrush(props["FillColor"]??props["BackColor"],Brushes.AliceBlue),
                BorderBrush=Brushes.LightSlateGray,BorderThickness=new Thickness(props["BorderStyle"]?.ToString() switch{"None"=>0,"Fixed3D"=>2,_=>1}),
                Child=caption};
            InspectOnClick(shape,item);
            Place(preview,shape,b.X,b.Y);
        }
        foreach(var item in items)Badge(preview,item,Bounds(item));
        HighlightMatches();
        Title=App.Caption(UiText("Tag monitor · ")+Path.GetFileName(root));
        if(draftConflict){Title+=UiText(" · Draft only");info.Text=ConflictText;}
        if(focus==null||focusPage!=(string)page["name"])return;
        var selected=items.FirstOrDefault(x=>(string)x["name"]==focus);
        if(selected!=null)
        {
            Title+=" · "+focusPage+" / "+focus;
            var b=Bounds(selected);
            Place(preview,new Border{Width=b.Width,Height=b.Height,BorderThickness=new Thickness(4),
                BorderBrush=Brushes.OrangeRed,IsHitTestVisible=false},b.X,b.Y);
        }
        else info.Text=UiText("Control not found. Refresh the audit.");
    }
    void Follow()
    {
        try
        {
            if(ws.Root!=root||!editor.Locate(root,ws.Home,layouts,out var page,out var clip))
            {
                layer.Hide();last="";info.Text=UiText("Bring the matching Wise SCADA design page forward. Tags reflect the last read.");
                return;
            }
            var scale=VisualTreeHelper.GetDpi(this);
            double dx=scale.DpiScaleX,dy=scale.DpiScaleY;
            var boxes=editor.Match(page,Bounds);
            string key=page["name"]+"|"+clip+"|"+dx+"|"+dy+"|"+string.Join(";",boxes.Select(x=>x.box.ToString()+x.item["name"]));
            if(key==last)return;
            last=key;
            marks.Children.Clear();
            foreach(var (item,box) in boxes)
                Badge(marks,item,new Rect((box.Left-clip.Left)/dx,(box.Top-clip.Top)/dy,box.Width/dx,box.Height/dy));
            layer.Left=clip.Left/dx;layer.Top=clip.Top/dy;layer.Width=clip.Width/dx;layer.Height=clip.Height/dy;
            if(!layer.IsVisible)layer.Show();
            info.Text=page["name"]+" · "+boxes.Count+UiText(" controls matched · Tags reflect the saved project. Refresh after saving.");
        }
        catch(Exception ex){live.IsChecked=false;Stop();info.Text=ex.Message;}
    }
}
