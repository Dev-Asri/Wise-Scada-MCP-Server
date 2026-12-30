using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace WiseScada;

public partial class HelpWindow : Window
{
    internal HelpWindow(GuideWindow guide,bool english)
    {
        InitializeComponent();
        if(guide.IsLoaded) Owner=guide;
        Resources.MergedDictionaries.Add(guide.Resources);
        Width=Math.Min(Width,SystemParameters.WorkArea.Width);
        Height=Math.Min(Height,SystemParameters.WorkArea.Height);
        string L(string text, params object[] args) => Localized(english, text, args);
        TxtHeaderSubtitle.Text=L("Technical information and AI protocols");
        Title=App.Caption(TxtHeaderSubtitle.Text);
        TxtFooterInfo.Text="Asri Akdeniz · asriakdeniz@gmail.com · www.asriakdeniz.com";
        BtnClose.Content=L("Close");
        BtnClose.Click+=(_,_)=>Close();
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape)Close();};

        void Card(string title,string body,string action=null,Action open=null)
        {
            var content=new StackPanel();
            var card=new Border{Child=content,CornerRadius=new CornerRadius(7),Padding=new Thickness(16),Margin=new Thickness(0,0,0,12)};
            card.SetResourceReference(BackgroundProperty,"BgSubCard");
            content.SetResourceReference(TextBlock.ForegroundProperty,"TextMain");
            content.Children.Add(new TextBlock{Text=title,FontSize=16,FontWeight=FontWeights.SemiBold});
            content.Children.Add(new TextBlock{Text=body,TextWrapping=TextWrapping.Wrap,FontSize=14,Margin=new Thickness(0,8,0,0)});
            if(action!=null)
            {
                var button=new Button{Content=action,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,10,0,0),Padding=new Thickness(12,6,12,6)};
                button.SetResourceReference(StyleProperty,"SlateToolButton");
                button.Click+=(_,_)=>{
                    if(open!=null){open();return;}
                    try {Clipboard.SetText(body);button.Content=L("Copied");}
                    catch(System.Runtime.InteropServices.ExternalException){button.Content=L("Clipboard busy · Retry");}
                };
                content.Children.Add(button);
            }
            Cards.Children.Add(card);
        }
        Card(L("Bridge · Copy a starter prompt"),L("Bridge. Confirm the active Wise SCADA project, then list screen names, IDs and control counts. Do not modify or save anything."),L("Copy example prompt"));
        Card(L("Compact view"),
            L("Shrink with the header arrow. Pin, help, instructions and theme work in both views. The animated icon indicates activity. Manual approval restores the main panel."));
        Card("MCP · stdio","codex mcp add wise-scada -- \""+typeof(HelpWindow).Assembly.Location+"\" --stdio",L("Copy command"));
        Card(L("AI role"),L("Bridge")+". "+L("As a Wise SCADA assistant, confirm the target via list_projects and project_info. Inspect screens and tags. Ask for missing details. Make no changes without explicit permission."),L("Copy role"));
        Card(L("Agent protocol"),L("Start with check_compatibility. Show the plan with build_project preview=true. After approval apply to the draft only. Report audit_project, check_scripts and compare_projects findings. Never call save_project without separate approval."),L("Copy protocol"));
        Card(L("Tool reference"),L("Inspect parameters and copy JSON schemas."),L("MCP tools")+" · "+Schema.Tools.Count,()=>{Close();guide.ShowTools();});
    }
}
