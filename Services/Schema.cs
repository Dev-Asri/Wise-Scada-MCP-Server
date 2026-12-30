using System.Reflection;
namespace WiseScada;

internal static class Schema
{
    public static readonly JArray Tools=Load();
    static JArray Load()
    {
        using var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Tools.json"));
        return JArray.Parse(reader.ReadToEnd());
    }
    public static JArray LocalizedTools()
    {
        if(!Turkish)return Tools;
        var copy=(JArray)Tools.DeepClone();
        foreach(var property in copy.Descendants().OfType<JProperty>().Where(p=>p.Name=="description").ToList())
            if(property.Value.Type==JTokenType.String)property.Value=UiText((string)property.Value);
        return copy;
    }

    public static void Check(string tool,JObject args)
    {
        var root=Tools.SingleOrDefault(x=>(string)x["name"]==tool)?["inputSchema"];
        Require(root!=null,UiText("Unknown tool: ")+tool);
        CheckValue(root,args,root,tool);
        Require(args["project_id"]==null||(string)args["project_id"]=="source",UiText("Only the active project is supported"));
    }
    static void CheckValue(JToken schema,JToken value,JToken root,string field)
    {
        if(schema["$ref"]!=null)schema=root["$defs"][((string)schema["$ref"]).Split('/').Last()];
        if(schema["anyOf"] is JArray options)
        {
            foreach(var opt in options)
            {
                try{CheckValue(opt,value,root,field);return;}
                catch(InvalidDataException){}
            }
            throw new InvalidDataException(UiText("Invalid field ")+field);
        }
        string type=(string)schema["type"];
        bool valid=type switch {
            "object"=>value is JObject,"array"=>value is JArray,"null"=>value.Type==JTokenType.Null,
            "boolean"=>value.Type==JTokenType.Boolean,"integer"=>value.Type==JTokenType.Integer,
            "number"=>value.Type is JTokenType.Float or JTokenType.Integer,"string"=>value.Type==JTokenType.String,_=>false};
        Require(valid,field+UiText(" field type: ")+type);
        if(schema["enum"] is JArray choices)Require(choices.Any(v=>JToken.DeepEquals(value,v)),field);
        if(value is JObject obj)
        {
            if(schema["required"] is JArray req)
                foreach(string name in req.Values<string>())Require(obj[name]!=null,UiText("Missing field ")+name);
            foreach(var p in obj.Properties())
            {
                var sub=schema["properties"]?[p.Name];
                if(sub==null && schema["additionalProperties"] is JToken addl)
                {
                    if(addl.Type==JTokenType.Boolean && (bool)addl) continue;
                    if(addl is JObject addlSchema) { CheckValue(addlSchema,p.Value,root,field+"."+p.Name); continue; }
                }
                Require(sub!=null,UiText("Unknown field ")+p.Name);
                CheckValue(sub,p.Value,root,field+"."+p.Name);
            }
        }
        if(value is JArray items)
        {
            Require(items.Count<=((int?)schema["maxItems"]??10000),field);
            foreach(var item in items)CheckValue(schema["items"],item,root,field);
        }
        if(type=="string")
        {
            string text=(string)value;
            Require(text.Length>=((int?)schema["minLength"]??0)&&text.Length<=((int?)schema["maxLength"]??100000),field);
            if(schema["pattern"]!=null)Require(!text.Contains('\n')&&Regex.IsMatch(text,(string)schema["pattern"]),field);
        }
        if(type=="integer"||type=="number")
        {
            double n=(double)value;
            Require(n>=((double?)schema["minimum"]??double.MinValue)&&n<=((double?)schema["maximum"]??double.MaxValue),field);
        }
    }
}
