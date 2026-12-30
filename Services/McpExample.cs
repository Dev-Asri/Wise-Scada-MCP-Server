namespace WiseScada;

internal sealed class McpExample
{
    public string Name {get;set;}
    public string Tr=>Localized(false,En);
    public string En {get;set;}
    public string BodyTR=>Localized(false,BodyEN);
    public string BodyEN {get;set;}
    public int Group {get;set;}
    public JObject Arguments {get;set;}
    public static readonly McpExample[] All=Load();
    static McpExample[] Load()
    {
        using var reader=new StreamReader(typeof(McpExample).Assembly.GetManifestResourceStream("McpExamples.json"),Utf);
        return JArray.Parse(reader.ReadToEnd()).ToObject<McpExample[]>();
    }
    public bool Resource=>Group==8;
    public bool Scenario=>Group==7;
    public bool Approval=>Name is "save_project" or "discard_draft" or "backup_project" or "add_image" or "select_project";
    public bool Preview=>Arguments["preview"]!=null;
    public string Title(bool en)=>(en?En:Tr)+" · "+Name;
    public string Goal(bool en)=>en?BodyEN:BodyTR;
    public string Section(bool en)=>Group switch {
        0=>Localized(en,"Projects and help"),
        1=>Localized(en,"Drafts and backups"),
        2=>Localized(en,"Screens and tags"),
        3=>Localized(en,"Diagnostics"),
        4=>"TIA Portal",
        5=>Localized(en,"Project data"),
        6=>Localized(en,"Symbols"),
        7=>Localized(en,"Design examples"),
        9=>"Flows",
        _=>Localized(en,"Skill resources")
    };
    public string Code=>new JObject {
        ["method"]=Resource?"resources/read":"tools/call",
        ["params"]=Resource?Arguments.DeepClone():new JObject {["name"]=Name,["arguments"]=Arguments.DeepClone()}
    }.ToString();

    public string Rule(bool en)=>Approval
        ? (Localized(en,"Plan only. Do not execute this call without separate explicit approval."))
        : Preview ? (Localized(en,"Keep preview=true. Do not stage or save changes."))
        : (Localized(en,"Read only. Make no project changes."));

    public string Description(bool en)
    {
        if(Resource) return (Localized(en,"Read the local workflow via resources/read. Confirm its URI with list_skills."))+"\n"+Rule(en);
        var schema=Schema.Tools.Single(t=>(string)t["name"]==Name)["inputSchema"];
        var required=schema["required"]?.Values<string>().ToArray()??Array.Empty<string>();
        var optional=((JObject)schema["properties"]).Properties().Select(p=>p.Name).Except(required);
        return Section(en)+" · "+Rule(en)+"\n"+
            (Localized(en,"Required fields: "))+string.Join(", ",required.DefaultIfEmpty("—"))+
            "\n"+(Localized(en,"Optional fields: "))+string.Join(", ",optional.DefaultIfEmpty("—"));
    }

    public void Validate(JObject call)
    {
        Require(call.Count==2 && (string)call["method"]==(Resource?"resources/read":"tools/call") && call["params"] is JObject,"method / params");
        var p=(JObject)call["params"];
        if(Resource){ Require(JToken.DeepEquals(p,Arguments),"uri"); return; }
        Require(p.Count==2 && (string)p["name"]==Name && p["arguments"] is JObject,Name+" / arguments");
        var args=(JObject)p["arguments"];
        Schema.Check(Name,args);
        if(Preview) Require((bool?)args["preview"]==true,"preview=true");
    }
}
