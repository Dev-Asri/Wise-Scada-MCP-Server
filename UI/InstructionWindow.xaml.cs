using System;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows;

namespace WiseScada
{
    public partial class InstructionWindow : Window
    {
        public InstructionWindow(MainWindow owner, bool english, string project, string screen)
        {
            InitializeComponent();
            if (owner.IsLoaded) Owner = owner;
            Resources.MergedDictionaries.Add(owner.Resources);
            Width = Math.Min(Width, SystemParameters.WorkArea.Width);
            Height = Math.Min(Height, SystemParameters.WorkArea.Height);
            InstructionScope.TextChanged+=(_,_)=>{ if(CallPanel.Visibility==Visibility.Visible) InstructionDraft.Clear(); };
            CallJson.TextChanged+=(_,_)=>{ if(CallPanel.Visibility==Visibility.Visible) InstructionDraft.Clear(); };
            ConfigureInstructions(english);
            PreviewKeyDown += (_,e) => {
                if(e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control) { InstructionSearch.Focus(); InstructionSearch.SelectAll(); }
                else if(e.Key==Key.Escape) Close();
                else if(e.Key==Key.F1) owner.ShowGuide();
                else return;
                e.Handled=true;
            };
            InstructionSource.ItemsSource = InstructionTarget.ItemsSource = new[] { project };
            InstructionSource.Text = project;
            if (!string.IsNullOrWhiteSpace(screen))
                InstructionScope.Text = IText("Screen: ") + screen;
        }

        private bool instructionsEnglish;
        private string IText(string text, params object[] args) => Localized(instructionsEnglish, text, args);

        private Instruction[] catalog;
        internal void ConfigureInstructions(bool english)
        {
            if ((catalog != null && instructionsEnglish == english)) return;
            instructionsEnglish = english;
            Title = App.Caption(IText("Prepare Instruction"));
            SearchLabel.Text = IText("Search instructions or skills");
            DraftLabel.Text = IText("Instruction draft");
            InstructionHeading.Text = IText("Instruction library");
            InstructionSearch.ToolTip = IText("Search title or skill");
            TargetLabel.Text = IText("Target project");
            ScopeLabel.Text = IText("Screen, tag, PLC or additional instructions");
            GenerateInstruction.Content = IText("Generate instruction");
            CopyInstruction.Content = IText("Copy");
            InstructionStatus.Text = IText("Edit and paste into your AI chat.");
            FillExample.Content = IText("Fill with example data");
            ClearInstruction.Content = IText("Clear");
            CallLabel.Text=IText("MCP example · Editable JSON, never executed here");
            catalog = CreateCatalog().Concat(McpExample.All.Select(x=>new Instruction {
                Example=x, Title=x.Title(english), Group=x.Group>=7?x.Section(english):IText("MCP tools"),
                Section=x.Section(english), Operation=x.Name, Skill=x.Resource?x.Name:"",
                Mode=x.Approval?Mode.Plan:x.Preview?Mode.Change:Mode.Read
            })).ToArray();
            InstructionHeading.Text = IText("Instruction library") + "  ·  " + catalog.Length;
            InstructionCategory.ItemsSource = new[]{IText("All groups")}.Concat(catalog.Select(i => i.Group).Distinct()).ToArray();
            InstructionCategory.SelectedIndex = 0;
            GroupChanged(null, null);
        }

        private void GroupChanged(object sender, RoutedEventArgs e)
        {
            if (catalog == null) return;
            var sections = catalog.Where(i => InstructionCategory.SelectedIndex <= 0 || i.Group == InstructionCategory.SelectedItem as string)
                .Select(i => i.Section).Distinct();
            Subcategory.ItemsSource = new[]{IText("All subcategories")}.Concat(sections).ToArray();
            Subcategory.SelectedIndex = 0;
            FilterInstructions(null, null);
        }

