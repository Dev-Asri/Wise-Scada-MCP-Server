namespace WiseScada;
internal sealed partial class Project
{
    static readonly Lazy<Dictionary<Type,Dictionary<string,byte[]>>> PropertyEnums=new(()=>
        new[]{typeof(System.Windows.Forms.BorderStyle),typeof(System.Windows.Forms.HorizontalAlignment),typeof(System.Drawing.ContentAlignment)}
        .ToDictionary(t=>t,t=>Enum.GetNames(t).ToDictionary(n=>n,n=>BinProp(Enum.Parse(t,n)))));
    static Type EnumType(string field,string type)=>field=="BorderStyle"?typeof(System.Windows.Forms.BorderStyle):
        type is "TextBox" or "NumericUpDown"?typeof(System.Windows.Forms.HorizontalAlignment):typeof(System.Drawing.ContentAlignment);
    internal static string[] Choices(string field,bool horizontal)=>PropertyEnums.Value[EnumType(field,horizontal?"TextBox":"Label")].Keys.ToArray();
    internal static string EnumLabel(string field,string type,byte[] bytes)
    {
        foreach(var option in PropertyEnums.Value[EnumType(field,type)])
            if(option.Value.SequenceEqual(bytes))return option.Key;
        return null;
    }
    internal static Dictionary<string,string> BulkFields=>new(){
        ["Tag"]=UiText("Tag binding"),["Minimum"]="Min",["Maximum"]="Max",
        ["Enabled"]=UiText("Enabled"),["Visible"]=UiText("Visible"),
        ["WiseProperties_Unit"]=UiText("Unit"),["DecimalPlaces"]=UiText("Decimal places"),
        ["ReadOnly"]=UiText("Read only"),["Text"]=UiText("Text"),
        ["BackColor"]=UiText("Background"),["ForeColor"]=UiText("Foreground"),["FillColor"]=UiText("Fill"),
        ["FontFamily"]=UiText("Font family"),["FontSize"]=UiText("Font size"),["FontBold"]=UiText("Bold"),
        ["TextAlign"]=UiText("Text alignment"),["BorderStyle"]=UiText("Border"),["AutoSize"]=UiText("Auto size"),
        ["X"]="X",["Y"]="Y",["Width"]=UiText("Width"),["Height"]=UiText("Height"),
        ["symbol_color"]=UiText("Inactive color"),["symbol_on_color"]=UiText("Active color")
    };
    internal static bool Accepts(string field,string type)=>field switch{
        "Tag"=>type is "Label" or "TextBox" or "NumericUpDown" or "ProgressBar" or "CircularGauge" or "LinearGauge" or "NumericIndicator" or "CheckBox" or "Button" or "Symbol",
        "Minimum" or "Maximum" or "DecimalPlaces"=>type=="NumericUpDown",
        "WiseProperties_Unit"=>type is "Label" or "NumericIndicator",
        "ReadOnly"=>type is "TextBox" or "NumericUpDown",
        "Text"=>type is "Button" or "Label" or "GroupBox" or "CheckBox",
        "symbol_color" or "symbol_on_color"=>type=="Symbol",
        "FillColor"=>type=="Ellipse",
        "TextAlign"=>type is "Label" or "Button" or "CheckBox" or "TextBox" or "NumericUpDown",
        "BorderStyle"=>type is "Label" or "Panel" or "TextBox" or "NumericUpDown" or "PictureBox" or "AlarmView",
        "AutoSize"=>type is "Label" or "Button" or "CheckBox",
        "BackColor" or "ForeColor"=>type!="Symbol"&&type!="Ellipse",
        "FontFamily" or "FontSize" or "FontBold"=>type is "Button" or "Label" or "GroupBox" or "CheckBox" or "TextBox" or "NumericUpDown",
        "X" or "Y" or "Width" or "Height" or "Enabled" or "Visible"=>true,_=>false};

