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
    public static void Check(string tool,JObject args)
    {
        var root=Tools.SingleOrDefault(x=>(string)x["name"]==tool)?["inputSchema"];
        Require(root!=null,"Bilinmeyen araç: "+tool);
        CheckValue(root,args,root,tool);
        Require(args["project_id"]==null||(string)args["project_id"]=="source","Yalnız aktif proje desteklenir");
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
            throw new InvalidDataException("Geçersiz alan "+field);
        }
        string type=(string)schema["type"];
        bool valid=type switch {
            "object"=>value is JObject,"array"=>value is JArray,"null"=>value.Type==JTokenType.Null,
            "boolean"=>value.Type==JTokenType.Boolean,"integer"=>value.Type==JTokenType.Integer,
            "number"=>value.Type is JTokenType.Float or JTokenType.Integer,"string"=>value.Type==JTokenType.String,_=>false};
        Require(valid,field+" alan türü: "+type);
        if(schema["enum"] is JArray choices)Require(choices.Any(v=>JToken.DeepEquals(value,v)),field);
        if(value is JObject obj)
        {
            if(schema["required"] is JArray req)
                foreach(string name in req.Values<string>())Require(obj[name]!=null,"Eksik alan "+name);
            foreach(var p in obj.Properties())
            {
                var sub=schema["properties"]?[p.Name];
                Require(sub!=null,"Bilinmeyen alan "+p.Name);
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
