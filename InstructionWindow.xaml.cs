using System;
using System.Linq;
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
            ConfigureInstructions(english);
            InstructionSource.ItemsSource = InstructionTarget.ItemsSource = new[] { project };
            InstructionSource.Text = project;
            if (!string.IsNullOrWhiteSpace(screen))
                InstructionScope.Text = IText("Ekran: ", "Screen: ") + screen;
        }

        private bool instructionsEnglish;
        private string IText(string tr, string en) => instructionsEnglish ? en : tr;

        private Instruction[] catalog;
        internal void ConfigureInstructions(bool english)
        {
            if ((catalog != null && instructionsEnglish == english)) return;
            instructionsEnglish = english;
            Title = IText("Talimat Hazırla", "Prepare Instruction");
            SearchLabel.Text = IText("Talimat veya Skill ara", "Search instructions or skills");
            DraftLabel.Text = IText("Talimat metni", "Instruction draft");
            InstructionHeading.Text = IText("Talimat kütüphanesi", "Instruction library");
            InstructionSearch.ToolTip = IText("Başlık veya Skill ara", "Search title or skill");
            TargetLabel.Text = IText("Hedef proje", "Target project");
            ScopeLabel.Text = IText("Ekran, tag, PLC veya ek talimat", "Screen, tag, PLC or additional instructions");
            GenerateInstruction.Content = IText("Talimat oluştur", "Generate instruction");
            CopyInstruction.Content = IText("Kopyala", "Copy");
            InstructionStatus.Text = IText("Metni düzenleyip AI sohbetine yapıştırın.", "Edit and paste into your AI chat.");
            catalog = CreateCatalog();
            InstructionHeading.Text = IText("Talimat kütüphanesi", "Instruction library") + "  ·  " + catalog.Length;
            InstructionCategory.ItemsSource = new[]{IText("Tüm gruplar","All groups")}.Concat(catalog.Select(i => i.Group).Distinct()).ToArray();
            InstructionCategory.SelectedIndex = 0;
            GroupChanged(null, null);
        }

        private void GroupChanged(object sender, RoutedEventArgs e)
        {
            if (catalog == null) return;
            var sections = catalog.Where(i => InstructionCategory.SelectedIndex <= 0 || i.Group == InstructionCategory.SelectedItem as string)
                .Select(i => i.Section).Distinct();
            Subcategory.ItemsSource = new[]{IText("Tüm alt kategoriler","All subcategories")}.Concat(sections).ToArray();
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
            public string Search => $"{Title} {Group} {Section} {Skill} {Operation}";
        }

        Instruction[] CreateCatalog()
        {
            string review = IText("İnceleme","Review"), design = IText("Tasarım","Design");
            string project = IText("Proje","Project"), screen = IText("Ekran","Screen");
            Instruction Entry(string group, string section, string tr, string en, string skill,
                string tools, Mode mode = Mode.Read, bool pair = false) => new Instruction {
                Group = group, Section = section, Title = IText(tr,en), Skill = "wise-" + skill,
                Operation = tools, Mode = mode, Pair = pair
            };
            return new[] {
                Entry(review,screen,"Ekranı, bağlantıları ve hataları incele","Inspect screen bindings and errors","project-audit","get_screen, dependencies, audit_project"),
                Entry(review,project,"Proje sağlığını denetle","Audit project health","project-audit","project_info, audit_project"),
                Entry(review,project,"İki projeyi karşılaştır","Compare two projects","project-compare","compare_projects",Mode.Read,true),
                Entry(review,project,"Sürüm uyumluluğunu kontrol et","Check version compatibility","version-compatibility","check_compatibility"),
                Entry(review,"Tag","Tag kullanımını ve etkilenen ekranları bul","Trace tag usage and affected screens","dependency-analysis","list_tags, dependencies"),
                Entry(review,"Script","Script hatalarını satır bazında raporla","Report script errors by line","compile-repair","check_scripts"),
                Entry(review,"Alarm","Alarm ve tag ilişkilerini denetle","Check alarm and tag references","project-audit","list_alarms, list_tags"),
                Entry(review,project,"Taslak ile diskteki projeyi doğrula","Verify draft against disk","project-verification","draft_status, compare_projects, audit_project, check_scripts"),
                Entry(design,screen,"Operatör ekranı tasarla","Design an operator screen","auto-scada-design","list_tags, build_project",Mode.Change),
                Entry(design,screen,"Yerel kontroller ve WebView2 SVG ile hibrit ekran tasarla","Design a hybrid screen with native controls and WebView2 SVG","auto-scada-design","get_screen, build_project",Mode.Change),
                Entry(design,"Script","Script derleme hatalarını taslakta düzelt","Fix script compilation errors in draft","compile-repair","check_scripts, build_project",Mode.Change),
                Entry(design,project,"Projeler arası aktarımı planla","Plan a project transfer","project-transfer","compare_projects, dependencies",Mode.Plan,true),
                Entry(design,project,"Yedekleme ve geri dönüşü planla","Plan backup and recovery","backup-recovery","audit_project, draft_status",Mode.Plan),
                Entry("TIA Portal","PLC","PLC tag ve DB alanlarını incele","Inspect PLC tags and DB fields","dependency-analysis","list_tia_sessions, read_tia_project, list_tia_tags, get_tia_db"),
                Entry("TIA Portal","PLC","PLC adreslerini doğrula ve Wise ekranını tasarla","Verify PLC addresses and design a Wise screen","auto-scada-design","read_tia_project, list_tia_tags, get_tia_db, build_project",Mode.Change)
            };
        }

        internal System.Collections.Generic.IEnumerable<string> GuideEntries()
        {
            foreach(var entry in catalog)
            {
                string mode=entry.Mode==Mode.Plan?IText("Yalnızca plan","Plan only"):
                    entry.Mode==Mode.Change?IText("Onaylı işlem","Approval required"):IText("Salt okunur","Read only");
                yield return entry.Group+" / "+entry.Section+" · "+mode+"|"+entry.Title+"|"+entry.Skill+" · "+entry.Operation;
            }
        }
        internal bool TestInstructions()
        {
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
                words.All(word => i.Search.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    i.Search.IndexOf(word, StringComparison.CurrentCultureIgnoreCase) >= 0)).ToArray();
            MatchCount.Text = matches.Length + IText(" talimat", " instructions");
            InstructionChoice.ItemsSource = matches;
            InstructionChoice.SelectedIndex = matches.Length > 0 ? 0 : -1;
            if (matches.Length > 0) InstructionChoice.ScrollIntoView(matches[0]);
            InstructionChanged(null,null);
        }

        private void InstructionChanged(object sender, RoutedEventArgs e)
        {
            var item = InstructionChoice.SelectedItem as Instruction;
            GenerateInstruction.IsEnabled = item != null;
            TargetPanel.Visibility = item?.Pair == true ? Visibility.Visible : Visibility.Collapsed;
            SourceLabel.Text = item?.Pair == true ? IText("Kaynak proje","Source project") : IText("Proje","Project");
            string mode = item?.Mode == Mode.Plan ? IText("Yalnızca plan", "Plan only") :
                item?.Mode == Mode.Change ? IText("Onaylı işlem", "Approval required") : IText("Salt okunur", "Read only");
            InstructionInfo.Text = item == null ? IText("Eşleşme yok","No matches") :
                $"{item.Group}  ›  {item.Section}\n{mode}  ·  {item.Operation}";
            InstructionInfo.ToolTip = item?.Skill;
        }

        private void BuildInstruction(object sender, RoutedEventArgs e)
        {
            if (!(InstructionChoice.SelectedItem is Instruction item)) return;
            string source = InstructionSource.Text.Trim(), target = InstructionTarget.Text.Trim();
            if ((source.Length == 0) || (item.Pair && (target.Length == 0 || string.Equals(source,target,StringComparison.OrdinalIgnoreCase))))
            {
                InstructionStatus.Text = item.Pair ? IText("İki farklı proje seçin veya yazın.","Select or enter two distinct projects.") : IText("Proje seçin veya yazın.","Select or enter a project.");
                return;
            }
            string rule = item.Mode == Mode.Plan
                ? IText("Yalnızca etki, risk ve geri dönüş planını raporla. İşlemi başlatma, hiçbir değişiklik yapma.",
                        "Report only impact, risks and recovery plan. Do not execute or change anything.")
                : item.Mode == Mode.Change
                ? IText("Önce build_project preview=true ile önizlemeyi göster. Onaydan sonra preview=false ile yalnız taslağa ekle. audit_project ve check_scripts ile doğrula. Kaydetme.",
                        "Show build_project preview=true first. After approval use preview=false for draft only. Verify with audit_project and check_scripts. Do not save.")
                : IText("Yalnızca raporla. Değişiklik yapma.", "Report only. Make no changes.");
            InstructionDraft.Text = IText("Wise SCADA köprüsün. $","Act as the Wise SCADA bridge. $") + item.Skill + "\n" +
                (item.Mode == Mode.Plan ? IText("Plan konusu: ", "Plan topic: ") : "") + item.Title +
                "\n" + IText("İlgili köprü işlemi: ", "Related bridge operation: ") + item.Operation +
                (source.Length == 0 ? "" : "\n" + SourceLabel.Text + ": " + source) +
                (item.Pair ? "\n" + TargetLabel.Text + ": " + target : "") +
                (string.IsNullOrWhiteSpace(InstructionScope.Text) ? "" : "\n" + InstructionScope.Text.Trim()) +
                "\n" + IText("list_projects ile aktif Wise projesini ve sürüm desteğini doğrula. Eksik bilgileri sor. ",
                            "Verify the active Wise project with list_projects and check version support. Ask for missing details. ") + rule;
            InstructionStatus.Text = IText("Taslak hazır. Düzenleyip kopyalayın.","Draft ready. Edit and copy.");
        }

        private void CopyInstruction_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(InstructionDraft.Text))
            {
                InstructionStatus.Text = IText("Önce bir talimat oluşturun.","Generate an instruction first.");
                return;
            }
            try
            {
                Clipboard.SetText(InstructionDraft.Text);
                InstructionStatus.Text = IText("Kopyalandı. AI sohbetine yapıştırın.","Copied. Paste into your AI chat.");
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                InstructionStatus.Text = IText("Pano meşgul. Tekrar deneyin.","Clipboard busy. Retry.");
            }
        }
    }
}
