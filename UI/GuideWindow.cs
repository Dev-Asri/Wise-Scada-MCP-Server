using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

using System.Windows;
using System.Windows.Input;

namespace WiseScada
{
    public partial class GuideWindow : Window
    {
        internal sealed class Topic
        {
            public McpExample Call;
            public string Section { get; set; }
            public string Title { get; set; }
            public string Body, Example, Code, Search, Form, TitleKey;
            public string Full => Section + "\n" + Title + "\n\n" + Body + "\n\n" + Example +
                (string.IsNullOrEmpty(Code) ? "" : "\n\n" + Code);
        }

        private readonly List<Topic> topics = new List<Topic>();
        private bool english;
        private string L(string text, params object[] args) => Localized(english, text, args);
        private Topic Current => Index.SelectedItem as Topic;

        readonly MainWindow main;
        readonly string root;
        public GuideWindow(MainWindow owner, bool en, string project)
        {
            main=owner; root=project;
            InitializeComponent();
            if (owner != null)
            {
                if(owner.IsLoaded) Owner = owner;
                Resources.MergedDictionaries.Add(owner.Resources);
            }
            Width = Math.Min(Width, SystemParameters.WorkArea.Width);
            Height = Math.Min(Height, SystemParameters.WorkArea.Height);
            ApplyLanguage(en);
            Loaded += (s,e) => Search.Focus();
        }

        internal void ApplyLanguage(bool en)
        {
            int previous = topics.IndexOf(Current);
            technicalWindow?.Close();
            english = en;
            Title = Heading.Text = App.Caption(L("Wise SCADA  ·  Help and examples"));
            Hint.Text = L("F1  Help     Ctrl+F  Search     Enter  Browse results     Esc  Close");
            Search.ToolTip = SearchLabel.Text = L("Search menus, commands or examples");
            System.Windows.Automation.AutomationProperties.SetName(Search, SearchLabel.Text);
            Classic.Content = L("Technical Information");
            Clear.ToolTip = L("Reset search and filter");
            FormButton.Content = L("Send to instruction form");
            CopyExample.Content = L("Copy example");
            CopyAll.Content = L("Copy topic");
            CloseButton.Content = L("Close");
            ExampleLabel.Text = L("EXAMPLE");
            CodeLabel.Text = L("Technical example · Not executed automatically");
            ToolsLink.Content=L("MCP tools")+" · "+Schema.Tools.Count;
            DesignLink.Content=L("Design")+" · "+McpExample.All.Count(x=>x.Scenario);
            FlowsLink.Content="Flows · "+McpExample.All.Count(x=>x.Group==9);
            SkillsLink.Content=L("Skills")+" · "+McpExample.All.Count(x=>x.Resource);
            CopySchema.Content=L("Copy schema");
            SchemaPanel.Header=L("Input parameters · JSON schema");
            topics.Clear();
            using var reader = new StreamReader(typeof(GuideWindow).Assembly.GetManifestResourceStream("Guide.txt"), Utf);
            string section = "", line;
            while ((line = reader.ReadLine()) != null)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                var p = line.Split('|');
                if(line.StartsWith("#")) { section=L(line.TrimStart('#')); continue; }
                topics.Add(new Topic { Section=section, Title=L(p[0]),
                    Form=p[0].StartsWith("Bridge ·",StringComparison.Ordinal)
                        ? McpExample.All.Single(x=>x.Name=="list_screens").Title(en) : null,
                    Body=L(p[1]).Replace("~","\n\n"),
                    Example=L(p[2]).Replace("~","\n"), Search=p[0]+" "+Localized(false,p[0]) });
            }
            var prompts = new InstructionWindow(main,en,"DemoSCADA","");
            foreach (var entry in prompts.GuideEntries())
            {
                var p=entry.Split('|');
                topics.Add(new Topic { Section=L("Instruction templates"), Title=p[1], Form=p[1],
                    Body=p[0]+"\n"+p[2]+"\n\n"+L("Open the form, fill in the sample values and adapt them to your project. Review and copy the generated text."),
                    Example=prompts.Sample(p[1]) });
            }
            prompts.Close();
            foreach(var x in McpExample.All)
            {
                topics.Add(new Topic { Section=x.Group>=7?x.Section(en):TechnicalSection,
                    Call=x, Title=x.Title(en), Form=x.Title(en), Body=x.Description(en), Example=x.Goal(en),
                    Code=x.Code, Search=x.Tr+" "+x.En+" "+x.Section(en) });
            }
            foreach (var t in topics)
            {
                t.TitleKey = Normalize(t.Title);
                t.Search = Normalize(t.Full + " " + t.Search);
            }
            Category.ItemsSource = new[]{L("All topics")}.Concat(topics.Select(t => t.Section).Distinct()).ToArray();
            Category.SelectedIndex = 0;
            Filter(null,null);
            if (previous >= 0 && previous < topics.Count && Index.Items.Contains(topics[previous]))
            {
                Index.SelectedItem = topics[previous];
                Index.ScrollIntoView(Current);
            }
        }

        string TechnicalSection => L("Technical information · MCP");

