using System.Windows.Controls;

namespace WiseScada;
internal sealed partial class RepairWindow
{
    static string[] areas=>new[]{UiText("All fields"),"Tag",UiText("Position"),UiText("Project"),"Script","Wise",UiText("Compilation")};
    static string TagStatus(string code)=>code switch{
        "undefined"=>UiText("Undefined"),"empty"=>UiText("Empty binding"),"review"=>UiText("Review required"),
        "unknown"=>UiText("Unreadable"),"unused"=>UiText("No usage found"),_=>""};
    readonly ComboBox area=new(){MinWidth=145,ItemsSource=areas,SelectedIndex=0};
    readonly ComboBox page=new(){MinWidth=150,MaxWidth=230,ItemsSource=new[]{UiText("All screens")},SelectedIndex=0};
    readonly ComboBox tagFilter=new(){MinWidth=180,ItemsSource=new[]{UiText("All tag states")}.Concat(
        new[]{"undefined","empty","review","unknown","unused"}.Select(TagStatus)).ToArray(),SelectedIndex=0};
    readonly Label countLabel=new();
    string RenderReport(string separator)
    {
        string Cell(string value)
        {
            string s=(value??"").Replace('\t',' ').Replace('\r',' ').Replace('\n',' ');
            if(Regex.IsMatch(s,@"^\s*[=+@-]"))s="'"+s;
            return separator=="\t"?s:"\""+s.Replace("\"","\"\"")+"\"";
        }
        string Line(params string[] values)=>string.Join(separator,values.Select(Cell));
        var header=Line(UiText("Status"),UiText("Field"),UiText("Tag status"),UiText("Screen"),UiText("Control"),UiText("Type"),UiText("Property"),UiText("Finding"),UiText("Current"),UiText("Suggestion"),UiText("Description"));
        var body=grid.Items.Cast<Row>().Select(r=>Line(r.Level,r.Category,r.BindingState,r.Screen,r.Name,
            r.Kind,r.Property,r.Reason,r.Current,r.Target,(string)r.Data["advice"]));
        return string.Join(Environment.NewLine,new[]{header}.Concat(body));
    }
    internal void VerifyFilters()
    {
        var project=ws.Current();
        var audit=report=project.RepairReport(false,false);
        var tags=project.AuditTagBindings();
        foreach(var f in audit.Rows("findings"))rows.Add(new Row{Data=f,Target=(string)f["proposed"]});
        area.SelectedIndex=1;
        Require(grid.Items.Count==tags["findings"].Count(),UiText("Missing or duplicate tag report record"));
        for(int i=1;i<tagFilter.Items.Count;i++){
            tagFilter.SelectedIndex=i;
            Require(grid.Items.Count==tags["findings"].Count(t=>TagStatus((string)t["status"])==(string)tagFilter.SelectedItem),UiText("Tag filter"));
        }
        area.SelectedIndex=0;
        Require(grid.Items.Count==rows.Count&&RenderReport("\t").Contains(UiText("Tag status")),UiText("Combined report"));
    }
}
