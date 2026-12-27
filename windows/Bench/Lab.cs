using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;
using Complex=System.Numerics.Complex;
namespace VectorBench;
public partial class MainWindow
{
    static Image Raster(int w,int h,byte[] pixels,double width,double height){
        var bmp=BitmapSource.Create(w,h,96,96,PixelFormats.Bgr32,null,pixels,w*4);
        return new Image{Source=bmp,Width=width,Height=height,Stretch=Stretch.Fill};
    }
    static Image Waterfall(float[] data,Level? dc=null){
        const int w=1024,h=224;
        var pixels=new byte[w*h*4];var fft=new Complex[w];
        for(int y=0;y<h;y++){
            int start=(int)((long)y*Math.Max(0,data.Length/2-w)/(h-1));
            for(int i=0;i<w;i++){
                int j=2*((start+i)%(data.Length/2));
                fft[i]=new Complex(data[j]-(dc?.I??0),data[j+1]-(dc?.Q??0))*(1-Math.Cos(Math.Tau*i/w))/w;
            }
            Dsp.Fft(fft);
            for(int x=0;x<w;x++){
                double v=Math.Clamp(1+20*Math.Log10(fft[(x+w/2)%w].Magnitude)/100,0,1);
                int p=4*(y*w+x);
                pixels[p]=(byte)(35+185*Math.Sin(Math.PI*v));pixels[p+1]=(byte)(240*v);
                pixels[p+2]=(byte)(10+245*Math.Pow(v,3));
            }
        }
        return Raster(w,h,pixels,840,260);
    }
    static Image Scatter(float[] data,int rate,double center,int stride,double gain=1,int radius=1,bool ideal=false,Wave wave=Wave.QPSK)
    {
        const int n=360;
        var pixels=new byte[n*n*4];
        for(int j=0;j<n*n;j++){
            bool axis=j%n==n/2||j/n==n/2;
            pixels[4*j]=(byte)(axis?90:36);pixels[4*j+1]=(byte)(axis?70:22);pixels[4*j+2]=(byte)(axis?58:10);
        }
        for(int i=0;i<data.Length/2;i+=stride){
            var v=new Complex(data[2*i],data[2*i+1])*Complex.FromPolarCoordinates(gain,-Math.Tau*center*i/rate);
            int x=(int)Math.Round(n/2+v.Real*170),y=(int)Math.Round(n/2-v.Imaginary*170);
            if(x<radius||y<radius||x>=n-radius||y>=n-radius)continue;
            for(int u=-radius;u<=radius;u++)for(int b=-radius;b<=radius;b++){
                int p=4*((y+b)*n+x+u);
                pixels[p]=210;pixels[p+1]=(byte)Math.Min(255,pixels[p+1]+115);pixels[p+2]=80;
            }
        }
        if(ideal){
            foreach(var z in Decisions.Grid(wave)){
                int x=180+(int)Math.Round(.58*170*z.Real),y=180-(int)Math.Round(.58*170*z.Imaginary);
                int r=wave==Wave.QAM256?3:6;
                for(int i=-r;i<=r;i++)foreach(int d in new[]{i,i*n}){
                    int p=4*(x+y*n+d);pixels[p]=75;pixels[p+1]=175;pixels[p+2]=255;
                }
            }
        }
        return Raster(n,n,pixels,297,297);
    }
    void Lab(bool useRx)
    {
        if(busy)return;
        Stop();Leave();Page(4);
        var t=Current;var step=t.Steps[index];
        var generated=Signals.Generate(step.Wave,t.Rate,step.Offset,step.Peak,step.Signal);
        var body=new StackPanel{Margin=new(12)};
        var win=this;
        var dc=new CheckBox{Content="Remove DC",Foreground=Text,Margin=new(8)};
        var ideals=new CheckBox{Content="Ideal points",Foreground=Gold,Margin=new(8),IsChecked=true};
        string[] choices=recording.Length>0?["Selected step","Last capture"]:["Selected step"];
        var source=Choice(choices,useRx&&recording.Length>0?1:0);source.Width=154;
        var chart=Choice(["Spectrum","Waterfall","Constellation","TX / RX compare"],0);chart.Width=158;
        var scatterMode=Choice(["Auto scale","Raw ±1 FS",..Decisions.Modes.Select(w=>w+" symbols")],Decisions.Modes.Contains(step.Wave)?2+Array.IndexOf(Decisions.Modes,step.Wave):0);
        scatterMode.Width=163;
        var baud=Numeric(Input((step.Signal.Baud/1000).ToString()),"Symbol rate");
        var roll=Numeric(Input(step.Signal.Alpha.ToString()),"RRC rolloff");
        var center=Numeric(Input((step.Offset/1000).ToString("G8")),"Center kHz","Baseband offset in kHz relative to the LO.");
        var width=Numeric(Input("500"),"BW kHz","Channel bandwidth for power and SNR.");
        var start=Numeric(Input("0"),"Start sample","Zero-based index in the current IQ buffer.");
        var stride=Numeric(Input("1"),"Scatter stride","Plot every nth sample in the raw IQ constellation.");
        var mask=Input("");mask.Width=440;mask.ToolTip="Offset kHz and dBFS/bin per point, separated by semicolons. Blank disables.";
        var summary=Label("",Teal,13);var detail=Label("",Gold,13);detail.TextWrapping=TextWrapping.Wrap;
        var canvas=new Canvas{Background=Panel,Width=898,Height=308,ClipToBounds=true};
        float[] InputData()=>source.SelectedIndex==1?recording:generated;
        void Export(){
            try{
                var f=new SaveFileDialog{Filter="Float32 IQ|*.cf32|Signed 16-bit IQ|*.cs16|Signed 8-bit IQ|*.cs8",FileName="VectorBench-IQ"};
                if(f.ShowDialog(win)!=true)return;
                Dsp.Export(f.FileName,InputData());detail.Text="Exported "+f.FileName;
            }catch(Exception ex){detail.Text=ex.Message;}
        }
        void Render(){
            canvas.Children.Clear();summary.Text="";detail.Text="";
            try{
                bool rx=source.SelectedIndex==1;
                var data=InputData();
                int rate=rx?recordingRate:t.Rate;
                long lo=rx?recordingLo:t.LO;
                if(!int.TryParse(start.Text,out int at)||at<0||at>=data.Length/2)throw new ArgumentException("Frame start must be a valid sample index.");
                if(!double.TryParse(center.Text,out double khz)||!double.TryParse(width.Text,out double bw))throw new ArgumentException("Check channel settings.");
                var frame=Dsp.Window(data,at);
                var raw=Level.Read(frame);
                if(dc.IsChecked==true)frame=raw.RemoveDc(frame);
                var (db,obw)=Analyze(frame);
                int n=db.Length;
                double power=Measurements.Power(frame,rate,khz*1000,bw*1000);
                summary.Text=$"{data.Length/2:N0} pairs    •    {rate/1e6:g} MS/s    •    LO {lo/1e6:0.######} MHz    •    Channel {power:F2} dBFS    •    OBW {obw*(double)rate/n/1000:F2} kHz";
                void Add(UIElement el,double x,double y){Canvas.SetLeft(el,x);Canvas.SetTop(el,y);canvas.Children.Add(el);}
                void Note(string s,double x,double y,Brush b)=>Add(Label(s,b,12),x,y);
                if(chart.SelectedIndex==3){
                    if(!rx||t.Rate!=rate||t.LO!=lo||data.Length/2-at<Signals.Size)
                        throw new ArgumentException("Choose Last capture with matching rate and LO and 65,536 contiguous pairs.");
                    var result=Comparison.Measure(generated,frame,rate);
                    Note($"Reference   {step.Wave}   /   lane {LaneName(lane)}     •     In-phase amplitude   /   first 1,024 samples",12,5,Muted);
                    double scale=94/result.Reference.Max(z=>z.Magnitude);
                    void PathLine(Func<int,double> value,Brush color){
                        var line=new Polyline{Stroke=color,StrokeThickness=1.3};
                        for(int i=0;i<1024;i++)line.Points.Add(new Point(18+i*860.0/1024,146-scale*value(i)));
                        canvas.Children.Add(line);
                    }
                    PathLine(i=>result.Reference[i].Real,Gold);
                    PathLine(i=>result.Corrected[i].Real,Teal);
                    PathLine(i=>result.Corrected[i].Real-result.Reference[i].Real,Brushes.Salmon);
                    Note("Aligned TX",12,269,Gold);Note("Corrected RX",140,269,Teal);Note("Residual",280,269,Brushes.Salmon);
                    detail.Text=$"Correlation  {result.Correlation:F5}    •    Residual RMS  {100*result.Residual:F2}%    •    RX / TX  {20*Math.Log10(result.Gain):F2} dB\n"+
                        $"Circular lag  {result.Delay} samples    •    Frequency error  {result.Hz:F2} Hz    •    Initial phase  {result.Phase:F2}°\n"+
                        "Periodic reference. A tone or repeating pattern can give ambiguous lag and phase.";
                    return;
                }
                if(chart.SelectedIndex==2){
                    if(!int.TryParse(stride.Text,out int dec)||dec is <1 or >65536)throw new ArgumentException("Use 1–65536 samples per point.");
                    bool symbols=scatterMode.SelectedIndex>=2;
                    Wave format=symbols?Decisions.Modes[scatterMode.SelectedIndex-2]:Wave.QPSK;
                    var pts=frame;
                    if(symbols){
                        if(!double.TryParse(baud.Text,out var bd)||!double.TryParse(roll.Text,out var alpha)||
                            !(bd>0&&alpha>0&&alpha<=1))throw new ArgumentException("Check kBd and rolloff.");
                        double baudHz=bd*1000,offset=khz*1000;
                        if(t.Rate==rate&&step.Wave==format){
                            double bin=(double)rate/Signals.Size;
                            if(Math.Abs(baudHz-step.Signal.Baud)<.01)baudHz=Math.Round(baudHz/bin)*bin;
                            if(Math.Abs(offset-step.Offset)<.01)offset=Math.Round(offset/bin)*bin;
                        }
                        pts=Constellation.Symbols(frame,rate,offset,baudHz,alpha,format)??
                            throw new ArgumentException("Check signal, bandwidth and symbol rate. At least 48 symbols required.");
                    }
                    double gain=scatterMode.SelectedIndex==1?1:Constellation.Scale(pts);
                    Add(Scatter(pts,rate,symbols?0:khz*1000,symbols?1:dec,gain,1,symbols&&ideals.IsChecked==true,format),300,5);
                    Note($"I  →     Q  ↑     Display ×{gain:G4}",30,28,Teal);
                    Note($"Mix down {khz:g} kHz",30,60,Text);
                    if(rx)Note(raw.Display.Replace("    ","\n"),5,108,raw.Rails>0?Brushes.Salmon:Text);
                    detail.Text=symbols?new Quality(Decisions.Evm(pts,format),Quality.SignalNoise(frame,rate,khz*1000,bw*1000),format.ToString()).Display+
                        "\nDecision-directed estimates • SNR uses channel BW above • stride ignored":"IQ scatter • no timing or phase recovery. Auto scale also magnifies noise.";
                    return;
                }
                double X(int i)=>36+i*840.0/n;
                double Y(double d)=>14+Math.Clamp(-d/120,0,1)*250;
                for(int i=0;i<=4;i++)Note($"{(lo+rate*(i/4.0-.5))/1e6:F4}",X(i*n/4)-31,277,Muted);
                if(chart.SelectedIndex==1){
                    Add(Waterfall(data,dc.IsChecked==true?raw:null),36,9);
                    detail.Text=$"Full buffer   /   Time downward 0–{data.Length*500.0/rate:F3} ms   /   RF MHz   /   1024-point Hann   /   Dark −100 to bright 0 dBFS";
                    return;
                }
                for(int i=0;i<=4;i++){
                    double y=Y(-30*i);
                    Add(new Line{X2=840,Stroke=GridLine},36,y);
                    Note((-30*i).ToString(),-4,y-13,Muted);
                }
                void Trace(float[] bins,Brush color){
                    var line=new Polyline{Stroke=color,StrokeThickness=1.25};
                    for(int i=0;i<840;i++){
                        double max=-240;
                        for(int j=i*n/840;j<(i+1)*n/840;j++)max=Math.Max(max,bins[j]);
                        line.Points.Add(new Point(36+i,Y(max)));
                    }
                    canvas.Children.Add(line);
                }
                if(rx&&t.Rate==rate&&t.LO==lo)Trace(Analyze(Dsp.Window(generated)).Db,Gold);
                Trace(db,Teal);
                var peaks=Measurements.Peaks(db);
                for(int j=0;j<peaks.Length;j++){
                    int i=peaks[j];
                    Add(new Ellipse{Width=6,Height=6,Fill=Gold},X(i)-3,Y(db[i])-3);
                    Note($"{j+1}",X(i),Math.Max(0,Y(db[i])-22),Text);
                }
                detail.Text="RF MHz   /   dBFS per bin    "+string.Join("    ",peaks.Select((k,j)=>$"{j+1}  {(lo+(k/(double)n-.5)*rate)/1e6:F6}  {db[k]:F1}"));
                if(rx)detail.Text+=t.Rate==rate&&t.LO==lo?"\nTeal capture    /    Amber selected step":"\nMatch rate and LO for a generated overlay.";
                if(!string.IsNullOrWhiteSpace(mask.Text)){
                    var limits=Measurements.Mask(mask.Text,rate,n);
                    Trace(limits.Select(x=>(float)x).ToArray(),Brushes.Salmon);
                    var exceed=db.Select((x,i)=>x-limits[i]).Max();
                    detail.Text+=$"\nMask {(exceed>0?"FAIL":"PASS")}    /    worst bin minus limit {exceed:F2} dB";
                }
            }catch(Exception ex){if(Opacity==0)throw;detail.Text=ex.Message;}
        }
        void Replay(){
            try{
                int offset=int.Parse(start.Text);
                if(offset<0||offset>=recording.Length/2)throw new ArgumentException("Check start sample.");
                if(t.Rate!=recordingRate)throw new ArgumentException("Match the destination lane rate to the capture.");
                int count=Math.Min(1048576,recording.Length/2-offset);
                Insert(new Step(Wave.IQ_File,Math.Max(.001m,1000m*count/t.Rate),0,.25,new(Extra:new(File:EncodeIQ(recording[(2*offset)..(2*(offset+count))])))));
                Design();
            }catch(Exception ex){detail.Text=ex.Message;}
        }
        var replay=ActionButton("Insert RX excerpt",Replay);
        replay.ToolTip="Up to 1,048,576 pairs from frame start. Normalized to 0.25 FS.";
        replay.IsEnabled=source.SelectedIndex==1;
        body.Children.Add(Row(source,chart,ActionButton("Measure",Render,true),ActionButton("Export IQ…",Export),replay));
        var scatterRow=Row(scatterMode,Label("Symbol rate kBd",Muted),baud,Label("RRC rolloff",Muted),roll,Label("Display only",Gold));
        scatterRow.Visibility=Visibility.Collapsed;body.Children.Add(scatterRow);
        scatterMode.SelectionChanged+=(_,_)=>Render();
        body.Children.Add(Row(Label("Center kHz",Muted),center,Label("BW kHz",Muted),width,Label("Start sample",Muted),start,Label("Scatter stride",Muted),stride));
        body.Children.Add(Row(Label("Mask",Muted),mask,Label("kHz dBFS/bin   •   e.g.  −500 −40; 0 0; 500 −40".Replace('−','-'),Muted,12)));
        var chartBox=new Viewbox{Child=canvas,Stretch=Stretch.Uniform};
        void ResizePlot()=>chartBox.Height=Math.Clamp(surface.ActualHeight-348,220,1300);
        body.SizeChanged+=(_,_)=>ResizePlot();ResizePlot();
        body.Children.Add(Row(dc,ideals,Label("Corrections affect analysis only",Muted,12)));
        dc.Click+=(_,_)=>Render();ideals.Click+=(_,_)=>Render();
        body.Children.Add(summary);body.Children.Add(chartBox);body.Children.Add(detail);
        body.Children.Add(Label("Comparison requires 65,536 contiguous pairs. Other frame views wrap short buffers. Export writes the full source.",Muted,12));
        source.SelectionChanged+=(_,_)=>{start.Text="0";replay.IsEnabled=source.SelectedIndex==1;Render();};
        chart.SelectionChanged+=(_,_)=>{scatterRow.Visibility=chart.SelectedIndex==2?Visibility.Visible:Visibility.Collapsed;Render();};
        if(Opacity==0){chart.SelectedIndex=1;chart.SelectedIndex=2;chart.SelectedIndex=0;if(useRx&&step.Wave==Wave.QAM64)chart.SelectedIndex=3;}
        Render();surface.Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    }
}