        internal void Verify()
        {
            Require(topics.All(t=>!t.Body.Contains(@"\n")),"Guide line breaks");
            Require(topics.Count>=80 && topics.All(t=>!string.IsNullOrEmpty(t.Example) && !string.IsNullOrEmpty(t.Body)),"Guide topics");
            Search.Text=L("Bridge");
            Require(Current?.Form!=null && Current.Example.StartsWith(L("Bridge")+".",StringComparison.Ordinal),"Bridge help");
            Search.Text="Profinet";
            Require(Index.Items.Count>0 && Index.Items.Count<topics.Count,"Guide search");
            Search.Clear();
            Category.SelectedItem=TechnicalSection;
            Require(Index.Items.Count==Schema.Tools.Count,"Technical topics");
            foreach(var tool in Schema.Tools)
            {
                var x=McpExample.All.Single(m=>m.Group<7 && m.Name==(string)tool["name"]);
                var entry=topics.Single(t=>t.Title==x.Title(english));
                Require(entry.Form==entry.Title,"Missing form "+entry.Title);
            }
            foreach(var x in McpExample.All) x.Validate(JObject.Parse(x.Code));
            Jump(DesignLink,null);
            Require(Index.Items.Count==McpExample.All.Count(x=>x.Scenario),"Design category");
            SchemaPanel.IsExpanded=true;
            Require(JObject.Parse(SchemaText.Text)["properties"]["plan"]!=null,"Design input schema");
            Jump(FlowsLink,null);
            Require(Index.Items.Count>=10 && Index.Items.Count==McpExample.All.Count(x=>x.Group==9),"Flows category");
            Jump(SkillsLink,null);
            Require(Index.Items.Count==McpExample.All.Count(x=>x.Resource),"Skill category");
            Reset(null,null);
            var technical=new HelpWindow(this,english);
            technical.Close();
            foreach (var topic in topics) Index.SelectedItem=topic;
        }

        private static string Normalize(string input)
        {
            var text = input.Replace('ı','i').Replace('İ','I').Normalize(NormalizationForm.FormD).ToLowerInvariant();
            return new string(text.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
        }

        private void Filter(object sender, RoutedEventArgs e)
        {
            if (Index == null || Category == null) return;
            var terms = Normalize(Search.Text).Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            var matches = topics.Where(t => (Category.SelectedIndex <= 0 || t.Section == Category.SelectedItem as string)
                && terms.All(t.Search.Contains))
                .OrderByDescending(t => terms.Length == 0 ? 0 : terms.Count(t.TitleKey.Contains))
                .ToList();
            Index.ItemsSource = matches;
            Count.Text = matches.Count + " / " + topics.Count + L(" topics");
            Index.SelectedIndex = matches.Count > 0 ? 0 : -1;
            if (Current != null) Index.ScrollIntoView(Current);
            else SelectTopic(null,null);
        }

        private void SelectTopic(object sender, RoutedEventArgs e)
        {
            var t = Current;
            SectionTitle.Text = t?.Section ?? "";
            TopicTitle.Text = t?.Title ?? L("No results");
            Details.Text = t?.Body ?? L("Use fewer words or reset filters with ×.");
            Sample.Text = t?.Example ?? "";
            SchemaPanel.IsExpanded=false;
            SchemaText.Clear();
            SchemaPanel.Visibility=t?.Call!=null && !t.Call.Resource?Visibility.Visible:Visibility.Collapsed;
            Code.Text = t?.Code ?? "";
            CopyCode.Content = t?.Code != null
                ? L("Copy JSON") : L("Copy technical text");
            FormButton.Visibility = t?.Form == null ? Visibility.Collapsed : Visibility.Visible;
            ExamplePanel.Visibility = t == null ? Visibility.Collapsed : Visibility.Visible;
            Technical.Visibility = string.IsNullOrEmpty(t?.Code) ? Visibility.Collapsed : Visibility.Visible;
            CopyAll.IsEnabled = CopyExample.IsEnabled = t != null;
            Page.ScrollToTop();
        }

        private void Copy(object sender, RoutedEventArgs e)
        {
            if (Current == null) return;
            try
            {
                var value = sender == CopyAll ? Current.Full : Current.Example;
                if(sender==CopyCode) value=Current.Code;
                if(sender==CopySchema) value=SchemaText.Text;
                Clipboard.SetText(value);
                Count.Text = L("Copied to clipboard");
            }
            catch (System.Runtime.InteropServices.ExternalException)
            { Count.Text = L("Clipboard busy. Try again."); }
        }

        void ExpandSchema(object sender,RoutedEventArgs e)
        {
            if(Current?.Call==null || Current.Call.Resource) return;
            SchemaText.Text=Schema.Tools.Single(t=>(string)t["name"]==Current.Call.Name)["inputSchema"].ToString();
        }

        void Jump(object sender,RoutedEventArgs e)
        {
            Search.Clear();
            Category.SelectedItem=sender==ToolsLink?TechnicalSection:
                McpExample.All.First(x=>x.Group==(sender==DesignLink?7:sender==FlowsLink?9:8)).Section(english);
        }

        private void Shortcut(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { Search.Focus(); Search.SelectAll(); }
            else if (e.Key == Key.Escape) Close();
            else if (e.Key == Key.Enter && Search.IsKeyboardFocused && Current != null)
                ((UIElement)Index.ItemContainerGenerator.ContainerFromItem(Current))?.Focus();
            else return;
            e.Handled = true;
        }
        private void Reset(object sender, RoutedEventArgs e) { Category.SelectedIndex = 0; Search.Clear(); Search.Focus(); }
        HelpWindow technicalWindow;
        private void OpenClassic(object sender, RoutedEventArgs e)
        {
            if (technicalWindow == null)
            {
                technicalWindow = new HelpWindow(this,english);
                technicalWindow.Closed += (_,_)=>technicalWindow=null;
                technicalWindow.Show();
            }
            if(technicalWindow.WindowState==WindowState.Minimized) technicalWindow.WindowState=WindowState.Normal;
            technicalWindow.Activate();
        }
        internal void ShowTools()
        {
            Search.Clear();
            Category.SelectedItem=TechnicalSection;
            Activate();
        }
        private void OpenForm(object sender, RoutedEventArgs e) => main.OpenGuideForm(Current.Form);
        private void ExitGuide(object sender, RoutedEventArgs e) => Close();
    }
}
