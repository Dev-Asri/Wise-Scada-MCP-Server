global using System;
global using System.IO;
global using System.Linq;
global using System.Text;
global using System.Globalization;
global using System.Collections.Generic;
global using System.Text.RegularExpressions;
global using Newtonsoft.Json;
global using Newtonsoft.Json.Linq;
global using static WiseScada.Common;
global using Files = System.Collections.Generic.Dictionary<string,byte[]>;
using System.Security.Cryptography;

namespace WiseScada;

internal static partial class Common
{
    internal static void Require(bool ok, string error)
    {
        if (!ok) throw new InvalidDataException(error);
    }
    internal static readonly Encoding Utf = new UTF8Encoding(false,true);
    internal static string Hash(byte[] data)
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","").ToLowerInvariant();
    }
    internal static string Revision(Files files)
    {
        // Match existing draft fingerprints including Python's JSON separators.
        string text = "{" + string.Join(", ", files.OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>
            JsonConvert.ToString(p.Key,'"',StringEscapeHandling.EscapeNonAscii) + ": \"" + Hash(p.Value) + "\"")) + "}";
        return Hash(Utf.GetBytes(text));
    }
    internal static string Json(object obj) => JsonConvert.SerializeObject(obj,Formatting.None);
    internal static JObject Parse(string text)
    {
        using var r = new JsonTextReader(new StringReader(text)){ DateParseHandling=DateParseHandling.None, MaxDepth=64 };
        return JObject.Load(r, new JsonLoadSettings { DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error });
    }
    internal static IEnumerable<JObject> Rows(this JObject obj, string name) =>
        (obj[name] as JArray ?? new JArray()).Cast<JObject>();
    internal static byte[] Pack(Action<BinaryWriter> action)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream,Utf);
        action(writer);
        return stream.ToArray();
    }
    internal static int Count(this BinaryReader r)
    {
        int n=r.ReadInt32();
        Require(n>=0 && n<=10000,UiText("Invalid record count"));
        return n;
    }
    internal static byte[] Take(this BinaryReader r, int n)
    {
        Require(n>=0 && n<=r.BaseStream.Length-r.BaseStream.Position,UiText("Missing record"));
        return r.ReadBytes(n);
    }
    internal static void End(this BinaryReader r) =>
        Require(r.BaseStream.Position==r.BaseStream.Length,UiText("Unexpected trailing data"));
    internal static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
}

