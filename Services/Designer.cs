namespace WiseScada;

internal sealed partial class Project
{
    static string LegacyJson(JToken node) => node switch {
        JObject o => "{" + string.Join(", ",o.Properties().Select(p=>Json(p.Name)+": "+LegacyJson(p.Value))) + "}",
        JArray a => "[" + string.Join(", ",a.Select(LegacyJson)) + "]",
        _ => Json(node)
    };
    static string Num(double x) => x.ToString("G17",Inv).ToLowerInvariant();
    static string Bind(List<(JObject item,string kind)> links)
    {
        var lines=new List<string>();
        bool needsTimer=false;
        for(int i=0;i<links.Count;i++)
        {
            var (c,kind)=links[i];
            string tag=(string)c["tag"], name=(string)c["name"], nav=(string)c["navigate"], img=(string)c["image"];
            string unit=(string)c["unit"]??"";
            var webTags=(c["tags"] as JArray)?.Values<string>().Where(s=>!string.IsNullOrEmpty(s)).Distinct().ToList()??new List<string>();
            lines.Add($"Control c{i} = FindCtrl(form, \"{name}\");");
            if(kind=="PictureBox" && !string.IsNullOrEmpty(img))
            {
                string safeImg=img.Replace("\\","\\\\").Replace("\"","\\\"");
                lines.Add($"PictureBox pb{i} = c{i} as PictureBox; if (pb{i} != null) {{ pb{i}.SizeMode = PictureBoxSizeMode.Zoom; string p{i} = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, \"Images\", \"{safeImg}\"); if (System.IO.File.Exists(p{i})) pb{i}.ImageLocation = p{i}; }}");
            }
            else if(kind=="WebView2" && webTags.Count>0)
            {
                needsTimer=true;
                string tagPairs=string.Join(" + \",\" + ",webTags.Select(t=>$"\"\\\"{t}\\\":\\\"\" + Convert.ToString(TagRead(\"{t}\")).Replace(\"\\\\\",\"\\\\\\\\\").Replace(\"\\\"\",\"\\\\\\\"\") + \"\\\"\""));
                string allowCases=string.Join(" ",webTags.Select(t=>$"case \"{t}\":"));
                lines.Add($$"""
        if (c{{i}} != null) {
            object core{{i}} = null;
            bool hooked{{i}} = false;
            timer.Tick += delegate {
                try {
                    if (core{{i}} == null) {
                        var prop = c{{i}}.GetType().GetProperty("CoreWebView2");
                        core{{i}} = prop != null ? prop.GetValue(c{{i}}, null) : null;
                        if (core{{i}} != null && !hooked{{i}}) {
                            hooked{{i}} = true;
                            var ev = core{{i}}.GetType().GetEvent("WebMessageReceived");
                            if (ev != null) {
                                Action<object, object> cb = (sObj, eArgs) => {
                                    try {
                                        var gm = eArgs.GetType().GetMethod("TryGetWebMessageAsString");
                                        string msg = gm != null ? Convert.ToString(gm.Invoke(eArgs, null)) : "";
                                        if (msg != null && msg.StartsWith("SET|")) {
                                            string[] parts = msg.Split('|');
                                            if (parts.Length >= 3) {
                                                switch (parts[1]) {
                                                    {{allowCases}}
                                                        if (parts[2] == "true" || parts[2] == "false") TagSet(parts[1], parts[2] == "true");
                                                        else { double dv; if (double.TryParse(parts[2], System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out dv)) TagSet(parts[1], dv); }
                                                        break;
                                                }
                                            }
                                        }
                                    } catch { }
                                };
                                Delegate d = Delegate.CreateDelegate(ev.EventHandlerType, cb, "Invoke");
                                ev.AddEventHandler(core{{i}}, d);
                            }
                        }
                    }
                    if (core{{i}} != null) {
                        string json = "{" + {{tagPairs}} + "}";
                        var post = core{{i}}.GetType().GetMethod("PostWebMessageAsString");
                        if (post != null) post.Invoke(core{{i}}, new object[] { json });
                    }
                } catch { }
            };
        }
""");
            }
            else if(kind=="Button" && !string.IsNullOrEmpty(nav))
            {
                string safeNav=nav.Replace("\\","\\\\").Replace("\"","\\\"");
                string mode=((string)c["navigate_mode"]??"").Trim();
                if(mode.Length==0)mode=nav.StartsWith("popup_",StringComparison.OrdinalIgnoreCase)?"Dialog":"Replace Existing";
                string safeMode=mode.Replace("\\","\\\\").Replace("\"","\\\"");
                if(mode=="Close")
                    lines.Add($"if (c{i} != null) c{i}.Click += delegate {{ SCADAFunctionRun(\"Screen\", null, null, \"Close\", null, null); }};");
                else
                    lines.Add($"if (c{i} != null) c{i}.Click += delegate {{ SCADAFunctionRun(\"Screen\", \"{safeNav}\", null, \"{safeMode}\", null, null); }};");
            }
            else if(kind=="Button" && !string.IsNullOrEmpty(tag))
            {
                lines.Add($"if (c{i} != null) c{i}.Click += delegate {{ TagSet(\"{tag}\", !Convert.ToBoolean(TagRead(\"{tag}\"))); }};");
            }
            else if(kind=="Ellipse" && !string.IsNullOrEmpty(tag))
            {
                needsTimer=true;
                lines.Add($"if (c{i} != null) timer.Tick += delegate {{ try {{ var fp = c{i}.GetType().GetProperty(\"FillColor\"); if (fp != null) fp.SetValue(c{i}, Convert.ToBoolean(TagRead(\"{tag}\")) ? System.Drawing.Color.LimeGreen : System.Drawing.Color.FromArgb(45, 58, 82), null); }} catch {{ }} }};");
            }
            else if(kind=="CheckBox" && !string.IsNullOrEmpty(tag))
            {
                needsTimer=true;
                lines.Add($"CheckBox cb{i} = c{i} as CheckBox; if (cb{i} != null) {{ cb{i}.Click += delegate {{ TagSet(\"{tag}\", cb{i}.Checked); }}; timer.Tick += delegate {{ bool bv = Convert.ToBoolean(TagRead(\"{tag}\")); if (cb{i}.Checked != bv) cb{i}.Checked = bv; }}; }}");
            }
            else if(kind=="Label" && !string.IsNullOrEmpty(tag))
            {
                needsTimer=true;
                string safeUnit=unit.Replace("\\","\\\\").Replace("\"","\\\"");
                lines.Add(string.IsNullOrEmpty(unit)
                    ? $"if (c{i} != null) timer.Tick += delegate {{ c{i}.Text = Convert.ToString(TagRead(\"{tag}\")); }};"
                    : $"if (c{i} != null) timer.Tick += delegate {{ c{i}.Text = Convert.ToString(TagRead(\"{tag}\")) + \"{safeUnit}\"; }};");
            }
            else if(kind is "CircularGauge" or "LinearGauge" or "NumericIndicator" && !string.IsNullOrEmpty(tag))
            {
                needsTimer=true;
                lines.Add($"if (c{i} != null) timer.Tick += delegate {{ try {{ var vp = c{i}.GetType().GetProperty(\"Value\"); if (vp != null) vp.SetValue(c{i}, Convert.ChangeType(TagRead(\"{tag}\"), vp.PropertyType), null); }} catch {{ }} }};");
            }
            else if(!string.IsNullOrEmpty(tag))
            {
                needsTimer=true;
                double lo=(double?)c["minimum"]??0, hi=(double?)c["maximum"]??100;
                Require(hi>lo && !double.IsInfinity(hi-lo),UiText("Invalid gauge range"));
                string v=$"Math.Max(0, Math.Min(1, (Convert.ToDouble(TagRead(\"{tag}\")) - ({Num(lo)})) / ({Num(hi)} - ({Num(lo)}))))";
                if(kind=="ProgressBar") lines.Add($"if (c{i} != null) timer.Tick += delegate {{ ((ProgressBar)c{i}).Value = (int)(100 * {v}); }};");
                else lines.Add($$"""
if (c{{i}} != null) {
        var q{{i}} = new System.Collections.Generic.List<float>();
        timer.Tick += delegate {
            q{{i}}.Add((float){{v}});
            if (q{{i}}.Count > 120) q{{i}}.RemoveAt(0);
            c{{i}}.Invalidate();
        };
        c{{i}}.Paint += delegate(object o, PaintEventArgs p) {
            float h = c{{i}}.Height - 1, dx = (c{{i}}.Width - 1) / 119f;
            for (int j = 1; j < q{{i}}.Count; j++)
                p.Graphics.DrawLine(System.Drawing.Pens.Teal, (j-1)*dx, h*(1-q{{i}}[j-1]), j*dx, h*(1-q{{i}}[j]));
        };
        }
""");
            }
        }
        string timerInit=needsTimer
            ?"var timer = new System.Windows.Forms.Timer();\n        timer.Interval = 500;"
            :"";
        string timerStart=needsTimer
            ?"form.Disposed += delegate { timer.Dispose(); };\n        timer.Start();"
            :"";
        return ($$"""
using System;
using System.Windows.Forms;
public class MainClass {
    public void Main() { }
    static Control FindCtrl(Form form, string name) {
        Control[] found = form.Controls.Find(name, true);
        return found != null && found.Length > 0 ? found[0] : null;
    }
    public void Screen_Load(Object sender, EventArgs e) {
        Form form = (Form)sender;
        {{timerInit}}
        {{string.Join("\n        ",lines)}}
        {{timerStart}}
        // Paint once before Wise restores the new window's opacity.
        void PaintFirstFrame(object source, EventArgs args) {
            if (form.IsDisposed || !form.Visible || !form.IsHandleCreated) return;
            form.VisibleChanged -= PaintFirstFrame;
            form.Refresh();
        }
        if (form.Visible && form.IsHandleCreated) PaintFirstFrame(form, EventArgs.Empty);
        else form.VisibleChanged += PaintFirstFrame;
    }
}
"""+"\n").Replace("\r\n","\n");
    }

