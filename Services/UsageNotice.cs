using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WiseScada;
internal sealed class UsageNotice : Window
{
    static string Terms=>Localized(false,EnglishTerms);
    const string EnglishTerms="Wise SCADA MCP Server is an assistant. It cannot guarantee a complete, verified project ready for direct use.\n\n"+
        "You are responsible for reviewing all generated or modified screens, tag addresses, scripts and connections, making backups and validating the project in a safe test environment before deployment.\n\n"+
        "To the extent permitted by applicable law, the developer accepts no liability for errors, data loss, production interruptions or other damage arising from this application or its use.";
    internal static string Record=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WiseScadaMCP","usage-accepted.txt");
    static string Version=>Hash(Utf.GetBytes(Terms));
    internal static bool Accepted(string path)
    {
        if(!File.Exists(path))return false;
        string saved=File.ReadAllText(path,Utf);
        // A display-name change alone does not invalidate existing acceptance.
        return saved==Version||saved==Hash(Utf.GetBytes(Terms.Replace("Wise Scada MCP Server","WiseScadaMCP")));
    }
    static void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        Workspace.Atomic(path,Version);
    }
    internal UsageNotice(string path)
    {
        Title="Wise SCADA MCP Server (Unofficial)  ·  "+UiText("Terms of use");Width=Math.Min(625,SystemParameters.WorkArea.Width);
        SizeToContent=SizeToContent.Height;MaxHeight=SystemParameters.WorkArea.Height;
        ResizeMode=ResizeMode.NoResize;WindowStartupLocation=WindowStartupLocation.CenterScreen;
        var main=new DockPanel{Background=Brushes.White};
        var head=new TextBlock{Text=UiText("Before using this application"),FontWeight=FontWeights.SemiBold,FontSize=22,
            Background=new SolidColorBrush(Color.FromRgb(22,49,77)),Foreground=Brushes.White,Padding=new Thickness(25,18,25,18)};
        var header=new DockPanel {Background=head.Background};
        var language=new ComboBox {ItemsSource=new[]{"English","Türkçe"},SelectedIndex=Turkish?1:0,
            Width=108,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,22,0)};
        DockPanel.SetDock(language,Dock.Right);
        header.Children.Add(language);
        header.Children.Add(head);
        DockPanel.SetDock(header,Dock.Top);
        main.Children.Add(header);
        var footer=new StackPanel{Margin=new Thickness(24,0,24,22)};
        DockPanel.SetDock(footer,Dock.Bottom);main.Children.Add(footer);
        var question=new TextBlock{FontSize=16,FontWeight=FontWeights.SemiBold};
        footer.Children.Add(question);
        var note=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,7,0,15),Foreground=Brushes.SlateGray};
        footer.Children.Add(note);
        var buttons=new System.Windows.Controls.Primitives.UniformGrid{Columns=2};
        var no=new Button{Content=UiText("No, close"),IsCancel=true,Padding=new Thickness(8),Margin=new Thickness(0,0,6,0)};
        var yes=new Button{Content=UiText("Yes, I accept"),Padding=new Thickness(8),Margin=new Thickness(6,0,0,0)};
        no.SetResourceReference(StyleProperty,"DialogButton");yes.SetResourceReference(StyleProperty,"DialogConfirm");
        buttons.Children.Add(no);buttons.Children.Add(yes);footer.Children.Add(buttons);
        yes.Click+=(_,_)=>{
            try{Save(path);DialogResult=true;}
            catch(Exception e){AppDialog.Show(this,UiText("Could not save acceptance.")+"\n"+e.Message,Title,MessageBoxButton.OK,MessageBoxImage.Error);}
        };
        var terms=new TextBlock{TextWrapping=TextWrapping.Wrap,Padding=new Thickness(24,20,24,20),FontSize=14,LineHeight=22,
            Foreground=new SolidColorBrush(Color.FromRgb(35,54,72))};
        var scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=terms};
        main.Children.Add(scroll);
        void RefreshNotice()
        {
            string Label(string text)=>Localized(language.SelectedIndex==0,text);
            Title="Wise SCADA MCP Server (Unofficial)  ·  "+Label("Terms of use");
            head.Text=Label("Before using this application");
            question.Text=Label("Do you accept these terms?");
            note.Text=Label("Only your acceptance is stored in this Windows account. Declining closes the app and displays this notice again next time.");
            no.Content=Label("No, close");
            yes.Content=Label("Yes, I accept");
            terms.Text=Label(EnglishTerms);
            scroll.ScrollToTop();
        }
        language.SelectionChanged+=(_,_)=>RefreshNotice();
        RefreshNotice();
        Content=main;
    }
    internal static void Verify(string work)
    {
        string file=Path.Combine(work,"acceptance-test","usage.txt");
        var dialog=new UsageNotice(file);dialog.Close();
        Require(!Accepted(file),"Closing must not count as acceptance.");
        Save(file);Require(Accepted(file),"Could not read acceptance record.");
    }
}
