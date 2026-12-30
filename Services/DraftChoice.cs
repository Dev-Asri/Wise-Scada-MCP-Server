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
            &&Path.GetFileName(archive).StartsWith(BackupName+"_archive_",StringComparison.Ordinal)
            &&!Directory.Exists(archive)&&!string.Equals(folder,Root,StringComparison.OrdinalIgnoreCase)
            &&(File.GetAttributes(folder)&FileAttributes.ReparsePoint)==0,UiText("Invalid draft archive path."));
        Require(File.ReadAllText(DraftPath)==manifest&&Revision(disk)==sourceId&&PendingDraftId()==draftId,
            UiText("Project or draft changed. Reconnect to check again."));
        Require(!PreviewEditor.Reuse(StagingWscada,"",null),UiText("Close the open draft preview first."));
        Directory.Move(folder,archive);
        try
        {
            EnsureStagingFrom(disk);
            Require(Revision(ReadStagingData(disk))==sourceId&&Revision(Disk())==sourceId,UiText("Copy verification failed."));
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
        return UiText("{0}   ·   {1}\n{2:yyyy-MM-dd HH:mm:ss}\n{3} screens   ·   {4} controls", project.Name, project.Version, modified, ids.Length, ids.Sum(i=>project.Screen(i).Controls.Count));
    }
    public DraftChoice(Workspace ws)
    {
        Title=App.Caption(UiText("Pending draft found"));Width=735;SizeToContent=SizeToContent.Height;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;ResizeMode=ResizeMode.NoResize;
        var disk=ws.Disk();var original=new Project(disk);
        string manifest=File.ReadAllText(ws.DraftPath);
        string sourceId=Revision(disk),draftId=ws.PendingDraftId();
        bool changed=(string)Parse(manifest)["before"]!=sourceId;
        var panel=new StackPanel{Margin=new Thickness(20)};Content=panel;
        panel.Children.Add(new TextBlock{Text=UiText("Which version would you like to use?"),FontSize=19,FontWeight=FontWeights.SemiBold});
        var cards=new System.Windows.Controls.Primitives.UniformGrid{Columns=2,Margin=new Thickness(0,12,0,8)};
        panel.Children.Add(cards);
        void Card(string title,string description,string path)
        {
            cards.Children.Add(new GroupBox{Header=title,Margin=new Thickness(3),Padding=new Thickness(10),
                Content=new TextBlock{Text=description+"\n"+path,TextWrapping=TextWrapping.Wrap,LineHeight=21}});
        }
        Card(UiText("Original"),Describe(original,ws.Root),ws.Root);
        bool valid=true;
        try{Card(UiText("Draft"),Describe(ws.ViewProject(true,out _),ws.StagingDir),ws.StagingDir);}
        catch(Exception e){valid=false;Card(UiText("Cannot read draft"),e.Message,ws.StagingDir);}
        panel.Children.Add(new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,4,4,12),
            Foreground=changed?Brushes.Firebrick:Brushes.DarkSlateBlue,
            Text=changed?UiText("The original changed after the draft was created. Saving over the original is blocked."):
                UiText("Starting over archives the current draft with your approval and creates a new draft.")});
        var buttons=new System.Windows.Controls.Primitives.UniformGrid{Columns=1};panel.Children.Add(buttons);
        void Add(string label,Action action,bool enabled=true,string style="DialogButton")
        {
            var b=new Button{Content=label,IsEnabled=enabled,Margin=new Thickness(4),Padding=new Thickness(10,9,10,9)};
            b.SetResourceReference(StyleProperty,style);buttons.Children.Add(b);
            b.Click+=(_,_)=>{try{action();}catch(Exception e){AppDialog.Show(this,e.Message,Title,MessageBoxButton.OK,MessageBoxImage.Error);}};
        }
        Add(UiText("Continue with draft"),()=>DialogResult=true,valid,"DialogPrimary");
        Add(UiText("Restart from original"),()=>{
            string archive=ws.StagingDir+"_archive_"+DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
            if(AppDialog.Show(this,UiText("The current draft will move to the folder below. A new draft will be created from the original.\n\n")+
                archive+UiText("\n\nContinue?"),Title,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            ws.StartFreshDraft(archive,sourceId,draftId,manifest);DialogResult=true;
        });
        Add(UiText("Compare original and draft"),()=>{
            var result=ws.Call("compare_projects",new JObject());
            var tabs=new TabControl();
            foreach(var group in new[]{"objects","files"})
            {
                var list=new List<string>();
                foreach(var pair in new[]{("added",UiText("Added")),("changed",UiText("Changed")),("removed",UiText("Removed"))})
                {
                    var names=result[group][pair.Item1].Values<string>().ToArray();
                    list.Add($"{pair.Item2} ({names.Length})");
                    list.AddRange(names.Select(n=>"    "+n));list.Add("");
                }
                tabs.Items.Add(new TabItem{Header=group=="objects"?UiText("Controls"):UiText("Files"),Content=new TextBox{
                    Text=string.Join(Environment.NewLine,list),IsReadOnly=true,Padding=new Thickness(10),
                    VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto}});
            }
            new Window{Title=App.Caption(UiText("Original → Draft")),Owner=this,Width=720,Height=510,Content=tabs,WindowStartupLocation=WindowStartupLocation.CenterOwner}.ShowDialog();
        },valid);
    }
}