    (string type,ushort size,string value) FormatTagValue(JObject t)
    {
        string type=(string)t["type"]??"REAL";
        if(type=="STRING")
        {
            string sv=t["initial"]?.Type==JTokenType.String?(string)t["initial"]:"";
            return ("STRING",(ushort)Math.Max(32,sv.Length),sv);
        }
        double n=t["initial"]?.Type==JTokenType.Boolean ? ((bool)t["initial"]?1:0) : (double?)t["initial"]??0;
        string value;ushort size;
        switch(type)
        {
            case "BOOL": Require(n==0||n==1,UiText("BOOL must be 0 or 1")); value=n==0?"false":"true"; size=0; break;
            case "SINT": Require(n==(sbyte)n,UiText("Invalid SINT range")); value=((sbyte)n).ToString(Inv); size=1; break;
            case "USINT": Require(n==(byte)n,UiText("Invalid USINT range")); value=((byte)n).ToString(Inv); size=1; break;
            case "INT": Require(n==(short)n,UiText("Invalid INT range")); value=((short)n).ToString(Inv); size=2; break;
            case "UINT": Require(n==(ushort)n,UiText("Invalid UINT range")); value=((ushort)n).ToString(Inv); size=2; break;
            case "DINT": Require(n==(int)n,UiText("Invalid DINT range")); value=((int)n).ToString(Inv); size=4; break;
            case "UDINT": Require(n==(uint)n,UiText("Invalid UDINT range")); value=((uint)n).ToString(Inv); size=4; break;
            case "LINT": Require(n>=-9e15&&n<=9e15&&n==Math.Truncate(n),UiText("Invalid LINT range")); value=((long)n).ToString(Inv); size=8; break;
            case "ULINT": Require(n>=0&&n<=9e15&&n==Math.Truncate(n),UiText("Invalid ULINT range")); value=((ulong)n).ToString(Inv); size=8; break;
            case "REAL": Require(Math.Abs(n)<=3.4e38,UiText("Invalid REAL range")); value=n.ToString("g8",Inv).Replace(".", (string)Header["decimal"]); size=4; break;
            case "LREAL": Require(!double.IsInfinity(n)&&!double.IsNaN(n),UiText("Invalid LREAL range")); value=n.ToString("G15",Inv).Replace(".", (string)Header["decimal"]); size=8; break;
            default: throw new InvalidDataException(UiText("Unsupported tag type: ")+type);
        }
        return (type,size,value);
    }

    static bool IsNumericType(string type)=>type is "SINT" or "USINT" or "INT" or "UINT" or "DINT" or "UDINT" or "LINT" or "ULINT" or "REAL" or "LREAL";
    static readonly Regex PlcAddressRx=new(@"^(?:[IQM][BWDL]?\s+\d+(?:\.\d+)?|DB\d+\.DB[XBWD]\d+(?:\.\d+)?)$",RegexOptions.IgnoreCase|RegexOptions.Compiled);
    static readonly HashSet<string> KnownExternalProtocols=new(StringComparer.OrdinalIgnoreCase){
        "Profinet","Modbus TCP","Modbus UDP","Modbus RTU","OPC UA Client","OPC DA Client",
        "Melsec TCP","Melsec UDP","Melsec Serial","Hostlink","Fins Ethernet",
        "Fulmatic TCP","Fulmatic Serial","DNP3 Master","DNP3 Outstation"};

    static string BuildOpcUaPort(string url,string user,string pass,string policy)
    {
        string u=(url??"").Trim();
        if(u.Contains(";"))return u;
        if(u.Length==0)u="opc.tcp://127.0.0.1:4840";
        string auth=string.IsNullOrEmpty(user)?";;":";"+user+";"+(pass??"");
        string pol=string.IsNullOrWhiteSpace(policy)||policy.Equals("None",StringComparison.OrdinalIgnoreCase)?";None;;":";"+policy.Trim()+";;";
        return u+auth+pol;
    }

    static NetworkModel CreateNetworkModel(int id,string name,string protocol,JObject spec)
    {
        string proto=NormalizeProtocol(protocol);
        Require(KnownExternalProtocols.Contains(proto),UiText("Unsupported protocol: ")+protocol);
        string ip=((string)spec?["ip"]??"").Trim();
        string port=((string)spec?["port"]??"").Trim();
        string adapter=((string)spec?["adapter"]??"All").Trim();
        if(adapter.Length==0)adapter="All";
        int baud=(int?)spec?["baudrate"]??(proto=="Modbus RTU"?9600:115200);
        string parity=((string)spec?["parity"]??"None").Trim();
        if(parity.Length==0)parity="None";
        byte stopBits=(byte)Math.Max(1,Math.Min(2,(int?)spec?["stop_bits"]??1));
        byte dataBits=(byte)Math.Max(7,Math.Min(8,(int?)spec?["data_bits"]??8));
        int delay=(int?)spec?["delay"]??100;
        int timeout=(int?)spec?["timeout"]??(proto=="Profinet"?250:1000);
        byte retry=(byte)Math.Max(0,Math.Min(20,(int?)spec?["retry"]??3));
        string comment=(string)spec?["comment"]??"";

        if(proto=="Profinet")
        {
            if(ip.Length==0)ip="192.168.0.1";
            if(port.Length==0)port="102";
        }
        else if(proto is "Modbus TCP" or "Modbus UDP")
        {
            if(ip.Length==0)ip="192.168.0.10";
            if(port.Length==0)port="502";
        }
        else if(proto=="Modbus RTU")
        {
            if(port.Length==0)port="COM1";
        }
        else if(proto=="OPC UA Client")
        {
            string url=((string)spec?["url"]??"").Trim();
            port=port.Contains(";")?port:BuildOpcUaPort(url.Length>0?url:ip,(string)spec?["username"]??"",(string)spec?["password"]??"",(string)spec?["policy"]??"None");
            ip="";
        }
        else
        {
            if(ip.Length==0)ip="192.168.0.10";
            if(port.Length==0)port="502";
        }

        string sym=string.IsNullOrWhiteSpace(name)?proto.Replace(" ","_"):name.Trim();
        var net=new NetworkModel{
            Error=0,Address=id.ToString(Inv),Symbol=sym,Enables="",
            Protocol=proto,EthernetAdapter=adapter,IP=ip,Port=port,
            PlcComp=new byte[6],Baudrate=baud,Parity=parity,StopBits=stopBits,DataBits=dataBits,
            Delay=delay,Timeout=timeout,RetryCount=retry,Connected="",Fault="",Comment=comment};

        string devName=((string)spec?["device"]??"").Trim();
        if(devName.Length==0)devName=proto=="Profinet"?"PLC_1":proto=="OPC UA Client"?"OPC_Server":"Device";
        int devAddr=(int?)spec?["slave_id"]??(int?)spec?["slot"]??(proto.StartsWith("Modbus",StringComparison.OrdinalIgnoreCase)?1:0);
        net.Devices.Add(new DeviceModel{
            Address=Math.Max(0,devAddr).ToString(Inv),Symbol=devName,System=0,Protocol=proto,Enables="",
            SkipAfterFailure=1,ByteOrdering=(byte)Math.Max(0,Math.Min(3,(int?)spec?["byte_ordering"]??0)),
            UseFunc5=(byte)(((bool?)spec?["use_func5"]??true)?1:0),
            UseFunc6=(byte)(((bool?)spec?["use_func6"]??true)?1:0),
            DiscrateMax=2040,AnalogMax=125,Connected="",Fault="",Comment=""});
        return net;
    }

