using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Complex=System.Numerics.Complex;
namespace VectorBench;

internal sealed class AnalyzerOptions
{
    public int Fft {get;set;}=2;
    public int Video {get;set;}
    public int Palette {get;set;}
    public int Floor {get;set;}=1;
    public int Ceiling {get;set;}
    public int Depth {get;set;}=1;
    public int Interval {get;set;}
    public int Goal {get;set;}
    public int Avg {get;set;}=1;
    public int Keep {get;set;}
    public bool Dc {get;set;}
    public bool Hold {get;set;}
    public bool Ideal {get;set;}=true;
    public int Mode {get;set;}
    public double? Center {get;set;}
    public double Width {get;set;}=337500;
    public void Validate(){
        int[] values=[Fft,Video,Palette,Floor,Ceiling,Depth,Interval,Goal,Avg,Keep,Mode];
        int[] maxima=[4,4,3,4,3,3,4,2,4,5,2];
        if(values.Where((v,i)=>v<0||v>maxima[i]).Any()||Width<=0)throw new ArgumentException("Invalid analyzer settings.");
    }
}

public partial class MainWindow
{
    sealed partial class LivePlot
    {
        public AnalyzerOptions Settings=new();
        const int W=768;
        int depth;
        byte[] history=[];
        double[] average=[],peak=[],video=[];
        public bool Paused;
        int a=-1,b=-1;
        Track? channel;
        string lane="";
        long stamp;
        readonly TextBlock markers=Label("Click the spectrum for A, right-click for B",Gold,12);
        static readonly double[] Filters=[0,.1,.3,1,3];
        static readonly int[] Floors=[-130,-110,-90,-75,-60],Tops=[0,-10,-20,-40];
        void ResetSpectrum(){
            depth=56<<Settings.Depth;
            history=new byte[W*depth*4];frames=0;
            average=peak=video=[];channel=null;stamp=0;
            a=b=-1;markers.Text="Spectrum    /    Left click A    •    Right click B";
            foreach(var c in Captions)c.Text="";
        }
        public void Controls(StackPanel body,WrapPanel tools){
            ComboBox Pick(string[] items,int index,Action<int> apply,string hint){
                var pick=Choice(items,index);pick.ToolTip=hint;
                pick.SelectionChanged+=(_,_)=>{apply(pick.SelectedIndex);ResetSpectrum();Screens[0].Content=Screens[1].Content=null;};
                return pick;
            }
            var s=Settings;
            var fft=Pick(["512","1024","2048","4096","8192"],s.Fft,v=>s.Fft=v,"Resolution bandwidth is 1.5 × sample rate / FFT length for this Hann window.");
            var filter=Pick(["Off","0.1 Hz","0.3 Hz","1 Hz","3 Hz"],s.Video,v=>s.Video=v,"Video bandwidth. One-pole power smoothing across displayed frames, limited by update rate.");
            var palette=Pick(["Ocean","Ember","Ice","Gray"],s.Palette,v=>s.Palette=v,"Waterfall color scale");
            var floor=Pick(Floors.Select(v=>v.ToString()).ToArray(),s.Floor,v=>s.Floor=v,"Minimum displayed dBFS per bin");
            var top=Pick(Tops.Select(v=>v.ToString()).ToArray(),s.Ceiling,v=>s.Ceiling=v,"Maximum displayed dBFS per bin");
            var lines=Pick(["56","112","224","448"],s.Depth,v=>s.Depth=v,"Waterfall rows, newest first");
            foreach(var c in new[]{fft,filter,palette,floor,top,lines})c.Width=78;
            var pause=new CheckBox{Content="Pause waterfall",Foreground=Text,Margin=new(6),VerticalAlignment=VerticalAlignment.Center};
            pause.Click+=(_,_)=>Paused=pause.IsChecked==true;
            body.Children.Add(Row(Label("RBW   /   FFT",Muted,12),fft,Label("VBW",Muted,12),filter,
                Label("Range dBFS",Muted,12),floor,top));
            body.Children.Add(Row(Label("Waterfall",Muted,12),palette,Label("Rows",Muted,12),lines,pause));
            tools.Children.Add(ActionButton("Peak A",()=>{if(average.Length>0){a=Array.IndexOf(average,average.Max());Paint();}}));
            tools.Children.Add(ActionButton("Clear A/B",()=>{a=b=-1;Paint();}));
            var screen=Screens[0];
            screen.ToolTip="Left click sets A. Right click sets B. Peak A finds the strongest displayed bin.";
            screen.MouseDown+=(_,e)=>{
                if(average.Length==0||screen.ActualWidth<=0)return;
                int x=Math.Clamp((int)(e.GetPosition(screen).X*W/screen.ActualWidth),0,W-1);
                int k=x*average.Length/W;
                for(int i=k+1;i<(x+1)*average.Length/W;i++)if(average[i]>average[k])k=i;
                if(e.ChangedButton==System.Windows.Input.MouseButton.Left)a=k;else b=k;
                Paint();e.Handled=true;
            };
        }
        public void TestAnalyzer(Track t){
            var tone=Signals.Generate(Wave.CW,t.Rate,-500000,.5,new());
            var save=Settings;
            Settings=new AnalyzerOptions{Fft=4,Depth=0,Palette=1};
            Reset();Draw(tone,t,"Test");
            a=Array.IndexOf(average,average.Max());b=a+1;Paint();
            if(average.Length!=8192||Math.Abs(Db(average[a])+6.0206)>.01||!markers.Text.Contains("Δ"))throw new Exception("Spectrum level or marker");
            var pixels=history.ToArray();
            Paused=true;Draw(tone,t,"Test");
            if(!history.SequenceEqual(pixels))throw new Exception("Waterfall pause");
            Paused=false;Settings=save;Reset();
        }
        public TextBlock MarkerText=>markers;
        static double Db(double p)=>10*Math.Log10(Math.Max(1e-20,p));
        double Fraction(double p)=>Math.Clamp((Db(p)-Floors[Settings.Floor])/(Tops[Settings.Ceiling]-Floors[Settings.Floor]),0,1);
        void Spectrum(float[] data,Track track,string name){
            int n=512<<Settings.Fft;
            while(n>data.Length/2)n/=2;
            if(average.Length!=n){ResetSpectrum();average=new double[n];peak=new double[n];video=new double[n];}
            channel=track;lane=name;
            var fft=new Complex[n];
            for(int i=0;i<n;i++){
                int j=data.Length-2*n+2*i;
                fft[i]=new Complex(data[j],data[j+1])*(1-Math.Cos(Math.Tau*i/n))/n;
            }
            Dsp.Fft(fft);
            long now=System.Diagnostics.Stopwatch.GetTimestamp();
            double dt=(now-stamp)/(double)System.Diagnostics.Stopwatch.Frequency;
            double mix=stamp==0||Settings.Video==0?1:1-Math.Exp(-Math.Tau*dt*Filters[Settings.Video]);
            stamp=now;frames=Math.Min(frames+1,Averaging);
            for(int i=0;i<n;i++){
                double p=Math.Pow(fft[(i+n/2)%n].Magnitude,2);
                video[i]+=(p-video[i])*mix;
                average[i]+=(video[i]-average[i])/frames;
                peak[i]=Math.Max(peak[i],p);
            }
            Paint();
            if(!Paused){
                Buffer.BlockCopy(history,0,history,W*4,(depth-1)*W*4);
                for(int x=0;x<W;x++){
                    double p=0;
                    for(int k=x*n/W;k<Math.Max(x*n/W+1,(x+1)*n/W);k++)p=Math.Max(p,video[k]);
                    double v=Fraction(p);
                    (double r,double g,double blue)=Settings.Palette switch{
                        1=>(Math.Min(1,2*v),v*v,v*v*v*v),
                        2=>(v*v,v,Math.Sqrt(v)),
                        3=>(v,v,v),
                        _=>(v*v*v,.9*v,.12+.8*Math.Sin(Math.PI*v))
                    };
                    history[x*4]=(byte)(255*blue);history[x*4+1]=(byte)(255*g);history[x*4+2]=(byte)(255*r);
                }
                Screens[1].Content=Raster(W,depth,history,double.NaN,double.NaN);
            }
            Captions[1].Text=$"{(track.LO-track.Rate/2)/1e6:g} – {(track.LO+track.Rate/2)/1e6:g} MHz    •    {(Paused?"PAUSED":"newest at top")}    •    {depth} rows";
        }
        void Paint(){
            if(channel is not Track t)return;
            int n=average.Length;
            var axes=new Canvas{Width=W,Height=180,ClipToBounds=true,Background=Brushes.Transparent};
            void Trace(double[] p,Brush color){
                var line=new Polyline{Stroke=color,StrokeThickness=1.6};
                for(int x=0;x<W;x++){
                    double v=0;
                    for(int i=x*n/W;i<Math.Max(x*n/W+1,(x+1)*n/W);i++)v=Math.Max(p[i],v);
                    line.Points.Add(new Point(x,179-178*Fraction(v)));
                }
                axes.Children.Add(line);
            }
            if(Hold)Trace(peak,Gold);
            Trace(average,Teal);
            string Marker(string name,int k,Brush c){
                if(k<0)return "";
                double x=k*(double)W/n;
                axes.Children.Add(new Line{X1=x,X2=x,Y2=180,Stroke=c,StrokeThickness=1.5});
                return $"{name} {(t.LO+t.Rate*(k/(double)n-.5))/1e6:F6} MHz  {Db(average[k]):F1} dBFS    ";
            }
            markers.Text=Marker("A",a,Gold)+Marker("B",b,Text);
            if(a>=0&&b>=0)markers.Text+=$"Δ B−A  {(b-a)*(double)t.Rate/n/1000:F3} kHz   {Db(average[b])-Db(average[a]):+0.0;-0.0;0} dB";
            if(a<0&&b<0)markers.Text="Spectrum    /    Left click A    •    Right click B";
            Screens[0].Content=new Viewbox{Child=axes,Stretch=Stretch.Fill};
            Captions[0].Text=$"{lane}   /   RBW {1.5*t.Rate/n:F1} Hz    •    {Floors[Settings.Floor]} to {Tops[Settings.Ceiling]} dBFS    •    LO {t.LO/1e6:g} MHz";
        }
    }
}
