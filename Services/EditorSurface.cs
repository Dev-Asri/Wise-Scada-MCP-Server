using System.Windows;
using System.Runtime.InteropServices;
using System.Diagnostics;
namespace WiseScada;

internal sealed class EditorSurface
{
    [StructLayout(LayoutKind.Sequential)] struct Box {public int left,top,right,bottom;}
    delegate bool Visitor(IntPtr h,IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h,Visitor visit,IntPtr data);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,int cmd);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Box rect);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder text,int n);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder text,int n);
    [DllImport("user32.dll")] static extern int GetWindowLongW(IntPtr h,int index);
    [DllImport("user32.dll")] static extern int SetWindowLongW(IntPtr h,int index,int value);
    public static void PassThrough(IntPtr h)
    {
        const int transparent=0x20,noActivate=0x08000000;
        SetWindowLongW(h,-20,GetWindowLongW(h,-20)|transparent|noActivate);
        Require((GetWindowLongW(h,-20)&transparent)!=0,UiText("Cannot initialize transparent overlay"));
    }
    static Rect Bounds(IntPtr h)=>GetWindowRect(h,out var b)&&b.right>b.left&&b.bottom>b.top
        ?new Rect(b.left,b.top,b.right-b.left,b.bottom-b.top):Rect.Empty;
    static string Caption(IntPtr h)
    {
        var text=new StringBuilder(1024);GetWindowText(h,text,text.Capacity);return text.ToString();
    }
    IntPtr main,surface;
    readonly Dictionary<JToken,IntPtr> matched=new();
    public void Reset(){main=surface=IntPtr.Zero;matched.Clear();}
    public bool Locate(string root,string home,JArray pages,out JToken page,out Rect clip)
    {
        page=null;clip=Rect.Empty;
        var front=GetForegroundWindow();
        if(front==IntPtr.Zero)return false;
        string path=Workspace.ParseWscadaPathFromText(Caption(front),home);
        if(path==null||!string.Equals(Path.GetDirectoryName(path),root.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))return false;
        if(main!=front)
        {
            if(GetWindowThreadProcessId(front,out var pid)==0)return false;
            using var process=Process.GetProcessById(pid);
            if(!string.Equals(process.ProcessName,"Wise SCADA",StringComparison.OrdinalIgnoreCase))return false;
            main=front;
        }
        return FindSurface(main,pages,out page,out clip);
    }
    internal bool FindSurface(IntPtr window,JArray pages,out JToken page,out Rect clip)
    {
        page=null;clip=Rect.Empty;
        IntPtr mdi=IntPtr.Zero;
        var cls=new StringBuilder(128);
        EnumChildWindows(window,(h,_)=>{
            GetClassName(h,cls,128);
            if(cls.ToString().IndexOf("MDICLIENT",StringComparison.OrdinalIgnoreCase)<0)return true;
            mdi=h;return false;
        },IntPtr.Zero);
        if(mdi==IntPtr.Zero)return false;
        var active=GetWindow(mdi,5);
        if(active==IntPtr.Zero||!IsWindowVisible(active))return false;
        var title=Caption(active).Trim().TrimEnd('*').TrimEnd();
        var name=Regex.Replace(title,@"^\[\d+\]\s*","");
        page=pages.FirstOrDefault(p=>(string)p["name"]==name);
        if(page==null)return false;
        IntPtr found=IntPtr.Zero;
        EnumChildWindows(active,(h,_)=>{
            if(!IsWindowVisible(h)||GetWindow(h,5)==IntPtr.Zero||Caption(h).Trim().TrimEnd('*').TrimEnd()!=title)return true;
            found=h;return false;
        },IntPtr.Zero);
        if(found==IntPtr.Zero)return false;
        if(found!=surface){matched.Clear();surface=found;}
        clip=Bounds(surface);
        for(var h=GetParent(surface);h!=IntPtr.Zero;h=GetParent(h))
        {
            clip.Intersect(Bounds(h));
            if(h==window)break;
        }
        return !clip.IsEmpty&&clip.Width>0&&clip.Height>0;
    }
    public List<(JToken item,Rect box)> Match(JToken page,Func<JToken,Rect> bounds)
    {
        var result=new List<(JToken,Rect)>();
        var origin=Bounds(surface);
        var children=new Dictionary<IntPtr,Rect>();
        for(var h=GetWindow(surface,5);h!=IntPtr.Zero && !children.ContainsKey(h);h=GetWindow(h,2))
            children[h]=Bounds(h);
        var eligible=page["items"].Where(x=>(string)x["status"]!="static").ToList();
        var taken=new HashSet<IntPtr>();
        foreach(var item in eligible)
        {
            if(!matched.TryGetValue(item,out var handle)||!children.ContainsKey(handle))continue;
            taken.Add(handle);
            if(IsWindowVisible(handle)&&!children[handle].IsEmpty)result.Add((item,children[handle]));
        }
        foreach(var item in eligible)
        {
            if(matched.TryGetValue(item,out var previous)&&children.ContainsKey(previous))continue;
            var local=bounds(item);
            var candidates=children.Where(c=>!taken.Contains(c.Key)&&!c.Value.IsEmpty&&
                Math.Abs(c.Value.X-origin.X-local.X)<=2&&Math.Abs(c.Value.Y-origin.Y-local.Y)<=2&&
                Math.Abs(c.Value.Width-local.Width)<=4&&Math.Abs(c.Value.Height-local.Height)<=4).Take(2).ToList();
            if(candidates.Count!=1)continue;
            var hit=candidates[0];matched[item]=hit.Key;taken.Add(hit.Key);
            if(IsWindowVisible(hit.Key))result.Add((item,hit.Value));
        }
        return result;
    }
}
