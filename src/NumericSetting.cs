using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Markup;

// Shared by every editable numeric preference. The editor preserves exact integers.
sealed class NumericSetting : Grid {
    public readonly TextBox Editor;
    readonly Slider slider;
    readonly int min,max;
    readonly bool logarithmic;
    bool updating;
    public event Action<int> Changed;
    internal static Slider CreateSlider(double ticks){
        var slider=new Slider{Minimum=0,Maximum=ticks,TickFrequency=1,IsSnapToTickEnabled=true,
            IsMoveToPointEnabled=true,SmallChange=1,LargeChange=10,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,12,0)};
        slider.Template=(ControlTemplate)XamlReader.Parse(
            "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Slider'><Grid Background='Transparent'><Border Height='4' VerticalAlignment='Center' CornerRadius='2' Background='#477D8186'/><Track x:Name='PART_Track'><Track.DecreaseRepeatButton><RepeatButton Command='Slider.DecreaseLarge'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Height='4' Background='#AFCED1D4' CornerRadius='2'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton><Track.Thumb><Thumb Width='14' Height='14'><Thumb.Template><ControlTemplate TargetType='Thumb'><Ellipse Fill='#FFF0F1F2' Stroke='#FFB4B8BC' StrokeThickness='1'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb><Track.IncreaseRepeatButton><RepeatButton Command='Slider.IncreaseLarge' Opacity='0'/></Track.IncreaseRepeatButton></Track></Grid></ControlTemplate>");
        return slider;
    }
    public NumericSetting(string label,int minimum,int maximum,int initial,TextBox editor=null){
        min=minimum;max=maximum;logarithmic=min>0 && max/min>100;
        ColumnDefinitions.Add(new ColumnDefinition());
        ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(78)});
        slider=CreateSlider(logarithmic?1000:max-min);
        Editor=editor??new TextBox();Editor.MinHeight=25;Editor.VerticalContentAlignment=VerticalAlignment.Center;
        AutomationProperties.SetName(slider,L.T(label));AutomationProperties.SetName(Editor,L.T(label));
        Children.Add(slider);SetColumn(Editor,1);Children.Add(Editor);
        slider.ValueChanged+=(s,e)=>{
            if(updating)return;
            int n=logarithmic?(int)Math.Round(min*Math.Pow((double)max/min,slider.Value/1000)):min+(int)slider.Value;
            Editor.Text=n.ToString();
        };
        Editor.TextChanged+=(s,e)=>{
            int n;if(!Int32.TryParse(Editor.Text,out n)||n<min||n>max)return;
            updating=true;slider.Value=logarithmic?1000*Math.Log((double)n/min)/Math.Log((double)max/min):n-min;updating=false;
            if(Changed!=null)Changed(n);
        };
        Editor.Text=initial.ToString();
    }
    public bool TryValue(out int n){return Int32.TryParse(Editor.Text,out n)&&n>=min&&n<=max;}
}