internal sealed partial class Project
{
    public readonly Files Data;
    public readonly JObject Header;
    public readonly string Version;
    public readonly System.Version ParsedVersion;
    public readonly int VersionInt;
    public readonly int PackedVersionInt;
    public readonly string WscadaFileName;
    public readonly bool HasCrc;
    public readonly string Name;
    static readonly uint[] Table=Enumerable.Range(0,256).Select(x=>{
        uint v=(uint)x;
        for(int j=0;j<8;j++) v=(v>>1)^((v&1)!=0 ? 0xedb88320u:0);
        return v;
    }).ToArray();
    static uint Crc(byte[] bytes,int n)
    {
        uint v=uint.MaxValue;
        for(int i=0;i<n;i++) v=Table[(v^bytes[i])&255]^(v>>8);
        return ~v;
    }
    public bool IsAtLeast(int major,int minor,int build,int rev)=>ParsedVersion>=new System.Version(major,minor,build,rev);
    public Project(Files files)
    {
        Data=files;
        var key=files.Keys.Single(k=>k.EndsWith(".wscada",StringComparison.OrdinalIgnoreCase));
        WscadaFileName=key;
        Name=Path.GetFileNameWithoutExtension(key);
        var raw=files[key];
        using var r=new BinaryReader(new MemoryStream(raw),Utf);
        Require(r.ReadString()=="WSCADA",UiText("Invalid Wise SCADA header"));
        Version=r.ReadString();
        var vm=Regex.Match(Version,@"^(\d+)\.(\d+)\.(\d+)\.(\d+)$");
        Require(vm.Success,UiText("Unsupported project version: ")+Version);
        int maj=int.Parse(vm.Groups[1].Value,Inv),min=int.Parse(vm.Groups[2].Value,Inv),
            bld=int.Parse(vm.Groups[3].Value,Inv),rev=int.Parse(vm.Groups[4].Value,Inv);
        ParsedVersion=new System.Version(maj,min,bld,rev);
        VersionInt=maj*1000+min*100+bld*10+rev;
        PackedVersionInt=(maj<<24)|(min<<16)|(bld<<8)|rev;
        HasCrc=raw.Length>=4 && BitConverter.ToUInt32(raw,raw.Length-4)==Crc(raw,raw.Length-4);
        using var verified=Open(key);
        Header=JObject.FromObject(new {project=Name,version=Version,locale=r.ReadString(),
                date_format=r.ReadString(),decimalSeparator=r.ReadString(),saved=r.ReadString()});
        Header["decimal"]=Header["decimalSeparator"];
        Header.Remove("decimalSeparator");
    }
    BinaryReader Open(string name)
    {
        var bytes=Data[name];
        int n=bytes.Length;
        if(HasCrc && name!="ProjectHistory.bin")
        {
            n-=4;
            Require(n>=0 && BitConverter.ToUInt32(bytes,n)==Crc(bytes,n),UiText("CRC error: ")+name);
        }
        return new BinaryReader(new MemoryStream(bytes,0,n,false),Utf);
    }
    void Put(string name, Action<BinaryWriter> action)
    {
        var b=Pack(action);
        Require(b.Length<16*1024*1024-4,UiText("File too large"));
        Data[name]=HasCrc ? b.Concat(BitConverter.GetBytes(Crc(b,b.Length))).ToArray() : b;
    }
    public int[] Ids(string prefix) => Data.Keys.Select(k=>Regex.Match(k,"^"+prefix+@"_(\d+)\.bin$"))
        .Where(m=>m.Success).Select(m=>int.Parse(m.Groups[1].Value)).OrderBy(i=>i).ToArray();
    public JObject Info()
    {
        var info=(JObject)Header.DeepClone();
        info["screens"]=new JArray(Ids("Screen")); info["networks"]=new JArray(Ids("Network")); info["flows"]=new JArray(Ids("Flow")); info["live"]=false;
        return info;
    }
    internal sealed class NetworkModel
    {
        public byte Error,StopBits,DataBits,RetryCount;
        public string Address,Symbol,Enables,Protocol,EthernetAdapter,IP,Port,Parity,Connected,Fault,Comment;
        public byte[] PlcComp=new byte[6];
        public int Baudrate,Delay,Timeout;
        public List<DeviceModel> Devices=new();
    }
    internal sealed class DeviceModel
    {
        public string Address,Symbol,Protocol,Enables,Connected,Fault,Comment;
        public byte System,SkipAfterFailure,ByteOrdering,UseFunc5,UseFunc6;
        public int DiscrateMax,AnalogMax;
        public List<TagModel> Tags=new();
    }
    internal sealed class TagModel
    {
        public string Address,Symbol,Type,Deadband,Value,Write,Historicals,Comment;
        public ushort Length,OmronValue;
        public long TimeStampRead,TimeStampWrite,TimeStampChanged;
    }

