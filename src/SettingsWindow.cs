using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Shell;

sealed class SettingsWindow : Window {
    readonly Preferences draft;
    readonly ComboBox languages = new ComboBox();
    readonly ListBox servers = new ListBox();
    readonly TextBox[] fields = {new TextBox(),new TextBox(),new TextBox(),new TextBox(),new TextBox(),new TextBox()};
    readonly string[] keys={"Display name","Host or SSH alias","User (optional)","Port (optional)","Private key file (optional)","Known hosts file (optional)"};
    readonly CheckBox startup=new CheckBox();
    readonly TextBlock error=new TextBlock{Foreground=Brushes.LightSalmon, TextWrapping=TextWrapping.Wrap};
    NumericSetting gpu, disk, maxOpacity, port;
    OpacitySetting opacity;
    Server selected;
    bool loading;
    public SettingsWindow(Preferences copy) {
        draft=copy;
        Title=L.T("Settings"); Width=Math.Min(740,SystemParameters.WorkArea.Width); Height=Math.Min(760,SystemParameters.WorkArea.Height); MinWidth=520;MinHeight=450;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;
        WindowChrome.SetWindowChrome(this,new WindowChrome{CaptionHeight=0,GlassFrameThickness=new Thickness(0),
            ResizeBorderThickness=new Thickness(5),CornerRadius=new CornerRadius(13),UseAeroCaptionButtons=false});
        FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI");FontSize=14;Foreground=Brushes.WhiteSmoke;
        UseLayoutRounding=true;SnapsToDevicePixels=true;
        TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);TextOptions.SetTextRenderingMode(this,TextRenderingMode.Grayscale);
        using(var stream=typeof(SettingsWindow).Assembly.GetManifestResourceStream("SettingsStyles.xaml"))
            Resources=(ResourceDictionary)XamlReader.Load(stream);
        var shell=new Grid();var backdrop=GlassBoard.CreateBackdrop();
        backdrop.Opacity=1-draft.Transparency/100.0;shell.Children.Add(backdrop);
        var outer=new DockPanel{Margin=new Thickness(22,8,22,15)};
        shell.Children.Add(new Border{CornerRadius=new CornerRadius(13),BorderThickness=new Thickness(1),
            BorderBrush=(Brush)Resources["Edge"],Child=outer});
        Content=shell;
        var titleBar=new DockPanel{Background=Brushes.Transparent,Height=43,Margin=new Thickness(0,0,0,6)};
        DockPanel.SetDock(titleBar,Dock.Top);outer.Children.Add(titleBar);
        var close=GlassBoard.CaptionButton("Close","\uE8BB",()=>DialogResult=false);
        DockPanel.SetDock(close,Dock.Right);titleBar.Children.Add(close);
        var title=new TextBlock{Text=Title,FontSize=22,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};
        var grip=new Border{Background=Brushes.Transparent,Child=title};
        grip.MouseLeftButtonDown+=(s,e)=>{if(e.LeftButton==MouseButtonState.Pressed)DragMove();};titleBar.Children.Add(grip);
        var bottom=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        DockPanel.SetDock(bottom,Dock.Bottom);outer.Children.Add(bottom);
        ButtonFor(bottom,"Cancel",()=>DialogResult=false).IsCancel=true;
        ButtonFor(bottom,"Save",Save).IsDefault=true;
        var sections=new StackPanel();var content=Section(sections);outer.Children.Add(new ScrollViewer{Content=sections,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});

