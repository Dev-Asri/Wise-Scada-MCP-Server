using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace WiseScada;

internal static class AppDialog
{
    internal static bool DarkMode { get; set; }

    static SolidColorBrush BrushOf(string hex)
    {
        var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
        b.Freeze();
        return b;
    }

    internal static MessageBoxResult Show(
        string message,
        string title = null,
        MessageBoxButton buttons = MessageBoxButton.OK,
        MessageBoxImage icon = MessageBoxImage.Information,
        MessageBoxResult defaultResult = MessageBoxResult.None)
        => Show(Application.Current?.MainWindow, message, title, buttons, icon, defaultResult);

    internal static MessageBoxResult Show(
        Window owner,
        string message,
        string title = null,
        MessageBoxButton buttons = MessageBoxButton.OK,
        MessageBoxImage icon = MessageBoxImage.Information,
        MessageBoxResult defaultResult = MessageBoxResult.None,
        string primaryLabel = null,
        string secondaryLabel = null)
    {
        if (Application.Current == null)
            return MessageBox.Show(message ?? "", title ?? "Wise SCADA MCP Server", buttons, icon);

        bool dark = DarkMode;
        var (accentHex, badgeBgHex, glyph) = icon switch
        {
            MessageBoxImage.Error => ("#DC2626", dark ? "#3B1820" : "#FEE2E2", "✕"),
            MessageBoxImage.Warning => ("#D97706", dark ? "#3A2B14" : "#FEF3C7", "!"),
            MessageBoxImage.Question => ("#0284C7", dark ? "#142D44" : "#E0F2FE", "?"),
            _ => ("#059669", dark ? "#11332A" : "#D1FAE5", "✓")
        };

        var bgWin = BrushOf(dark ? "#131D2E" : "#FFFFFF");
        var bgHeader = BrushOf(dark ? "#182538" : "#F3F7FB");
        var bgFooter = BrushOf(dark ? "#101827" : "#F6F9FC");
        var borderOuter = BrushOf(dark ? "#354B66" : "#C5D4E2");
        var borderSub = BrushOf(dark ? "#26384F" : "#DCE6F0");
        var textMain = BrushOf(dark ? "#EFF6FF" : "#13293D");
        var textBody = BrushOf(dark ? "#D6E4F2" : "#284158");
        var textMuted = BrushOf(dark ? "#9FB6CC" : "#567089");
        var accent = BrushOf(accentHex);
        var badgeBg = BrushOf(badgeBgHex);

        var result = buttons == MessageBoxButton.OK ? MessageBoxResult.OK : MessageBoxResult.Cancel;
        var win = new Window
        {
            Title = string.IsNullOrWhiteSpace(title) ? "Wise SCADA MCP Server" : title,
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ResizeMode = ResizeMode.NoResize,
            SizeToContent = SizeToContent.WidthAndHeight,
            ShowInTaskbar = false,
            MinWidth = 380,
            MaxWidth = 540,
            FontFamily = new FontFamily("Segoe UI")
        };

        bool validOwner = owner != null && owner.IsLoaded && owner.IsVisible;
        if (validOwner)
        {
            win.Owner = owner;
            win.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            win.Topmost = owner.Topmost;
        }
        else
        {
            win.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            win.Topmost = true;
        }

        var shell = new Border
        {
            Margin = new Thickness(14),
            CornerRadius = new CornerRadius(11),
            Background = bgWin,
            BorderBrush = borderOuter,
            BorderThickness = new Thickness(1),
            SnapsToDevicePixels = true,
            Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 4, Opacity = dark ? 0.55 : 0.24, Color = Colors.Black }
        };

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(4) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Top semantic accent bar
        var bar = new Border { Background = accent, CornerRadius = new CornerRadius(10, 10, 0, 0) };
        Grid.SetRow(bar, 0);
        root.Children.Add(bar);

