using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WiseScada;

internal sealed partial class TagView
{
    readonly Border marquee=new Border{IsHitTestVisible=false,BorderBrush=Brushes.DodgerBlue,
        BorderThickness=new Thickness(2),Background=new SolidColorBrush(Color.FromArgb(42,30,144,255))};
    Point anchor;
    bool dragging,extend;
    JToken pressed;
    void EnableAreaSelection()
    {
        preview.Focusable=true;
        preview.PreviewMouseLeftButtonDown+=(_,e)=>{
            if(editing||pages.SelectedIndex<0)return;
            pressed=null;
            for(var v=e.OriginalSource as Visual;v!=null&&v!=preview;v=VisualTreeHelper.GetParent(v) as Visual)
                if(v is FrameworkElement el&&el.Tag is JToken data){pressed=data;break;}
            anchor=e.GetPosition(preview);
            extend=(Keyboard.Modifiers&(ModifierKeys.Control|ModifierKeys.Shift))!=0;
            preview.Focus();preview.CaptureMouse();e.Handled=true;
        };
        preview.MouseMove+=(_,e)=>{
            if(!preview.IsMouseCaptured||e.LeftButton!=MouseButtonState.Pressed)return;
            var area=new Rect(anchor,e.GetPosition(preview));
            if(!dragging&&area.Width<SystemParameters.MinimumHorizontalDragDistance&&area.Height<SystemParameters.MinimumVerticalDragDistance)return;
            if(!dragging){dragging=true;preview.Children.Add(marquee);}
            Canvas.SetLeft(marquee,area.Left);Canvas.SetTop(marquee,area.Top);
            marquee.Width=area.Width;marquee.Height=area.Height;
        };
        preview.PreviewMouseLeftButtonUp+=(_,e)=>{
            if(!preview.IsMouseCaptured)return;
            var hit=pressed;
            bool area=dragging;
            var box=new Rect(anchor,e.GetPosition(preview));
            preview.ReleaseMouseCapture();
            if(area)SelectArea(box,extend);
            else if(hit!=null)Pin(hit,extend);
            else if(!extend)Unpin();
            e.Handled=true;
        };
        preview.LostMouseCapture+=(_,_)=>{preview.Children.Remove(marquee);dragging=false;pressed=null;};
        preview.PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Escape){
                if(preview.IsMouseCaptured)preview.ReleaseMouseCapture();else Unpin();
                e.Handled=true;
            }
            if(e.Key==Key.A&&Keyboard.Modifiers==ModifierKeys.Control){
                SelectArea(new Rect(0,0,preview.Width,preview.Height),false);e.Handled=true;
            }
        };
    }
    void SelectArea(Rect area,bool merge)
    {
        if(pages.SelectedIndex<0)return;
        if(!merge)selection.Clear();
        foreach(var item in layouts[pages.SelectedIndex]["items"])
        {
            var b=Bounds(item);
            if(!area.Contains(new Point(b.X+b.Width/2,b.Y+b.Height/2)))continue;
            if(!selection.Add(item)&&merge)selection.Remove(item);
        }
        if(selection.Count==0)Unpin();else RenderSelection(selection.Last());
    }
}
