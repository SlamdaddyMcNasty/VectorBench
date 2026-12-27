using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;

namespace VectorBench;
public partial class MainWindow
{
    [DllImport("Engine.dll")]
    static extern int spectrum(float[] iq,[Out]float[] db);

    static (float[] Db,int Width) Analyze(float[] samples)
    {
        var db=new float[Signals.Size];
        int width=spectrum(samples,db);
        if(width<0)throw new InvalidOperationException("Spectrum analysis failed.");
        return (db,width);
    }
    static void TestSpectrum()
    {
        var (db,width)=Analyze(Signals.Generate(Wave.CW,8000000,125000,.5,new()));
        if(width!=1 || Math.Abs(db[Signals.Size/2+1024]+6.0206)>.001)
            throw new Exception("FFT frequency or amplitude error");
    }

    Step?[] showing=[null,null];
    readonly Dictionary<(int,Step),(float[] IQ,float[] Db,int Width)> cache=new();
    readonly double?[] markers=[null,null];
    double zoom=1,focus=.5,left,span;
    const double L=60,R=50;
    double PlotWidth=>graph.ActualWidth-L-R;
    void ResetPlot(){markers[0]=markers[1]=null;focus=.5;Plot();}
    void Zoom(double x,int delta)
    {
        if(PlotWidth<=0)return;
        double ratio=Math.Clamp((x-L)/PlotWidth,0,1);
        double next=Math.Clamp(zoom*(delta>0?2:.5),1,view.SelectedIndex==2?32:8192);
        focus=Math.Clamp(focus+(ratio-.5)*(1/zoom-1/next),.5/next,1-.5/next);
        zoom=next;Plot();
    }
    void Measure(double x,int button)
    {
        if(PlotWidth<=0)return;
        markers[button]=left+span*Math.Clamp((x-L)/PlotWidth,0,1);Plot();
    }
    void Plot()
    {
        var c=graph;c.Children.Clear();
        double w=PlotWidth,h=c.ActualHeight-66;
        if(w<100||h<35)return;
        bool time=view.SelectedIndex==2,rf=view.SelectedIndex==0;
        var t=project.Tracks;
        double Origin(int i)=>time?0:(rf?t[i].LO:0)-.5*t[i].Rate;
        double Scale(int i)=>time?t[i].Rate/1e6:Signals.Size/(double)t[i].Rate;
        var origin=Math.Min(Origin(0),Origin(1));
        double extent=time?64:Math.Max(Origin(0)+t[0].Rate,Origin(1)+t[1].Rate)-origin;
        span=extent/zoom;
        left=origin+extent*(focus-.5/zoom);
        const double top=32;
        double X(double v)=>L+(v-left)*w/span;
        double Y(double v)=>top+h*(time?(1-v)/2:Math.Clamp(-v/110,0,1));
        void Caption(string text,double x,double y,System.Windows.Media.Brush brush){
            var label=Label(text,brush,12);label.Margin=new(0);
            Canvas.SetLeft(label,x);Canvas.SetTop(label,y);c.Children.Add(label);
        }
        string Unit(double v)=>time?$"{v:F4}":$"{v/1e6:F6}";
        for(int k=0;k<=4;k++){
            double x=L+w*k/4,y=top+h*k/4;
            c.Children.Add(new Line{X1=x,X2=x,Y1=top,Y2=top+h,Stroke=GridLine});
            c.Children.Add(new Line{X1=L,X2=L+w,Y1=y,Y2=y,Stroke=GridLine});
            Caption((time?1-k*.5:-27.5*k).ToString("0.#"),8,y-8,Muted);
            Caption(Unit(left+span*k/4),x-32,top+h+4,Muted);
        }
        Caption(time?"µs   /   FS    •    I solid   Q dotted":(rf?"RF":"Baseband")+" MHz    /    dBFS per bin    •    Hann",L,6,Muted);
        var values=new float[2][];
        for(int i=0;i<2;i++){
            var s=t[i].Mute?null:showing[i];
            var color=i==0?Teal:Gold;
            string tag=LaneName(i)+"    ";
            values[i]=[];
            if(s==null||s.Wave==Wave.Idle)tag+=t[i].Mute?"Muted":"Idle";
            else{
                var key=(t[i].Rate,s);
                if(!cache.TryGetValue(key,out var data)){
                    if(cache.Count>=24)cache.Clear();
                    var iq=Dsp.Window(Signals.Generate(s.Wave,t[i].Rate,s.Offset,s.Peak,s.Signal));
                    var fft=Analyze(iq);
                    cache[key]=data=(iq,fft.Db,fft.Width);
                }
                tag+=s.Wave+(time?"":$"    99% OBW {data.Width/Scale(i)/1000:F2} kHz");
                values[i]=time?data.IQ:data.Db;
                for(int q=0;q<(time?2:1);q++){
                    var line=new Polyline{Stroke=color,StrokeThickness=1.5};
                    if(q==1)line.StrokeDashArray=new(){2,2};
                    int first=Math.Max(0,(int)Math.Ceiling((left-Origin(i))*Scale(i)));
                    int end=Math.Min(Signals.Size,(int)Math.Floor((left+span-Origin(i))*Scale(i))+1);
                    int stride=time?1:Math.Max(1,(int)Math.Ceiling((end-first)/w));
                    for(int j=first;j<end;j+=stride){
                        int peak=j;
                        if(!time)for(int k=j+1;k<Math.Min(end,j+stride);k++)if(data.Db[k]>data.Db[peak])peak=k;
                        var p=new Point(X(Origin(i)+peak/Scale(i)),Y(time?data.IQ[2*j+q]:data.Db[peak]));
                        line.Points.Add(p);
                    }
                    c.Children.Add(line);
                }
            }
            Caption(tag,L+w*(.38+.31*i),6,color);
        }
        int n=Math.Max(0,target.SelectedIndex);
        var fields=new List<string>();
        double[] amp=[double.NaN,double.NaN];
        for(int j=0;j<2;j++)if(markers[j] is double m){
            double x=X(m);
            if(x>=L&&x<=L+w){
                c.Children.Add(new Line{X1=x,X2=x,Y1=top,Y2=top+h,Stroke=Text});
                Caption((j+1).ToString(),x+3,top,Text);
            }
            int b=(int)Math.Round((m-Origin(n))*Scale(n));
            var v=values[n];string result="—";
            if(b>=0&&b<Signals.Size&&v.Length>0){
                if(!time){
                    int radius=(int)Math.Floor(span*Scale(n)/w/2),stop=Math.Min(Signals.Size-1,b+radius);
                    for(int k=Math.Max(0,b-radius);k<=stop;k++)
                        if(v[k]>v[b])b=k;
                }
                amp[j]=time?Math.Sqrt(v[2*b]*v[2*b]+v[2*b+1]*v[2*b+1]):v[b];
                result=time?$"|IQ| {amp[j]:F4} FS":$"{amp[j]:F2} dBFS";
            }
            fields.Add($"{j+1}   {Unit(m)} {(time?"µs":"MHz")}   {result}");
        }
        if(markers[0] is double a&&markers[1] is double b2){
            fields.Add($"Δ   {b2-a:F4} {(time?"µs":"Hz")}"+(amp.All(double.IsFinite)?$"     {amp[1]-amp[0]:F3} {(time?"FS":"dB")}":""));
        }
        readout.Text=fields.Count==0?"Select a step to inspect both active waveform tables. Click the graph to measure.":LaneName(n)+"    "+string.Join("      /      ",fields);
    }
}