        // Header (draggable)
        var headerBorder = new Border
        {
            Background = bgHeader,
            BorderBrush = borderSub,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(16, 11, 10, 11)
        };
        var headerGrid = new Grid();
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var titleText = new TextBlock
        {
            Text = win.Title,
            Foreground = textMain,
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        var closeBtn = new Button
        {
            Content = "✕",
            Width = 28,
            Height = 26,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = textMuted,
            FontSize = 12,
            FontWeight = FontWeights.Bold,
            Cursor = Cursors.Hand,
            ToolTip = UiText("Close")
        };
        closeBtn.Click += (_, _) =>
        {
            result = buttons == MessageBoxButton.YesNo ? MessageBoxResult.No :
                     buttons == MessageBoxButton.OK ? MessageBoxResult.OK : MessageBoxResult.Cancel;
            win.DialogResult = false;
        };
        Grid.SetColumn(titleText, 0);
        Grid.SetColumn(closeBtn, 1);
        headerGrid.Children.Add(titleText);
        headerGrid.Children.Add(closeBtn);
        headerBorder.Child = headerGrid;
        headerBorder.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) win.DragMove(); };
        Grid.SetRow(headerBorder, 1);
        root.Children.Add(headerBorder);

        // Body with semantic circular icon badge + scrollable message
        var bodyGrid = new Grid { Margin = new Thickness(18, 16, 18, 16) };
        bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var badge = new Border
        {
            Width = 38,
            Height = 38,
            CornerRadius = new CornerRadius(19),
            Background = badgeBg,
            BorderBrush = accent,
            BorderThickness = new Thickness(1.5),
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 1, 14, 0),
            Child = new TextBlock
            {
                Text = glyph,
                Foreground = accent,
                FontSize = 18,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        Grid.SetColumn(badge, 0);
        bodyGrid.Children.Add(badge);

        var msgText = new TextBlock
        {
            Text = message ?? "",
            Foreground = textBody,
            FontSize = 12.8,
            LineHeight = 19,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };
        var scroll = new ScrollViewer
        {
            Content = msgText,
            MaxHeight = 320,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        Grid.SetColumn(scroll, 1);
        bodyGrid.Children.Add(scroll);
        Grid.SetRow(bodyGrid, 2);
        root.Children.Add(bodyGrid);

        // Footer with themed buttons
        var footerBorder = new Border
        {
            Background = bgFooter,
            BorderBrush = borderSub,
            BorderThickness = new Thickness(0, 1, 0, 0),
            CornerRadius = new CornerRadius(0, 0, 10, 10),
            Padding = new Thickness(16, 10, 16, 11)
        };
        var footerDock = new DockPanel { LastChildFill = false };

        if (icon == MessageBoxImage.Error && !string.IsNullOrWhiteSpace(message))
        {
            var copyBtn = MakeButton(UiText("Copy"), "DialogButton", dark);
            copyBtn.Padding = new Thickness(12, 5, 12, 5);
            copyBtn.Click += (_, _) =>
            {
                try { Clipboard.SetText(message); copyBtn.Content = "✓ " + UiText("Copy"); }
                catch { }
            };
            DockPanel.SetDock(copyBtn, Dock.Left);
            footerDock.Children.Add(copyBtn);
        }

        var btnPanel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(btnPanel, Dock.Right);
        footerDock.Children.Add(btnPanel);

        Button AddAction(string label, MessageBoxResult res, string styleKey, bool isDefault, bool isCancel, string customBg = null)
        {
            var b = MakeButton(label, styleKey, dark);
            b.MinWidth = 88;
            b.Padding = new Thickness(16, 6, 16, 6);
            b.Margin = new Thickness(8, 0, 0, 0);
            b.IsDefault = isDefault;
            b.IsCancel = isCancel;
            if (customBg != null)
            {
                b.Background = BrushOf(customBg);
                b.BorderBrush = BrushOf(customBg);
                b.Foreground = Brushes.White;
            }
            b.Click += (_, _) =>
            {
                result = res;
                win.DialogResult = res is MessageBoxResult.OK or MessageBoxResult.Yes;
            };
            btnPanel.Children.Add(b);
            return b;
        }

        if (buttons == MessageBoxButton.OK)
        {
            string okStyle = icon == MessageBoxImage.Error ? "DialogButton" :
                             icon == MessageBoxImage.Information ? "DialogConfirm" : "DialogPrimary";
            AddAction(primaryLabel ?? UiText("OK"), MessageBoxResult.OK, okStyle, true, true,
                icon == MessageBoxImage.Error ? "#B91C1C" : null);
        }
        else if (buttons == MessageBoxButton.YesNo)
        {
            bool defaultNo = defaultResult == MessageBoxResult.No;
            AddAction(secondaryLabel ?? UiText("No"), MessageBoxResult.No, "DialogButton", defaultNo, true);
            string yesStyle = icon == MessageBoxImage.Warning ? "DialogPrimary" : "DialogConfirm";
            AddAction(primaryLabel ?? UiText("Yes"), MessageBoxResult.Yes, yesStyle, !defaultNo, false,
                icon == MessageBoxImage.Warning ? "#B45309" : null);
        }
        else if (buttons == MessageBoxButton.OKCancel)
        {
            bool defaultCancel = defaultResult == MessageBoxResult.Cancel;
            AddAction(secondaryLabel ?? UiText("Cancel"), MessageBoxResult.Cancel, "DialogButton", defaultCancel, true);
            AddAction(primaryLabel ?? UiText("OK"), MessageBoxResult.OK, "DialogPrimary", !defaultCancel, false);
        }
        else
        {
            AddAction(UiText("Cancel"), MessageBoxResult.Cancel, "DialogButton", false, true);
            AddAction(secondaryLabel ?? UiText("No"), MessageBoxResult.No, "DialogButton", defaultResult == MessageBoxResult.No, false);
            AddAction(primaryLabel ?? UiText("Yes"), MessageBoxResult.Yes, "DialogConfirm", defaultResult != MessageBoxResult.No, false);
        }

        footerBorder.Child = footerDock;
        Grid.SetRow(footerBorder, 3);
        root.Children.Add(footerBorder);

        shell.Child = root;
        win.Content = shell;
        win.ShowDialog();
        return result;
    }

    static Button MakeButton(string text, string styleKey, bool dark)
    {
        var b = new Button { Content = text };
        b.SetResourceReference(FrameworkElement.StyleProperty, styleKey);
        if (dark && styleKey == "DialogButton")
        {
            b.Background = BrushOf("#223247");
            b.BorderBrush = BrushOf("#445D7B");
            b.Foreground = BrushOf("#EFF6FF");
        }
        return b;
    }
}
