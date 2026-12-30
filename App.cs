using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

namespace WiseScada;
internal static class App
{
    [DllImport("kernel32.dll")]static extern IntPtr GetStdHandle(int handle);
    [DllImport("kernel32.dll")]static extern uint GetFileType(IntPtr handle);
    internal static string Caption(string title)
    {
        if (string.IsNullOrWhiteSpace(title)) title = "Wise SCADA MCP Server";
        return title.Contains("(Unofficial)") ? title : title + " (Unofficial)";
    }

    [STAThread]
    static int Main(string[] args)
    {
        bool stdio=args.Contains("--stdio") || (args.Contains("--auto") && GetFileType(GetStdHandle(-10))==3);
        try
        {
            CultureInfo.DefaultThreadCurrentCulture=Inv;
            if(args.Length==3 && args[0]=="--wise-validation")
            {
                WiseValidation.Check(args[2],args[1]);
                return 0;
            }
            if(args.Length>=2 && args[0]=="--wise-flow-helper")
            {
                FlowHelper.RunCli(args);
                return 0;
            }
            var dir=new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while(dir.Parent!=null&&!Directory.Exists(Path.Combine(dir.FullName,".agents")))dir=dir.Parent;
            string home=Environment.GetEnvironmentVariable("WISE_HOME")??dir.FullName;
            string envRoot=Environment.GetEnvironmentVariable("WISE_PROJECT");
            bool testRun=args.Contains("--self-test")||args.Contains("--test-ui");
            bool explicitRoot=!string.IsNullOrWhiteSpace(envRoot)||testRun;
            string fixture=Directory.Exists(Path.Combine(home,"TestFixture","Sample Project"))
                ? Path.Combine(home,"TestFixture","Sample Project")
                : Path.Combine(home,"SampleProjects","Sample Project");
            string root=!string.IsNullOrWhiteSpace(envRoot)?envRoot:(testRun?fixture:"");
            var ws=new Workspace(home,root,explicitRoot);
            Turkish=!stdio&&!testRun&&SavedTurkish(ws.State);
            if(stdio){new Mcp(ws).Run();return 0;}
            var app=new Application();
            app.Resources.MergedDictionaries.Add(new ResourceDictionary{
                Source=new Uri("pack://application:,,,/UI/ActionButtons.xaml",UriKind.Absolute)});
            if(args.Contains("--self-test")){MainWindow.SelfTest(ws);return 0;}
            if(args.Contains("--preview")){ws.Preview(true);return 0;}
            if(args.Contains("--test-ui"))
            {
                var window=new MainWindow(ws,true);
                window.Verify();
                return 0;
            }
            using var mutex=new Mutex(true,@"Local\WiseScadaMcpDashboard",out bool first);
            if(!first){AppDialog.Show(UiText("Wise SCADA MCP Server (unofficial) is already open."),UiText("Wise SCADA MCP Server"),MessageBoxButton.OK,MessageBoxImage.Information);return 0;}
            app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
            if(!UsageNotice.Accepted(UsageNotice.Record)&&new UsageNotice(UsageNotice.Record).ShowDialog()!=true)
            {
                app.Shutdown();
                return 0;
            }
            var main=new MainWindow(ws,false);
            app.MainWindow=main;
            app.ShutdownMode=ShutdownMode.OnMainWindowClose;
            return app.Run(main);
        }
        catch(Exception e)
        {
            if(stdio || args.Contains("--wise-validation") || args.Contains("--test-ui") || args.Contains("--self-test") || args.Contains("--preview"))
            {
                using var err=new StreamWriter(Console.OpenStandardError(),Utf);err.WriteLine(e);
            }
            else MessageBox.Show(e.ToString(),"Wise SCADA MCP Server (Unofficial)");
            return 1;
        }
    }
}