    static void ApplyNetworkPatch(NetworkModel net,JObject spec)
    {
        if(spec["name"]!=null && !string.IsNullOrWhiteSpace((string)spec["name"]))net.Symbol=((string)spec["name"]).Trim();
        if(spec["protocol"]!=null && !string.IsNullOrWhiteSpace((string)spec["protocol"]))
        {
            string proto=NormalizeProtocol((string)spec["protocol"]);
            Require(net.Protocol=="Internal"?proto=="Internal":KnownExternalProtocols.Contains(proto),UiText("Unsupported protocol: ")+proto);
            net.Protocol=proto;
            foreach(var d in net.Devices)if(d.System==0)d.Protocol=proto;
        }
        if(spec["adapter"]!=null)net.EthernetAdapter=((string)spec["adapter"]??"All").Trim();
        if(spec["ip"]!=null)net.IP=((string)spec["ip"]??"").Trim();
        if(spec["url"]!=null && net.Protocol=="OPC UA Client")
            net.Port=BuildOpcUaPort((string)spec["url"],(string)spec["username"]??"",(string)spec["password"]??"",(string)spec["policy"]??"None");
        else if(spec["port"]!=null)net.Port=((string)spec["port"]??"").Trim();
        if(spec["baudrate"]!=null)net.Baudrate=(int)spec["baudrate"];
        if(spec["parity"]!=null)net.Parity=((string)spec["parity"]??"None").Trim();
        if(spec["stop_bits"]!=null)net.StopBits=(byte)(int)spec["stop_bits"];
        if(spec["data_bits"]!=null)net.DataBits=(byte)(int)spec["data_bits"];
        if(spec["delay"]!=null)net.Delay=(int)spec["delay"];
        if(spec["timeout"]!=null)net.Timeout=(int)spec["timeout"];
        if(spec["retry"]!=null)net.RetryCount=(byte)(int)spec["retry"];
        if(spec["comment"]!=null)net.Comment=(string)spec["comment"]??"";
        var dev=net.Devices.FirstOrDefault(d=>d.System==0);
        if(dev!=null)
        {
            if(spec["device"]!=null && !string.IsNullOrWhiteSpace((string)spec["device"]))dev.Symbol=((string)spec["device"]).Trim();
            if(spec["slave_id"]!=null)dev.Address=((int)spec["slave_id"]).ToString(Inv);
            else if(spec["slot"]!=null)dev.Address=((int)spec["slot"]).ToString(Inv);
            if(spec["byte_ordering"]!=null)dev.ByteOrdering=(byte)(int)spec["byte_ordering"];
            if(spec["use_func5"]!=null)dev.UseFunc5=(byte)((bool)spec["use_func5"]?1:0);
            if(spec["use_func6"]!=null)dev.UseFunc6=(byte)((bool)spec["use_func6"]?1:0);
        }
    }

    void UpsertNetworks(List<JObject> planNetworks)
    {
        if(planNetworks.Count==0)return;
        var ids=Ids("Network");
        Require(ids.Length>0&&ids[0]==0,UiText("Network_0 not found"));
        var list=ids.Select(ReadNetwork).ToList();
        int oldCount=list.Count;
        foreach(var spec in planNetworks)
        {
            int? reqId=(int?)spec["id"];
            string name=((string)spec["name"]??"").Trim();
            bool del=(bool?)spec["delete"]??false;
            bool upd=(bool?)spec["update"]??false;
            int idx=-1;
            if(reqId.HasValue)
            {
                Require(reqId.Value>=0&&reqId.Value<list.Count,UiText("Invalid network ID: ")+reqId.Value);
                idx=reqId.Value;
            }
            else if(name.Length>0)
                idx=list.FindIndex(n=>n.Symbol.Equals(name,StringComparison.OrdinalIgnoreCase));

            if(del)
            {
                Require(idx>0,UiText("External network to delete not found (Network_0 cannot be deleted)"));
                list.RemoveAt(idx);
                continue;
            }
            if(upd)
            {
                if(idx<0 && spec["protocol"]!=null)
                {
                    string np=NormalizeProtocol((string)spec["protocol"]);
                    idx=list.FindIndex(n=>NormalizeProtocol(n.Protocol).Equals(np,StringComparison.OrdinalIgnoreCase));
                }
                Require(idx>=0,UiText("Network to update not found: ")+(name.Length>0?name:reqId?.ToString()));
                ApplyNetworkPatch(list[idx],spec);
            }
            else
            {
                Require(idx<0,UiText("Duplicate network name: ")+name);
                string proto=(string)spec["protocol"]??"";
                Require(!string.IsNullOrWhiteSpace(proto),UiText("A new network requires protocol"));
                list.Add(CreateNetworkModel(list.Count,name,proto,spec));
            }
        }
        for(int i=0;i<list.Count;i++)
        {
            list[i].Address=i.ToString(Inv);
            WriteNetwork(i,list[i]);
        }
        for(int i=list.Count;i<oldCount;i++)Data.Remove($"Network_{i}.bin");
        if(list.Count!=oldCount)Put("Network.bin",w=>w.Write(list.Count));
    }

    static string FormatHistoricals(JToken tok)
    {
        if(tok==null||tok.Type==JTokenType.Null)return null;
        var arr=tok as JArray;
        if(arr==null||arr.Count==0)return "";
        var outArr=new JArray();
        foreach(JObject h in arr)
        {
            string db=((string)h["database"]??"Database").Trim();
            string tbl=((string)h["table"]??"").Trim();
            string col=((string)h["column"]??"").Trim();
            Require(db.Length>0&&tbl.Length>0&&col.Length>0,UiText("A historical entry requires database, table and column"));
            outArr.Add(new JObject{{"Database",db},{"Table",tbl},{"Column",col}});
        }
        return Json(outArr);
    }

