using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WiseScada;

internal sealed partial class Workspace
{
    internal bool? PanelDraft;
    internal bool ShowDraft=>PanelDraft!=false&&Pending()!=null;

    internal void StartFreshDraft(string archive,string sourceId,string draftId,string manifest)
    {
        using var guard=new FileStream(LockPath,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        var disk=Disk();
        var folder=Path.GetFullPath(StagingDir);
        string parent=Path.GetDirectoryName(folder);
        Require(string.Equals(parent,Path.GetDirectoryName(Path.GetFullPath(archive)),StringComparison.OrdinalIgnoreCase)
            &&Path.GetFileName(archive).StartsWith(BackupName+"_arsiv_",StringComparison.Ordinal)
            &&!Directory.Exists(archive)&&!string.Equals(folder,Root,StringComparison.OrdinalIgnoreCase)
            &&(File.GetAttributes(folder)&FileAttributes.ReparsePoint)==0,"Taslak arşiv yolu geçersiz.");
        Require(File.ReadAllText(DraftPath)==manifest&&Revision(disk)==sourceId&&PendingDraftId()==draftId,
            "Proje veya taslak değişti. Bağlan ile yeniden kontrol edin.");
        Require(!PreviewEditor.Reuse(StagingWscada,"",null),"Önce açık taslak önizlemesini kapatın.");
        Directory.Move(folder,archive);
        try
        {
            EnsureStagingFrom(disk);
            Require(Revision(ReadStagingData(disk))==sourceId&&Revision(Disk())==sourceId,"Kopya doğrulanamadı.");
            Atomic(DraftPath,Json(new{source=Root,staging=StagingDir,staging_file=StagingWscada,
                before=sourceId,after=sourceId,plans=new JArray()}));
        }
        catch
        {
            if(Directory.Exists(folder))Directory.Move(folder,archive+"_eksik");
            Directory.Move(archive,folder);
            throw;
        }
    }
}

internal sealed class DraftChoice : Window
{
    static string Describe(Project project,string dir)
    {
        var ids=project.Ids("Screen");
        var modified=Directory.EnumerateFiles(dir).Where(f=>f.EndsWith(".bin",StringComparison.OrdinalIgnoreCase)||
            f.EndsWith(".wscada",StringComparison.OrdinalIgnoreCase)).Max(File.GetLastWriteTime);
        return $"{project.Name}   ·   {project.Version}\n{modified:dd.MM.yyyy HH:mm:ss}\n{ids.Length} ekran   ·   {ids.Sum(i=>project.Screen(i).Controls.Count)} nesne";
    }
    public DraftChoice(Workspace ws)
    {
        Title="Bekleyen taslak bulundu";Width=735;SizeToContent=SizeToContent.Height;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;ResizeMode=ResizeMode.NoResize;
        var disk=ws.Disk();var original=new Project(disk);
        string manifest=File.ReadAllText(ws.DraftPath);
        string sourceId=Revision(disk),draftId=ws.PendingDraftId();
        bool changed=(string)Parse(manifest)["before"]!=sourceId;
        var panel=new StackPanel{Margin=new Thickness(20)};Content=panel;
        panel.Children.Add(new TextBlock{Text="Hangi sürümle devam etmek istiyorsunuz?",FontSize=19,FontWeight=FontWeights.SemiBold});
        var cards=new System.Windows.Controls.Primitives.UniformGrid{Columns=2,Margin=new Thickness(0,12,0,8)};
        panel.Children.Add(cards);
        void Card(string title,string description,string path)
        {
            cards.Children.Add(new GroupBox{Header=title,Margin=new Thickness(3),Padding=new Thickness(10),
                Content=new TextBlock{Text=description+"\n"+path,TextWrapping=TextWrapping.Wrap,LineHeight=21}});
        }
        Card("Orijinal Program",Describe(original,ws.Root),ws.Root);
        bool valid=true;
        try{Card("Taslak Program",Describe(ws.ViewProject(true,out _),ws.StagingDir),ws.StagingDir);}
        catch(Exception e){valid=false;Card("Taslak okunamadı",e.Message,ws.StagingDir);}
        panel.Children.Add(new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,4,4,12),
            Foreground=changed?Brushes.Firebrick:Brushes.DarkSlateBlue,
            Text=changed?"Orijinal proje taslak oluşturulduktan sonra değişti. Taslağı orijinalin üzerine kaydetme engelli.":
                "Orijinalden yeniden başlarsanız mevcut taslak onayınızla arşivlenir ve yeni bir taslak oluşturulur."});
        var buttons=new System.Windows.Controls.Primitives.UniformGrid{Columns=1};panel.Children.Add(buttons);
        void Add(string label,Action action,bool enabled=true,string style="DialogButton")
        {
            var b=new Button{Content=label,IsEnabled=enabled,Margin=new Thickness(4),Padding=new Thickness(10,9,10,9)};
            b.SetResourceReference(StyleProperty,style);buttons.Children.Add(b);
            b.Click+=(_,_)=>{try{action();}catch(Exception e){MessageBox.Show(this,e.Message,Title);}};
        }
        Add("Mevcut taslakla devam et",()=>DialogResult=true,valid,"DialogPrimary");
        Add("Orijinalden yeniden başla",()=>{
            string archive=ws.StagingDir+"_arsiv_"+DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
            if(MessageBox.Show(this,"Mevcut taslak aşağıdaki klasöre taşınacak ve orijinalden yeni taslak oluşturulacak.\n\n"+
                archive+"\n\nDevam edilsin mi?",Title,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            ws.StartFreshDraft(archive,sourceId,draftId,manifest);DialogResult=true;
        });
        Add("Orijinal ile taslağı karşılaştır",()=>{
            var result=ws.Call("compare_projects",new JObject());
            var tabs=new TabControl();
            foreach(var group in new[]{"objects","files"})
            {
                var list=new List<string>();
                foreach(var pair in new[]{("added","Eklenen"),("changed","Değişen"),("removed","Silinen")})
                {
                    var names=result[group][pair.Item1].Values<string>().ToArray();
                    list.Add($"{pair.Item2} ({names.Length})");
                    list.AddRange(names.Select(n=>"    "+n));list.Add("");
                }
                tabs.Items.Add(new TabItem{Header=group=="objects"?"Nesneler":"Dosyalar",Content=new TextBox{
                    Text=string.Join(Environment.NewLine,list),IsReadOnly=true,Padding=new Thickness(10),
                    VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto}});
            }
            new Window{Title="Orijinal → Taslak",Owner=this,Width=720,Height=510,Content=tabs,WindowStartupLocation=WindowStartupLocation.CenterOwner}.ShowDialog();
        },valid);
    }
}