        enum Mode { Read, Plan, Change }
        sealed class Instruction
        {
            public string Title { get; set; }
            public string Group, Section, Skill, Operation;
            public Mode Mode;
            public bool Pair;
            public McpExample Example;
            public string Search => $"{Title} {Group} {Section} {Skill} {Operation}";
        }

        Instruction[] CreateCatalog()
        {
            string review = IText("Review"), design = IText("Design");
            string project = IText("Project"), screen = IText("Screen");
            Instruction Entry(string group, string section, string en, string skill,
                string tools, Mode mode = Mode.Read, bool pair = false) => new Instruction {
                Group = group, Section = section, Title = IText(en), Skill = "wise-" + skill,
                Operation = tools, Mode = mode, Pair = pair
            };
            return new[] {
                Entry(review,screen,"Inspect screen bindings and errors","project-audit","get_screen, dependencies, audit_project"),
                Entry(review,project,"Audit project health","project-audit","project_info, audit_project"),
                Entry(review,project,"Compare two projects","project-compare","compare_projects",Mode.Read,true),
                Entry(review,project,"Check version compatibility","version-compatibility","check_compatibility"),
                Entry(review,"Tag","Trace tag usage and affected screens","dependency-analysis","list_tags, dependencies"),
                Entry(review,"Script","Report script errors by line","compile-repair","check_scripts"),
                Entry(review,"Alarm","Check alarm and tag references","project-audit","list_alarms, list_tags"),
                Entry(review,project,"Verify draft against disk","project-verification","draft_status, compare_projects, audit_project, check_scripts"),
                Entry(design,screen,"Design an operator screen","auto-scada-design","list_tags, build_project",Mode.Change),
                Entry(design,screen,"Design a hybrid screen with native controls and WebView2 SVG","auto-scada-design","get_screen, build_project",Mode.Change),
                Entry(design,"Script","Fix script compilation errors in draft","compile-repair","check_scripts, build_project",Mode.Change),
                Entry(design,project,"Plan a project transfer","project-transfer","compare_projects, dependencies",Mode.Plan,true),
                Entry(design,project,"Plan backup and recovery","backup-recovery","audit_project, draft_status",Mode.Plan),
                Entry("TIA Portal","PLC","Inspect PLC tags and DB fields","dependency-analysis","list_tia_sessions, read_tia_project, list_tia_tags, get_tia_db"),
                Entry("TIA Portal","PLC","Verify PLC addresses and design a Wise screen","auto-scada-design","read_tia_project, list_tia_tags, get_tia_db, build_project",Mode.Change)
            };
        }

