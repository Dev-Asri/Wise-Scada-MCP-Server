using System;
using System.Windows.Media.Imaging;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;
using System.Windows.Threading;


namespace WiseScada
{
    public partial class MainWindow
    {
        private readonly DispatcherTimer _compactTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        private bool _compact;
        private Rect _fullBounds;
        private WindowState _fullState;
        private WindowStyle _fullWindowStyle;
        private ResizeMode _fullResizeMode;
        private WindowChrome _fullChrome;
        private double _normalMinWidth, _normalMinHeight;
        private static readonly (Brush Received, Brush Working, Brush Sent, Brush Ready, Brush Approval, Brush Error)
            LightActivityColors = (Brushes.SteelBlue, Brushes.SaddleBrown, Brushes.DarkMagenta,
                Brushes.SeaGreen, Brushes.DarkGoldenrod, Brushes.Firebrick),
            DarkActivityColors = (Brushes.DeepSkyBlue, Brushes.SandyBrown, Brushes.Plum,
                Brushes.MediumAquamarine, Brushes.Gold, Brushes.Salmon);
        private string CompactText(string text, params object[] args) => Localized(CmbLanguage.SelectedIndex == 1, text, args);

        private void InitializeCompact()
        {
            _normalMinWidth = MinWidth;
            _normalMinHeight = MinHeight;
            _fullChrome = new WindowChrome
            {
                CaptionHeight = 32,
                ResizeBorderThickness = new Thickness(5),
                GlassFrameThickness = new Thickness(0),
                CornerRadius = new CornerRadius(0),
                UseAeroCaptionButtons = false
            };
            WindowChrome.SetWindowChrome(this, _fullChrome);
            _compactTimer.Tick += (s,e) => RenderCompact();
            StateChanged += (s,e) =>
            {
                if (_compact && WindowState == WindowState.Maximized) LeaveCompact(true);
                UpdateCompactTimer();
            };
            UpdateCompactLabels();
        }

        private void UpdateCompactLabels()
        {
            SetCompactButtonLabel(CompactToggle, CompactText("Switch to compact view"));
            CompactProjectLabel.Text = CompactText("Wise Project");
            CompactCpuLabel.Text = CompactText("Screen");
            SetCompactButtonLabel(CompactExpand, CompactText("Restore previous view"));
            SetCompactButtonLabel(CompactHelp, CompactText("Help (F1)"));
            SetCompactButtonLabel(FullHelp, CompactText("Help (F1)"));
            SetCompactButtonLabel(CompactInstructions, CompactText("Prepare instruction"));
            SetCompactButtonLabel(FullInstructions, CompactText("Prepare instruction"));
            SetCompactButtonLabel(CompactClose, CompactText("Close"));
            SetCompactButtonLabel(FullClose, CompactText("Close"));
            UpdateHeaderTheme();
            UpdateCompactTopmost();
            ReceivedStep.Text = CompactText("Request received");
            ProcessingStep.Text = CompactText("Processing");
            ReplyStep.Text = CompactText("Completed");
        }

        private static void SetCompactButtonLabel(FrameworkElement button, string label)
        {
            button.ToolTip = label;
            AutomationProperties.SetName(button, label);
        }

        private void UpdateCompactTopmost()
        {
            foreach (var button in new[] { CompactTopmost, FullTopmost })
            {
                if (Topmost)
                {
                    button.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "BtnToolHoverBg");
                    button.SetResourceReference(System.Windows.Controls.Control.BorderBrushProperty, "BtnToolHoverBorder");
                }
                else
                {
                    button.ClearValue(System.Windows.Controls.Control.BackgroundProperty);
                    button.ClearValue(System.Windows.Controls.Control.BorderBrushProperty);
                }
                SetCompactButtonLabel(button, Topmost
                    ? CompactText("Always on top is on · Turn off")
                    : CompactText("Always on top is off · Turn on"));
            }
        }

        private void UpdateHeaderTheme()
        {
            UpdateThemeButton(CompactTheme, CompactThemeIcon, compactDark);
            UpdateThemeButton(FullTheme, FullThemeIcon, night);
        }

