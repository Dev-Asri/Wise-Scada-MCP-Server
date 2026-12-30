using System.IO.Compression;
using System.Reflection;
using System.Xml;
using System.Xml.Linq;
namespace WiseScada;

// Wise locates its installed catalog relative to the application domain.
public sealed class SymbolHost : MarshalByRefObject
{
    public override object InitializeLifetimeService()=>null;
    public byte[] RenderPng(byte[] svg,int width,int height)
    {
        var browser=Assembly.LoadFrom(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Wise SCADA.exe")).GetType("WiseSCADA.SymbolBrowser",true);
        using var dialog=(IDisposable)Activator.CreateInstance(browser,true);
        var render=browser.GetMethod("GetImage",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,
            null,new[]{typeof(MemoryStream),typeof(System.Drawing.Size)},null);
        using var source=new MemoryStream(svg);
        using var image=(System.Drawing.Image)render.Invoke(dialog,new object[]{source,new System.Drawing.Size(width,height)});
        if(image==null)throw new InvalidDataException(UiText("Cannot render Wise symbol"));
        using var output=new MemoryStream();
        image.Save(output,System.Drawing.Imaging.ImageFormat.Png);
        return output.ToArray();
    }
    public bool Verify(MemoryStream[] states)
    {
        var browser=Assembly.LoadFrom(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Wise SCADA.exe")).GetType("WiseSCADA.SymbolBrowser",true);
        using var dialog=(IDisposable)Activator.CreateInstance(browser,true);
        var render=browser.GetMethod("GetImage",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,
            null,new[]{typeof(MemoryStream),typeof(System.Drawing.Size)},null);
        System.Drawing.Bitmap Draw(MemoryStream stream)=>(System.Drawing.Bitmap)render.Invoke(dialog,new object[]{stream,new System.Drawing.Size(96,96)});
        using var off=Draw(states[0]);
        using var on=Draw(states[1]);
        return off!=null && on!=null && Enumerable.Range(0,off.Width).Any(x=>
            Enumerable.Range(0,off.Height).Any(y=>off.GetPixel(x,y)!=on.GetPixel(x,y)));
    }
    public byte[] Read(string id)
    {
        var browser=Assembly.LoadFrom(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Wise SCADA.exe"))
            .GetType("WiseSCADA.SymbolBrowser",true);
        var files=(IReadOnlyDictionary<string,byte[]>)browser.GetMethod("GetSymbolFiles",
            BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic).Invoke(null,null);
        var key=files.Keys.SingleOrDefault(k=>string.Equals(k.Replace('\\','/'),id+".svg",StringComparison.OrdinalIgnoreCase));
        key??=files.Keys.SingleOrDefault(k=>Path.GetFileNameWithoutExtension(k).Equals(Path.GetFileName(id),StringComparison.OrdinalIgnoreCase));
        if(key==null)throw new InvalidDataException(UiText("Wise SVG not found ")+id);
        return files[key];
    }
}

internal static class Symbols
{
    internal static readonly string Dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Fultek","Wise SCADA");
    static readonly string Archive=Path.Combine(Dir,"symbols.thumbs.zip");
    static readonly Lazy<SymbolHost> Host=new(()=>{
        var domain=AppDomain.CreateDomain("WiseSymbols",null,new AppDomainSetup{ApplicationBase=Dir,ConfigurationFile=Path.Combine(Dir,"Wise SCADA.exe.config")});
        return (SymbolHost)domain.CreateInstanceFromAndUnwrap(typeof(SymbolHost).Assembly.Location,typeof(SymbolHost).FullName);
    });
    static readonly Lazy<string[]> Index=new(()=>{
        using var zip=ZipFile.OpenRead(Archive);
        return zip.Entries.Where(e=>e.FullName.EndsWith(".png")).Select(e=>e.FullName.Substring(0,e.FullName.Length-4))
            .OrderBy(s=>s,StringComparer.Ordinal).ToArray();
    });
    internal static byte[] RenderPng(byte[] svg,int[] size)=>Host.Value.RenderPng(svg,size[0],size[1]);
    internal static bool Verify(MemoryStream[] states)=>Host.Value.Verify(states);
    internal static byte[] Read(string id)
    {
        Require(Index.Value.Contains(id),UiText("Use search_symbols to find a valid symbol_id"));
        return Host.Value.Read(id);
    }
    static string Normalize(string s)=>new string(s.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
    public static JObject Query(string tool,JObject args)
    {
        var ids=Index.Value;
        if(tool=="list_symbol_categories")
            return JObject.FromObject(new{total=ids.Length,categories=ids.GroupBy(s=>s.Split('/')[0]).Select(g=>new{category=g.Key,count=g.Count()})});
        if(tool=="preview_symbol")
        {
            var id=(string)args["symbol_id"];
            Require(ids.Contains(id),UiText("Invalid symbol_id"));
            using var zip=ZipFile.OpenRead(Archive);
            using var stream=zip.GetEntry(id+".png").Open();
            using var buffer=new MemoryStream();
            stream.CopyTo(buffer);
            return JObject.FromObject(new{symbol_id=id,png_base64=Convert.ToBase64String(buffer.ToArray())});
        }
        string category=(string)args["category"],query=Normalize((string)args["query"]??"");
        var matches=ids.Where(s=>(category==null||s.StartsWith(category+"/",StringComparison.OrdinalIgnoreCase))&&Normalize(s).Contains(query)).ToArray();
        return JObject.FromObject(new{total=matches.Length,symbols=matches.Skip((int?)args["offset"]??0).Take((int?)args["limit"]??30)});
    }
}

internal sealed partial class Project
{
    const string SymbolMarker="<!--WiseMCP:";
    static JObject SymbolInfo(Element control)
    {
        if(!control.Props.TryGetValue("DefaultSvg",out var bytes))return null;
        var text=Encoding.UTF8.GetString(bytes);
        int start=text.LastIndexOf(SymbolMarker,StringComparison.Ordinal);
        if(start<0)return null;
        start+=SymbolMarker.Length;
        int end=text.IndexOf("-->",start,StringComparison.Ordinal);
        if(end<=start||end-start>4096)return null;
        try{return JObject.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(text.Substring(start,end-start))));}
        catch(Exception ex) when(ex is FormatException or Newtonsoft.Json.JsonException){return null;}
    }

    static MemoryStream[] ApplySymbol(Element c,JObject item,Dictionary<string,string> tags)
    {
        Require(item["tag"]==null,UiText("Use symbol_tag for symbols"));
        if(c.Props.ContainsKey("SymbolLib")&&!item.Properties().Any(p=>p.Name.StartsWith("symbol_")) &&
            (SymbolInfo(c)==null || (c.Props.ContainsKey("Image") && item["width"]==null && item["height"]==null)))return null;
        var info=SymbolInfo(c)??new JObject();
        foreach(var field in new[]{"symbol_id","symbol_tag","symbol_color","symbol_on_color"})
            if(item[field]!=null)info[field]=item[field];
        string tag=(string)info["symbol_tag"],on=(string)info["symbol_on_color"]??"#16A34A";
        bool bound=!string.IsNullOrEmpty(tag);
        Require(!bound||(tags.TryGetValue(tag,out var type)&&type=="BOOL"),UiText("Symbol requires an existing BOOL tag"));
        using var xml=XmlReader.Create(new MemoryStream(Symbols.Read((string)info["symbol_id"])),
            new XmlReaderSettings{XmlResolver=null,DtdProcessing=DtdProcessing.Ignore});
        var svg=XDocument.Load(xml);
        Require(svg.Root.Name.LocalName=="svg",UiText("Expected SVG"));
        byte[] Render(string color)
        {
            var copy=new XElement(svg.Root);
            if(!string.IsNullOrEmpty(color))
            {
                Require(System.Text.RegularExpressions.Regex.IsMatch(color,@"^#[a-fA-F0-9]{6}\z"),UiText("Color must be #RRGGBB"));
                foreach(var shape in copy.Descendants().Where(e=>e.Name.LocalName is "path" or "rect" or "circle" or "ellipse" or "polygon" or "polyline"))
                {
                    var style=(string)shape.Attribute("style")??"";
                    if((string)shape.Attribute("fill")=="none"||style.Replace(" ","").Contains("fill:none"))continue;
                    shape.SetAttributeValue("fill",color);
                    if(style.Length>0)shape.SetAttributeValue("style",style.TrimEnd(';')+";fill:"+color);
                }
            }
            return Encoding.UTF8.GetBytes(copy.ToString(SaveOptions.DisableFormatting));
        }
        var asm=Assembly.LoadFrom(Path.Combine(Symbols.Dir,"Wise SCADA.exe"));
        var lib=asm.GetType("WiseSCADA.Structures+SymbolLib",true);
        var compare=asm.GetType("WiseSCADA.Structures+Compare",true);
        var data=Activator.CreateInstance(lib);
        var streams=new MemoryStream[bound?2:1];
        var rules=Array.CreateInstance(compare,streams.Length);
        streams[0]=new MemoryStream(Render((string)info["symbol_color"]));
        if(bound)
        {
            var test=Activator.CreateInstance(compare);
            compare.GetField("Tag").SetValue(test,tag);
            compare.GetField("Expression").SetValue(test,"=");
            compare.GetField("Set").SetValue(test,"\"true\"");
            rules.SetValue(test,1);
            streams[1]=new MemoryStream(Render(on));
        }
        lib.GetField("SvgID").SetValue(data,(string)svg.Root.Attribute("id")??Path.GetFileName((string)info["symbol_id"]));
        lib.GetField("Streams").SetValue(data,streams);
        lib.GetField("Conditions").SetValue(data,rules);
        c.Props["SymbolLib"]=BinProp(data);
        var marker=SymbolMarker+Convert.ToBase64String(Encoding.UTF8.GetBytes(info.ToString(Newtonsoft.Json.Formatting.None)))+"-->";
        c.Props["DefaultSvg"]=BinProp(Render(null).Concat(Encoding.UTF8.GetBytes(marker)).ToArray());
        // Designer needs an initial bitmap before Runtime evaluates SymbolLib.
        var size=c.Props.ContainsKey("Size")?c.Pair("Size"):new[]{96,96};
        var png=Symbols.RenderPng(streams[0].ToArray(),size);
        c.Props["Image"]=Pack(w=>{w.Write("image");w.Write(png.Length);w.Write(png);});
        return streams;
    }

    internal static void VerifySymbolDrawing()
    {
        var sample=new JObject{{"symbol_id","Blowers/Blowers01_BeltDrivenBlowerWithGuard"},{"symbol_tag","Test"}};
        var states=ApplySymbol(new Element("1","Fan_0","Symbol",""),sample,new Dictionary<string,string>{{"Test","BOOL"}});
        Require(Symbols.Verify(states),UiText("Symbol states appear identical"));
    }
}