    internal NetworkModel ReadNetwork(int id)
    {
        using var r=Open($"Network_{id}.bin");
        var net=new NetworkModel{
            Error=r.ReadByte(),Address=r.ReadString(),Symbol=r.ReadString(),
            Enables=r.ReadString(),Protocol=r.ReadString(),
            EthernetAdapter=r.ReadString(),IP=r.ReadString(),Port=r.ReadString(),
            PlcComp=r.Take(6),Baudrate=r.ReadInt32(),Parity=r.ReadString(),
            StopBits=r.ReadByte(),DataBits=r.ReadByte(),Delay=r.ReadInt32(),
            Timeout=r.ReadInt32(),RetryCount=r.ReadByte(),
            Connected=r.ReadString(),Fault=r.ReadString(),Comment=r.ReadString()};
        int groups=r.Count();
        for(int g=0;g<groups;g++)
        {
            var dev=new DeviceModel{
                Address=r.ReadString(),Symbol=r.ReadString(),System=r.ReadByte(),
                Protocol=r.ReadString(),Enables=r.ReadString(),SkipAfterFailure=r.ReadByte(),
                ByteOrdering=r.ReadByte(),UseFunc5=r.ReadByte(),UseFunc6=r.ReadByte(),
                DiscrateMax=r.ReadInt32(),AnalogMax=r.ReadInt32(),
                Connected=r.ReadString(),Fault=r.ReadString(),Comment=r.ReadString()};
            int count=r.Count();
            for(int i=0;i<count;i++)
            {
                var tag=new TagModel{
                    Address=r.ReadString(),Symbol=r.ReadString(),Type=r.ReadString(),
                    Length=r.ReadUInt16(),Deadband=r.ReadString(),Value=r.ReadString(),
                    Write=r.ReadString(),OmronValue=r.ReadUInt16(),
                    TimeStampRead=r.ReadInt64(),TimeStampWrite=r.ReadInt64(),
                    TimeStampChanged=r.ReadInt64(),Historicals=r.ReadString(),
                    Comment=r.ReadString()};
                dev.Tags.Add(tag);
            }
            net.Devices.Add(dev);
        }
        r.End();
        return net;
    }

    internal void WriteNetwork(int id,NetworkModel net)
    {
        Put($"Network_{id}.bin",w=>{
            w.Write(net.Error);w.Write(net.Address??id.ToString(Inv));w.Write(net.Symbol??"");
            w.Write(net.Enables??"");w.Write(net.Protocol??"");
            w.Write(net.EthernetAdapter??"");w.Write(net.IP??"");w.Write(net.Port??"");
            w.Write(net.PlcComp??new byte[6]);w.Write(net.Baudrate);w.Write(net.Parity??"");
            w.Write(net.StopBits);w.Write(net.DataBits);w.Write(net.Delay);
            w.Write(net.Timeout);w.Write(net.RetryCount);
            w.Write(net.Connected??"");w.Write(net.Fault??"");w.Write(net.Comment??"");
            w.Write(net.Devices.Count);
            foreach(var dev in net.Devices)
            {
                w.Write(dev.Address??"0");w.Write(dev.Symbol??"");w.Write(dev.System);
                w.Write(dev.Protocol??net.Protocol??"");w.Write(dev.Enables??"");w.Write(dev.SkipAfterFailure);
                w.Write(dev.ByteOrdering);w.Write(dev.UseFunc5);w.Write(dev.UseFunc6);
                w.Write(dev.DiscrateMax);w.Write(dev.AnalogMax);
                w.Write(dev.Connected??"");w.Write(dev.Fault??"");w.Write(dev.Comment??"");
                w.Write(dev.Tags.Count);
                foreach(var tag in dev.Tags)
                {
                    w.Write(tag.Address??"");w.Write(tag.Symbol??"");w.Write(tag.Type??"REAL");
                    w.Write(tag.Length);w.Write(tag.Deadband??"");w.Write(tag.Value??"0");
                    w.Write(tag.Write??"");w.Write(tag.OmronValue);
                    w.Write(tag.TimeStampRead);w.Write(tag.TimeStampWrite);
                    w.Write(tag.TimeStampChanged);w.Write(tag.Historicals??"");
                    w.Write(tag.Comment??"");
                }
            }
        });
    }

    internal static string NormalizeProtocol(string protocol)
    {
        string p=(protocol??"").Trim();
        if(p.Length==0)return "";
        switch(p.ToLowerInvariant())
        {
            case "internal": return "Internal";
            case "profinet": case "profinet (siemens)": return "Profinet";
            case "modbus tcp": case "modbustcp": return "Modbus TCP";
            case "modbus udp": case "modbusudp": return "Modbus UDP";
            case "modbus rtu": case "modbusrtu": return "Modbus RTU";
            case "opc ua": case "opc ua client": case "opcua": return "OPC UA Client";
            case "opc da": case "opc da client": case "opcda": return "OPC DA Client";
            case "melsec tcp": case "melsec tcp (mitsubishi)": return "Melsec TCP";
            case "melsec udp": case "melsec udp (mitsubishi)": return "Melsec UDP";
            case "melsec serial": case "melsec serial (mitsubishi)": return "Melsec Serial";
            case "hostlink": case "hostlink (omron)": return "Hostlink";
            case "fins ethernet": case "fins ethernet (omron)": return "Fins Ethernet";
            case "fulmatic tcp": return "Fulmatic TCP";
            case "fulmatic serial": return "Fulmatic Serial";
            case "dnp3 master": return "DNP3 Master";
            case "dnp3 outstation": return "DNP3 Outstation";
            default: return p;
        }
    }

