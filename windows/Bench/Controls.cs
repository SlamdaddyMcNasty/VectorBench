using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;

namespace VectorBench;

public partial class MainWindow
{
    Window Popup(string title,StackPanel body,int width) => new()
    {
        Owner=this,Title=title,Background=Background,Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},
        Width=width,MaxHeight=SystemParameters.WorkArea.Height-20,
        SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,
        WindowStartupLocation=WindowStartupLocation.CenterOwner,Opacity=Opacity,ShowInTaskbar=false
    };


    string? dllPath=HackRF.FindLibrary();
    const string Filter="Vector Bench project|*.vb2.json|JSON|*.json";
    void Open()
    {
        Stop();
        var file=new OpenFileDialog{Filter=Filter};
        if(file.ShowDialog(this)!=true)return;
        try{
            if(new FileInfo(file.FileName).Length>67108864)throw new ArgumentException("Project exceeds 64 MiB.");
            var p=Session.Decode(File.ReadAllText(file.FileName));
            foreach(var t in p.Tracks)ValidateTrack(t);
            project=p;zoom=1;Select(0,0);
            Title="Vector Bench   /   "+Path.GetFileName(file.FileName);
        }catch(Exception ex){MessageBox.Show(this,ex.Message,"Cannot open project");}
    }
    void Save()
    {
        Stop();
        var file=new SaveFileDialog{Filter=Filter,FileName="Bench.vb2.json",DefaultExt=".vb2.json"};
        if(file.ShowDialog(this)!=true)return;
        try{
            if(project.Tracks.Sum(t=>t.Steps.Sum(s=>(long)(s.Signal.Extra?.File?.Length??0)))>60000000)
                throw new ArgumentException("Too much embedded IQ for one project. Remove some imported steps.");
            var json=project.Encode();
            if(json.Length>67108864)throw new ArgumentException("Project exceeds 64 MiB.");
            File.WriteAllText(file.FileName,json);
            Title="Vector Bench   /   "+Path.GetFileName(file.FileName);
        }catch(Exception ex){MessageBox.Show(this,ex.Message,"Cannot save project");}
    }
    static void ValidateTrack(Track t)
    {
        foreach(var s in t.Steps.Distinct())Signals.Generate(s.Wave,t.Rate,s.Offset,s.Peak,s.Signal);
    }
    void Editor(string title,Func<StackPanel,Action> build)
    {
        Stop();
        var body=new StackPanel{Margin=new(16)};
        var win=Popup(title,body,520);
        var apply=build(body);
        var error=Label("",Gold);error.TextWrapping=TextWrapping.Wrap;
        body.Children.Add(error);
        body.Children.Add(Row(ActionButton("Apply",()=>{
            try{apply();win.Close();}catch(Exception ex){error.Text=ex.Message;}
        },true),ActionButton("Cancel",win.Close)));
        win.ShowDialog();
    }
    static TextBox Field(StackPanel panel,string caption,object number,string hint="",Func<decimal,string?>? rule=null)
    {
        var input=Input(number.ToString()!);input.Width=135;
        if(number is not string)Numeric(input,caption,hint,rule);
        panel.Children.Add(Row(input,Label(caption,Text),Hint(hint.Length>0?hint:Explain(caption))));
        return input;
    }
    void LaneEdit(int n)=>Editor($"Lane {LaneName(n)}   /   Timing & tuning",panel=>{
        var t=project.Tracks[n];
        var rate=Choice(Session.Rates.Select(x=>(x/1e6).ToString()).ToArray(),Array.IndexOf(Session.Rates,t.Rate));
        panel.Children.Add(Row(rate,Label("Sample rate • MS/s",Text)));
        var center=Field(panel,"Center frequency • MHz",t.LO/1000000m);
        var gain=Field(panel,"TX VGA • dB",t.Gain,"Variable gain amplifier, 0–47 dB.");
        var delay=Numeric(Input(t.Delay.ToString()),"Delay");
        var units=Choice(Enum.GetNames<DelayUnit>(),(int)t.Unit);
        panel.Children.Add(Row(delay,units,Label("Delay each pass",Text),Hint(Explain("Delay"))));
        panel.Children.Add(Label("Delay rounds to whole samples. Shorter lanes end in idle.",Muted));
        return ()=>{
            var next=t with {Rate=Session.Rates[rate.SelectedIndex],LO=checked((long)Math.Round(decimal.Parse(center.Text)*1000000)),
                Gain=int.Parse(gain.Text),Delay=decimal.Parse(delay.Text),Unit=(DelayUnit)units.SelectedIndex};
            Commit(n,next,n==lane?index:0);
        };
    });
    void Commit(int n,Track t,int selected)
    {
        var tracks=project.Tracks.ToArray();tracks[n]=t;
        var candidate=project with {Tracks=tracks};
        candidate.Compile();ValidateTrack(t);
        project=candidate;zoom=1;Select(n,selected);
    }
    void StepEdit(bool append)=>Editor($"Lane {LaneName(lane)}   /   {(append?"New step":"Step "+(index+1))}",panel=>{
        var s=Current.Steps[index];
        var mode=Choice(Enum.GetNames<Wave>(),(int)s.Wave);mode.Width=135;
        panel.Children.Add(Row(mode,Label("Modulation",Teal)));
        var ms=Field(panel,"Dwell • "+durationUnits.Text,s.Ms/MsUnit,rule:v=>
            v<.001m/MsUnit||v>3600000m/MsUnit?"Dwell must be between 1 µs and 1 hour.":null);
        var offset=Field(panel,"Frequency offset • "+frequencyUnits.Text,s.Offset/HzUnit,rule:v=>
            Math.Abs((double)v)*HzUnit>Current.Rate*.4?$"Stay within ±{Current.Rate*.4/HzUnit:g} {frequencyUnits.Text} at this sample rate.":null);
        var peak=Field(panel,"Peak • FS",s.Peak,"Fraction of digital full scale, above 0 through 1.");
        var sub=new StackPanel();panel.Children.Add(sub);
        var p=s.Signal;
        TextBox Param(string caption,object v)=>Field(sub,caption,v);
        var baud=Param("Symbol rate • kBd",p.Baud/1000);
        var alpha=Param("Root raised cosine rolloff",p.Alpha);
        var seed=Param("Data seed",p.Seed);
        var tone=Param("Modulating tone • kHz",p.Tone/1000);
        var dev=Param("Peak deviation • kHz",p.Deviation/1000);
        var depth=Param("AM depth • 0–1",p.Depth);
        var span=Param("Chirp span • kHz",p.Span/1000);
        var sweeps=Param("Sweeps • power of two",p.Sweeps);
        var pm=Param("Phase index • rad",p.Index);
        var extra=p.Extra??new Extras();
        var bt=Param("Gaussian BT • 0.1–1",extra.BT);
        var fft=Param("FFT size",extra.Fft);
        var carriers=Param("Active carriers",extra.Carriers);
        var cp=Param("Cyclic prefix • samples",extra.Cp);
        var period=Param("Period • µs",extra.Period);
        var width=Param("Pulse width • µs",extra.Width);
        var rise=Param("Rise • µs",extra.Rise);
        var fall=Param("Fall • µs",extra.Fall);
        var tones=Param("kHz weight deg",extra.Tones);
        tones.Width=310;tones.ToolTip="Separate tones with semicolons. Use decimal points.";
        var fileInfo=Label(extra.File==null?"Choose interleaved IQ at this lane’s rate.":"Embedded IQ • reload to replace",Muted,12);
        var load=ActionButton("Import IQ…",()=>{
            try{
                var f=new OpenFileDialog{Filter="Interleaved IQ|*.cs8;*.cs16;*.cf32"};
                if(f.ShowDialog(Window.GetWindow(panel))!=true)return;
                var iq=Dsp.Import(f.FileName);
                extra=extra with {File=EncodeIQ(iq)};
                fileInfo.Text=$"{Path.GetFileName(f.FileName)}   •   {iq.Length/2:N0} pairs";
                ms.Text=(Math.Max(.001m,iq.Length*500m/Current.Rate)/MsUnit).ToString();
                offset.Text="0";
            }catch(Exception ex){MessageBox.Show(ex.Message);}
        });
        panel.Children.Add(Row(load,fileInfo));
        panel.Children.Add(ActionButton("Sweeps & impairments…",()=>Effects(extra,x=>extra=x)));
        void Show(){
            var w=(Wave)mode.SelectedIndex;
            bool digital=w==Wave.QPSK||(int)w is >=10 and <=25;
            bool ofdm=w is Wave.OFDM_QAM16 or Wave.OFDM_QPSK,pulse=w==Wave.Pulse;
            ((WrapPanel)load.Parent).Visibility=w==Wave.IQ_File?Visibility.Visible:Visibility.Collapsed;
            bool fsk=w is Wave.FSK2 or Wave.FSK4 or Wave.FSK8;
            bool[] show=[digital||w==Wave.GMSK,digital&&!fsk&&w!=Wave.MSK,true,w==Wave.FM||(int)w is >=5 and <=9,
                w==Wave.FM||fsk,w==Wave.AM,w==Wave.Chirp,w==Wave.Chirp,w==Wave.PM,
                w==Wave.GMSK,ofdm,ofdm,ofdm,pulse,pulse,pulse,pulse,w==Wave.Multitone];
            for(int j=0;j<show.Length;j++)sub.Children[j].Visibility=show[j]?Visibility.Visible:Visibility.Collapsed;
        }
        mode.SelectionChanged+=(_,_)=>Show();Show();
        return ()=>{
            double D(TextBox field)=>double.Parse(field.Text);
            var w=(Wave)mode.SelectedIndex;
            var next=extra with {BT=D(bt),Fft=int.Parse(fft.Text),Carriers=int.Parse(carriers.Text),Cp=int.Parse(cp.Text),
                Period=D(period),Width=D(width),Rise=D(rise),Fall=D(fall),Tones=tones.Text,File=w==Wave.IQ_File?extra.File:null};
            var signal=new SignalSettings(D(baud)*1000,D(alpha),D(tone)*1000,D(dev)*1000,D(depth),D(span)*1000,
                int.Parse(sweeps.Text),uint.Parse(seed.Text),D(pm),next==new Extras()?null:next);
            var step=new Step(w,decimal.Parse(ms.Text)*MsUnit,D(offset)*HzUnit,D(peak),signal);
            var steps=Current.Steps.ToList();
            if(append)steps.Add(step);else steps[index]=step;
            Commit(lane,Current with {Steps=steps},append?steps.Count-1:index);
        };
    });
}