        private void UpdateThemeButton(FrameworkElement button, System.Windows.Shapes.Path icon, bool isDark)
        {
            icon.Data = (Geometry)FindResource(isDark ? "HeaderSunIcon" : "HeaderMoonIcon");
            SetCompactButtonLabel(button, isDark ? CompactText("Switch to light theme")
                                                : CompactText("Switch to dark theme"));
        }

        private void ToggleHeaderTheme(object sender, RoutedEventArgs e)
        {
            bool compact = ReferenceEquals(sender, CompactTheme);
            if (!compact) Theme(!night);
            else { compactDark = !compactDark; ApplyCompactTheme(); Remember(); }
        }

        private void CloseMainWindow(object sender, RoutedEventArgs e) => Close();

        private void ExpandCompact(object sender, RoutedEventArgs e) => LeaveCompact(false);

        private void ToggleCompact(object sender, RoutedEventArgs e)
        {
            if (request != null) return;
            if (_compact) { LeaveCompact(false); return; }
            _fullState = WindowState;
            _fullWindowStyle = WindowStyle;
            _fullResizeMode = ResizeMode;
            _fullBounds = WindowState == WindowState.Normal
                ? new Rect(Left, Top, Width, Height) : RestoreBounds;
            WindowState = WindowState.Normal;
            _compact = true;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                CaptionHeight = 0,
                ResizeBorderThickness = new Thickness(0),
                GlassFrameThickness = new Thickness(0),
                CornerRadius = CompactPanel.CornerRadius
            });
            FullHeader.Visibility = MainTabControl.Visibility = QuickStrip.Visibility = FullWorkspace.Visibility = Visibility.Collapsed;
            CompactPanel.Visibility = Visibility.Visible;
            Width = MinWidth = 404;
            Height = MinHeight = 190;
            UpdateCompactLabels();
            UpdateCompactTimer();
        }

        private void LeaveCompact(bool maximize)
        {
            _compact = false;
            if (maximize) WindowState = WindowState.Normal;
            WindowChrome.SetWindowChrome(this, _fullChrome);
            WindowStyle = _fullWindowStyle;
            ResizeMode = _fullResizeMode;
            MinWidth = _normalMinWidth;
            MinHeight = _normalMinHeight;
            Width = _fullBounds.Width;
            Height = _fullBounds.Height;
            Left = _fullBounds.Left;
            Top = _fullBounds.Top;
            CompactPanel.Visibility = Visibility.Collapsed;
            FullHeader.Visibility = MainTabControl.Visibility = QuickStrip.Visibility = FullWorkspace.Visibility = Visibility.Visible;
            WindowState = maximize ? WindowState.Maximized : _fullState;
            UpdateCompactLabels();
            UpdateCompactTimer();
        }

        private void DragCompact(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2) LeaveCompact(false);
            else if (e.LeftButton == MouseButtonState.Pressed) DragMove();
        }

        private void UpdateCompactTimer()
        {
            bool visible = _compact && WindowState != WindowState.Minimized && IsLoaded;
            _compactTimer.IsEnabled = visible;
            if (visible) RenderCompact();
            else Spin(false);
        }

        private bool _spinning;
        private void Spin(bool on)
        {
            if (_spinning == on) return;
            _spinning = on;
            ActivityArc.StrokeDashArray = on ? new DoubleCollection { 5, 12 } : null;
            ActivityArc.BeginAnimation(System.Windows.Shapes.Shape.StrokeDashOffsetProperty, on
                ? new DoubleAnimation(0, -17, TimeSpan.FromSeconds(0.6)) { RepeatBehavior = RepeatBehavior.Forever }
                : null);
        }


        void VerifyCompact()
        {
            Left=Top=20;
            var previous=new Rect(Left,Top,Width,Height);
            ToggleCompact(null,null);
            Require(_compact && CompactPanel.Visibility==Visibility.Visible && FullWorkspace.Visibility==Visibility.Collapsed,"Compact panel");
            lastStatus="start";
            lastTool="audit_project";
            activityTime=DateTime.UtcNow;
            RenderCompact();
            Require(_spinning && CompactDetail.Text.Contains(lastTool),"Compact progress");
            SaveFormPreview(this,"compact");
            Require(CompactPreview.ActualWidth>0 && CompactPreview.IsEnabled==BtnPreview.IsEnabled &&
                Equals(CompactPreview.Content,BtnPreview.Content),"Compact preview button");
            ToggleHeaderTheme(CompactTheme,null);
            lastStatus="done";
            RenderCompact();
            Require(!_spinning && ReplyStep.Opacity==1,"Compact completion");
            ToggleHeaderTheme(CompactTheme,null);
            LeaveCompact(false);
            Require(!_compact && new Rect(Left,Top,Width,Height)==previous,"Restore full window");
        }

        void SaveFormPreview(Window form,string name)
        {
            var view=(FrameworkElement)form.Content;
            if(view is System.Windows.Controls.Panel panel) panel.Background=form.Background;
            var size=new Size(form.Width,form.Height);
            view.Measure(size);
            view.Arrange(new Rect(size));
            view.UpdateLayout();
            var bmp=new RenderTargetBitmap((int)size.Width,(int)size.Height,96,96,PixelFormats.Pbgra32);
            bmp.Render(view);
            var png=new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using(var output=File.Create(System.IO.Path.Combine(ws.State,name+".png"))) png.Save(output);
        }

        bool compactDark;
        string lastTool, lastStatus;
        DateTime activityTime;
        GuideWindow guideWindow;
        InstructionWindow instructionWindow;

        void ApplyCompactTheme()
        {
            foreach (var pair in dark)
                CompactPanel.Resources[pair.Key] = compactDark
                    ? new BrushConverter().ConvertFromString(pair.Value) : light[pair.Key];
            UpdateHeaderTheme();
        }

        void RenderCompact()
        {
            CompactProject.Text = connected ? System.IO.Path.GetFileName((ws.Root ?? "").TrimEnd('\\','/')) : L("Disconnected");
            CompactProject.ToolTip = ws.Root;
            CompactCpu.Text = connected ? selected ?? "—" : "—";
            var colors = compactDark ? DarkActivityColors : LightActivityColors;
            var elapsed = DateTime.UtcNow - activityTime;
            bool running = lastStatus == "start";
            bool active = running || elapsed.TotalSeconds < 6;
            bool working = busy || tiaBusy || running;
            bool failed = active && lastStatus == "error";
            Spin(working);
            CompactSteps.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            ReceivedStep.Foreground = colors.Received;
            ProcessingStep.Foreground = colors.Working;
            ReplyStep.Text = failed ? L("Error") : L("Completed");
            ReplyStep.Opacity = running ? 0.45 : 1;
            ReplyStep.Foreground = failed ? colors.Error : colors.Sent;
            ActivityArc.Stroke = working ? colors.Working : failed ? colors.Error : colors.Ready;
            CompactPhase.Text = working ? L("Processing") : failed ? ReplyStep.Text :
                active ? L("Completed") : connected ? L("Ready") : L("Waiting for connection");
            CompactDetail.Text = active ? lastTool + (running ? $" · {elapsed.TotalSeconds:0.0} s" : "") : TxtAiStatus.Text;
        }

        void BtnToggleTopmost_Click(object sender,RoutedEventArgs e)
        {
            Topmost = !Topmost;
            Labels();
            Remember();
        }

        static void Present(Window window)
        {
            if (!window.IsVisible) window.Show();
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            window.Activate();
        }

        void BtnHeaderHelp_Click(object sender,RoutedEventArgs e) => Guard(() => {
            if (guideWindow == null)
            {
                guideWindow = new GuideWindow(this,CmbLanguage.SelectedIndex == 1,ws.Root);
                guideWindow.Closed += (_,_) => guideWindow = null;
            }
            Present(guideWindow);
        });

        internal void ShowGuide() => BtnHeaderHelp_Click(null,null);
        void OpenInstructions(object sender,RoutedEventArgs e) => OpenGuideForm(null);
        internal void OpenGuideForm(string title) => Guard(() => {
            if (instructionWindow == null)
            {
                instructionWindow = new InstructionWindow(this,CmbLanguage.SelectedIndex == 1,connected ? ws.Root : "",connected ? selected : null);
                instructionWindow.Closed += (_,_) => instructionWindow = null;
            }
            instructionWindow.UpdateProjects(openProjects.Select(p=>p.Dir), connected ? ws.Root : "");
            if (title != null) instructionWindow.ImportExample(title);
            Present(instructionWindow);
        });
    }
}
