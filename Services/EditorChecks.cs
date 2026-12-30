using System.Reflection;
using System.Windows.Forms;

namespace WiseScada;

// Integration test only. Do not load arbitrary project assemblies or execute scripts.
internal static class EditorChecks
{
    internal static void Check(Project project)
    {
        var file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "Fultek","Wise SCADA","Wise SCADA.exe");
        Require(File.Exists(file),UiText("Install Wise SCADA for editor validation"));
        var asm=Assembly.LoadFrom(file);
        AppDomain.CurrentDomain.AssemblyResolve+=(_,e)=>e.Name==asm.FullName || e.Name==asm.GetName().Name ? asm : null;
        var helper=asm.GetType("WiseSCADA.ScreenHelper",true);
        const BindingFlags flags=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
        var add=helper.GetMethod("AddControlToTreeView",flags);
        var resolve=helper.GetMethod("GetControlType",flags);
        var loadScr=asm.GetType("WiseSCADA.LoadProjectClass",true).GetMethod("LoadSingleScreen",flags);
        var loadNet=asm.GetType("WiseSCADA.LoadProjectClass",true).GetMethod("LoadSingleNetwork",flags);
        var loadRec=asm.GetType("WiseSCADA.LoadProjectClass",true).GetMethod("LoadSingleRecipe",flags);
        var loadAlr=asm.GetType("WiseSCADA.LoadProjectClass",true).GetMethod("LoadSingleAlarm",flags);
        var loadTrg=asm.GetType("WiseSCADA.LoadProjectClass",true).GetMethod("LoadSingleTrigger",flags);
        var loadUsr=asm.GetType("WiseSCADA.LoadProjectClass",true).GetMethod("LoadUsers",flags);
        var loadFlow=asm.GetType("WiseSCADA.LoadProjectClass",true).GetMethod("LoadSingleFlow",flags);
        var tagType=asm.GetType("WiseSCADA.Structures+Tag",true);
        var phType=asm.GetType("WiseSCADA.ProfinetHelper",true);
        var getByteAddr=phType.GetMethod("GetByteAddress",flags);
        var buildReadReq=phType.GetMethod("BuildReadRequest",flags);
        Require(add!=null && resolve!=null && loadScr!=null && loadNet!=null && loadRec!=null && loadAlr!=null && loadTrg!=null && loadUsr!=null && getByteAddr!=null && buildReadReq!=null,UiText("Check the Wise SCADA editor API version"));
        int verified=0;
        foreach(int id in project.Ids("Screen"))
        {
            var page=project.Screen(id);
            using var tree=new TreeView();
            tree.Nodes.Add(page.Name);
            foreach(var control in page.Controls)
            {
                try
                {
                    // Only the standard types that our designer actually emits.
                    if(control.Fields[2] is "Label" or "Button" or "ProgressBar" or "Panel" or "ComboBox" or
                       "PictureBox" or "WebView2" or "CircularGauge" or "LinearGauge" or "NumericIndicator" or
                       "AlarmView" or "CheckBox" or "GroupBox" or "TextBox" or "NumericUpDown" or "Ellipse" or "Symbol")
                    {
                        object[] args={null,control.Fields[2],null,false};
                        Require((bool)resolve.Invoke(null,args) && args[2] is Type,UiText("Unknown control type"));
                    }
                    add.Invoke(null,new object[]{tree,control.Name,1});
                    verified++;
                }
                catch(Exception e)
                {
                    throw new InvalidDataException(page.Name+"/"+control.Name+": "+e.GetBaseException().Message,e);
                }
            }
        }
        int netTags=0;
        string tempDir=Path.Combine(Path.GetTempPath(),"WiseNetChk-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            File.WriteAllBytes(Path.Combine(tempDir,project.WscadaFileName),project.Data[project.WscadaFileName]);
            int verInt=WiseValidation.ResolveWiseVersion(asm,tempDir,project.ParsedVersion);
            foreach(int id in project.Ids("Screen"))
            {
                string sbin=$"Screen_{id}.bin";
                string spath=Path.Combine(tempDir,sbin);
                File.WriteAllBytes(spath,project.Data[sbin]);
                object scrObj=loadScr.Invoke(null,new object[]{spath,verInt});
                Require(scrObj!=null,UiText("Wise SCADA could not load screen: ")+sbin);
                var loaded=(System.Collections.IEnumerable)scrObj.GetType().GetField("Controls",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).GetValue(scrObj);
                foreach(var c in project.Screen(id).Controls.Where(c=>c.Props.ContainsKey("WiseProperties_Tag")))
                {
                    var actual=loaded.Cast<object>().Single(v=>(string)v.GetType().GetField("Symbol",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).GetValue(v)==c.Name);
                    var properties=(System.Collections.IDictionary)actual.GetType().GetField("Properties",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).GetValue(actual);
                    Require((string)properties["WiseProperties_Tag"]==(string)c.View()["properties"]["WiseProperties_Tag"],"Wise tag: "+c.Name);
                }
            }
            var dictType=typeof(Dictionary<,>).MakeGenericType(typeof(string),tagType);
            var netField=asm.GetType("WiseSCADA.Structures",true).GetField("Networks",flags);
            var networks=Array.CreateInstance(netField.FieldType.GetElementType(),project.Ids("Network").Length);
            foreach(int id in project.Ids("Network"))
            {
                string bin=$"Network_{id}.bin";
                string path=Path.Combine(tempDir,bin);
                File.WriteAllBytes(path,project.Data[bin]);
                object dict=Activator.CreateInstance(dictType);
                object[] nArgs={path,verInt,true,dict};
                object netObj=loadNet.Invoke(null,nArgs);
                Require(netObj!=null,UiText("Wise SCADA could not load network: ")+bin);
                networks.SetValue(netObj,id);
                string proto=(string)netObj.GetType().GetField("Protocol").GetValue(netObj);
                Require(proto!="Profinet (Siemens)",UiText("Invalid protocol name. Expected Profinet"));
                var devs=(Array)netObj.GetType().GetField("Devices").GetValue(netObj);
                foreach(object dev in devs)
                {
                    var tags=(Array)dev.GetType().GetField("Tags").GetValue(dev);
                    foreach(object tg in tags)
                    {
                        netTags++;
                        if(proto=="Profinet")
                        {
                            string addr=(string)tg.GetType().GetField("Address").GetValue(tg);
                            Require(!string.IsNullOrWhiteSpace(addr),UiText("Empty Profinet tag address"));
                            getByteAddr.Invoke(null,new object[]{addr});
                        }
                    }
                }
                if(proto=="Profinet")buildReadReq.Invoke(null,new object[]{netObj});
            }
            foreach(int id in project.Ids("Recipe"))
            {
                string rbin=$"Recipe_{id}.bin";
                string rpath=Path.Combine(tempDir,rbin);
                File.WriteAllBytes(rpath,project.Data[rbin]);
                object recObj=loadRec.Invoke(null,new object[]{rpath,verInt});
                Require(recObj!=null,UiText("Wise SCADA could not load recipe: ")+rbin);
            }
            foreach(int id in project.Ids("Alarm"))
            {
                string abin=$"Alarm_{id}.bin";
                string apath=Path.Combine(tempDir,abin);
                File.WriteAllBytes(apath,project.Data[abin]);
                object alrObj=loadAlr.Invoke(null,new object[]{apath,verInt});
                Require(alrObj!=null,UiText("Wise SCADA could not load alarm: ")+abin);
                var previous=netField.GetValue(null);
                try
                {
                    netField.SetValue(null,networks);
                    object[] diagnostics={null};
                    var suitable=alrObj.GetType().GetMethod("Suitability",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
                    bool valid=(bool)suitable.Invoke(alrObj,diagnostics);
                    Require(valid,abin+" "+string.Join(" ",(string[])diagnostics[0]??Array.Empty<string>()));
                }
                finally { netField.SetValue(null,previous); }
            }
            foreach(int id in project.Ids("Trigger"))
            {
                string tbin=$"Trigger_{id}.bin";
                string tpath=Path.Combine(tempDir,tbin);
                File.WriteAllBytes(tpath,project.Data[tbin]);
                object trgObj=loadTrg.Invoke(null,new object[]{tpath,verInt});
                Require(trgObj!=null,UiText("Wise SCADA could not load trigger: ")+tbin);
            }
            if(project.Data.ContainsKey("Users.bin"))
            {
                File.WriteAllBytes(Path.Combine(tempDir,"Users.bin"),project.Data["Users.bin"]);
                bool uOk=(bool)loadUsr.Invoke(null,new object[]{tempDir,verInt});
                Require(uOk,UiText("Wise SCADA could not load Users.bin"));
            }
            int[] flowIds=project.Ids("Flow");
            if(flowIds.Length>0 && loadFlow!=null)
            {
                var flowField=asm.GetType("WiseSCADA.Structures",true).GetField("Flows",flags);
                var prevNet=netField.GetValue(null);
                var prevFlows=flowField?.GetValue(null);
                try
                {
                    netField.SetValue(null,networks);
                    var flowArr=flowField!=null?Array.CreateInstance(flowField.FieldType.GetElementType(),flowIds.Length):null;
                    for(int i=0;i<flowIds.Length;i++)
                    {
                        string fbin=$"Flow_{flowIds[i]}.bin";
                        string fpath=Path.Combine(tempDir,fbin);
                        File.WriteAllBytes(fpath,project.Data[fbin]);
                        object flowObj=loadFlow.Invoke(null,new object[]{fpath,verInt});
                        Require(flowObj!=null,UiText("Wise SCADA could not load flow: ")+fbin);
                        flowArr?.SetValue(flowObj,i);
                    }
                    flowField?.SetValue(null,flowArr);
                    if(flowArr!=null)
                    {
                        foreach(object flowObj in flowArr)
                        {
                            var compile=flowObj.GetType().GetMethod("Compile",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
                            var prog=compile?.Invoke(flowObj,new object[]{false});
                            bool hasErr=prog!=null && (bool)(prog.GetType().GetProperty("HasError")?.GetValue(prog)??false);
                            Require(!hasErr,UiText("Flow compilation failed"));
                            object[] diagnostics={null};
                            var suitable=flowObj.GetType().GetMethod("Suitability",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
                            bool valid=(bool)suitable.Invoke(flowObj,diagnostics);
                            Require(valid,string.Join(" ",(string[])diagnostics[0]??Array.Empty<string>()));
                        }
                    }
                }
                finally { netField.SetValue(null,prevNet); flowField?.SetValue(null,prevFlows); }
            }
        }
        finally{Directory.Delete(tempDir,true);}
        using var log=new StreamWriter(Console.OpenStandardOutput(),Utf);
        log.WriteLine($"Wise SCADA: {verified} controls, {netTags} tags OK");
    }
}