    internal static bool IsProfinet(string protocol)=>NormalizeProtocol(protocol)=="Profinet";

    public string ProfinetIp()
    {
        foreach(int id in Ids("Network"))
        {
            try
            {
                var net=ReadNetwork(id);
                if(IsProfinet(net.Protocol)&&!string.IsNullOrWhiteSpace(net.IP))return net.IP;
            }
            catch{}
        }
        return "";
    }

    public List<JObject> Networks()
    {
        var list=new List<JObject>();
        foreach(int id in Ids("Network"))
        {
            var net=ReadNetwork(id);
            list.Add(JObject.FromObject(new{
                id,address=net.Address,name=net.Symbol,protocol=net.Protocol,
                adapter=net.EthernetAdapter,ip=net.IP,port=net.Port,
                baudrate=net.Baudrate,parity=net.Parity,stop_bits=net.StopBits,data_bits=net.DataBits,
                delay=net.Delay,timeout=net.Timeout,retry=net.RetryCount,
                has_enables=!string.IsNullOrEmpty(net.Enables),comment=net.Comment,
                devices=net.Devices.Select(d=>new{
                    address=d.Address,name=d.Symbol,system=d.System!=0,protocol=d.Protocol,
                    byte_ordering=d.ByteOrdering,use_func5=d.UseFunc5!=0,use_func6=d.UseFunc6!=0,
                    tags=d.Tags.Count,historical_tags=d.Tags.Count(t=>!string.IsNullOrEmpty(t.Historicals)),
                    comment=d.Comment}).ToList()
            }));
        }
        return list;
    }

    internal sealed class AlarmModel
    {
        public byte Error;
        public string Address,Symbol,Enables,Set,Reset,LinesJson,Extra1,Extra2,Extra3,Extra4,Comment;
        public bool Flag1,Flag2,Flag3;
        public int Delay=1000;
    }

    internal AlarmModel ReadAlarm(int id)
    {
        using var r=Open($"Alarm_{id}.bin");
        var m=new AlarmModel{
            Error=r.ReadByte(),Address=r.ReadString(),Symbol=r.ReadString(),
            Enables=r.ReadString(),Set=r.ReadString(),Reset=r.ReadString(),
            LinesJson=r.ReadString(),Flag1=r.ReadBoolean(),
            Extra1=r.ReadString(),Extra2=r.ReadString(),Extra3=r.ReadString(),Extra4=r.ReadString(),
            Flag2=r.ReadBoolean(),Flag3=r.ReadBoolean(),Delay=r.ReadInt32(),Comment=r.ReadString()};
        r.End();
        return m;
    }

    internal void WriteAlarm(int id,AlarmModel m)
    {
        Put($"Alarm_{id}.bin",w=>{
            w.Write(m.Error);w.Write(id.ToString(Inv));w.Write(m.Symbol??"");
            w.Write(m.Enables??"");w.Write(m.Set??"");w.Write(m.Reset??"");
            w.Write(m.LinesJson??"[]");w.Write(m.Flag1);
            w.Write(m.Extra1??"");w.Write(m.Extra2??"");w.Write(m.Extra3??"");w.Write(m.Extra4??"");
            w.Write(m.Flag2);w.Write(m.Flag3);w.Write(m.Delay);w.Write(m.Comment??"");
        });
    }

