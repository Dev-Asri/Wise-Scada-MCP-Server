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
        return MessageBox.Show(owner,message,"Önizle",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    });
    internal static Button Button(Window owner,Workspace ws,string root)
    {
        var button=new Button{Content="Önizle",Padding=new Thickness(14,5,14,5),
            ToolTip="Bekleyen taslak varsa taslağı, yoksa orijinalin çalışma kopyasını Wise SCADA’da gösterir."};
        button.SetResourceReference(FrameworkElement.StyleProperty,"DialogConfirm");
        bool running=false;
        owner.Closing+=(_,e)=>{if(running)e.Cancel=true;};
        button.Click+=async (_,_)=>{
            if(running)return;
            var body=(UIElement)owner.Content;
            var label=button.Content;
            try
            {
                Require(ws.Root==root,"Proje değişti. Pencereyi yeniden açın.");
                running=true;body.IsEnabled=false;button.Content="Hazırlanıyor…";
                await Task.Run(()=>ws.Preview(true,out _,Confirm(owner)));
            }
            catch(Exception ex){MessageBox.Show(owner,ex.Message,"Önizle");}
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
            string reason=windows.Length>1?"Aynı yedeğe ait "+windows.Length+" önizleme açık.":
                !loaded.TryGetValue(Key(window),out var previous)?"Önizleme açık. Açık sürüm doğrulanamadı.":
                previous==revision?"Önizleme açık.":"Önizleme açık. Dosya değişti.";
            if(!confirm(reason+"\n"+path+"\n\nBu yedeğe ait açık önizlemeler kapatılıp güncel dosya tek pencerede yeniden açılacak. Onaylıyor musunuz?"+
                "\n\nKaydedilmemiş düzenlemelerinizi kontrol edin. Wise SCADA kaydetme sorarsa eski içeriği kaydetmek yeni taslağın üzerine yazabilir. Hayır seçerseniz açık pencere öne gelir."))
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
                    "Önizleme kapanmadı. Yeni pencere açılmadı. Wise SCADA’daki iletileri kontrol edin.");
                loaded.TryRemove(id,out _);
            }
            return false;
        }
        finally{foreach(var p in processes)p.Dispose();}
    }
    internal static void Launch(string path,string revision)
    {
        string exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Fultek","Wise SCADA","Wise SCADA.exe");
        Require(File.Exists(exe),"Wise SCADA editörü bulunamadı");
        if(Reuse(path,revision,null))return;
        using var process=Process.Start(new ProcessStartInfo(exe,"\""+path+"\""){WorkingDirectory=Path.GetDirectoryName(exe),UseShellExecute=false});
        var timeout=Stopwatch.StartNew();
        while(timeout.ElapsedMilliseconds<20000&&!process.HasExited)
        {
            if(Matches(process,path)){loaded[Key(process)]=revision;Focus(process);return;}
            System.Threading.Thread.Sleep(200);
        }
        Require(Reuse(path,revision,null),"Wise SCADA açılışı doğrulanamadı. Editördeki iletileri kontrol edin.");
    }
}