    void UpsertTags(List<JObject> planTags)
    {
        if(planTags.Count==0)return;
        var netIds=Ids("Network");
        Require(netIds.Length>0&&netIds[0]==0,UiText("Network_0 not found"));
        var networks=netIds.ToDictionary(id=>id,ReadNetwork);
        var modified=new HashSet<int>();
        bool addedNetwork=false;

        NetworkModel EnsureTargetNetwork(string reqNet,string ip,string deviceName,int slot,out int netId,out DeviceModel device)
        {
            string norm=NormalizeProtocol(reqNet);
            var byName=networks.FirstOrDefault(kv=>kv.Key>0&&kv.Value.Symbol.Equals(reqNet,StringComparison.OrdinalIgnoreCase));
            var byProto=byName.Value==null
                ? networks.FirstOrDefault(kv=>kv.Key>0&&NormalizeProtocol(kv.Value.Protocol).Equals(norm,StringComparison.OrdinalIgnoreCase))
                : byName;
            NetworkModel net;
            if(byProto.Value!=null)
            {
                netId=byProto.Key;
                net=byProto.Value;
                string fixedProto=NormalizeProtocol(net.Protocol);
                if(net.Protocol!=fixedProto)
                {
                    net.Protocol=fixedProto;
                    if(net.Baudrate==0)net.Baudrate=115200;
                    if(net.StopBits==0)net.StopBits=1;
                    if(net.DataBits==0)net.DataBits=8;
                    modified.Add(netId);
                }
                if(!string.IsNullOrWhiteSpace(ip)&&net.Protocol!="OPC UA Client"&&net.IP!=ip.Trim())
                {
                    net.IP=ip.Trim();
                    modified.Add(netId);
                }
            }
            else
            {
                string proto=KnownExternalProtocols.Contains(norm)?norm:"Profinet";
                netId=networks.Keys.Max()+1;
                var spec=new JObject{{"ip",ip},{"device",deviceName},{"slot",slot}};
                net=CreateNetworkModel(netId,proto=="Profinet"?"Siemens_PLC":reqNet,proto,spec);
                networks[netId]=net;
                addedNetwork=true;
                modified.Add(netId);
            }
            string devSym=string.IsNullOrWhiteSpace(deviceName)?(net.Protocol=="Profinet"?"PLC_1":"Device"):deviceName.Trim();
            device=net.Devices.FirstOrDefault(d=>d.Symbol.Equals(devSym,StringComparison.OrdinalIgnoreCase))
                ??net.Devices.FirstOrDefault();
            if(device==null)
            {
                device=new DeviceModel{
                    Address=Math.Max(0,slot).ToString(Inv),Symbol=devSym,System=0,
                    Protocol=net.Protocol,Enables="",SkipAfterFailure=1,ByteOrdering=0,UseFunc5=1,UseFunc6=1,
                    DiscrateMax=2040,AnalogMax=125,Connected="",Fault="",Comment=""};
                net.Devices.Add(device);
                modified.Add(netId);
            }
            else if(device.Protocol!=net.Protocol||device.DiscrateMax==0||device.AnalogMax==0)
            {
                device.Protocol=net.Protocol;
                device.SkipAfterFailure=1;device.UseFunc5=1;device.UseFunc6=1;
                if(device.DiscrateMax==0)device.DiscrateMax=2040;
                if(device.AnalogMax==0)device.AnalogMax=125;
                modified.Add(netId);
            }
            return net;
        }

        (int netId,DeviceModel dev,TagModel tag)? FindTag(string name)
        {
            foreach(var kv in networks)
                foreach(var dev in kv.Value.Devices)
                    foreach(var tag in dev.Tags)
                        if(tag.Symbol.Equals(name,StringComparison.OrdinalIgnoreCase))
                            return (kv.Key,dev,tag);
            return null;
        }

        var internalAdded=new List<TagModel>();

        foreach(var t in planTags)
        {
            string name=(string)t["name"];
            bool del=(bool?)t["delete"]??false;
            var existing=FindTag(name);
            if(del)
            {
                Require(existing!=null,UiText("Tag to delete not found: ")+name);
                var (dNetId,dDev,dTag)=existing.Value;
                Require(dDev.System==0&&!string.Equals(dDev.Symbol,"System",StringComparison.OrdinalIgnoreCase),
                    UiText("Cannot delete system tag: ")+name);
                dDev.Tags.Remove(dTag);
                if(dDev.Tags.Count==0&&dNetId==0&&dDev.System==0)networks[dNetId].Devices.Remove(dDev);
                modified.Add(dNetId);
                continue;
            }

            string address=((string)t["address"]??"").Trim();
            string reqNet=((string)t["network"]??"").Trim();
            bool explicitInternal=reqNet.Equals("Internal",StringComparison.OrdinalIgnoreCase);
            bool matchesExistingExt=reqNet.Length>0&&!explicitInternal&&
                networks.Any(kv=>kv.Key>0&&(kv.Value.Symbol.Equals(reqNet,StringComparison.OrdinalIgnoreCase)||
                    NormalizeProtocol(kv.Value.Protocol).Equals(NormalizeProtocol(reqNet),StringComparison.OrdinalIgnoreCase)));
            bool toExternal=!explicitInternal && (matchesExistingExt || KnownExternalProtocols.Contains(NormalizeProtocol(reqNet)) ||
                (reqNet.Length==0 && address.Length>0 && PlcAddressRx.IsMatch(address)));
            string targetNetKey=reqNet.Length>0?reqNet:"Profinet";
            bool allowUpdate=(bool?)t["update"]??false;
            var (type,size,value)=FormatTagValue(t);
            string comment=(string)t["comment"]??"";
            string histJson=FormatHistoricals(t["historicals"]);

            if(existing!=null)
            {
                Require(allowUpdate,UiText("Duplicate tag ")+name);
                var (oldNetId,oldDev,oldTag)=existing.Value;
                Require(oldDev.System==0&&!string.Equals(oldDev.Symbol,"System",StringComparison.OrdinalIgnoreCase),
                    UiText("Cannot update system tag: ")+name);

                bool movingToExt=toExternal && (oldNetId==0 || (reqNet.Length>0 &&
                    !networks[oldNetId].Symbol.Equals(reqNet,StringComparison.OrdinalIgnoreCase) &&
                    !NormalizeProtocol(networks[oldNetId].Protocol).Equals(NormalizeProtocol(reqNet),StringComparison.OrdinalIgnoreCase)));
                if(movingToExt)
                {
                    oldDev.Tags.Remove(oldTag);
                    if(oldDev.Tags.Count==0&&oldNetId==0&&oldDev.System==0)networks[oldNetId].Devices.Remove(oldDev);
                    modified.Add(oldNetId);
                    EnsureTargetNetwork(targetNetKey,(string)t["ip"]??"",(string)t["device"]??"",(int?)t["slot"]??0,out int pNetId,out var pDev);
                    pDev.Tags.Add(new TagModel{
                        Address=address,Symbol=oldTag.Symbol,Type=type,Length=size,
                        Deadband=oldTag.Deadband??"",Value=value,Write=oldTag.Write??"",
                        OmronValue=oldTag.OmronValue,TimeStampRead=oldTag.TimeStampRead,
                        TimeStampWrite=oldTag.TimeStampWrite,TimeStampChanged=oldTag.TimeStampChanged,
                        Historicals=histJson??oldTag.Historicals??"",Comment=t["comment"]!=null?comment:oldTag.Comment});
                    modified.Add(pNetId);
                }
                else
                {
                    oldTag.Type=type;
                    oldTag.Length=size;
                    oldTag.Value=value;
                    if(address.Length>0)
                    {
                        oldTag.Address=address;
                        if(oldNetId>0&&!string.IsNullOrWhiteSpace((string)t["ip"]))
                            EnsureTargetNetwork(networks[oldNetId].Symbol,(string)t["ip"]??"",(string)t["device"]??"",(int?)t["slot"]??0,out _,out _);
                    }
                    if(histJson!=null)oldTag.Historicals=histJson;
                    if(t["comment"]!=null)oldTag.Comment=comment;
                    modified.Add(oldNetId);
                }
            }
            else
            {
                var model=new TagModel{
                    Address=address,Symbol=name,Type=type,Length=size,
                    Deadband="",Value=value,Write="",Historicals=histJson??"",Comment=comment};
                if(toExternal)
                {
                    EnsureTargetNetwork(targetNetKey,(string)t["ip"]??"",(string)t["device"]??"",(int?)t["slot"]??0,out int pNetId,out var pDev);
                    pDev.Tags.Add(model);
                    modified.Add(pNetId);
                }
                else internalAdded.Add(model);
            }
        }

        if(internalAdded.Count>0)
        {
            var net0=networks[0];
            int idx=net0.Devices.Count;
            var grp=new DeviceModel{
                Address=idx.ToString(Inv),Symbol=idx==1?"MCP":"MCP"+idx,System=0,
                Protocol="Internal",Enables="",SkipAfterFailure=1,ByteOrdering=0,UseFunc5=1,UseFunc6=1,
                DiscrateMax=2040,AnalogMax=125,Connected="",Fault="",Comment=""};
            grp.Tags.AddRange(internalAdded);
            net0.Devices.Add(grp);
            modified.Add(0);
        }

        foreach(int id in modified.OrderBy(x=>x))WriteNetwork(id,networks[id]);
        if(addedNetwork)Put("Network.bin",w=>w.Write(networks.Count));
    }

