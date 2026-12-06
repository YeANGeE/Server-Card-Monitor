using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

sealed class OpacitySetting : Grid {
    readonly Slider slider=NumericSetting.CreateSlider(100);
    readonly TextBox editor=new TextBox{MinHeight=25,VerticalContentAlignment=VerticalAlignment.Center};
    int maximum;
    decimal requested;
    bool updating;
    public event Action<double> Changed;
    public OpacitySetting(int limit,double value){
        ColumnDefinitions.Add(new ColumnDefinition());
        ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(78)});
        string caption=L.T("Background transparency");
        AutomationProperties.SetName(slider,caption);AutomationProperties.SetName(editor,caption);
        Children.Add(slider);SetColumn(editor,1);Children.Add(editor);
        slider.ValueChanged+=(s,e)=>{
            if(updating)return;
            requested=maximum*(decimal)Math.Round(slider.Value)/100m;
            Render(true);
        };
        editor.TextChanged+=(s,e)=>{
            decimal input;
            if(updating||!Read(out input))return;
            requested=input;Render(false);
        };
        editor.LostKeyboardFocus+=(s,e)=>{decimal input;if(Read(out input))Render(true);};
        requested=(decimal)value;SetLimit(limit);
    }
    bool Read(out decimal n){
        const NumberStyles format=NumberStyles.AllowDecimalPoint;
        string s=editor.Text.Trim();
        bool parsed=decimal.TryParse(s,format,CultureInfo.CurrentCulture,out n)||
            decimal.TryParse(s,format,CultureInfo.InvariantCulture,out n);
        return parsed&&n>=0&&n<=maximum;
    }
    decimal Snapped(){
        if(maximum==0)return 0;
        decimal n=Math.Max(0,Math.Min(requested,maximum));
        return maximum*Math.Round(100m*n/maximum,MidpointRounding.AwayFromZero)/100m;
    }
    void Render(bool formatEditor){
        decimal n=Snapped();updating=true;
        slider.Value=maximum==0?0:(double)(100m*n/maximum);
        if(formatEditor)editor.Text=n.ToString("0.##",CultureInfo.CurrentCulture);
        updating=false;
        if(Changed!=null)Changed((double)n);
    }
    public void SetLimit(int limit){
        maximum=limit;slider.IsEnabled=maximum>0;editor.IsEnabled=maximum>0;Render(true);
    }
    public bool TryValue(out double n){
        decimal input;n=(double)Snapped();return Read(out input);
    }
}