        internal System.Collections.Generic.IEnumerable<string> GuideEntries()
        {
            foreach(var entry in catalog.Where(i=>i.Example==null))
            {
                string mode=entry.Mode==Mode.Plan?IText("Plan only"):
                    entry.Mode==Mode.Change?IText("Approval required"):IText("Read only");
                yield return entry.Group+" / "+entry.Section+" · "+mode+"|"+entry.Title+"|"+entry.Skill+" · "+entry.Operation;
            }
        }
        internal bool TestInstructions()
        {
            var original=InstructionSource.Text;
            foreach(var item in catalog.Where(i=>i.Example!=null))
            {
                ImportExample(item.Title);
                var example=item.Example;
                Require(InstructionDraft.Text.StartsWith(IText("Bridge")+".",StringComparison.Ordinal) && CallJson.Text==example.Code && InstructionDraft.Text.Contains(example.Name) &&
                    InstructionDraft.Text.Contains(example.Goal(instructionsEnglish)), "Transfer "+example.Name+" "+InstructionStatus.Text);
            }
            ImportExample(McpExample.All.Single(x=>x.Name=="get_screen").Title(instructionsEnglish));
            CallJson.Text=CallJson.Text.Replace("\"screen_id\": 1","\"screen_id\": 42");
            BuildInstruction(null,null);
            Require(InstructionDraft.Text.Contains("\"screen_id\": 42"),"Edited JSON transfer");
            CallJson.Text="{";
            BuildInstruction(null,null);
            Require(InstructionDraft.Text.Length==0,"Invalid JSON draft");
            foreach(var item in catalog.Where(i=>i.Example==null))
            {
                var text=Sample(item.Title);
                if(!text.StartsWith(IText("Bridge")+".",StringComparison.Ordinal) || text.Contains(@"\n") || !text.Contains(item.Skill) || !text.Contains("DemoSCADA") || !text.Contains(fields[0].Example)) return false;
            }
            ClearInstruction_Click(null,null);
            if(fields.Any(f=>f.Box.Text.Length!=0) || InstructionDraft.Text.Length!=0) return false;
            InstructionSource.Text=original;
            InstructionSearch.Text = "project-compare";
            BuildInstruction(null,null);
            if (InstructionDraft.Text.Length != 0) return false;
            InstructionTarget.Text = "other-project";
            BuildInstruction(null,null);
            if (!InstructionDraft.Text.Contains("other-project")) return false;
            InstructionSearch.Text = "build_project PLC";
            BuildInstruction(null,null);
            return InstructionDraft.Text.Contains("preview=true") && InstructionDraft.Text.Contains("read_tia_project");
        }
        private void FilterInstructions(object sender, RoutedEventArgs e)
        {
            if (catalog == null) return;
            var words = InstructionSearch.Text.Split(new[]{' '}, StringSplitOptions.RemoveEmptyEntries);
            var matches = catalog.Where(i =>
                (InstructionCategory.SelectedIndex <= 0 || i.Group == InstructionCategory.SelectedItem as string) &&
                (Subcategory.SelectedIndex <= 0 || i.Section == Subcategory.SelectedItem as string) &&
                words.All(word => (i.Operation=="wise-agent-operation-mode" && (word.Equals("Bridge",StringComparison.OrdinalIgnoreCase) || word.Equals(Localized(false,"Bridge"),StringComparison.OrdinalIgnoreCase))) || i.Search.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    i.Search.IndexOf(word, StringComparison.CurrentCultureIgnoreCase) >= 0)).ToArray();
            MatchCount.Text = matches.Length + IText(" instructions");
            InstructionChoice.ItemsSource = matches;
            InstructionChoice.SelectedIndex = matches.Length > 0 ? 0 : -1;
            if (matches.Length > 0) InstructionChoice.ScrollIntoView(matches[0]);
            InstructionChanged(null,null);
        }

        McpExample previousExample;
        private void InstructionChanged(object sender, RoutedEventArgs e)
        {
            var item = InstructionChoice.SelectedItem as Instruction;
            FillExample.IsEnabled = GenerateInstruction.IsEnabled = item != null;
            InstructionTitle.Text = item?.Title ?? "";
            FormRow.Height = new GridLength(1.7,GridUnitType.Star);
            FormScroll.ScrollToTop();
            InstructionDraft.Clear();
            CallPanel.Visibility=item?.Example==null?Visibility.Collapsed:Visibility.Visible;
            CallJson.Text=item?.Example?.Code??"";
            ScopeLabel.Text=item?.Example==null?IText("Screen, tag, PLC or additional instructions"):IText("Requested result");
            if(item?.Example!=null) InstructionScope.Text=item.Example.Goal(instructionsEnglish);
            else if(previousExample!=null && InstructionScope.Text==previousExample.Goal(instructionsEnglish)) InstructionScope.Clear();
            previousExample=item?.Example;
            ShowFields(item);
            TargetPanel.Visibility = item?.Pair == true ? Visibility.Visible : Visibility.Collapsed;
            SourceLabel.Text = item?.Pair == true ? IText("Source project") : IText("Project");
            string mode = item?.Mode == Mode.Plan ? IText("Plan only") :
                item?.Mode == Mode.Change ? IText("Approval required") : IText("Read only");
            InstructionInfo.Text = item == null ? IText("No matches") :
                $"{item.Group}  ›  {item.Section}\n{mode}  ·  {item.Operation}";
            if(item?.Example!=null) InstructionInfo.Text=item.Example.Rule(instructionsEnglish);
            InstructionInfo.ToolTip = item?.Example?.Description(instructionsEnglish)??item?.Skill;
        }