    public List<JObject> Alarms()
    {
        var list=new List<JObject>();
        foreach(int id in Ids("Alarm"))
        {
            var a=ReadAlarm(id);
            var lines=JArray.Parse(string.IsNullOrEmpty(a.LinesJson)?"[]":a.LinesJson);
            list.Add(JObject.FromObject(new{id,address=a.Address,name=a.Symbol,lines,comment=a.Comment}));
        }
        return list;
    }

    internal sealed class RecipeModel
    {
        public byte Error;
        public string Address,Symbol,ActiveRecord,LinesJson,Comment;
    }

    internal RecipeModel ReadRecipe(int id)
    {
        using var r=Open($"Recipe_{id}.bin");
        var m=new RecipeModel{
            Error=r.ReadByte(),Address=r.ReadString(),Symbol=r.ReadString(),
            ActiveRecord=r.ReadString(),LinesJson=r.ReadString(),Comment=r.ReadString()};
        r.End();
        return m;
    }

    internal void WriteRecipe(int id,RecipeModel m)
    {
        Put($"Recipe_{id}.bin",w=>{
            w.Write(m.Error);w.Write(id.ToString(Inv));w.Write(m.Symbol??"");
            w.Write(m.ActiveRecord??"");w.Write(m.LinesJson??"[]");w.Write(m.Comment??"");
        });
    }

    public List<JObject> Recipes()
    {
        var list=new List<JObject>();
        foreach(int id in Ids("Recipe"))
        {
            var rec=ReadRecipe(id);
            var lines=JArray.Parse(string.IsNullOrEmpty(rec.LinesJson)?"[]":rec.LinesJson);
            list.Add(JObject.FromObject(new{id,address=rec.Address,name=rec.Symbol,active_record=rec.ActiveRecord,lines,comment=rec.Comment}));
        }
        return list;
    }

    internal sealed class TriggerModel
    {
        public byte Error;
        public string Address,Symbol,Enables,LinesJson,Comment;
    }

    internal TriggerModel ReadTrigger(int id)
    {
        using var r=Open($"Trigger_{id}.bin");
        var m=new TriggerModel{
            Error=r.ReadByte(),Address=r.ReadString(),Symbol=r.ReadString(),
            Enables=r.ReadString(),LinesJson=r.ReadString(),Comment=r.ReadString()};
        r.End();
        return m;
    }

    internal void WriteTrigger(int id,TriggerModel m)
    {
        Put($"Trigger_{id}.bin",w=>{
            w.Write(m.Error);w.Write(id.ToString(Inv));w.Write(m.Symbol??"");
            w.Write(m.Enables??"");w.Write(m.LinesJson??"[]");w.Write(m.Comment??"");
        });
    }

    public List<JObject> Triggers()
    {
        var list=new List<JObject>();
        foreach(int id in Ids("Trigger"))
        {
            var tr=ReadTrigger(id);
            var lines=JArray.Parse(string.IsNullOrEmpty(tr.LinesJson)?"[]":tr.LinesJson);
            list.Add(JObject.FromObject(new{id,address=tr.Address,name=tr.Symbol,lines,comment=tr.Comment}));
        }
        return list;
    }

    internal sealed class ScriptModel
    {
        public byte Error,Flag;
        public string Address,Symbol,Language,RunType,S1,S2,S3,S4,Code,Comment;
        public int RunOrder;
        public byte[] Extra;
    }

    internal ScriptModel ReadScript(int id)
    {
        using var r=Open($"Script_{id}.bin");
        var m=new ScriptModel{
            Error=r.ReadByte(),Address=r.ReadString(),Symbol=r.ReadString(),Flag=r.ReadByte(),
            Language=r.ReadString(),RunOrder=r.ReadInt32(),
            RunType=r.ReadString(),S1=r.ReadString(),S2=r.ReadString(),S3=r.ReadString(),S4=r.ReadString(),
            Code=Utf.GetString(r.Take(r.ReadInt32())).TrimStart('\ufeff'),
            Extra=r.Take(r.ReadInt32())};
        r.ReadInt32();m.Comment=r.ReadString();r.End();
        return m;
    }

