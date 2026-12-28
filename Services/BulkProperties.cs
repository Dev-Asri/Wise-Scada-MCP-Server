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
    internal static readonly Dictionary<string,string> BulkFields=new(){
        ["Tag"]="Tag bağlantısı",["Minimum"]="Min",["Maximum"]="Max",
        ["Enabled"]="Enabled · Etkin",["Visible"]="Visible · Görünür",
        ["WiseProperties_Unit"]="Birim",["DecimalPlaces"]="Ondalık basamak",
        ["ReadOnly"]="Salt okunur",["Text"]="Metin",
        ["BackColor"]="Arka plan",["ForeColor"]="Ön plan",["FillColor"]="Dolgu",
        ["FontFamily"]="Yazı tipi",["FontSize"]="Punto",["FontBold"]="Kalın",
        ["TextAlign"]="Metin hizası",["BorderStyle"]="Kenarlık",["AutoSize"]="Otomatik boyut",
        ["X"]="X",["Y"]="Y",["Width"]="Genişlik",["Height"]="Yükseklik",
        ["symbol_color"]="Pasif renk",["symbol_on_color"]="Aktif renk"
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
            CultureInfo.InvariantCulture,out decimal n),"Geçerli bir sayı girin.");
        return n;
    }
    internal void ApplyBulk(JObject plan)
    {
        Require(Revision(Data)==(string)plan["fingerprint"],"Proje değişti. Tag görünümünü yenileyin.");
        string field=(string)plan["field"];
        var updates=plan.Rows("updates").ToList();
        Require(BulkFields.ContainsKey(field)&&updates.Count!=0,"Alan ve nesne seçin.");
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
                Require(seen.Add(name)&&Accepts(field,type),context+"Özellik bu nesnede desteklenmiyor.");
                var props=c.View()["properties"];
                Require(BulkValue(props,field) is not JObject,context+"Mevcut özellik okunamadı.");
                switch(field)
                {
                    case "TextAlign":case "BorderStyle":
                        var choices=PropertyEnums.Value[EnumType(field,type)];
                        if(field=="TextAlign" && value is "Left" or "Center" or "Right" && type is not ("TextBox" or "NumericUpDown"))
                            value="Middle"+value;
                        Require(choices.TryGetValue(value,out var encoded),context+"Geçersiz hizalama veya kenarlık.");
                        c.Props[field]=encoded;
                        break;
                    case "X":case "Y":case "Width":case "Height":
                        var loc=c.Pair("Location");var size=c.Pair("Size");var limit=page.Pair("Size");
                        Require(int.TryParse(value,out var number)&&number>=0,context+"Pozitif tam sayı veya sıfır girin.");
                        bool position=field=="X"||field=="Y";
                        (position?loc:size)[field=="X"||field=="Width"?0:1]=number;
                        Require(size[0]>0&&size[1]>0&&loc[0]>=0&&loc[1]>=0&&(long)loc[0]+size[0]<=limit[0]&&(long)loc[1]+size[1]<=limit[1],context+"Nesne ekran dışına taşıyor.");
                        string key=position?"Location":"Size";
                        var pair=position?loc:size;
                        c.Props[key]=Geometry(c,key,pair[0],pair[1]);
                        if(!position&&type=="Symbol")
                        {
                            Require(props["symbol"]?["symbol_id"]!=null,context+"Sembol kimliği yok.");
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
                            Require(style>=0&&style<=15,context+"Geçersiz yazı biçimi.");
                        }
                        Require(family.Length>0&&family.Length<=128&&points>=6&&points<=120,context+"Yazı tipi ve 6–120 arası punto gerekli.");
                        if(field=="FontBold")style=bool.Parse(value)?style|1:style&~1;
                        c.Props["Font"]=Pack(w=>{w.Write("font");w.Write(family);w.Write(points);w.Write(style);w.Write(3);w.Write((byte)162);});
                        break;
                    case "BackColor":case "ForeColor":case "FillColor":
                        c.Props[field]=ColorProp(value);break;
                    case "symbol_color":case "symbol_on_color":
                        Require(props["symbol"]?["symbol_id"]!=null,context+"Sembol kimliği yok.");
                        Require(Regex.IsMatch(value,@"^#[0-9a-fA-F]{6}\z"),"Renk #RRGGBB biçiminde olmalı.");
                        ApplySymbol(c,new JObject{{field,value}},tags);break;
                    case "Tag":
                        Require(tags.TryGetValue(value,out var dataType)&&Fits(type,dataType),context+"Uyumsuz veya tanımsız tag "+value);
                        if(type=="Symbol")
                        {
                            Require(props["symbol"]?["symbol_id"]!=null&&dataType=="BOOL",context+"BOOL ve tanımlı sembol gerekli.");
                            ApplySymbol(c,new JObject{{"symbol_tag",value}},tags);
                        }
                        else c.Props["WiseProperties_Tag"]=Text(value);
                        break;
                    case "Minimum":case "Maximum":
                        decimal n=Number(value);
                        var opposite=props[field=="Minimum"?"Maximum":"Minimum"];
                        Require(opposite==null||opposite.Type is JTokenType.Integer or JTokenType.Float,context+"Sınır okunamadı.");
                        if(opposite!=null)Require(field=="Minimum"?n<=(decimal)opposite:n>=(decimal)opposite,context+"Min, Max değerini aşamaz.");
                        c.Props[field]=BinProp(n);break;
                    case "DecimalPlaces":
                        Require(int.TryParse(value,out int digits)&&digits>=0&&digits<=28,context+"0–28 arasında tam sayı girin.");
                        c.Props[field]=IntProp(digits);break;
                    case "Enabled":case "Visible":case "ReadOnly":case "AutoSize":
                        Require(bool.TryParse(value,out bool flag),context+"Evet veya Hayır seçin.");
                        c.Props[field]=BoolProp(flag);break;
                    default:
                        Require(value.Length<=1024,context+"Metin çok uzun.");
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