    static byte[] Geometry(Element template,string key,int x,int y)
    {
        byte[] b;
        if(template!=null && template.Props.TryGetValue(key,out var tpl) && (tpl.Length==163||tpl.Length==171) && tpl.Last()==11)
        {
            b=(byte[])tpl.Clone();
            BitConverter.GetBytes(x).CopyTo(b,b.Length-9);
            BitConverter.GetBytes(y).CopyTo(b,b.Length-5);
            return b;
        }
        object val=key=="Size"?(object)new System.Drawing.Size(x,y):new System.Drawing.Point(x,y);
        using var ms=new MemoryStream();
        new System.Runtime.Serialization.Formatters.Binary.BinaryFormatter().Serialize(ms,val);
        var raw=ms.ToArray();
        return Pack(w=>{w.Write("bin");w.Write(raw.Length);w.Write(raw);});
    }
    static byte[] Text(string text)=>Pack(w=>{w.Write("string");w.Write(text);});
    static byte[] BoolProp(bool value)=>Pack(w=>{w.Write("bool");w.Write((byte)(value?1:0));});
    static byte[] IntProp(int value)=>Pack(w=>{w.Write("int");w.Write(value);});
    static byte[] BinProp(object val)
    {
        using var ms=new MemoryStream();
        new System.Runtime.Serialization.Formatters.Binary.BinaryFormatter().Serialize(ms,val);
        var raw=ms.ToArray();
        return Pack(w=>{w.Write("bin");w.Write(raw.Length);w.Write(raw);});
    }
    // Use the installed editor's exact List<(Compare, object)> property format.
    static byte[] ColorConditions(string tag,string on,string off)
    {
        var asm=System.Reflection.Assembly.LoadFrom(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "Fultek","Wise SCADA","Wise SCADA.exe"));
        var compare=asm.GetType("WiseSCADA.Structures+Compare",true);
        var tuple=typeof(ValueTuple<,>).MakeGenericType(compare,typeof(object));
        var rules=(System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(tuple));
        foreach(bool state in new[]{true,false})
        {
            var test=Activator.CreateInstance(compare);
            compare.GetField("Tag").SetValue(test,tag);
            compare.GetField("Expression").SetValue(test,"=");
            compare.GetField("Set").SetValue(test,state?"\"true\"":"\"false\"");
            var color=System.Drawing.ColorTranslator.FromHtml(state?on:off);
            rules.Add(Activator.CreateInstance(tuple,test,color));
        }
        return BinProp(rules);
    }

    static byte[] ColorProp(string hex)
    {
        string s=(hex??"").Trim().TrimStart('#');
        uint val=0;
        Require(s.Length is 6 or 8 && uint.TryParse(s,NumberStyles.HexNumber,Inv,out val),UiText("Invalid color: ")+hex);
        uint argb=s.Length==6?(0xFF000000u|val):val;
        return Pack(w=>{w.Write("color");w.Write("argb");w.Write(unchecked((int)argb));});
    }
    static byte[] FontProp(string family,float size,bool bold)=>
        Pack(w=>{w.Write("font");w.Write(string.IsNullOrWhiteSpace(family)?"Segoe UI":family.Trim());
            w.Write(Math.Max(6f,Math.Min(120f,size)));w.Write(bold?1:0);w.Write(3);w.Write((byte)162);});
    static void ApplyStyle(Element el,JObject spec,string kind="")
    {
        if((string)spec["back_color"] is string bg && bg.Length>0)
        {
            if(kind=="Ellipse") el.Props["FillColor"]=ColorProp(bg);
            else el.Props["BackColor"]=ColorProp(bg);
        }
        if((string)spec["fore_color"] is string fg && fg.Length>0)el.Props["ForeColor"]=ColorProp(fg);
        if(spec["font_family"]!=null||spec["font_size"]!=null||spec["font_bold"]!=null)
            el.Props["Font"]=FontProp((string)spec["font_family"]??"Segoe UI",(float?)spec["font_size"]??10f,(bool?)spec["font_bold"]??false);
        if(kind=="Label") el.Props["AutoSize"]=BoolProp(false);
        string bs=(string)spec["border_style"];
        if(string.IsNullOrEmpty(bs) && kind is "TextBox" or "NumericUpDown") bs="Fixed3D";
        if(!string.IsNullOrEmpty(bs) && kind is "Label" or "Panel" or "TextBox" or "NumericUpDown" or "PictureBox" or "AlarmView")
        {
            var bval=bs switch {
                "FixedSingle"=>System.Windows.Forms.BorderStyle.FixedSingle,
                "Fixed3D"=>System.Windows.Forms.BorderStyle.Fixed3D,
                _=>System.Windows.Forms.BorderStyle.None
            };
            el.Props["BorderStyle"]=BinProp(bval);
        }
        if((string)spec["text_align"] is string ta && ta.Length>0)
        {
            if(kind is "TextBox" or "NumericUpDown")
            {
                var ha=ta switch {
                    "Right" or "MiddleRight" or "TopRight" or "BottomRight"=>System.Windows.Forms.HorizontalAlignment.Right,
                    "Center" or "MiddleCenter" or "TopCenter" or "BottomCenter"=>System.Windows.Forms.HorizontalAlignment.Center,
                    _=>System.Windows.Forms.HorizontalAlignment.Left
                };
                el.Props["TextAlign"]=BinProp(ha);
            }
            else if(kind is "Label" or "Button" or "CheckBox")
            {
                var ca=ta switch {
                    "TopLeft"=>System.Drawing.ContentAlignment.TopLeft,
                    "TopCenter"=>System.Drawing.ContentAlignment.TopCenter,
                    "TopRight"=>System.Drawing.ContentAlignment.TopRight,
                    "MiddleCenter" or "Center"=>System.Drawing.ContentAlignment.MiddleCenter,
                    "MiddleRight" or "Right"=>System.Drawing.ContentAlignment.MiddleRight,
                    "BottomLeft"=>System.Drawing.ContentAlignment.BottomLeft,
                    "BottomCenter"=>System.Drawing.ContentAlignment.BottomCenter,
                    "BottomRight"=>System.Drawing.ContentAlignment.BottomRight,
                    _=>System.Drawing.ContentAlignment.MiddleLeft
                };
                el.Props["TextAlign"]=BinProp(ca);
            }
        }
        if(spec["read_only"] is JValue ro && ro.Type==JTokenType.Boolean && kind is "TextBox" or "NumericUpDown")
            el.Props["ReadOnly"]=BoolProp((bool)ro);
        if(kind=="NumericUpDown")
        {
            if(spec["minimum"]!=null) el.Props["Minimum"]=BinProp((decimal)(double)spec["minimum"]);
            if(spec["maximum"]!=null) el.Props["Maximum"]=BinProp((decimal)(double)spec["maximum"]);
            if(spec["decimals"]!=null) el.Props["DecimalPlaces"]=IntProp((int)spec["decimals"]);
        }
    }
    // Wise SCADA groups the control tree by the prefix before the last underscore.
    static string EditorName(string name)
    {
        if(name.Contains('_'))return name;
        Require(name.Length<=46,UiText("Control name including _0 cannot exceed 48 characters: ")+name);
        return name+"_0";
    }
    static byte[] ScaleFontProp(byte[] raw,double factor)
    {
        using var r=new BinaryReader(new MemoryStream(raw),Utf);
        if(r.ReadString()!="font")return raw;
        string fam=r.ReadString();
        float sz=r.ReadSingle();
        byte[] tail=r.Take(9);
        float scaled=(float)Math.Max(6.5,Math.Min(120.0,Math.Round(sz*factor*2.0)/2.0));
        return Pack(w=>{w.Write("font");w.Write(fam);w.Write(scaled);w.Write(tail);});
    }
    static void ScaleScreenControls(Element page,Element template,int oldW,int oldH,int newW,int newH)
    {
        if(oldW<=0||oldH<=0||(oldW==newW&&oldH==newH))return;
        double sx=(double)newW/oldW, sy=(double)newH/oldH, sf=Math.Min(sx,sy);
        foreach(var c in page.Controls)
        {
            if(c.Props.ContainsKey("Location")&&c.Props.ContainsKey("Size"))
            {
                var pos=c.Pair("Location");
                var dim=c.Pair("Size");
                int nx=Math.Max(0,(int)Math.Round(pos[0]*sx));
                int ny=Math.Max(0,(int)Math.Round(pos[1]*sy));
                int nw=Math.Max(2,(int)Math.Round(dim[0]*sx));
                int nh=Math.Max(2,(int)Math.Round(dim[1]*sy));
                if(nx>=newW)nx=Math.Max(0,newW-2);
                if(ny>=newH)ny=Math.Max(0,newH-2);
                if(nx+nw>newW)nw=Math.Max(1,newW-nx);
                if(ny+nh>newH)nh=Math.Max(1,newH-ny);
                c.Props["Location"]=Geometry(template,"StoredLocation",nx,ny);
                c.Props["Size"]=Geometry(template,"Size",nw,nh);
            }
            if(c.Props.TryGetValue("Font",out var fraw))c.Props["Font"]=ScaleFontProp(fraw,sf);
        }
    }
    static void Edit(Element page, JObject spec, Element template, Dictionary<string,string> tags,List<JObject> scripts,bool nativeLabels)
    {
        var fields=page.Fields;
        if((string)spec["name"] is string title)
        {
            fields[1]=title;
            page.Props["Text"]=Text($"[{fields[0]}] {title}");
        }
        ApplyStyle(page,spec);
        var size=page.Props.ContainsKey("Size")?page.Pair("Size"):new[]{800,480};
        int oldW=size[0],oldH=size[1];
        int width=(int?)spec["width"]??oldW,height=(int?)spec["height"]??oldH;
        page.Props["Size"]=Geometry(template,"Size",width,height);
        if(((bool?)spec["scale"]??false) && (width!=oldW || height!=oldH))
            ScaleScreenControls(page,template,oldW,oldH,width,height);
        var links=new List<(JObject,string)>();
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var item in spec.Rows("controls"))
        {
            string requested=(string)item["name"],rawKind=(string)item["kind"],kind=rawKind;
            string name=EditorName(requested);
            Require(seen.Add(name),UiText("Duplicate control ")+name);
            var c=page.Controls.SingleOrDefault(v=>v.Name.Equals(name,StringComparison.OrdinalIgnoreCase))
                ??page.Controls.SingleOrDefault(v=>v.Name.Equals(requested,StringComparison.OrdinalIgnoreCase));
            if((bool?)item["delete"]??false)
            {
                Require(c!=null,UiText("Control to delete not found: ")+requested);
                page.Controls.Remove(c);
                continue;
            }
            if(kind=="Gauge")kind="ProgressBar";
            if(kind=="Trend")kind="Panel";
            if(c==null)
            {
                Require(kind!=null,UiText("A new control requires kind"));
                int addr=page.Controls.Select(x=>int.Parse(x.Fields[0])).DefaultIfEmpty(-1).Max()+1;
                c=new Element(addr.ToString(),name,kind,"");
                page.Controls.Add(c);
            }
            else
            {
                Require(name==c.Name && (kind==null||kind==c.Fields[2]),UiText("Control type or name mismatch"));
                kind=c.Fields[2];
            }
            var pos=c.Props.ContainsKey("Location")?c.Pair("Location"):new[]{0,0};
            var dims=c.Props.ContainsKey("Size")?c.Pair("Size"):new[]{100,30};
            int x=(int?)item["x"]??pos[0],y=(int?)item["y"]??pos[1];
            int cw=(int?)item["width"]??dims[0],ch=(int?)item["height"]??dims[1];
            Require(x+cw<=width && y+ch<=height,name+UiText(" outside screen bounds"));
            c.Props["Location"]=Geometry(template,"StoredLocation",x,y);
            c.Props["Size"]=Geometry(template,"Size",cw,ch);
            ApplyStyle(c,item,kind);
            if(kind=="Symbol")ApplySymbol(c,item,tags);
            else Require(!item.Properties().Any(p=>p.Name.StartsWith("symbol_")),UiText("Symbol control required"));
            if(item["color_binding"] is JObject colors)
            {
                string symbol=(string)colors["tag"];
                Require(tags.TryGetValue(symbol,out var dataType) && dataType is "BOOL" or "SYSTEM_BOOL",UiText("Color binding requires a BOOL tag: ")+symbol);
                Require(kind is "Label" or "Button" or "Panel" or "TextBox",UiText("Unsupported color condition: ")+kind);
                c.Props["WiseProperties_Back Color"]=ColorConditions(symbol,(string)colors["on"],(string)colors["off"]);
                if(colors["fore_on"]!=null || colors["fore_off"]!=null)
                {
                    Require(colors["fore_on"]!=null && colors["fore_off"]!=null,UiText("Two text colors required"));
                    c.Props["WiseProperties_Fore Color"]=ColorConditions(symbol,(string)colors["fore_on"],(string)colors["fore_off"]);
                }
                if((bool?)colors["caption_only"]==true)
                {
                    Require(kind=="Label" && (string)item["tag"]==null,UiText("Only unbound labels support fixed captions"));
                    c.Props.Remove("WiseProperties_Tag");
                }
            }
            if((string)item["text"]!=null || ((kind is "Button" or "Label" or "CheckBox" or "GroupBox")&&!c.Props.ContainsKey("Text")))
                c.Props["Text"]=Text((string)item["text"]??requested);

            if(kind=="WebView2")
            {
                var webTags=(item["tags"] as JArray)?.Values<string>().Where(s=>!string.IsNullOrEmpty(s)).Distinct().ToList()??new List<string>();
                foreach(string wt in webTags)Require(tags.ContainsKey(wt),UiText("Unknown WebView2 tag ")+wt);
                if((string)item["html"] is string html)
                {
                    string prefix=webTags.Count>0 && !html.Contains("<!--WISE_TAGS")
                        ?"<!--WISE_TAGS "+Json(webTags)+" WISE_TAGS-->\n":"";
                    c.Props["SvgContent"]=Text(prefix+html);
                }
                if(webTags.Count>0)
                {
                    var binding=(JObject)item.DeepClone();binding["name"]=c.Name;
                    links.Add((binding,kind));
                }
            }
            else if(kind=="PictureBox")
            {
                if((string)item["image"] is string img && img.Length>0)
                {
                    var binding=(JObject)item.DeepClone();binding["name"]=c.Name;
                    links.Add((binding,kind));
                }
            }
            else if(kind=="Button" && (string)item["navigate"] is string nav && nav.Length>0)
            {
                var binding=(JObject)item.DeepClone();binding["name"]=c.Name;
                links.Add((binding,kind));
            }
            else if((string)item["tag"] is string tag)
            {
                Require(tags.TryGetValue(tag,out string type),UiText("Unknown tag ")+tag);
                Require(kind switch {
                    "Button" or "CheckBox" or "Ellipse"=>type=="BOOL",
                    "Label" or "TextBox"=>true,
                    "NumericUpDown" or "Panel" or "ProgressBar" or "CircularGauge" or "LinearGauge" or "NumericIndicator"=>IsNumericType(type),
                    _=>false},UiText("Invalid tag binding"));
                if(nativeLabels && kind is "Label" or "TextBox" or "NumericUpDown" or "CheckBox" or "Button" or "ProgressBar" or "CircularGauge" or "LinearGauge" or "NumericIndicator")
                {
                    c.Props["WiseProperties_Tag"]=Text(tag);
                    if(item["unit"]!=null && kind is "Label" or "NumericIndicator")
                        c.Props["WiseProperties_Unit"]=Text((string)item["unit"]??"");
                    if(kind is "Label" or "TextBox" or "NumericUpDown") continue;
                }
                var binding=(JObject)item.DeepClone();
                binding["name"]=c.Name;
                links.Add((binding,kind));
            }
            else Require(rawKind!="Trend",UiText("Trend requires a tag"));
        }
        if(links.Count>0)
        {
            Require(fields[3]=="" && (string)spec["script"]==null,UiText("Screen script already exists"));
            fields[3]="McpScreen"+fields[0];
            page.Props["WiseWrittenEvents"]=Text("Screen_Load");
            scripts.Add(new JObject{{"name",fields[3]},{"source",Bind(links)}});
        }
        else if((string)spec["script"] is string script) fields[3]=script;
    }

    public void Apply(JObject plan,bool nativeLabels=true,bool quoteAlarmConstants=true,bool runtime=true)
    {
        UpsertNetworks(plan.Rows("networks").ToList());
        var planTags=plan.Rows("tags").ToList();
        var seenPlan=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var t in planTags)Require(seenPlan.Add((string)t["name"]),UiText("Duplicate tag ")+(string)t["name"]);
        UpsertTags(planTags);
        var tags=Tags().ToDictionary(t=>(string)t["name"],t=>(string)t["group"]=="System" && (string)t["type"]=="BOOL"?"SYSTEM_BOOL":(string)t["type"],StringComparer.OrdinalIgnoreCase);
        var scripts=plan.Rows("scripts").ToList();
        var template=Screen(1);
        var screenList=Ids("Screen").Select(Screen).ToList();
        int oldScreens=screenList.Count;
        var deletedScreens=new HashSet<int>();
        var changedScreens=new HashSet<int>();
        foreach(var spec in plan.Rows("screens"))
        {
            int? id=(int?)spec["id"];
            string sname=(string)spec["name"];
            bool del=(bool?)spec["delete"]??false;
            if(del)
            {
                int idx=id.HasValue?id.Value-1:screenList.FindIndex(s=>s.Name.Equals(sname,StringComparison.OrdinalIgnoreCase));
                Require(idx>=0&&idx<screenList.Count,UiText("Screen to delete not found"));
                Require(deletedScreens.Add(idx),UiText("Screen already deleted"));
                continue;
            }
            if(id.HasValue)
            {
                Require(id.Value>=1&&id.Value<=screenList.Count,UiText("Invalid screen ID"));
                Require(changedScreens.Add(id.Value),UiText("Duplicate screen ID"));
                Edit(screenList[id.Value-1],spec,template,tags,scripts,nativeLabels);
            }
            else
            {
                Require(sname!=null,UiText("A new screen requires name"));
                int newId=screenList.Count+1;
                Require(newId<=9999,UiText("Screen limit exceeded"));
                var page=new Element(newId.ToString(Inv),"","","","");
                Edit(page,spec,template,tags,scripts,nativeLabels);
                screenList.Add(page);
                changedScreens.Add(newId);
            }
        }
        if(deletedScreens.Count>0)
        {
            var kept=screenList.Where((_,idx)=>!deletedScreens.Contains(idx)).ToList();
            Require(kept.Count>=1,UiText("A project must retain at least one screen"));
            for(int i=0;i<kept.Count;i++)
            {
                var page=kept[i];
                int newId=i+1;
                page.Fields[0]=newId.ToString(Inv);
                if(page.Name.Length>0)page.Props["Text"]=Text($"[{newId}] {page.Name}");
                Put($"Screen_{newId}.bin",w=>{w.Write(false);page.Write(w);w.Write(page.Controls.Count);foreach(var c in page.Controls)c.Write(w);});
            }
            for(int i=kept.Count+1;i<=oldScreens;i++)Data.Remove($"Screen_{i}.bin");
            Put("Screens.bin",w=>w.Write(kept.Count+5));
        }
        else if(changedScreens.Count>0)
        {
            foreach(int key in changedScreens.OrderBy(x=>x))
            {
                var page=screenList[key-1];
                Put($"Screen_{key}.bin",w=>{w.Write(false);page.Write(w);w.Write(page.Controls.Count);foreach(var c in page.Controls)c.Write(w);});
            }
            if(screenList.Count!=oldScreens)Put("Screens.bin",w=>w.Write(screenList.Count+5));
        }

        if(plan.Rows("alarms").Any())
        {
            var alarmList=Ids("Alarm").Select(ReadAlarm).ToList();
            int oldAlarms=alarmList.Count;
            foreach(var a in plan.Rows("alarms"))
            {
                string aname=(string)a["name"];
                bool del=(bool?)a["delete"]??false;
                bool upd=(bool?)a["update"]??false;
                int idx=alarmList.FindIndex(x=>x.Symbol.Equals(aname,StringComparison.OrdinalIgnoreCase));
                if(del)
                {
                    Require(idx>=0,UiText("Alarm to delete not found: ")+aname);
                    alarmList.RemoveAt(idx);
                    continue;
                }
                string tag=(string)a["tag"],op=(string)a["operator"];
                Require(!string.IsNullOrEmpty(tag)&&!string.IsNullOrEmpty(op)&&a["threshold"]!=null&&!string.IsNullOrEmpty((string)a["message"]),
                    UiText("An alarm requires tag, operator, threshold and message"));
                int threshold=(int)a["threshold"];
                Require(tags.TryGetValue(tag,out string type) && (IsNumericType(type) ||
                    ((type=="BOOL"||type=="SYSTEM_BOOL") && op=="=" && (threshold==0||threshold==1))),UiText("Invalid alarm tag"));
                string setStr=(type=="BOOL"||type=="SYSTEM_BOOL")?(threshold==0?"false":"true"):threshold.ToString(Inv);
                // Wise resolves unquoted Set values as tag names, including numeric literals.
                if(quoteAlarmConstants)setStr="\""+setStr+"\"";
                var line=new {Tag=tag,Expression=op,Set=setStr,Message=(string)a["message"],Priority=(int?)a["priority"]??1,
                    ActiveColor="200.50.50:255.255.255",SeenColor="125.50.50:255.255.255",NormalColor="50.100.170:255.255.255",
                    Acknowledge=new{Auto=false,Conditions=(object)null},Comment=""};
                string linesJson=LegacyJson(JToken.FromObject(new[]{line}));
                if(upd)
                {
                    Require(idx>=0,UiText("Alarm to update not found: ")+aname);
                    alarmList[idx].LinesJson=linesJson;
                    if(a["comment"]!=null)alarmList[idx].Comment=(string)a["comment"]??"";
                }
                else
                {
                    Require(idx<0,UiText("Duplicate alarm: ")+aname);
                    alarmList.Add(new AlarmModel{Error=0,Symbol=aname,Enables="",Set="",Reset="",LinesJson=linesJson,Delay=1000,Comment=(string)a["comment"]??""});
                }
            }
            for(int i=0;i<alarmList.Count;i++)WriteAlarm(i,alarmList[i]);
            for(int i=alarmList.Count;i<oldAlarms;i++)Data.Remove($"Alarm_{i}.bin");
            Put("Alarms.bin",w=>w.Write(alarmList.Count));
        }

        if(plan.Rows("recipes").Any())
        {
            var recList=Ids("Recipe").Select(ReadRecipe).ToList();
            int oldRecs=recList.Count;
            foreach(var rec in plan.Rows("recipes"))
            {
                string rname=(string)rec["name"];
                bool del=(bool?)rec["delete"]??false;
                bool upd=(bool?)rec["update"]??false;
                int idx=recList.FindIndex(x=>x.Symbol.Equals(rname,StringComparison.OrdinalIgnoreCase));
                if(del)
                {
                    Require(idx>=0,UiText("Recipe to delete not found: ")+rname);
                    recList.RemoveAt(idx);
                    continue;
                }
                var rlines=new JArray();
                foreach(var item in rec.Rows("lines"))
                {
                    string rtag=(string)item["tag"];
                    Require(tags.ContainsKey(rtag),UiText("Unknown recipe tag: ")+rtag);
                    rlines.Add(new JObject{
                        {"Description",(string)item["description"]??rtag},
                        {"Tag",rtag},
                        {"Minimum",item["minimum"]!=null&&item["minimum"].Type!=JTokenType.Null?new JValue(Convert.ToString(item["minimum"],Inv)):JValue.CreateNull()},
                        {"Maximum",item["maximum"]!=null&&item["maximum"].Type!=JTokenType.Null?new JValue(Convert.ToString(item["maximum"],Inv)):JValue.CreateNull()},
                        {"Default",item["default_value"]!=null&&item["default_value"].Type!=JTokenType.Null?Convert.ToString(item["default_value"],Inv):"0"},
                        {"Comment",item["comment"]!=null&&item["comment"].Type!=JTokenType.Null?new JValue((string)item["comment"]):JValue.CreateNull()}
                    });
                }
                if(upd)
                {
                    Require(idx>=0,UiText("Recipe to update not found: ")+rname);
                    recList[idx].LinesJson=Json(rlines);
                    if(rec["comment"]!=null)recList[idx].Comment=(string)rec["comment"]??"";
                }
                else
                {
                    Require(idx<0,UiText("Duplicate recipe: ")+rname);
                    recList.Add(new RecipeModel{Error=0,Symbol=rname,ActiveRecord="",LinesJson=Json(rlines),Comment=(string)rec["comment"]??""});
                }
            }
            for(int i=0;i<recList.Count;i++)WriteRecipe(i,recList[i]);
            for(int i=recList.Count;i<oldRecs;i++)Data.Remove($"Recipe_{i}.bin");
            Put("Recipes.bin",w=>w.Write(recList.Count));
        }

        if(plan.Rows("triggers").Any())
        {
            var trigList=Ids("Trigger").Select(ReadTrigger).ToList();
            int oldTrigs=trigList.Count;
            foreach(var tr in plan.Rows("triggers"))
            {
                string tname=(string)tr["name"];
                bool del=(bool?)tr["delete"]??false;
                bool upd=(bool?)tr["update"]??false;
                int idx=trigList.FindIndex(x=>x.Symbol.Equals(tname,StringComparison.OrdinalIgnoreCase));
                if(del)
                {
                    Require(idx>=0,UiText("Trigger to delete not found: ")+tname);
                    trigList.RemoveAt(idx);
                    continue;
                }
                var tlines=new JArray();
                foreach(var line in tr.Rows("lines"))
                {
                    string ttag=((string)line["tag"]??"").Trim();
                    string timeBased=((string)line["time_based"]??"").Trim();
                    Require(ttag.Length>0||timeBased.Length>0,UiText("Trigger line requires tag or time_based"));
                    string ttype="";
                    if(ttag.Length>0)Require(tags.TryGetValue(ttag,out ttype),UiText("Unknown trigger tag: ")+ttag);
                    string setVal="";
                    if(line["set"]!=null&&line["set"].Type!=JTokenType.Null)
                    {
                        if(line["set"].Type==JTokenType.Boolean)setVal=(bool)line["set"]?"true":"false";
                        else if((ttype=="BOOL"||ttype=="SYSTEM_BOOL") && (line["set"].ToString()=="0"||line["set"].ToString()=="1"))
                            setVal=line["set"].ToString()=="0"?"false":"true";
                        else setVal=Convert.ToString(line["set"],Inv);
                    }
                    if(quoteAlarmConstants && line["set"]!=null && (line["set"].Type is JTokenType.Boolean or JTokenType.Integer or JTokenType.Float))
                        setVal="\""+setVal+"\"";
                    var funcs=new JArray();
                    foreach(var fn in line.Rows("functions"))
                    {
                        string ftype=((string)fn["type"]??"").Trim();
                        Require(ftype.Length>0,UiText("Trigger function type required"));
                        var rawP=(fn["parameters"] as JArray)?.Select(x=>x==null||x.Type==JTokenType.Null?"":Convert.ToString(x,Inv)).ToList()??new List<string>();
                        while(rawP.Count<5)rawP.Add("");
                        funcs.Add(new JObject{{"Type",ftype},{"Parameters",new JArray(rawP.Take(5))},{"Comment",(string)fn["comment"]??""}});
                    }
                    tlines.Add(new JObject{
                        {"Enables",JValue.CreateNull()},
                        {"Tag",ttag},
                        {"Bitwise",(bool?)line["bitwise"]??false},
                        {"Bit",(byte)Math.Max(0,Math.Min(63,(int?)line["bit"]??0))},
                        {"Expression",(string)line["expression"]??""},
                        {"Set",setVal},
                        {"TimeBased",timeBased},
                        {"Functions",funcs},
                        {"Comment",(string)line["comment"]??""}
                    });
                }
                if(upd)
                {
                    Require(idx>=0,UiText("Trigger to update not found: ")+tname);
                    trigList[idx].LinesJson=Json(tlines);
                    if(tr["comment"]!=null)trigList[idx].Comment=(string)tr["comment"]??"";
                }
                else
                {
                    Require(idx<0,UiText("Duplicate trigger: ")+tname);
                    trigList.Add(new TriggerModel{Error=0,Symbol=tname,Enables="",LinesJson=Json(tlines),Comment=(string)tr["comment"]??""});
                }
            }
            for(int i=0;i<trigList.Count;i++)WriteTrigger(i,trigList[i]);
            for(int i=trigList.Count;i<oldTrigs;i++)Data.Remove($"Trigger_{i}.bin");
            Put("Triggers.bin",w=>w.Write(trigList.Count));
        }

        if(scripts.Count>0)
        {
            var scrList=Ids("Script").Select(ReadScript).ToList();
            int oldScripts=scrList.Count;
            foreach(var script in scripts)
            {
                string sname=(string)script["name"];
                bool del=(bool?)script["delete"]??false;
                bool upd=(bool?)script["update"]??false;
                int idx=scrList.FindIndex(x=>x.Symbol.Equals(sname,StringComparison.OrdinalIgnoreCase));
                if(del)
                {
                    Require(idx>=0,UiText("Script to delete not found: ")+sname);
                    scrList.RemoveAt(idx);
                    continue;
                }
                string code=(string)script["source"]??"";
                if(runtime && code.Contains("Screen_Load"))
                {
                    // Ignore whitespace, comments and string literals in custom screen scripts.
                    var tokens=Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(code).GetRoot().DescendantTokens();
                    string compact=string.Concat(tokens.Select(t=>t.Text.StartsWith("\"")?"":t.Text));
                    Require(!(compact.Contains("TagRead(") && compact.Contains(".Tick+=") &&
                        (compact.Contains(".BackColor=") || compact.Contains(".ForeColor="))),
                        UiText("Use color_binding instead of scanning colors"));
                    Require(!(compact.Contains(".SetBounds(") && compact.Contains("foreach(") &&
                        (compact.Contains(".Controls") || compact.Contains(".Resize+="))),
                        UiText("Specify control and screen dimensions in the design instead of bulk resizing"));
                }
                Require(code.Contains("class MainClass") && code.Contains("void Main("),UiText("MainClass and Main required"));
                if(upd)
                {
                    Require(idx>=0,UiText("Script to update not found: ")+sname);
                    scrList[idx].Code=code;
                    if(runtime){
                        Require(scrList[idx].Language=="C#",UiText("C# script required"));
                        scrList[idx].Extra=Library(sname,code);
                        scrList[idx].Error=0;
                    }
                    if(script["comment"]!=null)scrList[idx].Comment=(string)script["comment"]??"";
                }
                else
                {
                    Require(idx<0,UiText("Duplicate script: ")+sname);
                    scrList.Add(new ScriptModel{Error=0,Symbol=sname,Flag=0,Language="C#",RunOrder=0,
                        RunType="Synchronous",S1="",S2="",S3="",S4="[]",Code=code,Extra=runtime?Library(sname,code):Array.Empty<byte>(),Comment=(string)script["comment"]??""});
                }
            }
            for(int i=0;i<scrList.Count;i++)WriteScript(i,scrList[i]);
            for(int i=scrList.Count;i<oldScripts;i++)Data.Remove($"Script_{i}.bin");
            Put("Scripts.bin",w=>w.Write(scrList.Count));
        }

        if(plan.Rows("users").Any())
        {
            var userList=ReadUsers();
            foreach(var u in plan.Rows("users"))
            {
                string uname=((string)u["name"]??"").Trim();
                bool del=(bool?)u["delete"]??false;
                bool upd=(bool?)u["update"]??false;
                int idx=userList.FindIndex(x=>x.Symbol.Equals(uname,StringComparison.OrdinalIgnoreCase));
                if(del)
                {
                    Require(idx>=0,UiText("User to delete not found: ")+uname);
                    userList.RemoveAt(idx);
                    continue;
                }
                if(upd)
                {
                    Require(idx>=0,UiText("User to update not found: ")+uname);
                    if(u["password"]!=null && u["password"].Type!=JTokenType.Null)userList[idx].Password=(string)u["password"];
                    if(u["level"]!=null && u["level"].Type!=JTokenType.Null)userList[idx].Level=(ushort)(int)u["level"];
                    if(u["comment"]!=null && u["comment"].Type!=JTokenType.Null)userList[idx].Comment=(string)u["comment"];
                }
                else
                {
                    Require(idx<0,UiText("Duplicate user: ")+uname);
                    userList.Add(new UserModel{
                        Symbol=uname,Password=(string)u["password"]??"",
                        Level=(ushort)((int?)u["level"]??1),Comment=(string)u["comment"]??""});
                }
            }
            WriteUsers(userList);
        }
        ApplyFlows(plan,runtime);
        SetConfig(plan);
        if(runtime && plan["sqlite_database"]!=null && Data["Databases.bin"][4]!=0)
        {
            var validation=WiseValidation.Run(this);
            Require((string)validation["sections"]?["Databases"]?["status"]=="ok",UiText("SQLite validation failed"));
            using var input=Open("Databases.bin");
            var payload=input.Take((int)input.BaseStream.Length);
            payload[4]=0;
            Put("Databases.bin",w=>w.Write(payload));
        }
    }
}