    internal void WriteScript(int id,ScriptModel m)
    {
        Put($"Script_{id}.bin",w=>{
            w.Write(m.Error);w.Write(id.ToString(Inv));w.Write(m.Symbol??"");w.Write(m.Flag);
            w.Write(m.Language??"C#");w.Write(m.RunOrder);
            w.Write(m.RunType??"Synchronous");w.Write(m.S1??"");w.Write(m.S2??"");w.Write(m.S3??"");w.Write(m.S4??"[]");
            var b=Utf.GetBytes(m.Code??"");w.Write(b.Length);w.Write(b);
            var ex=m.Extra??Array.Empty<byte>();w.Write(ex.Length);if(ex.Length>0)w.Write(ex);
            w.Write((m.Code??"").Replace("\r\n","\n").TrimEnd('\n').Split('\n').Length);
            w.Write(m.Comment??"");
        });
    }

    internal sealed class UserModel
    {
        public string Symbol,Password,Comment;
        public ushort Level;
    }

    internal List<UserModel> ReadUsers()
    {
        var list=new List<UserModel>();
        if(!Data.ContainsKey("Users.bin"))return list;
        using var r=Open("Users.bin");
        int n=r.Count();
        for(int i=0;i<n;i++)
        {
            string sym=r.ReadString();
            string pwdB64=r.ReadString();
            string pwd=string.IsNullOrEmpty(pwdB64)?"":Utf.GetString(Convert.FromBase64String(pwdB64));
            ushort lvl=r.ReadUInt16();
            string cmt=r.ReadString();
            list.Add(new UserModel{Symbol=sym,Password=pwd,Level=lvl,Comment=cmt});
        }
        r.End();
        return list;
    }

    internal void WriteUsers(List<UserModel> users)
    {
        Put("Users.bin",w=>{
            w.Write(users.Count);
            foreach(var u in users)
            {
                w.Write(u.Symbol??"");
                w.Write(string.IsNullOrEmpty(u.Password)?"":Convert.ToBase64String(Utf.GetBytes(u.Password)));
                w.Write(u.Level);
                w.Write(u.Comment??"");
            }
        });
    }

    public List<JObject> Users()=>ReadUsers().Select(u=>JObject.FromObject(new{
        name=u.Symbol,level=u.Level,has_password=!string.IsNullOrEmpty(u.Password),comment=u.Comment})).ToList();

