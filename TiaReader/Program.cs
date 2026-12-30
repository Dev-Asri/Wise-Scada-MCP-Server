using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace WiseScada.TiaReader;

// Run each attachment in a separate net48 process to isolate Siemens API versions.
internal static class Program
{
    static object Get(object obj,string key) => obj?.GetType().GetProperty(key)?.GetValue(obj);
    static string Str(object obj,string key) => Get(obj,key)?.ToString()??"";
    static IEnumerable<object> Children(object obj,string key) =>
        (Get(obj,key) as IEnumerable)?.Cast<object>()??Enumerable.Empty<object>();
    static IEnumerable<object> Walk(object node,string property)
    {
        foreach(var c in Children(node,property))
        {
            yield return c;
            foreach(var descendant in Walk(c,property))yield return descendant;
        }
    }
    static Type Find(string type) => AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType(type)).First(t=>t!=null);
    static (string api,string version) ApiPath(int pid)
    {
        using var process=Process.GetProcessById(pid);
        if(process.ProcessName!="Siemens.Automation.Portal")throw new Exception("Expected TIA Portal PID");
        var dir=Directory.GetParent(process.MainModule.FileName).Parent;
        var automation=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Siemens","Automation");
        var version=Regex.Match(dir.Name,@"^Portal V(\d+)(?:[_.](\d+))?$");
        if(!version.Success || !dir.Parent.FullName.Equals(automation,StringComparison.OrdinalIgnoreCase))
            throw new Exception("Cannot verify Siemens PublicAPI directory");
        string major="V"+version.Groups[1].Value;
        foreach(string v in new[]{dir.Name.Substring(7).Replace('_','.'),major})
        {
            var path=Path.Combine(dir.FullName,"PublicAPI",v);
            if(File.Exists(Path.Combine(path,"Siemens.Engineering.dll")))return (path,dir.Name);
            if(File.Exists(Path.Combine(path,"net48","Siemens.Engineering.Base.dll")))return (Path.Combine(path,"net48"),dir.Name);
        }
        throw new Exception("Openness PublicAPI not found: "+dir.Name);
    }
    static JObject Hardware(object cpu)
    {
        var nodes=new JArray();
        var warnings=new JArray();
        var result=new JObject {["interfaces"]=nodes,["warnings"]=warnings};
        try { result["cpu_slot"]=(int?)Get(cpu,"PositionNumber"); }
        catch(Exception e){warnings.Add(e.GetBaseException().Message);}
        try
        {
            var type=Find("Siemens.Engineering.HW.Features.NetworkInterface");
            foreach(var item in new[]{cpu}.Concat(Walk(cpu,"DeviceItems")))
            {
                try
                {
                    var method=item.GetType().GetMethods().FirstOrDefault(m=>m.Name=="GetService"&&m.IsGenericMethodDefinition&&m.GetParameters().Length==0);
                    var service=method?.MakeGenericMethod(type).Invoke(item,null);
                    foreach(var node in Children(service,"Nodes"))
                    {
                        var address=node.GetType().GetMethod("GetAttribute",new[]{typeof(string)})?.Invoke(node,new object[]{"Address"}) as string;
                        if(System.Net.IPAddress.TryParse(address,out var ip)&&ip.AddressFamily==System.Net.Sockets.AddressFamily.InterNetwork&&!ip.Equals(System.Net.IPAddress.Any))
                            nodes.Add(new JObject {["name"]=Str(item,"Name"),["ip"]=ip.ToString()});
                    }
                }
                catch(Exception e){warnings.Add(e.GetBaseException().Message);}
            }
        }
        catch(Exception e){warnings.Add(e.GetBaseException().Message);}
        var addresses=nodes.Select(n=>(string)n["ip"]).Distinct().ToArray();
        result["ip"]=addresses.Length==1?addresses[0]:null;
        return result;
    }

    static object Read(int pid,string plc,bool list)
    {
        var (api,portalVersion)=ApiPath(pid);
        AppDomain.CurrentDomain.AssemblyResolve+=(_,e)=>{
            var name=new AssemblyName(e.Name).Name;
            if(!name.StartsWith("Siemens.")||Path.GetFileName(name)!=name)return null;
            var file=Path.Combine(api,name+".dll");
            return File.Exists(file)?Assembly.LoadFrom(file):null;
        };
        foreach(var file in new[]{"Siemens.Engineering.dll","Siemens.Engineering.Base.dll","Siemens.Engineering.Step7.dll"})
            if(File.Exists(Path.Combine(api,file)))Assembly.LoadFrom(Path.Combine(api,file));
        var all=(IEnumerable)Find("Siemens.Engineering.TiaPortal").GetMethod("GetProcesses",Type.EmptyTypes).Invoke(null,null);
        var processes=all.Cast<object>().ToList();
        if(list)return new {version=portalVersion,sessions=processes.Select(p=>new{pid=Get(p,"Id"),path=Str(p,"ProjectPath"),version=portalVersion}).ToList()};
        var item=processes.SingleOrDefault(p=>Convert.ToInt32(Get(p,"Id"))==pid)
            ??throw new Exception("No Openness session");
        using var portal=(IDisposable)item.GetType().GetMethod("Attach",Type.EmptyTypes).Invoke(item,null);
        var project=Children(portal,"Projects").SingleOrDefault()??throw new Exception("No project open in this session");
        var softwareType=Find("Siemens.Engineering.HW.Features.SoftwareContainer");
        var plcs=new List<(string name,string device,object software,JObject hardware)>();
        var groups=new[]{project}.Concat(Walk(project,"DeviceGroups")).Concat(new[]{Get(project,"UngroupedDevicesGroup")});
        foreach(var device in groups.SelectMany(g=>Children(g,"Devices")))
        foreach(var module in Walk(device,"DeviceItems"))
        {
            var get=module.GetType().GetMethods().FirstOrDefault(m=>m.Name=="GetService"&&m.IsGenericMethodDefinition&&m.GetParameters().Length==0);
            var container=get?.MakeGenericMethod(softwareType).Invoke(module,null);
            var sw=Get(container,"Software");
            if(sw!=null && sw.GetType().Name=="PlcSoftware")
                plcs.Add((Str(sw,"Name"),Str(device,"Name"),sw,Hardware(module)));
        }
        var names=plcs.Select(p=>new{p.name,p.device,p.hardware}).ToList();
        var title=Str(project,"Name");string path=Str(project,"Path");
        if(string.IsNullOrEmpty(plc)&&plcs.Count!=1)return new{pid,version=portalVersion,project=title,path,plcs=names};
        var active=string.IsNullOrEmpty(plc)
            ? plcs.Single()
            : plcs.SingleOrDefault(x=>x.name.Equals(plc,StringComparison.OrdinalIgnoreCase));
        if(active.software==null)throw new Exception("PLC not found: "+plc);
        var tags=new JArray();var dbs=new JArray();var errors=new JArray();
        var tables=Get(active.software,"TagTableGroup");
        foreach(var g in new[]{tables}.Concat(Walk(tables,"Groups")))
        foreach(var table in Children(g,"TagTables"))
        foreach(var t in Children(table,"Tags"))
            tags.Add(new JObject{{"name",Str(t,"Name")},{"table",Str(table,"Name")},{"type",Str(t,"DataTypeName")},
                {"address",Str(t,"LogicalAddress")},{"accessible",Get(t,"ExternalAccessible") as bool? ??true}});
        var blocks=Get(active.software,"BlockGroup");
        foreach(var g in new[]{blocks}.Concat(Walk(blocks,"Groups")))
        foreach(var block in Children(g,"Blocks").Where(b=>b.GetType().Name.EndsWith("DB")))
        {
            string name=Str(block,"Name");
            var db=new JObject{{"name",name},{"number",Convert.ToInt32(Get(block,"Number"))},
                {"kind",block.GetType().Name},{"layout",Str(block,"MemoryLayout")},{"members",new JArray()}};
            dbs.Add(db);
            try{ExportMembers(block,db);}
            catch(Exception ex){errors.Add(name+": "+ex.GetBaseException().Message);}
        }
        return new{pid,version=portalVersion,project=title,path,plcs=names,plc=active.name,hardware=active.hardware,tags,dbs,errors};
    }
    static void ExportMembers(object block,JObject db)
    {
        string file=Path.Combine(Path.GetTempPath(),"WiseTia-"+Guid.NewGuid().ToString("N")+".xml");
        try
        {
            var export=block.GetType().GetMethods().First(m=>m.Name=="Export"&&m.GetParameters().Length==2&&m.GetParameters()[0].ParameterType==typeof(FileInfo));
            var optType=export.GetParameters()[1].ParameterType;
            int flags=Convert.ToInt32(Enum.Parse(optType,"WithDefaults"));
            if(Enum.GetNames(optType).Contains("WithReadOnly"))
                flags|=Convert.ToInt32(Enum.Parse(optType,"WithReadOnly"));
            export.Invoke(block,new object[]{new FileInfo(file),Enum.ToObject(optType,flags)});
            var doc=XDocument.Load(file);
            var iface=doc.Descendants().FirstOrDefault(x=>x.Name.LocalName=="Interface");
            if(iface==null)throw new Exception("DB interface not found");
            foreach(var m in iface.Descendants().Where(x=>x.Name.LocalName=="Member"))
            {
                var chain=m.AncestorsAndSelf().Where(x=>x.Name.LocalName=="Member").Reverse().ToList();
                string field=string.Join(".",chain.Select(x=>(string)x.Attribute("Name")));
                int totalBits=0;
                bool hasOffset=true;
                foreach(var node in chain)
                {
                    var offElem=node.Element(node.Name.Namespace+"AttributeList")?
                        .Elements().FirstOrDefault(e=>e.Name.LocalName=="IntegerAttribute"&&(string)e.Attribute("Name")=="Offset");
                    if(offElem!=null&&int.TryParse(offElem.Value.Trim(),out int bits))totalBits+=bits;
                    else{hasOffset=false;break;}
                }
                string offsetStr=hasOffset?$"{totalBits/8}.{totalBits%8}":null;
                bool accessible=!chain.Any(node=>{
                    if((string)node.Attribute("ExternalAccessible")=="false")return true;
                    var attr=node.Element(node.Name.Namespace+"AttributeList")?
                        .Elements().FirstOrDefault(e=>e.Name.LocalName=="BooleanAttribute"&&(string)e.Attribute("Name")=="ExternalAccessible");
                    return attr!=null&&string.Equals(attr.Value.Trim(),"false",StringComparison.OrdinalIgnoreCase);
                });
                var row=new JObject{{"name",field},{"type",(string)m.Attribute("Datatype")},
                    {"section",(string)m.Ancestors().FirstOrDefault(x=>x.Name.LocalName=="Section")?.Attribute("Name")},
                    {"offset",offsetStr},{"accessible",accessible}};
                ((JArray)db["members"]).Add(row);
            }
        }
        finally{if(File.Exists(file))File.Delete(file);}
    }
    static int Main(string[] args)
    {
        Console.OutputEncoding=new UTF8Encoding(false);
        try
        {
            if(args.Length==0||!int.TryParse(args[0],out int pid)||pid<=0)throw new Exception("Expected a valid TIA Portal PID");
            bool list=args.Contains("--list");
            string plc=args.Length>1&&args[1]!="--list"?args[1]:"";
            var result=Read(pid,plc,list);
            Console.WriteLine(JsonConvert.SerializeObject(result));return 0;
        }
        catch(Exception ex){Console.Error.WriteLine(ex.GetBaseException().Message);return 1;}
    }
}
