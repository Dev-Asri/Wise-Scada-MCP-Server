using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using System.Reflection;
using System.Collections.Concurrent;
namespace WiseScada;

internal sealed partial class Project
{
    // Wise Runtime attaches these handlers to an instance of MainClass before invoking Main.
    const string BridgeSource=@" 
public partial class MainClass {
 public event System.Func<string,object> OnTagRead;
 public event System.Func<string,object,bool> OnTagSet;
 public event System.Func<string,System.DateTime> OnTagTimeStampRead,OnTagTimeStampWrite,OnTagTimeStampChanged;
 public event System.Func<string,object,object,object,object,object,bool> OnSCADAFunctionRun;
 public object TagRead(string name)=>OnTagRead?.Invoke(name);
 public bool TagSet(string name,object value)=>OnTagSet?.Invoke(name,value)??false;
 public System.DateTime TagTimeStampRead(string name)=>OnTagTimeStampRead.Invoke(name);
 public System.DateTime TagTimeStampWrite(string name)=>OnTagTimeStampWrite.Invoke(name);
 public System.DateTime TagTimeStampChanged(string name)=>OnTagTimeStampChanged.Invoke(name);
 public bool SCADAFunctionRun(string name,object value1,object value2,object value3,object value4,object value5)
   =>OnSCADAFunctionRun?.Invoke(name,value1,value2,value3,value4,value5)??false;
}";
    static readonly ConcurrentDictionary<string,byte[]> Libraries=new();
    static readonly Lazy<MetadataReference[]> RuntimeRefs=new(()=>new[]{
        typeof(object),typeof(Uri),typeof(Enumerable),typeof(System.Windows.Forms.Form),typeof(System.Drawing.Color),
        typeof(System.Data.DataTable),typeof(System.Xml.XmlDocument),typeof(System.Net.Http.HttpClient),typeof(Microsoft.CSharp.RuntimeBinder.Binder)
    }.Select(t=>t.Assembly.Location).Distinct().Select(file=>(MetadataReference)MetadataReference.CreateFromFile(file)).ToArray());

    static byte[] Library(string name,string code)
    {
        Require(!Regex.IsMatch(code,@"(?m)^\s*#"),UiText("Unsupported script directive: ")+name);
        const string aliases="using BOOL=System.Boolean;using SINT=System.SByte;using USINT=System.Byte;using INT=System.Int16;using UINT=System.UInt16;using DINT=System.Int32;using UDINT=System.UInt32;using LINT=System.Int64;using ULINT=System.UInt64;using REAL=System.Single;using LREAL=System.Double;using STRING=System.String;using DATE=System.DateTime;using TIME=System.DateTime;using DATETIME=System.DateTime;using SHEX=System.String;using HEX=System.String;using DHEX=System.String;using LHEX=System.String;\n";
        var source=aliases+new Regex(@"\bclass\s+MainClass\b").Replace(code,"partial class MainClass",1)+BridgeSource;
        string key=Hash(Utf.GetBytes(name+"\n"+source));
        if(Libraries.TryGetValue(key,out var image))return image;
        var tree=CSharpSyntaxTree.ParseText(source);
        var assembly=CSharpCompilation.Create("Wise_"+key.Substring(0,24),new[]{tree},RuntimeRefs.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,optimizationLevel:OptimizationLevel.Release,deterministic:true));
        var main=assembly.GetTypeByMetadataName("MainClass");
        Require(main!=null && main.GetMembers("Main").OfType<IMethodSymbol>().Any(m=>m.DeclaredAccessibility==Accessibility.Public &&
                !m.IsStatic && m.ReturnsVoid && m.Parameters.Length==0),name+UiText(" MainClass.Main() required"));
        using var output=new MemoryStream();
        var emit=assembly.Emit(output);
        if(!emit.Success)throw new InvalidDataException(name+" "+string.Join("\n",emit.Diagnostics.Where(d=>d.Severity==DiagnosticSeverity.Error).Take(8)));
        image=output.ToArray();
        if(Libraries.Count>=128)Libraries.Clear();
        Libraries[key]=image;
        return image;
    }

    public object Compile()
    {
        var results=new JObject();
        foreach(int id in Ids("Script"))
        {
            var script=ReadScript(id);
            try
            {
                Require(script.Language=="C#",UiText("Only C# is supported"));
                var expected=Library(script.Symbol,script.Code);
                Require(script.Extra.Length>=64 && script.Extra[0]=='M' && script.Extra[1]=='Z',UiText("Runtime library missing. Recompile the script."));
                using var pe=new System.Reflection.PortableExecutable.PEReader(new MemoryStream(script.Extra,false));
                Require(pe.HasMetadata,UiText("Invalid Runtime DLL"));
                var md=System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe);
                var assemblyName=md.GetString(md.GetAssemblyDefinition().Name);
                if(assemblyName.StartsWith("Wise_",StringComparison.Ordinal))
                    Require(script.Extra.SequenceEqual(expected),UiText("Source and Runtime DLL do not match"));
                Require(md.TypeDefinitions.Any(h=>md.GetString(md.GetTypeDefinition(h).Name)=="MainClass"),UiText("MainClass not found"));
                results[script.Symbol]=JObject.FromObject(new{ok=true,library_bytes=script.Extra.Length,diagnostics=""});
            }
            catch(Exception e){results[script.Symbol]=JObject.FromObject(new{ok=false,diagnostics=e.GetBaseException().Message});}
        }
        return new {ok=results.Properties().All(p=>(bool)p.Value["ok"]),scripts=results,
            scope=UiText("Roslyn C# and Wise Runtime events. Project code was not executed.")};
    }
}