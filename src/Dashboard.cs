using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Input;
using Microsoft.Win32;
using System.Windows.Threading;
using System.Windows.Markup;

class GlassBoard : Window {
    static readonly Dictionary<string,Brush> palette=new Dictionary<string,Brush>();
    static Brush B(string hex) {
        Brush b;
        if(!palette.TryGetValue(hex,out b)){b=(Brush)new BrushConverter().ConvertFromString(hex);b.Freeze();palette.Add(hex,b);}return b;
    }
    const string White="#FFF2F6FA", Gray="#FFB5BFC8", Red="#FFFF7087";
    readonly Border surface=new Border();
    readonly Grid body=new Grid();
    readonly StackPanel actions=new StackPanel {Orientation=Orientation.Horizontal};
    readonly StackPanel map=new StackPanel();
    readonly TextBlock summary=Text("",13,Gray);
    readonly Dictionary<string,Button> buttons=new Dictionary<string,Button>();
    readonly Action<string> command;
    readonly Popup processPopup=new Popup{Placement=PlacementMode.Custom,AllowsTransparency=true};
    readonly TextBlock processTitle=Text("",13,White);
    readonly StackPanel processList=new StackPanel();
    Button processAnchor;
    string processServer;
    int processIndex;
    string processStatus;
    Tuple<string,string>[] processRows=new Tuple<string,string>[0];
    internal static readonly ControlTemplate ButtonShell=(ControlTemplate)XamlReader.Parse(
        "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'><Grid><Canvas IsHitTestVisible='False'><Path x:Name='shell' Width='{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}' Height='{Binding ActualHeight, RelativeSource={RelativeSource TemplatedParent}}' Stretch='Fill' Data='M0,0 L95,0 100,5 100,30 5,30 0,25 Z' Fill='{TemplateBinding Background}' Stroke='{TemplateBinding BorderBrush}'/></Canvas><Border Background='Transparent' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border></Grid><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='shell' Property='Stroke' Value='#C4E5E8EC'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='shell' Property='Stroke' Value='#FFF6F7FA'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='shell' Property='Opacity' Value='0.75'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter TargetName='shell' Property='Opacity' Value='0.5'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
    Grid tint;
    public void Tint(double percent){tint.Opacity=1-percent/100.0;}
    bool disk;
    string lastKey, mapKey;
    static Brush Grain() {
        const int size=128;
        var pixels=new byte[size*size*4];var rng=new Random(23);
        for(int i=0;i<pixels.Length;i+=4) {
            byte tone=rng.Next(2)==0?(byte)0:(byte)255;
            pixels[i]=pixels[i+1]=pixels[i+2]=tone;pixels[i+3]=(byte)rng.Next(2,8);
        }
        var image=BitmapSource.Create(size,size,96,96,PixelFormats.Bgra32,null,pixels,size*4);image.Freeze();
        var b=new ImageBrush(image){TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,size,size),Stretch=Stretch.None};b.Freeze();return b;
    }

