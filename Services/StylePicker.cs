using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

namespace WiseScada;
internal sealed partial class TagView
{
    sealed class DialogOwner : Forms.IWin32Window
    {
        public IntPtr Handle {get;}
        public DialogOwner(Window parent)=>Handle=new WindowInteropHelper(parent).Handle;
    }
    static bool HasPicker(string key)=>key is "BackColor" or "ForeColor" or "FillColor" or "FontFamily" or "symbol_color" or "symbol_on_color";
    Button StyleButton(string key,IEnumerable<JToken> items,bool pending)
    {
        bool font=key=="FontFamily";
        var values=items.Select(x=>x["properties"]).Select(p=>font?p["Font"]:Project.BulkValue(p,key))
            .Select(FormatProperty).Distinct().Take(2).ToArray();
        var props=items.First()["properties"];
        var initial=props["Font"] as JObject;
        string family=(string)initial?["family"]??"Segoe UI";
        float size=(float?)initial?["size"]??10f;
        int style=(int?)initial?["style"]??0;
        string current=values.FirstOrDefault()??"";
        string label=values.Length>1?UiText("Mixed"):current==""?UiText("Select"):font?$"{family} · {size:0.##} pt":current;
        var bar=new DockPanel();
        var more=new TextBlock{Text="…",FontWeight=FontWeights.Bold,Margin=new Thickness(5,0,0,0)};
        DockPanel.SetDock(more,Dock.Right);bar.Children.Add(more);
        if(!font)
        {
            Brush color=Brushes.Transparent;
            if(values.Length==1&&current!="")
                try{color=new SolidColorBrush((Color)ColorConverter.ConvertFromString(current));}
                catch(FormatException){}
            bar.Children.Add(new Border{Width=17,Height=17,CornerRadius=new CornerRadius(3),Background=color,
                BorderBrush=Brushes.SlateGray,BorderThickness=new Thickness(1),Margin=new Thickness(0,0,6,0)});
        }
        bar.Children.Add(new TextBlock{Text=label,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center});
        var button=new Button{Content=bar,IsEnabled=!pending,MinHeight=29,Padding=new Thickness(6,3,6,3),
            HorizontalContentAlignment=HorizontalAlignment.Stretch,Tag=key};
        button.SetResourceReference(StyleProperty,"DialogButton");
        button.Click+=(_,_)=>{
            try
            {
                var owner=new DialogOwner(this);
                if(font)
                {
                    using var start=new Drawing.Font(family,Math.Max(6f,Math.Min(120f,size)),(Drawing.FontStyle)(style&15));
                    using var dialog=new Forms.FontDialog{Font=start,MinSize=6,MaxSize=120,FontMustExist=true,ShowColor=false,ShowEffects=true};
                    if(dialog.ShowDialog(owner)!=Forms.DialogResult.OK)return;
                    using var chosen=dialog.Font;
                    CommitField(key,chosen.Name,JObject.FromObject(new{size=chosen.SizeInPoints,style=(int)chosen.Style}));
                }
                else
                {
                    using var dialog=new Forms.ColorDialog{FullOpen=true,AnyColor=true};
                    if(current!="")
                        try{dialog.Color=Drawing.ColorTranslator.FromHtml(current);}
                        catch(ArgumentException){}
                    if(dialog.ShowDialog(owner)!=Forms.DialogResult.OK)return;
                    var c=dialog.Color;
                    CommitField(key,$"#{c.R:X2}{c.G:X2}{c.B:X2}");
                }
            }
            catch(Exception e){AppDialog.Show(this,e.Message,Project.BulkFields[key],MessageBoxButton.OK,MessageBoxImage.Warning);}
        };
        return button;
    }
}
