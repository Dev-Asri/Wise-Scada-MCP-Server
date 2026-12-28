using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;

namespace WiseScada;
internal sealed class GuideWindow : Window
{
    readonly List<(string Section,string Title,string Body,string Example)> topics=new();
    readonly ListBox index=new(){BorderThickness=new Thickness(0),HorizontalContentAlignment=HorizontalAlignment.Stretch};
    readonly TextBox search=new(){Padding=new Thickness(8,6,8,6),Margin=new Thickness(0,4,0,8)};
    readonly StackPanel content=new();
    readonly ScrollViewer scroll=new(){VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    readonly TextBlock counter=new(){Margin=new Thickness(10),VerticalAlignment=VerticalAlignment.Center};
    readonly bool english;
    string L(string tr,string en)=>english?en:tr;
    static readonly Brush navy=new SolidColorBrush(Color.FromRgb(22,49,77));
    static readonly Brush teal=new SolidColorBrush(Color.FromRgb(0,111,104));
    static TextBlock Text(string text,double size,Brush color,bool bold=false)=>new(){
        Text=text,FontSize=size,LineHeight=size*1.45,TextWrapping=TextWrapping.Wrap,Foreground=color,
        FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,Margin=new Thickness(0,3,0,4)};
    internal GuideWindow(MainWindow owner,bool en,string root)
    {
        english=en;
        if(owner.IsLoaded)Owner=owner;
        Title=L("Wise Scada MCP Server · Yardım ve örnekler","Wise Scada MCP Server · Help and examples");
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        Width=Math.Min(1080,SystemParameters.WorkArea.Width);Height=Math.Min(760,SystemParameters.WorkArea.Height);
        MinWidth=700;MinHeight=460;
        using var reader=new StreamReader(typeof(GuideWindow).Assembly.GetManifestResourceStream("Guide.txt"),Utf);
        string section="",line;
        while((line=reader.ReadLine())!=null)
        {
            if(string.IsNullOrWhiteSpace(line))continue;
            var parts=line.Split('|');
            if(line.StartsWith("#")){section=parts[en?1:0].TrimStart('#');continue;}
            Require(parts.Length==6,"Yardım biçimi: "+parts[0]);
            int n=en?3:0;
            topics.Add((section,parts[n],parts[n+1],parts[n+2]));
        }
        var prompts=new InstructionWindow(owner,en,root,"");
        foreach(string entry in prompts.GuideEntries())
        {
            var p=entry.Split('|');
            topics.Add((L("Talimat şablonları","Instruction templates"),p[1],p[0]+"\n"+p[2]+"\n"+
                L("Talimat Hazırla’da bu başlığı seçin. Proje ve kapsamı girin, metni oluşturup gözden geçirin.",
                "Select this title in Create Prompt. Supply the project and scope, generate the text and review it."),
                p[1]+". "+L("Kapsamı AnaEkran ve Eksen_X ile sınırla. Önce bulguları ve eksikleri bildir. Onaysız değişiklik yapma.",
                "Limit the scope to AnaEkran and Eksen_X. Report findings and gaps first. Wait for approval before changing anything.")));
        }
        prompts.Close();
        var panel=new DockPanel{Background=Brushes.White};Content=panel;
        var head=new StackPanel{Background=navy};
        var heading=Text(Title,21,Brushes.White,true);heading.Margin=new Thickness(20,14,12,0);head.Children.Add(heading);
        var contact=Text("asriakdeniz@gmail.com   ·   www.asriakdeniz.com",14,Brushes.White);
        contact.Margin=new Thickness(20,3,12,0);head.Children.Add(contact);
        var sub=Text(L("Bir konu seçin veya düğme adıyla arayın.   Ctrl+F   Arama   ·   Esc   Kapat",
            "Choose a topic or search by button name.   Ctrl+F   Search   ·   Esc   Close"),13,Brushes.LightBlue);
        sub.Margin=new Thickness(20,3,12,12);head.Children.Add(sub);
        DockPanel.SetDock(head,Dock.Top);panel.Children.Add(head);
        var bottom=new DockPanel{Margin=new Thickness(10,6,12,6)};DockPanel.SetDock(bottom,Dock.Bottom);panel.Children.Add(bottom);
        Button Btn(string title,Action action){
            var b=new Button{Content=title,Padding=new Thickness(12,6,12,6),Margin=new Thickness(4)};
            b.SetResourceReference(StyleProperty,"DialogButton");b.Click+=(_,_)=>action();return b;
        }
        void Copy(string value){
            try{Clipboard.SetText(value);counter.Text=L("Panoya kopyalandı","Copied");}
            catch(Exception e){MessageBox.Show(this,e.Message,Title);}
        }
        var close=Btn(L("Kapat","Close"),Close);close.IsCancel=true;DockPanel.SetDock(close,Dock.Right);bottom.Children.Add(close);
        var copy=Btn(L("Örneği kopyala","Copy example"),()=>{
            if(index.SelectedItem is ListBoxItem i)Copy(topics[(int)i.Tag].Example);
        });DockPanel.SetDock(copy,Dock.Right);bottom.Children.Add(copy);
        var all=Btn(L("Konuyu kopyala","Copy topic"),()=>{
            if(index.SelectedItem is ListBoxItem i){var t=topics[(int)i.Tag];Copy(t.Title+"\n"+t.Body+"\n"+t.Example);}
        });DockPanel.SetDock(all,Dock.Right);bottom.Children.Add(all);bottom.Children.Add(counter);
        var side=new DockPanel{Width=290,Margin=new Thickness(12)};DockPanel.SetDock(side,Dock.Left);panel.Children.Add(side);
        var bar=new DockPanel();
        var clear=Btn("×",()=>{search.Clear();search.Focus();});DockPanel.SetDock(clear,Dock.Right);bar.Children.Add(clear);bar.Children.Add(search);
        DockPanel.SetDock(bar,Dock.Top);side.Children.Add(bar);
        ScrollViewer.SetHorizontalScrollBarVisibility(index,ScrollBarVisibility.Disabled);
        side.Children.Add(index);
        scroll.Content=content;scroll.Margin=new Thickness(18,14,20,12);panel.Children.Add(scroll);
        index.SelectionChanged+=(_,_)=>{
            content.Children.Clear();scroll.ScrollToTop();
            copy.IsEnabled=all.IsEnabled=index.SelectedItem!=null;
            if(index.SelectedItem is not ListBoxItem i)return;
            var item=topics[(int)i.Tag];
            content.Children.Add(Text(item.Section,13,teal,true));
            content.Children.Add(Text(item.Title,22,navy,true));
            foreach(var paragraph in item.Body.Split('~'))content.Children.Add(Text(paragraph,15,navy));
            var sample=new StackPanel();
            sample.Children.Add(Text(L("ÖRNEK","EXAMPLE"),12,teal,true));
            sample.Children.Add(Text(item.Example,15,navy));
            content.Children.Add(new Border{Child=sample,Padding=new Thickness(16),CornerRadius=new CornerRadius(8),
                Background=new SolidColorBrush(Color.FromRgb(232,247,245)),Margin=new Thickness(0,14,0,10)});
            if((int)i.Tag==1)content.Children.Add(Text(UsageNotice.Terms,14,navy));
        };
        search.TextChanged+=(_,_)=>Filter();
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control){search.Focus();search.SelectAll();e.Handled=true;}};
        Loaded+=(_,_)=>search.Focus();Filter();
    }
    void Filter()
    {
        index.Items.Clear();
        var terms=search.Text.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
        for(int i=0;i<topics.Count;i++)
        {
            var t=topics[i];
            string text=t.Section+" "+t.Title+" "+t.Body+" "+t.Example;
            if(!terms.All(q=>text.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0||
                CultureInfo.GetCultureInfo("tr-TR").CompareInfo.IndexOf(text,q,CompareOptions.IgnoreCase)>=0))continue;
            var caption=new StackPanel();
            caption.Children.Add(Text(t.Section,11,teal));
            caption.Children.Add(Text(t.Title,13,navy,true));
            index.Items.Add(new ListBoxItem{Tag=i,Content=caption,Padding=new Thickness(9,3,8,4)});
        }
        counter.Text=index.Items.Count+" / "+topics.Count+L(" konu"," topics");
        if(index.Items.Count>0){index.SelectedIndex=0;index.ScrollIntoView(index.SelectedItem);}
        else content.Children.Add(Text(L("Sonuç bulunamadı. × ile aramayı temizleyin.","No results. Use × to clear the search."),16,navy));
    }
    internal void Verify()
    {
        Require(topics.Count>=40&&topics.All(t=>t.Example.Length>0&&t.Body.Length>0),"Yardım içeriği");
        search.Text="Profinet";Require(index.Items.Count>0&&index.Items.Count<topics.Count,"Yardım araması");
        search.Clear();for(int i=0;i<index.Items.Count;i++)index.SelectedIndex=i;
    }
}
