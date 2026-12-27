using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Markup;
namespace VectorBench;

public partial class MainWindow
{
    static readonly ControlTemplate SelectShape=(ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="ComboBox">
          <Grid>
            <ToggleButton Focusable="False" ClickMode="Press" IsChecked="{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}">
              <ToggleButton.Template>
                <ControlTemplate TargetType="ToggleButton">
                  <Border Name="edge" CornerRadius="3" BorderThickness="1" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}"/>
                  <ControlTemplate.Triggers>
                    <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="edge" Property="BorderBrush" Value="#2DB7AC"/></Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </ToggleButton.Template>
            </ToggleButton>
            <DockPanel IsHitTestVisible="False" Margin="7,6">
              <TextBlock DockPanel.Dock="Right" Text="⌄" Foreground="{TemplateBinding Foreground}"/>
              <ContentPresenter Content="{TemplateBinding SelectionBoxItem}" VerticalAlignment="Center"/>
            </DockPanel>
            <Popup Name="PART_Popup" Placement="Bottom" AllowsTransparency="True" Focusable="False" IsOpen="{TemplateBinding IsDropDownOpen}">
              <Border MinWidth="{Binding ActualWidth,RelativeSource={RelativeSource TemplatedParent}}" MaxHeight="320" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="1">
                <ScrollViewer VerticalScrollBarVisibility="Auto"><ItemsPresenter/></ScrollViewer>
              </Border>
            </Popup>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value="0.6"/></Trigger>
            <Trigger Property="IsKeyboardFocusWithin" Value="True"><Setter Property="BorderBrush" Value="#2DB7AC"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);
    static Style OptionShape {
        get {
            var s=new Style(typeof(ComboBoxItem));
            // Styles freeze brush values when the first dropdown opens. Keep the theme palette mutable.
            s.Setters.Add(new Setter(ForegroundProperty,new System.Windows.Data.Binding{Source=Text}));
            s.Setters.Add(new Setter(PaddingProperty,new Thickness(7,5,7,5)));
            foreach(var property in new[]{ComboBoxItem.IsHighlightedProperty,ComboBoxItem.IsSelectedProperty}){
                var t=new Trigger{Property=property,Value=true};
                t.Setters.Add(new Setter(ForegroundProperty,Brushes.Black));
                t.Setters.Add(new Setter(BackgroundProperty,Brushes.LightCyan));
                s.Triggers.Add(t);
            }
            return s;
        }
    }
    static readonly ControlTemplate KeyShape=(ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="Button">
          <Border Name="plate" Background="{TemplateBinding Background}" CornerRadius="4" BorderThickness="1"
              BorderBrush="Transparent" Padding="{TemplateBinding Padding}" SnapsToDevicePixels="True">
            <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True">
              <Setter TargetName="plate" Property="BorderBrush" Value="{Binding Foreground, RelativeSource={RelativeSource TemplatedParent}}"/>
            </Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="plate" Property="BorderBrush" Value="#2DB7AC"/></Trigger>
            <Trigger Property="IsPressed" Value="True"><Setter TargetName="plate" Property="Opacity" Value="0.68"/></Trigger>
            <Trigger Property="IsEnabled" Value="False"><Setter TargetName="plate" Property="Opacity" Value="0.45"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);
    static TextBlock Hint(string message){
        var icon=Label("ⓘ",Teal,15);
        icon.ToolTip=message;icon.Cursor=Cursors.Help;
        ToolTipService.SetShowDuration(icon,30000);ToolTipService.SetInitialShowDelay(icon,150);
        return icon;
    }
    static string Explain(string caption)=>caption switch{
        var s when s.Contains("Dwell")=>"Duration of this waveform step. Timing rounds to sample boundaries.",
        var s when s.Contains("Frequency offset")=>"Signed frequency shift from the lane local oscillator. The usable range depends on sample rate and signal bandwidth.",
        var s when s.Contains("Center frequency")=>"Local oscillator tuning. MHz means millions of cycles per second.",
        var s when s.Contains("rolloff")=>"RRC means root raised cosine. Excess bandwidth as a fraction of symbol rate, above zero through one.",
        var s when s.Contains("Symbol rate")=>"kBd is thousands of symbols per second. The generator snaps to a whole number per periodic table.",
        var s when s.Contains("Delay")=>"Leading zero IQ on each pass. The delay rounds to an integer number of samples.",
        var s when s.Contains("Gaussian")=>"BT is Gaussian filter bandwidth multiplied by symbol duration.",
        var s when s.Contains("FFT")=>"Fast Fourier transform size in samples. Use a power of two.",
        var s when s.Contains("VGA")=>"Variable gain amplifier. TX gain uses integer dB steps.",
        var s when s.Contains("AWGN")=>"Additive white Gaussian noise, specified by signal-to-noise ratio in decibels. Zero disables it.",
        var s when s.Contains("seed",StringComparison.OrdinalIgnoreCase)=>"Unsigned integer for repeatable symbols and noise.",
        var s when s.Contains("Peak")=>"Digital peak amplitude as a fraction of full scale.",
        var s when s.Contains("DC")=>"Constant offset in the in-phase or quadrature channel, relative to the clean peak.",
        _=>caption
    };
    static TextBox Numeric(TextBox box,string caption,string help="",Func<decimal,string?>? rule=null)
    {
        bool whole=caption.StartsWith("Passes")||caption.StartsWith("TX limit")||caption.Contains("FFT")||
            caption.Contains("VGA")||caption.Contains("seed",StringComparison.OrdinalIgnoreCase)||caption.Contains("Sweeps")||
            caption.Contains("carriers")||caption.Contains("prefix")||caption.Contains("stride")||caption.Contains("Start sample");
        string description=(help.Length>0?help:Explain(caption))+"\nFocus the field and scroll or use ↑ ↓. Shift ×10"+(whole?".":", Ctrl ×0.1.");
        string? Issue(decimal v){
            if(whole&&v!=decimal.Truncate(v))return "Use a whole number.";
            if(rule!=null)return rule(v);
            if(caption.Contains("Center frequency")&&v is <1 or >6000)return "Choose 1–6000 MHz.";
            if(caption.Contains("VGA")&&v is <0 or >47)return "TX VGA accepts 0–47 dB.";
            if((caption.Contains("Peak • FS")||caption.Contains("rolloff"))&&(v<=0||v>1))return "Choose a value above 0 through 1.";
            if(caption.Contains("AM depth")&&v is <0 or >1)return "Choose 0–1.";
            if(caption.Contains("Gaussian")&&v is <.1m or >1)return "Choose BT from 0.1 to 1.";
            if(caption.Contains("seed",StringComparison.OrdinalIgnoreCase)&&v is <0 or >uint.MaxValue)return "Use 0–4294967295.";
            if(caption.Contains("FFT")&&(v is <32 or >4096||((int)v&((int)v-1))!=0))return "Use a power of two from 32 to 4096.";
            if(caption.Contains("Sweeps")&&(v is <1 or >4096||((int)v&((int)v-1))!=0))return "Use a power of two from 1 to 4096.";
            if(caption.Contains("carriers")&&(v<2||v%2!=0))return "Choose an even number below FFT size.";
            if(caption.Contains("Delay")&&v<0)return "Delay cannot be negative.";
            if(caption.Contains("Passes")&&v is <0 or >100000)return "Use 0–100000 passes.";
            if((caption.StartsWith("TX limit")||caption.StartsWith("RX length"))&&v is <0 or >86400)return "Use 0–86400 seconds.";
            if((caption.StartsWith("Dwell")||caption.Contains("Symbol rate")||caption.Contains("BW kHz")||caption.Contains("stride"))&&v<=0)return "Use a positive number.";
            return null;
        }
        bool Read(out decimal v)=>decimal.TryParse(box.Text,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.CurrentCulture,out v);
        void Check(){
            var issue=Read(out var v)?Issue(v):"Enter a finite number.";
            bool unlimited=v==0&&(caption=="Passes"||caption.StartsWith("TX limit")||caption.StartsWith("RX length"));
            box.BorderBrush=issue!=null?Brushes.IndianRed:unlimited?Gold:Teal;
            box.ToolTip=issue!=null?"Invalid • "+issue+"\n"+description:unlimited?"Unlimited • this field sets no stop limit.\n"+description:
                "Valid numeric entry • related settings are checked on Apply.\n"+description;
        }
        void Adjust(int sign){
            if(!Read(out var value))return;
            decimal step=caption.Contains("Peak • FS")||caption.Contains("rolloff")||caption.Contains("depth")?.01m:
                caption.Contains("frequency • MHz")?.1m:1;
            if(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))step*=10;
            if(!whole&&Keyboard.Modifiers.HasFlag(ModifierKeys.Control))step/=10;
            try{
                var next=value+sign*step;
                if(caption.Contains("FFT")||caption.Contains("Sweeps"))next=sign>0?value*2:value/2;
                if(caption.Contains("carriers"))next=value+sign*step*2;
                box.Text=next.ToString("G29");box.SelectAll();
            }catch(OverflowException){}
        }
        box.TextChanged+=(_,_)=>Check();
        box.PreviewMouseWheel+=(_,e)=>{if(box.IsKeyboardFocusWithin){Adjust(Math.Sign(e.Delta));e.Handled=true;}};
        box.PreviewKeyDown+=(_,e)=>{if(e.Key is Key.Up or Key.Down){Adjust(e.Key==Key.Up?1:-1);e.Handled=true;}};
        ToolTipService.SetInitialShowDelay(box,250);ToolTipService.SetShowDuration(box,30000);Check();
        return box;
    }
}
