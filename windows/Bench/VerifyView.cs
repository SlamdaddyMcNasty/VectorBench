using System.IO;
using Path=System.IO.Path;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;
using Complex=System.Numerics.Complex;
namespace VectorBench;

public partial class MainWindow
{
    CheckInput[] paired=[];
    string captureNote="Run a paired TX/RX sequence with matching LO and rate.";
    static readonly Brush Good=ColorOf("#41DDAA"),Bad=ColorOf("#FF5268");

    string[] offlineFiles=[];
    static Image ErrorsPlot(CheckResult r,SymbolScore s){
        const int n=460;
        var pixels=new byte[n*n*4];
        for(int i=0;i<n*n;i++){
            bool axis=i%n==n/2||i/n==n/2;
            pixels[i*4]=(byte)(axis?95:34);pixels[i*4+1]=(byte)(axis?70:22);pixels[i*4+2]=(byte)(axis?53:11);
        }
        void Dot(Complex z,int radius,byte red,byte g,byte b,bool cross=false){
            int x=(int)Math.Round(n/2+z.Real*155),y=(int)Math.Round(n/2-z.Imaginary*155);
            for(int i=-radius;i<=radius;i++)for(int j=-radius;j<=radius;j++){
                if(cross&&i*j!=0||!cross&&i*i+j*j>radius*radius)continue;
                if(x+i<0||x+i>=n||y+j<0||y+j>=n)continue;
                int p=4*((y+j)*n+x+i);pixels[p]=b;pixels[p+1]=g;pixels[p+2]=red;
            }
        }
        foreach(bool wrong in new[]{false,true})for(int i=0;i<s.Points.Count;i++)if(s.Bad[i]==wrong){
            if(wrong)Dot(s.Points[i],2,255,82,104);else Dot(s.Points[i],1,65,221,170);
        }
        foreach(var target in Decisions.Grid(r.Input.Step.Wave))Dot(target,3,255,211,98,true);
        var image=Raster(n,n,pixels,double.NaN,double.NaN);image.Stretch=Stretch.Uniform;
        image.ToolTip=$"First {s.Points.Count:N0} scored symbols. Green correct, red incorrect, gold ideal. Points outside ±1.48 are clipped to the view.";
        return image;
    }
    static Viewbox Eye(CheckResult r,bool q){
        var c=new Canvas{Width=520,Height=160,Background=Base,ClipToBounds=true};
        for(int k=0;k<=4;k++)c.Children.Add(new Line{X1=130*k,X2=130*k,Y2=160,Stroke=k==2?Gold:GridLine,StrokeThickness=1});
        c.Children.Add(new Line{X2=520,Y1=80,Y2=80,Stroke=GridLine});
        foreach(var trace in r.Eyes){
            var line=new Polyline{Stroke=q?Gold:Teal,StrokeThickness=1.1,Opacity=.28};
            for(int i=0;i<trace.Length;i++)line.Points.Add(new Point(i*520.0/64,80-48*(q?trace[i].Imaginary:trace[i].Real)));
            c.Children.Add(line);
        }
        return new Viewbox{Child=c,Stretch=Stretch.Fill,Margin=new(6,0,6,5)};
    }
    sealed record VerificationRow(CheckInput Data,CheckResult? Result,string Reason);
    void Verify(bool demo=false){
        if(busy)return;
        Stop();Leave();Page(5);
        var host=new DockPanel{Margin=new(6),MinHeight=605};
        surface.Content=new ScrollViewer{Content=host,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var top=new StackPanel();
        DockPanel.SetDock(top,Dock.Top);host.Children.Add(top);
        var source=Choice(["Paired sweep","Last RX + step","Simulation","IQ files"],demo?2:0);source.Width=155;
        var copies=Choice(["1×","2×","4×","8×","16×","32×"],0);copies.Width=80;
        copies.ToolTip="Coherently average aligned copies before slicing. Increasing the factor reduces the number of independent decisions.";
        var viewMode=Choice(["Compare","ADC histogram","Magnitude / phase","Eyes"],0);viewMode.Width=172;
        var metrics=Label("",Muted,13);metrics.TextWrapping=TextWrapping.Wrap;
        metrics.ToolTip="Varying and repeatable RMS errors use aligned individual copies before averaging. Variation can include phase and timing changes. Histogram uses 8-bit equivalent bins.";
        CancellationTokenSource? work=null;
        var eq=new CheckBox{Content="Adaptive EQ",Foreground=Text,Margin=new(8),VerticalAlignment=VerticalAlignment.Center,
            ToolTip="Fit a five-tap complex equalizer on the first quarter of each block. Off uses a single fitted gain. Training symbols are excluded from scoring."};
        var limit=Numeric(Input("0"),"BER limit","Maximum observed bit error fraction, 0 to 1. Zero requires no observed errors.",v=>v is <0 or >1?"Enter 0 through 1.":null);
        var start=Numeric(Input("0"),"Start sample","First IQ pair of the retained RX buffer.");
        var context=Label("",Muted,13);context.TextWrapping=TextWrapping.Wrap;
        var summary=Label("",Teal,15);summary.TextWrapping=TextWrapping.Wrap;
        var table=new StackPanel{Background=Panel};
        var scroller=new ScrollViewer{MaxHeight=222,Content=table,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var detail=Label("",Text,13);detail.TextWrapping=TextWrapping.Wrap;
        var charts=new Grid{MinHeight=246};
        charts.ColumnDefinitions.Add(new ColumnDefinition{Width=new(4,GridUnitType.Star)});
        charts.ColumnDefinitions.Add(new ColumnDefinition{Width=new(6,GridUnitType.Star)});
        List<VerificationRow> rows=[];
        int selected=0,epoch=0;
        var export=ActionButton("Export CSV",Export);
        var iq=ActionButton("Save step IQ",()=>{
            if(selected<0||selected>=rows.Count)return;
            var x=rows[selected].Data;
            string ext=x.Source=="File CS16"?"cs16":x.Source=="File CF32"?"cf32":"cs8";
            var file=new SaveFileDialog{Filter=$"Interleaved IQ|*.{ext}",FileName=$"Step-{x.Number:D2}-{x.Step.Wave}-{x.Rate}sps.{ext}"};
            try{if(file.ShowDialog(this)==true)Dsp.Export(file.FileName,x.Data);}
            catch(Exception ex){summary.Text=ex.Message;}
        });
        iq.ToolTip="Save the original capture for the selected step, including a failed acquisition.";
        var run=ActionButton("Verify all",()=>{},true);
        run.Click+=(_,_)=>Calculate();
        var load=ActionButton("Load IQ…",()=>{
            var f=new OpenFileDialog{Multiselect=true,Filter="IQ captures|*.cs8;*.cs16;*.cf32"};
            if(f.ShowDialog(this)!=true)return;
            if(f.FileNames.Length>12){summary.Text="Open up to 12 files together.";return;}
            offlineFiles=f.FileNames;start.Text="0";
            if(source.SelectedIndex==3)Calculate();else source.SelectedIndex=3;
        });
        load.ToolTip="Open the TX project first. Step-nn-format-ratesps files match by step. Other files use the selected TX step.";
        top.Children.Add(Row(source,load,Label("Start pair",Muted,12),start,run,export,iq));
        top.Children.Add(Row(Label("Combine",Teal),copies,eq,Label("BER limit",Muted,12),limit,Label("Plots",Muted,12),viewMode));
        top.Children.Add(context);top.Children.Add(scroller);top.Children.Add(summary);top.Children.Add(detail);top.Children.Add(metrics);
        void Fit(){
            charts.Height=Math.Max(246,surface.ActualHeight-top.ActualHeight-22);
        }
        top.SizeChanged+=(_,_)=>Fit();
        host.SizeChanged+=(_,_)=>Fit();
        host.Children.Add(charts);
        void Show(VerificationRow row){
            charts.Children.Clear();
            bool split=viewMode.SelectedIndex==3;
            charts.ColumnDefinitions[0].Width=new(split?4:5,GridUnitType.Star);
            charts.ColumnDefinitions[1].Width=new(split?6:5,GridUnitType.Star);
            if(row.Result is not {} r){detail.Text=row.Reason;return;}
            detail.Text=$"Step {row.Data.Number}    /    {row.Data.Step.Wave}     •     LOCKED     •     Wide {r.Wide:F3}     •     Channel {r.Channel:F3}     •     Min pilot {r.Lock:F4}     •     Lag {r.Delay} pairs     •     Carrier {r.Hz:+0.00;-0.00;0} Hz     •     Phase {r.Phase:F1}°     •     {(eq.IsChecked==true?"5 taps":"1 tap")}";
            var stats=r.Stats;
            string estimate=stats.Varying.HasValue?$"Varying {stats.Varying:P2}   /   Repeatable {stats.Repeatable:P2}":"Need ≥2 copies for error split";
            metrics.Text=$"{stats.Frames} blocks   •   {stats.Copies}×    /    Pre-combine RMS    {estimate}     •     Input peak {stats.Level.Peak:P1}    RMS {stats.Level.Rms:P1}    {stats.Level.Rails:N0} rail pairs";
            if(viewMode.SelectedIndex!=3){Diagnostics(charts,r,viewMode.SelectedIndex,eq.IsChecked==true);return;}
            var scatter=new DockPanel{Background=Panel,Margin=new(0,0,4,0)};
            var key=Row(Label("DECISIONS",Text,12),Label("● Correct",Good,12),Label("● Error",Bad,12),Label("+ Ideal",Gold,12));
            DockPanel.SetDock(key,Dock.Top);scatter.Children.Add(key);scatter.Children.Add(ErrorsPlot(r,r.Stats.Selected));charts.Children.Add(scatter);
            var eyes=new Grid{Background=Panel,Margin=new(4,0,0,0)};
            Grid.SetColumn(eyes,1);charts.Children.Add(eyes);
            for(int i=0;i<2;i++){
                eyes.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
                eyes.RowDefinitions.Add(new RowDefinition());
                var title=Label((i==0?"I    /    In-phase":"Q    /    Quadrature")+"     •     Before combining    /    −1 to +1 symbol",i==0?Teal:Gold,12);
                Grid.SetRow(title,2*i);eyes.Children.Add(title);
                var eye=Eye(r,i==1);Grid.SetRow(eye,2*i+1);eyes.Children.Add(eye);
            }
        }
        void Render(){
            table.Children.Clear();charts.Children.Clear();detail.Text="";metrics.Text="";
            iq.IsEnabled=source.SelectedIndex!=2&&selected>=0&&selected<rows.Count&&rows[selected].Data.Data.Length>0;
            if(rows.Count==0)return;
            if(!double.TryParse(limit.Text,out double max)||!(max>=0&&max<=1)){summary.Text="Enter a BER limit from 0 to 1.";return;}
            Grid Line(string[] cells,Brush brush,bool header=false){
                var grid=new Grid();
                double[] widths=[1.25,1.28,1.56,1.08,1.52,1.06,1.06,1.04];
                for(int i=0;i<cells.Length;i++){
                    grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new(widths[i],GridUnitType.Star)});
                    var text=Label(cells[i],header?Muted:i==7?brush:Text,header?12:13);
                    text.Margin=new(8,4,3,4);text.TextTrimming=TextTrimming.CharacterEllipsis;text.ToolTip=cells[i];
                    Grid.SetColumn(text,i);grid.Children.Add(text);
                }
                return grid;
            }
            table.Children.Add(Line(["Step","Symbols","Symbol errors","SER","Bit errors / bits","BER","Ref EVM","Result"],Muted,true));
            var pass=new List<CheckResult>();
            for(int i=0;i<rows.Count;i++){
                int k=i;var row=rows[k];var r=row.Result;
                bool ok=r!=null&&r.Ber<=max;
                if(ok)pass.Add(r!);
                var name=$"{row.Data.Number:D2}   {row.Data.Step.Wave}";
                var g=Line(r==null?[name,"—","—","—","—","—","—",row.Reason.StartsWith("Need ")?"TOO SHORT":"NO LOCK"]:
                    [name,$"{r.Total:N0}",$"{r.Errors:N0}",$"{r.Ser:E2}",$"{r.WrongBits:N0} / {r.Bits:N0}",$"{r.Ber:E2}",$"{r.Evm:P2}",ok?"PASS":"FAIL"],ok?Teal:Gold);
                g.Background=i==selected?GridLine:Brushes.Transparent;
                g.Cursor=System.Windows.Input.Cursors.Hand;g.MouseLeftButtonDown+=(_,_)=>{selected=k;Render();};
                if(r==null)g.ToolTip=row.Reason;
                if(source.SelectedIndex==3&&i<offlineFiles.Length)g.ToolTip=Path.GetFileName(offlineFiles[i])+" "+row.Reason;
                table.Children.Add(g);
            }
            var highest=pass.MaxBy(r=>Verification.Bits(r.Input.Step.Wave));
            summary.Text=$"{pass.Count} / {rows.Count} meet observed BER limit    •    Highest passing format   {highest?.Input.Step.Wave.ToString()??"—"}    /    Select a row to inspect";
            Show(rows[selected]);
        }
        void Export(){
            if(!double.TryParse(limit.Text,out double threshold)||!(threshold>=0&&threshold<=1)){
                summary.Text="Enter a BER limit from 0 to 1.";return;
            }
            var file=new SaveFileDialog{Filter="Verification results|*.csv",FileName="Verification.csv"};
            if(file.ShowDialog(this)!=true)return;
            try{
                var lines=rows.Select((row,number)=>{
                    var s=row.Data;var r=row.Result;
                    var outcome=r==null?(row.Reason.StartsWith("Need ")?"TOO SHORT":"NO LOCK"):r.Ber<=threshold?"PASS":"FAIL";
                    var a=r?.Stats;
                    string file=source.SelectedIndex==3?Path.GetFileName(offlineFiles[number]):"";
                    if(file.Length>0&&"=+-@".Contains(file[0]))file="'"+file;
                    return FormattableString.Invariant($"{s.Source},{s.Number},{s.Step.Wave},{s.Rate},{s.Step.Signal.Seed},{eq.IsChecked},{r!=null},{r?.Total},{r?.Errors},{r?.Ser:G9},{r?.Bits},{r?.WrongBits},{r?.Ber:G9},{r?.Evm:G9},{r?.Delay},{r?.Hz:F5},{r?.Phase:F5},{r?.Lock:F6},{threshold:G9},{outcome},{r?.Wide:F6},{r?.Channel:F6},{1<<copies.SelectedIndex},{a?.Frames},{a?.Baseline.Evm:G9},{a?.Baseline.Ber:G9},{a?.Varying:G9},{a?.Repeatable:G9},{a?.Level.Peak:G9},{a?.Level.Rms:G9},{a?.Level.Rails},\"{file}\",\"{row.Reason.Replace("\"","\"\"")}\"");
                });
                File.WriteAllLines(file.FileName,lines.Prepend("source,step,format,rate,seed,equalized,locked,symbols,symbol_errors,ser,bits,bit_errors,ber,evm_fraction,lag_pairs,carrier_hz,phase_deg,min_pilot_correlation,ber_limit,result,wide_correlation,channel_correlation,combine,blocks,baseline_evm,baseline_ber,varying_rms,repeatable_rms,input_peak,input_rms,rail_pairs,file,diagnostic"));
            }catch(Exception ex){summary.Text=ex.Message;}
        }
        async void Calculate(){
            work?.Cancel();work=new();var token=work.Token;
            int id=++epoch;
            int factor=1<<copies.SelectedIndex;
            bool files=source.SelectedIndex==3;
            var paths=offlineFiles;var reference=Current;var chosen=index;
            rows.Clear();Render();export.IsEnabled=false;
            bool manual=source.SelectedIndex==1,simulation=source.SelectedIndex==2;
            start.IsEnabled=manual||files;
            context.Text=files?$"File IQ   •   Lane {LaneName(lane)}    /    {paths.Length} files    •    Verify the original TX seed, rate, offset and symbol settings.":manual?$"Retained capture against lane {LaneName(lane)} step {index+1}   /   {Current.Steps[index].Wave}":
                simulation?"SIMULATED   /   Six generated signals with noise, delay, phase and carrier offset. No radio activity.":captureNote;
            summary.Text="Aligning and scoring…";
            run.IsEnabled=false;
            try{
                CheckInput[] inputs=paired;
                long fileStart=0;
                if(files){
                    if(paths.Length==0)throw new ArgumentException("Load one or more IQ files.");
                    if(!long.TryParse(start.Text,out fileStart)||fileStart<0)throw new ArgumentException("Invalid start pair.");
                }
                if(manual){
                    if(recording.Length==0||recordingRate!=Current.Rate||recordingLo!=Current.LO)
                        throw new ArgumentException("Choose a TX step matching the capture rate and LO.");
                    if(!int.TryParse(start.Text,out int at)||at<0||at>recording.Length/2-Signals.Size)
                        throw new ArgumentException("Choose a start pair with at least 65,536 IQ pairs remaining.");
                    var step=Current.Steps[index];
                    if(!Decisions.Modes.Contains(step.Wave))throw new ArgumentException("Select a supported PSK or QAM step in Sequence.");
                    inputs=[new(index+1,step,recordingRate,recording[(2*at)..Math.Min(recording.Length,2*at+64*Signals.Size)],"Last RX")];
                }
                if(!files&&!simulation&&inputs.Length==0){
                    summary.Text="No paired sweep yet. Open Symbols-6.vb2.json in Sequence or choose Simulation above.";return;
                }
                bool adaptive=eq.IsChecked==true;
                List<VerificationRow> Evaluate(){
                    List<VerificationRow> output=[];
                    IEnumerable<CheckInput> items=files?paths.Select(p=>Offline.Load(p,reference,chosen,fileStart)):simulation?Sweep.Demo(Math.Max(factor,8)):inputs;
                    foreach(var x in items){
                        token.ThrowIfCancellationRequested();
                        try{output.Add(new(x,Verification.Run(x,adaptive,factor,token),""));}
                        catch(ArgumentException ex){output.Add(new(x,null,ex.Message));}
                    }
                    return output;
                }
                var results=testing?Evaluate():await Task.Run(Evaluate);
                if(id!=epoch)return;
                rows=results;selected=demo&&results.Count>4?4:Math.Clamp(selected,0,rows.Count-1);
                export.IsEnabled=true;Render();
            }catch(Exception ex){if(id!=epoch)return;if(testing)throw;summary.Text=ex.Message;}
            finally{if(id==epoch)run.IsEnabled=true;}
        }
        limit.TextChanged+=(_,_)=>Render();
        start.TextChanged+=(_,_)=>{if(start.IsEnabled){epoch++;rows.Clear();Render();summary.Text="Press Verify all to apply the start pair.";export.IsEnabled=false;run.IsEnabled=true;}};
        source.SelectionChanged+=(_,_)=>{selected=0;Calculate();};
        eq.Click+=(_,_)=>Calculate();
        viewMode.SelectionChanged+=(_,_)=>Render();
        copies.SelectionChanged+=(_,_)=>Calculate();
        releaseWorkspace=()=>{epoch++;work?.Cancel();};
        if(demo&&offlineFiles.Length>0){
            source.SelectedIndex=3;
            copies.SelectedIndex=3;
            if(rows.Count!=3||rows[1].Result?.WrongBits!=0||rows[2].Result?.WrongBits!=61)throw new Exception("Offline UI recovery mismatch");
            selected=1;Render();
        }else if(demo){
            copies.SelectedIndex=2;
            foreach(int k in new[]{1,2,3,0}){viewMode.SelectedIndex=k;UpdateLayout();}
        }else Calculate();
    }
}