    internal static Grid CreateBackdrop() {
        var material=new LinearGradientBrush(BColor("#10274B"),BColor("#43151B"),new Point(0,0),new Point(1,1));
        material.GradientStops.Add(new GradientStop(BColor("#152537"),.31));
        material.GradientStops.Add(new GradientStop(BColor("#201F27"),.52));
        material.GradientStops.Add(new GradientStop(BColor("#341C23"),.76));
        var backdrop=new Grid{IsHitTestVisible=false};
        backdrop.Children.Add(new Border{CornerRadius=new CornerRadius(13),Background=material});
        backdrop.Children.Add(new Border{CornerRadius=new CornerRadius(13),Background=B("#52000000")});
        backdrop.Children.Add(new Border{CornerRadius=new CornerRadius(13),Background=Grain()});
        return backdrop;
    }
    internal static Button CaptionButton(string key,string glyph,Action invoke) {
        string caption=L.T(key);
        var button=new Button{Content=glyph,FontFamily=new FontFamily("Segoe MDL2 Assets"),
            FontSize=11,Template=ButtonShell,Foreground=B(Gray),
            Background=Brushes.Transparent,BorderBrush=Brushes.Transparent,Width=31,Height=24,ToolTip=caption};
        if(key=="Settings"){
            // Let WPF draw the keyboard-only focus adorner. Mouse focus after a dialog has no outline.
            button.Template=(ControlTemplate)XamlReader.Parse(
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>"+
                "<Border x:Name='Tile' CornerRadius='3' Background='{TemplateBinding Background}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>"+
                "<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Tile' Property='Background' Value='#38D8DFE6'/></Trigger>"+
                "<Trigger Property='IsPressed' Value='True'><Setter TargetName='Tile' Property='Background' Value='#50D8DFE6'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
            button.Width=36;button.Height=26;button.Background=B("#20D8DFE6");
            button.Content=new System.Windows.Shapes.Path{
                Width=18,Height=18,Stretch=Stretch.Uniform,Fill=B(White),IsHitTestVisible=false,
                Data=Geometry.Parse("F0 M10,1 L14,1 14.6,3.5 16.1,4.2 18.4,2.9 21.1,5.6 19.8,7.9 20.5,9.4 23,10 23,14 20.5,14.6 19.8,16.1 21.1,18.4 18.4,21.1 16.1,19.8 14.6,20.5 14,23 10,23 9.4,20.5 7.9,19.8 5.6,21.1 2.9,18.4 4.2,16.1 3.5,14.6 1,14 1,10 3.5,9.4 4.2,7.9 2.9,5.6 5.6,2.9 7.9,4.2 9.4,3.5 Z M16,12 A4,4 0 1 1 8,12 A4,4 0 1 1 16,12 Z")};
        }
        System.Windows.Automation.AutomationProperties.SetName(button,caption);
        button.Click+=(s,e)=>invoke();
        return button;
    }
    static TextBlock Text(string text,double size,string color,bool number=false) {
        var t=new TextBlock {Text=text,FontSize=size,Foreground=B(color),VerticalAlignment=VerticalAlignment.Center,
            TextTrimming=TextTrimming.CharacterEllipsis};
        if(number)t.FontFamily=new FontFamily("Consolas");
        return t;
    }
    static Grid Columns(params double[] widths) {
        var g=new Grid();
        foreach(var w in widths)g.ColumnDefinitions.Add(new ColumnDefinition{Width=w>0?new GridLength(w):new GridLength(-w,GridUnitType.Star)});
        return g;
    }
    static void Put(Grid g,UIElement child,int col) {Grid.SetColumn(child,col);g.Children.Add(child);}
    Button Btn(string key,string caption,Panel parent,bool primary=false) {
        var b=new Button{Content=caption,Template=ButtonShell,Height=32,VerticalAlignment=VerticalAlignment.Center,Padding=new Thickness(11,6,11,6),FontSize=13,Foreground=B(primary?"#FFF8F9FA":White),
            Background=B(primary?"#35DFE3E8":"#10FFFFFF"),BorderBrush=B(primary?"#85D7DCE2":"#38D3D5E0"),Margin=new Thickness(3,0,0,0)};
        b.Click+=(s,e)=>command(key); buttons[key]=b;parent.Children.Add(b);return b;
    }
    public GlassBoard(Action<string> action) {
        command=action; Title="Spectrum Resource Monitor";Width=1120;Height=745;MinWidth=850;MinHeight=480;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;
        WindowChrome.SetWindowChrome(this,new WindowChrome{GlassFrameThickness=new Thickness(0),CaptionHeight=0,
            ResizeBorderThickness=new Thickness(5),CornerRadius=new CornerRadius(13),UseAeroCaptionButtons=false});
        FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI");UseLayoutRounding=true;SnapsToDevicePixels=true;
        TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
        TextOptions.SetTextRenderingMode(this,TextRenderingMode.Grayscale);
        var shell=new Grid();Content=shell;
        var backdrop=CreateBackdrop();shell.Children.Add(backdrop);
        surface.Padding=new Thickness(24,8,24,16);surface.BorderBrush=B("#4CE6F5FF");surface.BorderThickness=new Thickness(1);surface.CornerRadius=new CornerRadius(13);shell.Children.Add(surface);
        var layout=new DockPanel();surface.Child=layout;
        backdrop.Opacity=1-Client.Config.Transparency/100.0;
        tint=backdrop;
        var titleBar=new DockPanel{Height=30,Background=Brushes.Transparent,Margin=new Thickness(0,0,0,5)};
        DockPanel.SetDock(titleBar,Dock.Top);layout.Children.Add(titleBar);
        var chrome=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        DockPanel.SetDock(chrome,Dock.Right);titleBar.Children.Add(chrome);
        chrome.Children.Add(CaptionButton("Settings","\uE713",()=>command("settings")));
        chrome.Children.Add(CaptionButton("Minimize","\uE921",()=>WindowState=WindowState.Minimized));
        chrome.Children.Add(CaptionButton("Maximize / restore","\uE922",()=>WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized));
        chrome.Children.Add(CaptionButton("Hide to tray","\uE8BB",Close));
        var brand=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        for(int i=0;i<3;i++)brand.Children.Add(new System.Windows.Shapes.Path{Data=Geometry.Parse("M5,0 L9,0 4,10 0,10 Z"),Fill=B(i==2?"#75FF526E":Red),Margin=new Thickness(0,0,1,0)});
        var word=Text("SPECTRUM",11,Gray,true);word.Margin=new Thickness(8,0,0,0);brand.Children.Add(word);
        var drag=new Border{Background=Brushes.Transparent,Child=brand};
        drag.MouseLeftButtonDown+=(s,e)=>{if(e.ClickCount==2)WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;else if(e.LeftButton==MouseButtonState.Pressed)DragMove();};titleBar.Children.Add(drag);
        var head=Columns(-1,-1);head.Margin=new Thickness(0,0,0,16);DockPanel.SetDock(head,Dock.Top);layout.Children.Add(head);
        var titles=new StackPanel();var heading=Text(L.T("Resource monitor"),28,White);heading.FontWeight=FontWeights.SemiBold;
        titles.Children.Add(heading);summary.Margin=new Thickness(1,4,0,0);titles.Children.Add(summary);Put(head,titles,0);
        var overview=new StackPanel{HorizontalAlignment=HorizontalAlignment.Right};
        overview.Children.Add(new ScrollViewer{Content=map,MaxHeight=80,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalContentAlignment=HorizontalAlignment.Right});
        var mute=Btn("mute",L.T("Mute notifications"),overview);
        mute.HorizontalAlignment=HorizontalAlignment.Right;mute.Margin=new Thickness(0,5,2,0);mute.Height=28;
        mute.ToolTip=new ToolTip{Background=B("#F3242A32"),Foreground=B(White),BorderBrush=B("#77969FAB"),Padding=new Thickness(9,5,9,5)};
        ToolTipService.SetInitialShowDelay(mute,350);
        Put(head,overview,1);
        var toolbar=new DockPanel{Height=36,Margin=new Thickness(0,0,0,15)};DockPanel.SetDock(toolbar,Dock.Top);layout.Children.Add(toolbar);
        var segments=new StackPanel{Orientation=Orientation.Horizontal};DockPanel.SetDock(segments,Dock.Left);toolbar.Children.Add(segments);
        Btn("gpu",L.T("GPUs"),segments);Btn("disk",L.T("Storage"),segments);
        DockPanel.SetDock(actions,Dock.Right);toolbar.Children.Add(actions);
        
        Btn("gpu-now",L.T("Refresh GPUs"),actions,true);Btn("disk-now",L.T("Refresh storage"),actions,true);
        body.ColumnDefinitions.Add(new ColumnDefinition());body.ColumnDefinitions.Add(new ColumnDefinition());
        var scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Content=body};
        layout.Children.Add(scroll);
        var bubbleContent=new StackPanel();
        processTitle.FontWeight=FontWeights.SemiBold;
        processTitle.Margin=new Thickness(0,0,0,6);
        bubbleContent.Children.Add(processTitle);
        bubbleContent.Children.Add(new ScrollViewer{Content=processList,MaxHeight=192,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
        processPopup.Child=new Border{Width=308,Padding=new Thickness(10,8,10,8),CornerRadius=new CornerRadius(6),
            Background=B("#F3242A32"),BorderBrush=B("#77969FAB"),BorderThickness=new Thickness(1),Child=bubbleContent};
        processPopup.CustomPopupPlacementCallback=(bubble,anchor,offset)=>new[]{
            new CustomPopupPlacement(new Point(0,anchor.Height+4),PopupPrimaryAxis.Horizontal),
            new CustomPopupPlacement(new Point(0,-bubble.Height-4),PopupPrimaryAxis.Horizontal)};
        shell.Children.Add(processPopup);
        PreviewMouseDown+=(s,e)=>{if(processAnchor!=null&&!processAnchor.IsMouseOver&&!processPopup.IsMouseOver)CloseProcesses();};
        PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape&&processPopup.IsOpen){CloseProcesses();e.Handled=true;}};
        Deactivated+=(s,e)=>CloseProcesses();
        LocationChanged+=(s,e)=>CloseProcesses();
        SizeChanged+=(s,e)=>CloseProcesses();
        IsVisibleChanged+=(s,e)=>{if(!IsVisible)CloseProcesses();};
        scroll.ScrollChanged+=(s,e)=>{if(e.VerticalChange!=0)CloseProcesses();};
        Select(false);
    }
    static Color BColor(string hex){return (Color)ColorConverter.ConvertFromString(hex);}
    public void Select(bool storage) {
        CloseProcesses();
        disk=storage;lastKey=null;
        foreach(var k in new[]{"gpu-now","disk-now"})
            buttons[k].Visibility=(k.StartsWith("disk")==disk)?Visibility.Visible:Visibility.Collapsed;
        buttons["gpu"].Background=B(!disk?"#4CCFD4DA":"#0FFFFFFF");buttons["disk"].Background=B(disk?"#4CCFD4DA":"#0FFFFFFF");
        buttons["gpu"].BorderBrush=B(!disk?"#A1EDF0F3":"#38D3D5E0");buttons["disk"].BorderBrush=B(disk?"#A1EDF0F3":"#38D3D5E0");
    }
    public void Enable(string key,bool enabled){buttons[key].IsEnabled=enabled;}
    static string Stamp(long at){return DateTimeOffset.FromUnixTimeSeconds(at).LocalDateTime.ToString("HH:mm:ss");}
    static string Space(long bytes){return (bytes/1073741824.0).ToString("N1")+" GiB";}
    sealed class SpectrumMeter : FrameworkElement {
        const int Count=12;
        static readonly SolidColorBrush[] ColorsBySegment=Spectrum();
        static SolidColorBrush[] Spectrum() {
            var stops=new[]{"#AA58E5CD","#AA66B7FF","#AA9688FF","#AACC7AFF","#AAF978B2","#AAFF696C"}.Select(BColor).ToArray();
            var brushes=new SolidColorBrush[Count];
            for(int i=0;i<Count;i++) {
                double position=(double)i*(stops.Length-1)/(Count-1);
                int left=(int)position;var a=stops[left];var b=stops[Math.Min(left+1,stops.Length-1)];
                double t=position-left;
                var brush=new SolidColorBrush(Color.FromArgb(a.A,(byte)Math.Round(a.R+(b.R-a.R)*t),
                    (byte)Math.Round(a.G+(b.G-a.G)*t),(byte)Math.Round(a.B+(b.B-a.B)*t)));
                brush.Freeze();brushes[i]=brush;
            }
            return brushes;
        }
        public static string ReadoutColor(double ratio) {
            if(ratio<=0)return Gray;
            int i=(int)Math.Ceiling(Math.Min(1,ratio)*Count)-1;
            var color=ColorsBySegment[i].Color;
            color.A=255;
            return color.ToString();
        }
        readonly double level;
        public SpectrumMeter(double ratio) { level=Math.Max(0,Math.Min(1,ratio)); Height=7;Margin=new Thickness(0,4,0,0);IsHitTestVisible=false; }
        protected override void OnRender(DrawingContext dc) {
            double step=ActualWidth/Count,h=ActualHeight;
            if(step<1 || h<=0)return;
            double gap=Math.Min(1.5,step*.18),width=step-gap,slant=Math.Min(2,width*.21);
            for(int i=0;i<Count;i++) {
                double x=i*step;var shape=new StreamGeometry();
                using(var path=shape.Open()){
                    path.BeginFigure(new Point(x+slant,0),true,true);
                    path.PolyLineTo(new[]{new Point(x+width,0),new Point(x+width-slant,h),new Point(x,h)},true,false);
                }
                double part=Math.Max(0,Math.Min(1,level*Count-i));
                if(part<1)dc.DrawGeometry(B("#22BCC8DE"),null,shape);
                if(part<=0)continue;
                if(part<1)dc.PushClip(new RectangleGeometry(new Rect(x,0,width*part,h)));
                dc.DrawGeometry(ColorsBySegment[i],null,shape);
                if(part<1)dc.Pop();
            }
        }
    }
    static FrameworkElement Meter(string value,double ratio) {
        var stack=new StackPanel {VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(3,0,8,0)};
        var label=Text(value,13,SpectrumMeter.ReadoutColor(ratio),true);stack.Children.Add(label);
        stack.Children.Add(new SpectrumMeter(ratio));
        return stack;
    }
    static Border Line(UIElement child,int height) {
        return new Border{Height=height,Child=child,BorderBrush=B("#16DDEAF3"),BorderThickness=new Thickness(0,0,0,1)};
    }
    Button ProcessButton(Feed feed,Card card) {
        string caption=L.T("GPU processes");
        var button=new Button{Width=22,Height=22,Margin=new Thickness(0,0,5,0),ToolTip=caption,
            Template=ButtonShell,Foreground=B(Gray),Background=B("#10FFFFFF"),BorderBrush=B("#38D3D5E0"),
            Content=new System.Windows.Shapes.Path{
                Width=10,Height=8,Stretch=Stretch.Uniform,Stroke=B(Gray),StrokeThickness=1.15,IsHitTestVisible=false,
                Data=Geometry.Parse("M0,0 H1 M3.5,0 H10 M0,4 H1 M3.5,4 H10 M0,8 H1 M3.5,8 H10")}};
        System.Windows.Automation.AutomationProperties.SetName(button,"GPU "+card.index.ToString("D2")+" · "+caption);
        button.Click+=(s,e)=>{
            if(processAnchor==button){CloseProcesses();return;}
            CloseProcesses();
            processServer=feed.server.Id;
            processIndex=card.index;
            processTitle.Text="GPU "+card.index.ToString("D2")+" · "+caption;
            AnchorProcesses(button,card);
            processPopup.IsOpen=true;
        };
        return button;
    }
    void AnchorProcesses(Button button,Card card) {
        bool restoreFocus=processAnchor!=null&&processAnchor.IsKeyboardFocused;
        processAnchor=button;
        processAnchor.Background=B("#35DFE3E8");
        processPopup.PlacementTarget=button;
        if(restoreFocus)button.Focus();

        string status=card.pids==0?L.T("No GPU processes"):card.processes==null?L.T("Update GPU agent for names"):null;
        var rows=status!=null?new Tuple<string,string>[0]:card.processes.Select(process=>Tuple.Create(
            String.IsNullOrWhiteSpace(process.name)?L.T("Process name unavailable"):process.name,
            String.IsNullOrWhiteSpace(process.user)?L.T("Process owner unavailable"):process.user)).ToArray();
        if(processStatus==status&&processRows.SequenceEqual(rows))return;
        processStatus=status;
        processRows=rows;
        processList.Children.Clear();
        if(status!=null){
            processList.Children.Add(ProcessText(status,12,Gray));
            return;
        }
        processList.Children.Add(ProcessRow(L.T("Process name"),L.T("Process owner"),true));
        foreach(var row in rows)processList.Children.Add(ProcessRow(row.Item1,row.Item2,false));
    }
    static Grid ProcessRow(string name,string user,bool heading) {
        var row=Columns(-1.5,-1);
        Put(row,ProcessText(name,heading?11:12,heading?Gray:White),0);
        Put(row,ProcessText(user,heading?11:12,Gray),1);
        return row;
    }
    static TextBlock ProcessText(string content,double size,string color) {
        var label=Text(content,size,color);
        label.TextTrimming=TextTrimming.None;
        label.TextWrapping=TextWrapping.Wrap;
        label.VerticalAlignment=VerticalAlignment.Top;
        label.Margin=new Thickness(0,1,6,3);
        return label;
    }
    void CloseProcesses() {
        if(processAnchor==null)return;
        processPopup.IsOpen=false;
        processPopup.PlacementTarget=null;
        processAnchor.Background=B("#10FFFFFF");
        processAnchor=null;
        processServer=null;
    }
    void Map(Feed[] feeds, bool[] fresh) {
        var key=String.Join("/",feeds.Select(f=>f.name))+"|"+String.Join("/",feeds.Select((f,i)=>fresh[i]?String.Join(",",f.snapshot.cards.Select(c=>c.util+"-"+c.free_since+"-"+c.used)):"?"));
        if(key==mapKey)return;mapKey=key;map.Children.Clear();
        for(int j=0;j<feeds.Length;j++){
            var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,1,0,1)};map.Children.Add(row);
            var host=Text(feeds[j].name,11,Gray,true);host.ToolTip=host.Text;host.Width=96;row.Children.Add(host);
            for(int i=0;i<(fresh[j]?feeds[j].snapshot.cards.Length:0);i++){
                var c=fresh[j]?feeds[j].snapshot.cards[i]:null;
                bool free=c!=null && c.free_since>0;
                int util=c==null?0:Math.Min(100,Math.Max(0,c.util));
                string fill=c==null?"#168C9097":free?"#1BCDD1D5":"#"+(35+util*148/100).ToString("X2")+"D8DBDF";
                var num=Text(i.ToString(),11,!free && util>=68?"#FF131518":White,true);num.HorizontalAlignment=HorizontalAlignment.Center;
                row.Children.Add(new Border{Width=16,Height=18,CornerRadius=new CornerRadius(3),Background=B(fill),
                    BorderThickness=new Thickness(1),BorderBrush=B(free?"#CBE6E8EA":"#217F8387"),Margin=new Thickness(0,0,2,0),Child=num,
                    ToolTip=host.Text+" · GPU "+i+" · "+(c==null?L.T("Waiting"):(free?L.T("Idle")+" · ":"")+c.util+"% · "+c.used+" MiB")});
            }
        }
    }
    public void UpdateView(Feed[] feeds,bool[] fresh,bool muted,string key) {
        var mute=buttons["mute"];
        mute.Content=L.T(muted?"Unmute notifications":"Mute notifications");
        string hint=L.T(muted?"resumeHint":"muteHint");
        ((ToolTip)mute.ToolTip).Content=hint;
        System.Windows.Automation.AutomationProperties.SetHelpText(mute,hint);
        Map(feeds,fresh);
        int online=fresh.Count(x=>x),free=feeds.Where((f,i)=>fresh[i]).Sum(f=>f.snapshot.cards.Count(c=>c.free_since>0));
        summary.Text=L.F("summary",online,feeds.Length,free);
        if(key==lastKey)return;lastKey=key;body.Children.Clear();body.RowDefinitions.Clear();
        if(feeds.Length==0){
            CloseProcesses();
            var empty=new StackPanel{Margin=new Thickness(16,30,16,24)};
            empty.Children.Add(Text(L.T("No servers configured"),21,White));
            empty.Children.Add(Text(L.T("Open Settings to add your first SSH server."),14,Gray));
            Grid.SetColumnSpan(empty,2);body.Children.Add(empty);return;
        }
        Button nextProcessAnchor=null;
        Card nextProcessCard=null;
        for(int j=0;j<feeds.Length;j++){
            var f=feeds[j];var list=new StackPanel();
            var box=new Grid{VerticalAlignment=VerticalAlignment.Top};
            box.Children.Add(new ModuleFrame());list.Margin=new Thickness(15,12,15,11);box.Children.Add(list);
            if(j%2==0)body.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            box.Margin=new Thickness(4,4,4,6);Grid.SetRow(box,j/2);Put(body,box,j%2);
            if(feeds.Length==1)Grid.SetColumnSpan(box,2);
            var top=Columns(-1,86);top.Height=34;list.Children.Add(top);
            var host=Text(feeds[j].name,23,White);host.FontFamily=new FontFamily("Bahnschrift SemiCondensed, Segoe UI");host.FontWeight=FontWeights.SemiBold;Put(top,host,0);
            var src=disk?f.storage:f.snapshot;var time=Text(src==null?L.T("Waiting"):Stamp(src.at),13,Gray,true);time.HorizontalAlignment=HorizontalAlignment.Right;Put(top,time,1);
            double[] widths=disk?new double[]{-1.35,-1.02,-1.12,-.95}:new double[]{61,-1.32,-1.05,-.75};
            string[] titles=disk?new[]{L.T("Mount / type"),L.T("Available"),L.T("Used / total"),L.T("Usage")}:new[]{"GPU",L.T("Users"),L.T("VRAM used"),L.T("Utilization")};
            var columns=Columns(widths);for(int i=0;i<titles.Length;i++)Put(columns,Text(titles[i],11.5,Gray),i);
            list.Children.Add(Line(columns,30));
            if(!disk){
                foreach(var c in fresh[j]?f.snapshot.cards:new Card[0]){
                    var r=Columns(widths);
                    var gpu=new StackPanel{Orientation=Orientation.Horizontal};
                    var number=Text(c.index.ToString("D2"),15,White,true);number.Width=34;
                    gpu.Children.Add(number);
                    var processButton=ProcessButton(f,c);
                    gpu.Children.Add(processButton);
                    Put(r,gpu,0);
                    if(processServer==f.server.Id&&processIndex==c.index){
                        nextProcessAnchor=processButton;
                        nextProcessCard=c;
                    }
                    var info=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,6,0)};
                    string users=c.pids==0?"—":c.users;
                    var account=Text(users,13,White);account.ToolTip=users;info.Children.Add(account);
                    info.Children.Add(Text(c.free_since>0?L.T("Idle"):c.pids>0?L.T("In use"):L.T("Pending"),11,c.free_since>0?"#FF91E6A4":Gray));Put(r,info,1);
                    Put(r,Meter(c.used.ToString("N0")+" MiB",c.used/(double)Math.Max(1,c.total)),2);
                    Put(r,Meter(c.util+"%",c.util/100.0),3);list.Children.Add(Line(r,48));
                }
            } else if(src!=null && src.disks!=null){
                foreach(var d in src.disks){
                    var r=Columns(widths);var loc=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                    var mount=Text(d.mount,13.5,White,true);mount.ToolTip=d.mount;loc.Children.Add(mount);loc.Children.Add(Text(d.kind,11,Gray,true));Put(r,loc,0);
                    bool ok=String.IsNullOrEmpty(d.error);Put(r,Text(ok?Space(d.avail):L.T("Query failed"),13,White,true),1);
                    var totals=new StackPanel{VerticalAlignment=VerticalAlignment.Center};totals.Children.Add(Text(ok?Space(d.used):"—",12.5,White,true));
                    totals.Children.Add(Text(ok?Space(d.total):"—",11.5,Gray,true));Put(r,totals,2);
                    Put(r,Meter(ok?d.percent+"%":"—",ok?d.percent/100.0:0),3);
                    var row=Line(r,57);if(!ok)row.ToolTip=d.error;list.Children.Add(row);
                }
            }
            string details=disk?f.diskMessage:f.error;
            if(src!=null && String.IsNullOrEmpty(details))details=src.error??(disk?
                (src.disks!=null && src.disks.Any(d=>d.error!=null)?L.T("Partial disk data"):L.T("Ready")):L.T("Ready"));
            var tools=new WrapPanel{Margin=new Thickness(0,9,0,0)};list.Children.Add(tools);
            string action=f.server.Id;var repair=Btn("repair-"+action,L.T(disk?"Repair storage":"Install / repair"),tools);
            repair.IsEnabled=!f.busy;
            buttons.Remove("repair-"+action);
            var query=Btn("query-"+action,L.T("Refresh"),tools);query.IsEnabled=!f.busy;buttons.Remove("query-"+action);
            var footer=Text(details.Trim(),12,Gray);footer.Margin=new Thickness(0,10,0,0);footer.TextWrapping=TextWrapping.Wrap;footer.ToolTip=details;list.Children.Add(footer);
        }
        if(nextProcessAnchor==null)CloseProcesses();
        else AnchorProcesses(nextProcessAnchor,nextProcessCard);
    }
    sealed class ModuleFrame : FrameworkElement {
        protected override void OnRender(DrawingContext dc) {
            double w=ActualWidth-.5,h=ActualHeight-.5;
            if(w<40||h<30)return;
            var g=new StreamGeometry();
            using(var c=g.Open()){
                c.BeginFigure(new Point(.5,.5),true,true);
                c.PolyLineTo(new[]{new Point(w-18,.5),new Point(w,18),new Point(w,h),new Point(12,h),new Point(.5,h-12)},true,false);
            }
            dc.DrawGeometry(new LinearGradientBrush(BColor("#2665677D"),BColor("#12667080"),55.0),new Pen(B("#4BBDC0D0"),1),g);
            dc.DrawLine(new Pen(B("#CFFF637C"),2),new Point(1,1),new Point(48,1));
            for(int i=0;i<3;i++)dc.DrawLine(new Pen(B("#6BB2A4B6"),1.25),new Point(w-53+i*5,5),new Point(w-49+i*5,1));
        }
    }
}
