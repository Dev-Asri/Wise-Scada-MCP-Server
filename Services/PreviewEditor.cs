using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;

namespace WiseScada;

internal static class PreviewEditor
{
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr handle);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr handle);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr handle,int command);

    internal static Func<string,bool> Confirm(Window owner)=>message=>owner.Dispatcher.Invoke(()=>{
        return AppDialog.Show(owner,message,UiText("Preview"),MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    });
    internal static Button Button(Window owner,Workspace ws,string root)
    {
        var button=new Button{Content=UiText("Preview"),Padding=new Thickness(14,5,14,5),
            ToolTip=UiText("Open the pending draft or a working copy of the original in Wise SCADA.")};
        button.SetResourceReference(FrameworkElement.StyleProperty,"DialogConfirm");
        bool running=false;
        owner.Closing+=(_,e)=>{if(running)e.Cancel=true;};
        button.Click+=async (_,_)=>{
            if(running)return;
            var body=(UIElement)owner.Content;
            var label=button.Content;
            try
            {
                Require(ws.Root==root,UiText("Project changed. Reopen the window."));
                running=true;body.IsEnabled=false;button.Content=UiText("Preparing…");
                await Task.Run(()=>ws.Preview(true,out _,Confirm(owner)));
            }
            catch(Exception ex){AppDialog.Show(owner,ex.Message,UiText("Preview"),MessageBoxButton.OK,MessageBoxImage.Error);}
            finally{running=false;body.IsEnabled=true;button.Content=label;}
        };
        return button;
    }
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string,string> loaded=new();
    static string Key(Process process)=>process.Id+"-"+process.StartTime.ToUniversalTime().Ticks;
    static bool Matches(Process process,string path)
    {
        try
        {
            process.Refresh();
            return !process.HasExited&&process.MainWindowHandle!=IntPtr.Zero&&
                string.Equals(Workspace.ParseWscadaPathFromText(process.MainWindowTitle,Path.GetDirectoryName(path),true),
                    path,StringComparison.OrdinalIgnoreCase);
        }
        catch(InvalidOperationException){return false;}
        catch(System.ComponentModel.Win32Exception){return false;}
    }
    static void Focus(Process process)
    {
        var handle=process.MainWindowHandle;
        if(IsIconic(handle))ShowWindowAsync(handle,9);
        SetForegroundWindow(handle);
    }
    internal static bool Reuse(string path,string revision,Func<string,bool> confirm)
    {
        var processes=Process.GetProcessesByName("Wise SCADA");
        try
        {
            var windows=processes.Where(p=>Matches(p,path)).ToArray();
            if(windows.Length==0)return false;
            var window=windows[0];
            if(confirm==null){Focus(window);return true;}
            string reason=windows.Length>1?UiText("Open previews for this copy: ")+windows.Length+UiText(" open."):
                !loaded.TryGetValue(Key(window),out var previous)?UiText("Preview open. Unable to verify the open version."):
                previous==revision?UiText("Preview open."):UiText("Preview open. The file changed.");
            if(!confirm(reason+"\n"+path+UiText("\n\nClose previews for this copy and reopen the latest version in one window?")+
                UiText("\n\nCheck unsaved changes. Saving older content when Wise SCADA prompts may overwrite the new draft. Choose No to bring the open window forward.")))
            {
                if(Matches(window,path))Focus(window);
                return true;
            }
            foreach(var p in windows)
            {
                if(!Matches(p,path))continue;
                var id=Key(p);
                Focus(p);
                Require(Matches(p,path)&&p.CloseMainWindow()&&p.WaitForExit(20000),
                    UiText("Preview did not close. No new window opened. Check messages in Wise SCADA."));
                loaded.TryRemove(id,out _);
            }
            return false;
        }
        finally{foreach(var p in processes)p.Dispose();}
    }
    internal static bool IsOpen(string path)
    {
        var processes=Process.GetProcessesByName("Wise SCADA");
        try{return processes.Any(p=>Matches(p,path));}
        finally{foreach(var p in processes)p.Dispose();}
    }
    internal static bool CloseIfOpen(string path)
    {
        var processes=Process.GetProcessesByName("Wise SCADA");
        try
        {
            var windows=processes.Where(p=>Matches(p,path)).ToArray();
            if(windows.Length==0)return false;
            foreach(var p in windows)
            {
                if(!Matches(p,path))continue;
                var id=Key(p);
                Focus(p);
                Require(Matches(p,path)&&p.CloseMainWindow()&&p.WaitForExit(20000),
                    UiText("Original project in Wise SCADA did not close. Check prompts in Wise SCADA and try again."));
                loaded.TryRemove(id,out _);
            }
            return true;
        }
        finally{foreach(var p in processes)p.Dispose();}
    }
    internal static void Launch(string path,string revision)
    {
        string exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Fultek","Wise SCADA","Wise SCADA.exe");
        Require(File.Exists(exe),UiText("Wise SCADA editor not found"));
        if(Reuse(path,revision,null))return;
        using var process=Process.Start(new ProcessStartInfo(exe,"\""+path+"\""){WorkingDirectory=Path.GetDirectoryName(exe),UseShellExecute=false});
        var timeout=Stopwatch.StartNew();
        while(timeout.ElapsedMilliseconds<20000&&!process.HasExited)
        {
            if(Matches(process,path)){loaded[Key(process)]=revision;Focus(process);return;}
            System.Threading.Thread.Sleep(200);
        }
        Require(Reuse(path,revision,null),UiText("Could not confirm Wise SCADA startup. Check editor messages."));
    }
}
