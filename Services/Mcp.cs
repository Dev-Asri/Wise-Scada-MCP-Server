using System.Threading;
namespace WiseScada;

internal sealed class Mcp(Workspace ws)
{
    string Mode()
    {
        string path=Path.Combine(ws.State,"mode");
        return File.Exists(path)&&DateTime.UtcNow-File.GetLastWriteTimeUtc(path)<TimeSpan.FromSeconds(6)
            ? File.ReadAllText(path).Trim() : "offline";
    }
    void Event(string tool,string status)
    {
        try{Workspace.Atomic(Path.Combine(ws.State,Guid.NewGuid().ToString("N")+".event"),Json(new{tool,status}));}
        catch(IOException){}
    }
    void Approve(string tool,JObject args)
    {
        string key=Path.Combine(ws.State,Guid.NewGuid().ToString("N"));
        long expires=DateTimeOffset.UtcNow.ToUnixTimeSeconds()+90;
        Workspace.Atomic(key+".request",Json(new{tool,args,expires}));
        try
        {
            while(DateTimeOffset.UtcNow.ToUnixTimeSeconds()<expires)
            {
                if(File.Exists(key+".answer"))
                {
                    Require(File.ReadAllText(key+".answer").Trim()=="yes",UiText("Operation rejected"));
                    return;
                }
                Require(Mode()!="offline",UiText("Approval window closed"));
                Thread.Sleep(200);
            }
            throw new TimeoutException(UiText("Approval timed out"));
        }
        finally {File.Delete(key+".request");File.Delete(key+".answer");}
    }
    object Invoke(JObject parameters)
    {
        string tool=(string)parameters["name"];
        JObject args=(JObject)parameters["arguments"]??new JObject();
        string mode=Mode();
        try
        {
            Schema.Check(tool,args);
            if(mode!="offline") Event(tool,"start");
            bool writes=tool is "backup_project" or "save_project" or "discard_draft" or "add_image" ||
                ((tool is "apply_project_fixes" or "build_project" or "add_symbol" or "set_symbol_style" or "bind_symbol_tag") && (bool?)args["preview"]==false);
            if(writes && mode!="offline" && mode!="auto") Approve(tool,args);
            var result=ws.Call(tool,args);
            if(mode!="offline") Event(tool,"done");
            if(tool=="preview_symbol")return new{structuredContent=result,content=new[]{new{type="image",mimeType="image/png",data=(string)result["png_base64"]}},isError=false};
            return new{structuredContent=result,content=new[]{new{type="text",text=Json(result)}},isError=false};
        }
        catch(Exception e)
        {
            if(mode!="offline")Event(tool,"error");
            return new{isError=true,content=new[]{new{type="text",text=e.Message}}};
        }
    }
    string SkillContent(string name)
    {
        if(!Turkish)return ws.Skills[name];
        using var stream=typeof(Mcp).Assembly.GetManifestResourceStream(name+".tr.md");
        if(stream==null)return ws.Skills[name];
        using var reader=new StreamReader(stream,Utf);
        return reader.ReadToEnd();
    }

    object Dispatch(string method,JObject p)
    {
        Turkish=SavedTurkish(ws.State);
        switch(method)
        {
            case "initialize":
                var version=(string)p["protocolVersion"];
                return new{protocolVersion=version is "2024-11-05" or "2025-03-26" or "2025-06-18" or "2025-11-25"?version:"2025-06-18",
                    serverInfo=new{name="Wise Scada MCP Server (non official)",version="1.0.0"},capabilities=new{tools=new{},resources=new{}}};
            case "ping":return new{};
            case "tools/list":return new{tools=Schema.LocalizedTools()};
            case "tools/call":return Invoke(p);
            case "resources/list":return new{resources=ws.Skills.Keys.Select(name=>new{name,uri="wise://skills/"+name,mimeType="text/markdown"})};
            case "resources/templates/list":return new{resourceTemplates=new[]{new{name="skill",uriTemplate="wise://skills/{name}"}}};
            case "resources/read":
                string uri=(string)p["uri"];
                string skill=ws.Skills.Keys.Single(n=>"wise://skills/"+n==uri);
                return new{contents=new[]{new{uri,text=SkillContent(skill),mimeType="text/markdown"}}};
            default:throw new NotSupportedException(method);
        }
    }
    public void Run()
    {
        using var input=new StreamReader(Console.OpenStandardInput(),Utf);
        using var output=new StreamWriter(Console.OpenStandardOutput(),Utf){AutoFlush=true,NewLine="\n"};
        string line;
        while((line=input.ReadLine())!=null)
        {
            JToken id=null;
            try
            {
                var msg=Parse(line);
                if(!msg.TryGetValue("id",out id)||msg["method"]==null)continue;
                var result=Dispatch((string)msg["method"],(JObject)msg["params"]??new JObject());
                output.WriteLine(Json(new{jsonrpc="2.0",id,result}));
            }
            catch(Exception e)
            {
                int code=e is NotSupportedException?-32601:e is JsonReaderException?-32700:-32602;
                output.WriteLine(Json(new{jsonrpc="2.0",id,error=new{code,message=e.Message}}));
            }
        }
    }
}