    internal static JToken BulkValue(JToken props,string field)
    {
        if(field=="Tag")return props["symbol"]?["symbol_tag"]??props["WiseProperties_Tag"];
        if(field=="X"||field=="Y")return (props["Location"] as JArray)?[field=="X"?0:1];
        if(field=="Width"||field=="Height")return (props["Size"] as JArray)?[field=="Width"?0:1];
        if(field=="FontFamily")return props["Font"]?["family"];
        if(field=="FontSize")return props["Font"]?["size"];
        if(field=="FontBold"&&props["Font"]?["style"]!=null)return ((int)props["Font"]["style"]&1)!=0;
        if(field.StartsWith("symbol_"))return props["symbol"]?[field];
        return props[field];
    }
    internal static decimal Number(string text)
    {
        Require(decimal.TryParse(text.Trim().Replace(',','.'),NumberStyles.AllowDecimalPoint|NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture,out decimal n),UiText("Enter a valid number."));
        return n;
    }
    internal void ApplyBulk(JObject plan)
    {
        Require(Revision(Data)==(string)plan["fingerprint"],UiText("The project changed. Refresh the tag view."));
        string field=(string)plan["field"];
        var updates=plan.Rows("updates").ToList();
        Require(BulkFields.ContainsKey(field)&&updates.Count!=0,UiText("Select a field and a control."));
        var tags=Tags().ToDictionary(x=>(string)x["name"],x=>(string)x["type"]);
        foreach(var group in updates.GroupBy(x=>(int)x["screenId"]))
        {
            var page=Screen(group.Key);
            var controls=page.Controls.ToDictionary(c=>c.Name);
            var seen=new HashSet<string>();
            foreach(var update in group)
            {
                string name=(string)update["name"],value=(string)update["value"];
                var c=controls[name];
                string type=c.Fields[2],context=page.Name+" / "+name+" · ";
                Require(seen.Add(name)&&Accepts(field,type),context+UiText("This control does not support this property."));
                var props=c.View()["properties"];
                Require(BulkValue(props,field) is not JObject,context+UiText("Cannot read the current property."));
                switch(field)
                {
                    case "TextAlign":case "BorderStyle":
                        var choices=PropertyEnums.Value[EnumType(field,type)];
                        if(field=="TextAlign" && value is "Left" or "Center" or "Right" && type is not ("TextBox" or "NumericUpDown"))
                            value="Middle"+value;
                        Require(choices.TryGetValue(value,out var encoded),context+UiText("Invalid alignment or border."));
                        c.Props[field]=encoded;
                        break;
                    case "X":case "Y":case "Width":case "Height":
                        var loc=c.Pair("Location");var size=c.Pair("Size");var limit=page.Pair("Size");
                        Require(int.TryParse(value,out var number)&&number>=0,context+UiText("Enter a nonnegative integer."));
                        bool position=field=="X"||field=="Y";
                        (position?loc:size)[field=="X"||field=="Width"?0:1]=number;
                        Require(size[0]>0&&size[1]>0&&loc[0]>=0&&loc[1]>=0&&(long)loc[0]+size[0]<=limit[0]&&(long)loc[1]+size[1]<=limit[1],context+UiText("Control exceeds screen bounds."));
                        string key=position?"Location":"Size";
                        var pair=position?loc:size;
                        c.Props[key]=Geometry(c,key,pair[0],pair[1]);
                        if(!position&&type=="Symbol")
                        {
                            Require(props["symbol"]?["symbol_id"]!=null,context+UiText("Missing symbol ID."));
                            ApplySymbol(c,new JObject{{"width",size[0]},{"height",size[1]}},tags);
                        }
                        break;
                    case "FontFamily":case "FontSize":case "FontBold":
                        var font=props["Font"] as JObject;
                        string family=field=="FontFamily"?value.Trim():(string)font?["family"]??"Segoe UI";
                        float points=field=="FontSize"?(float)Number(value):(float?)font?["size"]??10f;
                        int style=(int?)font?["style"]??0;
                        if(field=="FontFamily"&&plan["chosenFont"] is JObject chosen)
                        {
                            points=(float)chosen["size"];
                            style=(int)chosen["style"];
                            Require(style>=0&&style<=15,context+UiText("Invalid font style."));
                        }
                        Require(family.Length>0&&family.Length<=128&&points>=6&&points<=120,context+UiText("Specify a font and a size from 6 to 120 points."));
                        if(field=="FontBold")style=bool.Parse(value)?style|1:style&~1;
                        c.Props["Font"]=Pack(w=>{w.Write("font");w.Write(family);w.Write(points);w.Write(style);w.Write(3);w.Write((byte)162);});
                        break;
                    case "BackColor":case "ForeColor":case "FillColor":
                        c.Props[field]=ColorProp(value);break;
                    case "symbol_color":case "symbol_on_color":
                        Require(props["symbol"]?["symbol_id"]!=null,context+UiText("Missing symbol ID."));
                        Require(Regex.IsMatch(value,@"^#[0-9a-fA-F]{6}\z"),UiText("Use #RRGGBB for colors."));
                        ApplySymbol(c,new JObject{{field,value}},tags);break;
                    case "Tag":
                        Require(tags.TryGetValue(value,out var dataType)&&Fits(type,dataType),context+UiText("Incompatible or undefined tag ")+value);
                        if(type=="Symbol")
                        {
                            Require(props["symbol"]?["symbol_id"]!=null&&dataType=="BOOL",context+UiText("A BOOL tag and a defined symbol are required."));
                            ApplySymbol(c,new JObject{{"symbol_tag",value}},tags);
                        }
                        else c.Props["WiseProperties_Tag"]=Text(value);
                        break;
                    case "Minimum":case "Maximum":
                        decimal n=Number(value);
                        var opposite=props[field=="Minimum"?"Maximum":"Minimum"];
                        Require(opposite==null||opposite.Type is JTokenType.Integer or JTokenType.Float,context+UiText("Cannot read limit."));
                        if(opposite!=null)Require(field=="Minimum"?n<=(decimal)opposite:n>=(decimal)opposite,context+UiText("Minimum cannot exceed maximum."));
                        c.Props[field]=BinProp(n);break;
                    case "DecimalPlaces":
                        Require(int.TryParse(value,out int digits)&&digits>=0&&digits<=28,context+UiText("Enter an integer from 0 to 28."));
                        c.Props[field]=IntProp(digits);break;
                    case "Enabled":case "Visible":case "ReadOnly":case "AutoSize":
                        Require(bool.TryParse(value,out bool flag),context+UiText("Select Yes or No."));
                        c.Props[field]=BoolProp(flag);break;
                    default:
                        Require(value.Length<=1024,context+UiText("Text is too long."));
                        c.Props[field]=Text(value);break;
                }
            }
            Put($"Screen_{group.Key}.bin",w=>{
                w.Write(false);page.Write(w);w.Write(page.Controls.Count);
                foreach(var c in page.Controls)c.Write(w);
            });
        }
    }
}
