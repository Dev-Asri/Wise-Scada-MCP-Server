using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace WiseScada;

internal sealed partial class Project
{
    // Match the exact primitive field layout written by BinProp(decimal).
    // No project types are instantiated when inspecting a property.
    internal static bool TryReadDecimal(byte[] raw,out decimal value)
    {
        value=0;
        const string format="\u000eSystem.Decimal\u0004\0\0\0\u0005flags\u0002hi\u0002lo\u0003mid\0\0\0\0\b\b\b\b";
        if(raw.Length!=82||raw[17]!=4||raw[81]!=11||Encoding.ASCII.GetString(raw,22,43)!=format)return false;
        try
        {
            value=new decimal(new[]{BitConverter.ToInt32(raw,73),BitConverter.ToInt32(raw,77),
                BitConverter.ToInt32(raw,69),BitConverter.ToInt32(raw,65)});
            return true;
        }
        catch(ArgumentException){return false;}
    }
}

// Extract literal assignments without evaluating any project script.
internal sealed class TagDetails
{
    readonly Dictionary<string,List<string>> settings=new();
    readonly Dictionary<string,string> routes=new();
    public string Route(string name)=>routes.TryGetValue(name,out var target)?target:null;
    public TagDetails(string code)
    {
        var nodes=CSharpSyntaxTree.ParseText(code).GetRoot().DescendantNodes().ToList();
        var names=new Dictionary<string,string>();
        foreach(var declaration in nodes.OfType<VariableDeclaratorSyntax>())
        {
            var expression=declaration.Initializer?.Value;
            if(expression==null)continue;
            foreach(var call in expression.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>())
            {
                if(call.Expression.ToString() is not ("FindCtrl" or "Lookup" or "form.Controls.Find"))continue;
                var literal=call.ArgumentList.Arguments.Select(a=>a.Expression).OfType<LiteralExpressionSyntax>()
                    .FirstOrDefault(l=>l.Token.Value is string);
                if(literal!=null)names[declaration.Identifier.ValueText]=literal.Token.ValueText;
            }
        }
        foreach(var a in nodes.OfType<AssignmentExpressionSyntax>())
        {
            if(a.Left is not MemberAccessExpressionSyntax member)continue;
            string variable=member.Expression.ToString();
            if(!names.TryGetValue(variable,out var name))continue;
            string property=member.Name.Identifier.ValueText;
            if(property=="Click")
            {
                foreach(var call in a.Right.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>())
                {
                    var args=call.ArgumentList.Arguments;
                    if(call.Expression.ToString()=="SCADAFunctionRun"&&args.Count>1&&
                        args[0].Expression.ToString()=="\"Screen\""&&args[1].Expression is LiteralExpressionSyntax page)
                        routes[name]=page.Token.ValueText;
                }
                continue;
            }
            if(property is not ("Minimum" or "Maximum" or "Enabled" or "Visible"))continue;
            var right=a.Right;
            while(right is AssignmentExpressionSyntax nested)right=nested.Right;
            string val=right.ToString();
            if(!Regex.IsMatch(val,@"^(?:true|false|[+-]?\d+(?:\.\d+)?[mMdDfF]?)$"))val=UiText("Dynamic");
            string key=name+"/"+property;
            if(!settings.TryGetValue(key,out var list))settings[key]=list=new List<string>();
            if(!list.Contains(val))list.Add(val);
        }
    }
    public string Read(JToken item,string field)
    {
        var props=(JObject)item["properties"];
        var rules=(JObject)item["rules"];
        string shortName=field switch{"Minimum"=>"Min","Maximum"=>"Max","Enabled"=>"Enable",_=>field};
        var result=new List<string>();
        foreach(var p in props.Properties())
        {
            var key=Regex.Replace(p.Name,@"^WiseProperties_|[\s_]","",RegexOptions.IgnoreCase);
            if(!key.Equals(field,StringComparison.OrdinalIgnoreCase)&&!key.Equals(shortName,StringComparison.OrdinalIgnoreCase))continue;
            if(rules[p.Name]!=null)result.Add(UiText("Condition · ")+rules[p.Name]);
            else if(p.Value.Type==JTokenType.Boolean)result.Add((bool)p.Value?UiText("Yes"):UiText("No"));
            else if(p.Value.Type==JTokenType.Object)result.Add(UiText("Unreadable"));
            else if(!string.IsNullOrWhiteSpace(p.Value.ToString()))result.Add(p.Value.ToString());
        }
        if(settings.TryGetValue(item["name"]+"/"+field,out var scriptValues))
            result.Add(string.Join(" / ",scriptValues)+" (script)");
        return result.Count>0?string.Join(" · ",result):UiText("No record");
    }
}