        private void BuildInstruction(object sender, RoutedEventArgs e)
        {
            if (!(InstructionChoice.SelectedItem is Instruction item)) return;
            string source = InstructionSource.Text.Trim(), target = InstructionTarget.Text.Trim();
            if(item.Example is McpExample example)
            {
                InstructionDraft.Clear();
                try
                {
                    var call=JObject.Parse(CallJson.Text,new Newtonsoft.Json.Linq.JsonLoadSettings {DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error});
                    example.Validate(call);
                    InstructionDraft.Text=IText("Bridge")+".\n"+(source.Length==0?"":SourceLabel.Text+": "+source+"\n")+
                        InstructionScope.Text.Trim()+"\n"+example.Rule(instructionsEnglish)+"\n"+
                        IText("Verify sample identifiers, addresses and paths. Ask for missing details.")+
                        "\n\n"+call.ToString();
                    InstructionStatus.Text=IText("Example ready. No call was executed.");
                }
                catch(Exception ex) when(ex is Newtonsoft.Json.JsonException or InvalidDataException or ArgumentException or InvalidCastException or FormatException)
                {
                    InstructionStatus.Text=IText("JSON validation: ")+ex.Message;
                }
                return;
            }
            if ((source.Length == 0) || (item.Pair && (target.Length == 0 || string.Equals(source,target,StringComparison.OrdinalIgnoreCase))))
            {
                InstructionStatus.Text = item.Pair ? IText("Select or enter two distinct projects.") : IText("Select or enter a project.");
                return;
            }
            string rule = item.Mode == Mode.Plan
                ? IText("Report only impact, risks and recovery plan. Do not execute or change anything.")
                : item.Mode == Mode.Change
                ? IText("Show build_project preview=true first. After approval use preview=false for draft only. Verify with audit_project and check_scripts. Do not save.")
                : IText("Report only. Make no changes.");
            InstructionDraft.Text = IText("Bridge") + ". $" + item.Skill + "\n" +
                (item.Mode == Mode.Plan ? IText("Plan topic: ") : "") + item.Title +
                "\n" + IText("Related bridge operation: ") + item.Operation +
                (source.Length == 0 ? "" : "\n" + SourceLabel.Text + ": " + source) +
                (item.Pair ? "\n" + TargetLabel.Text + ": " + target : "") +
                string.Concat(fields.Where(f=>!string.IsNullOrWhiteSpace(f.Box.Text)).Select(f=>"\n"+f.Label+": "+f.Box.Text.Trim())) +
                (string.IsNullOrWhiteSpace(InstructionScope.Text) ? "" : "\n" + InstructionScope.Text.Trim()) +
                "\n" + IText("Verify the active Wise project with list_projects and check version support. Ask for missing details. ") + rule;
            InstructionStatus.Text = IText("Draft ready. Edit and copy.");
        }

        readonly List<(string Label, TextBox Box, string Example)> fields = new();
        void ShowFields(Instruction item)
        {
            TaskFields.Children.Clear();
            fields.Clear();
            if(item==null || item.Example!=null) return;
            void Field(string label,string example)
            {
                var panel=new StackPanel { Margin=new Thickness(0,8,8,0) };
                panel.Children.Add(new TextBlock { Text=label });
                var box=new TextBox { ToolTip=example, Margin=new Thickness(0,4,0,0) };
                panel.Children.Add(box);
                TaskFields.Children.Add(panel);
                fields.Add((label,box,example));
            }
            if(item.Section=="PLC")
            {
                Field("PLC","PLC_1");
                Field(IText("Data block"),"DB_Tank");
            }
            if(item.Section=="Script") Field(IText("Script name"),"ReadLevel");
            if(item.Section=="Alarm") Field(IText("Alarm name"),"HighLevel");
            if(item.Section==IText("Project"))
            {
                Field(IText("Sections to inspect"),IText("Screens, alarms"));
                Field(IText("Version"),"1.0.3.0");
            }
            else
            {
                if(item.Section==IText("Screen") || item.Mode==Mode.Change)
                    Field(IText("Screen name"),"Tank");
                Field(IText("Tags"),"Level, Pump1");
                if(item.Mode==Mode.Change && item.Section!="Script")
                {
                    Field(IText("Resolution"),"1280 × 720");
                    Field(IText("Controls"),"Gauge, Trend, Label");
                }
            }
        }

