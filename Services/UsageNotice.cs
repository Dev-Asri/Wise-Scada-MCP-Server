using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WiseScada;
internal sealed class UsageNotice : Window
{
    internal const string Terms="Wise Scada MCP Server bir yardımcı araçtır. Nihai, doğrulanmış ve doğrudan kullanıma hazır bir proje oluşturmayı garanti etmez.\n\n"+
        "Oluşturulan veya değiştirilen ekranları, tag adreslerini, scriptleri ve bağlantıları kontrol etmek, yedek almak ve projeyi devreye almadan önce güvenli bir test ortamında doğrulamak kullanıcının sorumluluğundadır.\n\n"+
        "Yürürlükteki mevzuatın izin verdiği ölçüde geliştirici, programdan veya kullanımından kaynaklanan hatalar, veri kaybı, üretim kesintisi ve diğer zararlar için sorumlu tutulamaz.";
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
        Title="Wise Scada MCP Server  ·  Kullanım koşulları";Width=Math.Min(625,SystemParameters.WorkArea.Width);
        SizeToContent=SizeToContent.Height;MaxHeight=SystemParameters.WorkArea.Height;
        ResizeMode=ResizeMode.NoResize;WindowStartupLocation=WindowStartupLocation.CenterScreen;
        var main=new DockPanel{Background=Brushes.White};
        var head=new TextBlock{Text="Kullanmadan önce",FontWeight=FontWeights.SemiBold,FontSize=22,
            Background=new SolidColorBrush(Color.FromRgb(22,49,77)),Foreground=Brushes.White,Padding=new Thickness(25,18,25,18)};
        DockPanel.SetDock(head,Dock.Top);main.Children.Add(head);
        var footer=new StackPanel{Margin=new Thickness(24,0,24,22)};
        DockPanel.SetDock(footer,Dock.Bottom);main.Children.Add(footer);
        footer.Children.Add(new TextBlock{Text="Bu koşulları kabul ediyor musunuz?",FontSize=16,FontWeight=FontWeights.SemiBold});
        footer.Children.Add(new TextBlock{Text="Yalnızca kabulünüz bu Windows hesabında saklanır. Hayır seçerseniz program kapanır ve bir sonraki açılışta tekrar sorar.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,7,0,15),Foreground=Brushes.SlateGray});
        var buttons=new System.Windows.Controls.Primitives.UniformGrid{Columns=2};
        var no=new Button{Content="Hayır, kapat",IsCancel=true,Padding=new Thickness(8),Margin=new Thickness(0,0,6,0)};
        var yes=new Button{Content="Evet, kabul ediyorum",Padding=new Thickness(8),Margin=new Thickness(6,0,0,0)};
        no.SetResourceReference(StyleProperty,"DialogButton");yes.SetResourceReference(StyleProperty,"DialogConfirm");
        buttons.Children.Add(no);buttons.Children.Add(yes);footer.Children.Add(buttons);
        yes.Click+=(_,_)=>{
            try{Save(path);DialogResult=true;}
            catch(Exception e){MessageBox.Show(this,"Kabul kaydedilemedi.\n"+e.Message,Title);}
        };
        main.Children.Add(new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=new TextBlock{
            Text=Terms,TextWrapping=TextWrapping.Wrap,Padding=new Thickness(24,20,24,20),FontSize=14,LineHeight=22,
            Foreground=new SolidColorBrush(Color.FromRgb(35,54,72))}});
        Content=main;
    }
    internal static void Verify(string work)
    {
        string file=Path.Combine(work,"acceptance-test","usage.txt");
        var dialog=new UsageNotice(file);dialog.Close();
        Require(!Accepted(file),"Kapatma kabul olarak kaydedilmemeli.");
        Save(file);Require(Accepted(file),"Kabul kaydı okunamadı.");
    }
}