        content.Children.Add(LabelFor("Language"));languages.ItemsSource=L.Names;
        languages.SelectedIndex=Array.IndexOf(L.Codes,draft.Language);if(languages.SelectedIndex<0)languages.SelectedIndex=L.Codes.Length-1;
        AutomationProperties.SetName(languages,L.T("Language"));content.Children.Add(languages);
        startup.Content=L.T("Start at Windows sign-in");startup.Foreground=Foreground;startup.IsChecked=draft.Startup;
        startup.Margin=new Thickness(0,12,0,12);content.Children.Add(startup);
        gpu=Number(content,"GPU interval (seconds)",5,86400,draft.GpuSeconds);
        disk=Number(content,"Disk interval (seconds)",15,86400,draft.DiskSeconds);
        maxOpacity=Number(content,"Maximum transparency",0,100,draft.MaxTransparency);
        content.Children.Add(LabelFor("Background transparency"));
        opacity=new OpacitySetting(draft.MaxTransparency,draft.Transparency);content.Children.Add(opacity);
        maxOpacity.Changed+=opacity.SetLimit;
        opacity.Changed+=n=>{backdrop.Opacity=1-n/100.0;if(Owner is GlassBoard)((GlassBoard)Owner).Tint(n);};
        content=Section(sections);
        var columns=new Grid();columns.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        columns.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(2,GridUnitType.Star)});content.Children.Add(columns);
        var left=new StackPanel{Margin=new Thickness(0,0,14,0)};columns.Children.Add(left);
        left.Children.Add(LabelFor("Servers"));servers.Height=154;left.Children.Add(servers);
        servers.SelectionChanged+=(s,e)=>{if(!loading){Capture();LoadServer(servers.SelectedItem as Server);}};
        var controls=new WrapPanel();left.Children.Add(controls);
        ButtonFor(controls,"Add",()=>{Capture();var server=new Server();draft.Servers.Add(server);Reload(server);fields[0].Focus();});
        ButtonFor(controls,"Remove",()=>{if(selected!=null){draft.Servers.Remove(selected);Reload(draft.Servers.FirstOrDefault());}});
        var right=new StackPanel();Grid.SetColumn(right,1);columns.Children.Add(right);
        for(int i=0;i<fields.Length;i++){
            right.Children.Add(LabelFor(keys[i]));fields[i].MinHeight=26;AutomationProperties.SetName(fields[i],L.T(keys[i]));if(i==3){port=new NumericSetting(keys[i],1,65535,22,fields[i]);right.Children.Add(port);}else right.Children.Add(fields[i]);
        }
        fields[1].ToolTip=L.T("endpointHelp");
        var browse=ButtonFor(right,"Browse",()=>{if(selected==null)return;var picker=new OpenFileDialog();if(picker.ShowDialog(this)==true)fields[4].Text=picker.FileName;});
        browse.HorizontalAlignment=HorizontalAlignment.Left;
        var help=LabelFor("sshHelp");help.TextWrapping=TextWrapping.Wrap;content.Children.Add(help);content.Children.Add(error);
        Reload(draft.Servers.FirstOrDefault());
    }
    StackPanel Section(Panel parent){
        var panel=new StackPanel();
        parent.Children.Add(new Border{Child=panel,Background=(Brush)Resources["PanelFill"],BorderBrush=(Brush)Resources["Edge"],
            BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(5),Padding=new Thickness(15,9,15,12),Margin=new Thickness(0,0,5,9)});
        return panel;
    }
    NumericSetting Number(Panel parent,string label,int min,int max,int initial){
        parent.Children.Add(LabelFor(label));var number=new NumericSetting(label,min,max,initial);parent.Children.Add(number);return number;
    }
    TextBlock LabelFor(string key){return new TextBlock{Text=L.T(key),Margin=new Thickness(0,5,0,3),Foreground=(Brush)Resources["SecondaryText"]};}
    Button ButtonFor(Panel panel,string key,Action action){
        var button=new Button{Content=L.T(key),Template=GlassBoard.ButtonShell,Foreground=Brushes.WhiteSmoke,Background=(Brush)Resources[key=="Save"?"Selection":"Field"],BorderBrush=(Brush)Resources["Edge"],Padding=new Thickness(10,4,10,4),Margin=new Thickness(2,6,2,2),MinWidth=60};
        button.Click+=(s,e)=>action();panel.Children.Add(button);return button;
    }
    void Capture(){
        if(selected==null)return;
        selected.Name=fields[0].Text.Trim();selected.Host=fields[1].Text.Trim();selected.User=fields[2].Text.Trim();
        selected.Port=fields[3].Text.Trim();selected.Key=fields[4].Text.Trim();selected.KnownHosts=fields[5].Text.Trim();

    }
    void LoadServer(Server server){
        selected=server;port.IsEnabled=server!=null;string[] values=server==null?new[]{"","","","","",""}:new[]{server.Name,server.Host,server.User,server.Port,server.Key,server.KnownHosts};
        for(int i=0;i<fields.Length;i++){fields[i].Text=values[i];fields[i].IsEnabled=server!=null;}
    }
    void Reload(Server server){
        loading=true;servers.ItemsSource=null;servers.ItemsSource=draft.Servers;servers.SelectedItem=server;LoadServer(server);loading=false;
    }
    void Save(){
        Capture();
        string host,portText;
        var badAddress=draft.Servers.FirstOrDefault(s=>!s.Endpoint(out host,out portText));
        if(badAddress!=null){Reload(badAddress);error.Text=L.T("endpointHelp");return;}
        var invalid=draft.Servers.FirstOrDefault(s=>!s.Valid());
        if(invalid!=null){Reload(invalid);error.Text=L.T("invalid");return;}
        int g,d,limit;double t;
        if(!gpu.TryValue(out g)||!disk.TryValue(out d)){error.Text=L.T("invalidInterval");return;}
        if(!maxOpacity.TryValue(out limit)||!opacity.TryValue(out t)){error.Text=L.T("opacityRange");return;}
        draft.MaxTransparency=limit;
        draft.GpuSeconds=g;draft.DiskSeconds=d;draft.Transparency=t;
        draft.Language=L.Codes[languages.SelectedIndex];draft.Startup=startup.IsChecked==true;
        try {draft.Save();DialogResult=true;}catch(Exception ex){error.Text=ex.Message;}
    }
}


