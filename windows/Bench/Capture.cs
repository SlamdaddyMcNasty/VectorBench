using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Complex=System.Numerics.Complex;
namespace VectorBench;

public partial class MainWindow
{
    float[] recording=[];
    int recordingRate;
    long recordingLo;
    readonly (float[] Data,int Rate,long Lo)?[] captures=new (float[],int,long)?[2];
    void CaptureDialog()=>Radios(false,true);
    void Hardware()=>Radios();
    sealed partial class LivePlot
    {
        readonly Queue<float[]> previous=new();
        string last="";
        int frames;
        public bool Dc,Hold,Ideal=true;
        public int Persistence=1,Averaging=4;
        public Level Raw;
        public Quality Metrics;
        public double Shift;
        public (double Center,double Width)? Band;
        public (double Center,double Width)? ActualBand;
        public readonly ContentControl[] Screens=Enumerable.Range(0,3).Select(_=>new ContentControl{
            HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch}).ToArray();
        public readonly TextBlock[] Captions=[Label("MHz    /    dBFS per bin",Muted,12),Label("Newest at top",Muted,12),Label("I / Q",Muted,12)];
        public readonly TextBlock Accuracy=Label("",Teal,15),LevelText=Label("",Text),Means=Label("",Muted,12);
        public bool HasFrame;
        public LivePlot(){
            Accuracy.ToolTip="Decision-directed EVM and MER use the nearest ideal symbols. Dense QAM may give low error even with incorrect decisions. Verify against the transmitted reference in Analysis.";
            Reset();
        }
        public void Reset(){
            ResetSpectrum();ActualBand=null;
            previous.Clear();last="";Metrics=default;HasFrame=false;
            foreach(var screen in Screens)screen.Content=new TextBlock{Text="Waiting for RX",Foreground=Muted,
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            Accuracy.Text="EVM   —     MER   —     SNR   —";LevelText.Text="ADC   —";Means.Text="";
        }
        public void Draw(float[] data,Track track,string name,int mode=0,RadioPlan? tx=null,double seconds=0)
        {
            if(data.Length<1024)return;
            Raw=Level.Read(data);
            if(Dc)data=Raw.RemoveDc(data);
            HasFrame=true;
            Spectrum(data,track,name);
            Wave format=Wave.QPSK;
            double shift=0;
            ActualBand=Band;
            float[]? symbols=null;
            string caption="Raw IQ";
            if(mode==0&&tx!=null){
                long at=(long)(seconds*tx.Rate)%tx.Spans[^1].End;
                if(tx.Spans.First(s=>s.End>at).Source is Step step&&step.Wave!=Wave.Idle){
                    double offset=tx.Frequency-track.LO+Math.Round(step.Offset*Signals.Size/tx.Rate)*tx.Rate/Signals.Size;
                    if(Math.Abs(offset)<track.Rate*.5){
                        shift=offset;caption=step.Wave+" IQ";
                        if(Decisions.Modes.Contains(step.Wave)){
                            format=step.Wave;
                            var bd=Math.Round(step.Signal.Baud*Signals.Size/tx.Rate)*tx.Rate/Signals.Size;
                            symbols=Constellation.Symbols(data,track.Rate,shift,bd,step.Signal.Alpha,format);
                            ActualBand??=(shift,bd*(1+step.Signal.Alpha));
                            if(symbols!=null)caption=format+" symbols";
                        }
                    }
                }
            }
            Shift=shift;
            Metrics=new(Decisions.Evm(symbols,format),ActualBand is {} band?Quality.SignalNoise(data,track.Rate,band.Center,band.Width):null,symbols!=null?format.ToString():"IQ");
            string key=$"{name} {caption} {shift} {mode}";
            if(last!=key){previous.Clear();last=key;}
            var values=symbols??data;
            double gain=mode==2?1:Constellation.Scale(values);
            // Normalize each plotted frame separately. Limit raw point density on long persistence.
            int skip=symbols==null?Math.Max(1,values.Length/4096):1;
            var points=new float[2*((values.Length/2+skip-1)/skip)];
            for(int j=0,k=0;j<values.Length/2;j+=skip){
                var z=new Complex(values[2*j],values[2*j+1])*Complex.FromPolarCoordinates(gain,symbols==null?-Math.Tau*shift*j/track.Rate:0);
                points[k++]=(float)z.Real;points[k++]=(float)z.Imaginary;
            }
            previous.Enqueue(points);
            while(previous.Count>Persistence)previous.Dequeue();
            var scatter=Scatter(previous.SelectMany(a=>a).ToArray(),track.Rate,0,1,1,2,Ideal&&symbols!=null,format);
            scatter.Width=scatter.Height=double.NaN;scatter.Stretch=Stretch.Uniform;
            Screens[2].Content=scatter;
            Captions[2].Text=$"{caption}  ×{gain:G3}    /    {shift/1000:G6} kHz";
            Accuracy.Text=Metrics.Display;LevelText.Text=Raw.Display;
            LevelText.Foreground=Raw.Rails>0?Brushes.Salmon:Text;
            Means.Text=$"Mean I {Raw.I:F4}    Q {Raw.Q:F4}    •    DC {(Dc?"removed":"retained")}";
        }
    }
    static string PlayPosition(RadioPlan plan,double seconds)
    {
        if(plan.Rx!=null)return "";
        long total=plan.Spans[^1].End;
        long at=(long)(seconds*plan.Rate)%total;
        var current=plan.Spans.First(s=>s.End>at);
        int step=plan.Spans.TakeWhile(s=>s.Start<=at).Count(s=>s.Source!=null);
        return $"≈ {(current.Source==null?"Pad":$"{step} {current.Wave}")}   {at*1000.0/plan.Rate:F1} / {total*1000.0/plan.Rate:F1} ms";
    }
}