        string lastProject;
        internal void UpdateProjects(IEnumerable<string> paths,string current)
        {
            var source=InstructionSource.Text;
            var target=InstructionTarget.Text;
            var projects=paths.Append(current).Where(p=>!string.IsNullOrWhiteSpace(p))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if(current==lastProject && InstructionSource.Items.Cast<string>().SequenceEqual(projects)) return;
            InstructionSource.ItemsSource=InstructionTarget.ItemsSource=projects;
            InstructionSource.Text=string.IsNullOrWhiteSpace(source) || source==lastProject ? current : source;
            lastProject=current;
            InstructionTarget.Text=target;
        }

        internal void SelectForm(string title)
        {
            InstructionSearch.Clear();
            InstructionCategory.SelectedIndex=Subcategory.SelectedIndex=0;
            InstructionChoice.SelectedItem=catalog.First(i=>i.Title==title);
            InstructionChoice.ScrollIntoView(InstructionChoice.SelectedItem);
        }

        internal void ImportExample(string title)
        {
            var source=InstructionSource.Text;
            var target=InstructionTarget.Text;
            SelectForm(title);
            FillExample_Click(null,null);
            if(!string.IsNullOrWhiteSpace(source)) InstructionSource.Text=source;
            if(TargetPanel.Visibility==Visibility.Visible && !string.IsNullOrWhiteSpace(target)) InstructionTarget.Text=target;
            BuildInstruction(null,null);
            InstructionChoice.Focus();
            if(!IsLoaded) Loaded+=ScrollToCurrent;
        }

        void ScrollToCurrent(object sender,RoutedEventArgs e)
        {
            Loaded-=ScrollToCurrent;
            InstructionChoice.ScrollIntoView(InstructionChoice.SelectedItem);
        }

        internal string Sample(string title)
        {
            SelectForm(title);
            FillExample_Click(null,null);
            BuildInstruction(null,null);
            return InstructionDraft.Text;
        }

        void FillExample_Click(object sender,RoutedEventArgs e)
        {
            if(InstructionChoice.SelectedItem is Instruction item && item.Example!=null)
            {
                CallJson.Text=item.Example.Code;
                InstructionScope.Text=item.Example.Goal(instructionsEnglish);
                InstructionDraft.Clear();
                InstructionStatus.Text=IText("Review the sample and generate the instruction.");
                return;
            }
            InstructionSource.Text="DemoSCADA";
            InstructionTarget.Text=TargetPanel.Visibility==Visibility.Visible ? "DemoSCADA_Test" : "";
            foreach(var f in fields) f.Box.Text=f.Example;
            InstructionScope.Text=IText("Ask for missing details. List results by priority.");
            InstructionDraft.Clear();
            InstructionStatus.Text=IText("Adapt the sample values to your project.");
        }

        void ClearInstruction_Click(object sender,RoutedEventArgs e)
        {
            InstructionSource.Text=InstructionTarget.Text="";
            foreach(var f in fields) f.Box.Clear();
            CallJson.Clear();
            InstructionScope.Clear();
            InstructionDraft.Clear();
            InstructionStatus.Text="";
        }

        private void CopyInstruction_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(InstructionDraft.Text))
            {
                InstructionStatus.Text = IText("Generate an instruction first.");
                return;
            }
            try
            {
                Clipboard.SetText(InstructionDraft.Text);
                InstructionStatus.Text = IText("Copied. Paste into your AI chat.");
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                InstructionStatus.Text = IText("Clipboard busy. Retry.");
            }
        }
    }
}