    public List<JObject> Tags(string query="")
    {
        var tags=new List<JObject>();
        foreach(int id in Ids("Network"))
        {
            var net=ReadNetwork(id);
            foreach(var dev in net.Devices)
            {
                foreach(var tag in dev.Tags)
                {
                    if((tag.Symbol+" "+tag.Type+" "+tag.Address+" "+net.Protocol).IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0)
                    {
                        JArray hist=string.IsNullOrWhiteSpace(tag.Historicals)?new JArray():JArray.Parse(tag.Historicals);
                        tags.Add(JObject.FromObject(new{
                            name=tag.Symbol,type=tag.Type,group=dev.Symbol,
                            network=net.Symbol,protocol=net.Protocol,address=tag.Address,
                            historicals=hist,description=tag.Comment}));
                    }
                }
            }
        }
        return tags;
    }
    internal sealed class Element
    {
        public string[] Fields;
        public Dictionary<string,byte[]> Props = new();
        public List<Element> Controls = new();
        public string Name=>Fields[1];
        public Element(params string[] fields) => Fields=fields;
        public static Element Read(BinaryReader r,int fields)
        {
            var item=new Element(Enumerable.Range(0,fields).Select(_=>r.ReadString()).ToArray());
            int count=r.Count();
            for(int i=0;i<count;i++)
            {
                string key=r.ReadString(),kind=r.ReadString();
                item.Props.Add(key,Pack(w=>{
                    w.Write(kind);
                    if(kind=="null") {}
                    else if(kind=="string") w.Write(r.ReadString());
                    else if(kind=="bin"||kind=="image") {var b=r.Take(r.ReadInt32());w.Write(b.Length);w.Write(b);}
                    else if(kind=="font") {w.Write(r.ReadString());w.Write(r.Take(13));}
                    else if(kind=="color")
                    {
                        string sub=r.ReadString();w.Write(sub);
                        if(sub=="empty") {}
                        else if(sub=="argb") w.Write(r.Take(4));
                        else w.Write(r.ReadString());
                    }
                    else if(kind=="bool") w.Write(r.ReadByte());
                    else if(kind=="int") w.Write(r.ReadInt32());
                    else throw new InvalidDataException(UiText("Property type: ")+kind);
                }));
            }
            return item;
        }
        public void Write(BinaryWriter w)
        {
            foreach(var field in Fields) w.Write(field);
            w.Write(Props.Count);
            foreach(var prop in Props){w.Write(prop.Key);w.Write(prop.Value);}
        }
        public int[] Pair(string key)
        {
            var b=Props[key];
            Require((b.Length==163 || b.Length==171) && b.Last()==11,UiText("Unsupported geometry"));
            return new[]{BitConverter.ToInt32(b,b.Length-9),BitConverter.ToInt32(b,b.Length-5)};
        }
        public JObject View()
        {
            var props=new JObject();
            foreach(var entry in Props)
            {
                using var r=new BinaryReader(new MemoryStream(entry.Value),Utf);
                string kind=r.ReadString();
                if(kind=="null") props[entry.Key]=JValue.CreateNull();
                else if(kind=="string") props[entry.Key]=r.ReadString();
                else if(kind=="font")
                {
                    string fam=r.ReadString();
                    float sz=r.ReadSingle();
                    int style=r.ReadInt32();
                    props[entry.Key]=new JObject{{"family",fam},{"size",sz},{"style",style}};
                }
                else if(kind=="color")
                {
                    string sub=r.ReadString();
                    if(sub=="empty") props[entry.Key]="";
                    else if(sub=="argb") props[entry.Key]="#"+BitConverter.ToUInt32(r.Take(4),0).ToString("X8",Inv);
                    else props[entry.Key]=r.ReadString();
                }
                else if(kind=="bool") props[entry.Key]=r.ReadByte()!=0;
                else if(kind=="int") props[entry.Key]=r.ReadInt32();
                else if(kind=="image")
                {
                    var raw=r.Take(r.ReadInt32());
                    props[entry.Key]=new JObject{{"image_bytes",raw.Length}};
                }
                else
                {
                    var raw=r.Take(r.ReadInt32());
                    if((raw.Length==163 && Encoding.ASCII.GetString(raw,110,19)=="System.Drawing.Size") ||
                       (raw.Length==155 && Encoding.ASCII.GetString(raw,110,20)=="System.Drawing.Point"))
                        props[entry.Key]=new JArray(Pair(entry.Key));
                    else if((entry.Key is "TextAlign" or "BorderStyle") && Fields.Length==4 && EnumLabel(entry.Key,Fields[2],entry.Value) is string option)
                        props[entry.Key]=option;
                    else if((entry.Key is "Minimum" or "Maximum" or "Min" or "Max") && TryReadDecimal(raw,out var number))
                        props[entry.Key]=number;
                    else props[entry.Key]=new JObject{{"binary_bytes",raw.Length}};
                }
            }
            if(Fields.Length==4 && Fields[2]=="Symbol" && SymbolInfo(this) is JObject info)props["symbol"]=info;
            if(Fields.Length==4) return new JObject{{"id",Fields[0]},{"name",Name},{"type",Fields[2]},
                {"comment",Fields[3]},{"properties",props}};
            return new JObject{{"id",int.Parse(Fields[0])},{"name",Name},{"script",Fields[3]},
                {"properties",props},{"controls",new JArray(Controls.Select(c=>c.View()))}};
        }
    }
    public Element Screen(int id)
    {
        using var r=Open($"Screen_{id}.bin");
        Require(r.ReadByte()==0,UiText("Invalid screen"));
        var page=Element.Read(r,5);
        Require(page.Fields[0]==id.ToString(),UiText("Screen ID mismatch"));
        int n=r.Count();
        for(int i=0;i<n;i++) page.Controls.Add(Element.Read(r,4));
        r.End();
        return page;
    }
}
