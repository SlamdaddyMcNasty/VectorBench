using System.Numerics;

namespace VectorBench;

internal readonly record struct Level(double Peak,double Rms,int Rails,int Samples,double I,double Q)
{
    public static Level Read(float[] raw)
    {
        double peak=0,power=0,i=0,q=0;int rails=0;
        for(int k=0;k<raw.Length;k+=2){
            double a=raw[k],b=raw[k+1];
            i+=a;q+=b;power+=a*a+b*b;
            peak=Math.Max(peak,Math.Max(Math.Abs(a),Math.Abs(b)));
            if(a<=-1||a>=127/128.0||b<=-1||b>=127/128.0)rails++;
        }
        int n=Math.Max(1,raw.Length/2);
        return new(peak,Math.Sqrt(power/(2*n)),rails,n,i/n,q/n);
    }
    public float[] RemoveDc(float[] raw){
        var copy=new float[raw.Length];
        for(int j=0;j<raw.Length;j+=2){copy[j]=(float)(raw[j]-I);copy[j+1]=(float)(raw[j+1]-Q);}
        return copy;
    }
    public string Display=>$"ADC  {Peak*100:F1}% peak    {Rms*100:F1}% RMS    •    "+(Rails>0?$"CLIP?  {Rails:N0} rail hits":"0 rail hits");
}

internal readonly record struct Quality(double? Evm,double? Snr,string Format="QPSK")
{
    public double? Mer=>Evm is double v && v>0 ? -20*Math.Log10(v):null;
    public string Display=>(Evm.HasValue?$"{Format} EVM  {100*Evm:F2}%  ({-Mer:F1} dB)    MER  {Mer:F1} dB": $"EVM / MER  —")+
        (Snr.HasValue?$"    SNR est.  {Snr:F1} dB":"    SNR est.  —");
    // Decision-directed, post-filter RMS error relative to the fitted unit-energy reference.
    public static double? Error(float[]? points){
        if(points==null||points.Length<64)return null;
        double axis=points.Sum(v=>Math.Abs((double)v))/points.Length;
        if(axis<1e-10)return null;
        double sum=0;int quadrants=0;
        for(int j=0;j<points.Length;j+=2){
            quadrants|=1<<((points[j]>0?1:0)+(points[j+1]>0?2:0));
            for(int k=j;k<j+2;k++){
                double e=Math.Abs(points[k])/axis-1;
                sum+=e*e;
            }
        }
        if(quadrants!=15)return null;
        double rms=Math.Sqrt(sum/points.Length);
        return rms<.55?Math.Max(1e-12,rms):null;
    }
    // Hann FFT, robust noise density from neighboring bins outside the channel.
    public static double? SignalNoise(float[] frame,int rate,double center,double width){
        int n=frame.Length/2;
        if(n<512||(n&(n-1))!=0||!(width>0&&Math.Abs(center)+width/2<rate*.5))return null;
        var bins=new Complex[n];
        for(int i=0;i<n;i++)bins[i]=new Complex(frame[2*i],frame[2*i+1])*(1-Math.Cos(Math.Tau*i/n));
        Dsp.Fft(bins);
        double total=0;int inside=0;
        var side=new List<double>();
        for(int i=0;i<n;i++){
            double f=(i<n/2?i:i-n)*(double)rate/n;
            if(Math.Abs(f)<3.0*rate/n)continue;
            double rel=Math.Abs(f-center)/width;
            double p=bins[i].Real*bins[i].Real+bins[i].Imaginary*bins[i].Imaginary;
            if(rel<=.5){total+=p;inside++;}
            else if(rel>=.65&&rel<=1.65)side.Add(p);
        }
        if(side.Count<32||inside<8)return null;
        side.Sort();
        double noise=inside*side[side.Count/2]/Math.Log(2);
        if(noise<1e-15||total<=noise)return null;
        return 10*Math.Log10((total-noise)/noise);
    }
    public static void Test(){
        float[] points=Enumerable.Range(0,128).SelectMany(i=>new[]{(i%2==0?1f:-1f)*(i%8<4?.9f:1.1f),
            (i%4<2?1f:-1f)*(i%8<4?1.1f:.9f)}).ToArray();
        var q=new Quality(Error(points),null);
        if(q.Mer==null||Math.Abs(q.Mer.Value-20)>.001)throw new Exception("10% EVM / 20 dB MER");
        float[] raw=[-1,.25f,0,127/128f,.25f,.5f];
        var l=Level.Read(raw);var fixedIq=l.RemoveDc(raw);
        if(l.Rails!=2||l.Peak!=1||raw[0]!=-1||Math.Abs(Level.Read(fixedIq).Q)>1e-6)throw new Exception("DC or ADC test");
        var row=new Observation(DateTime.UtcNow,1,"B",8000000,915000000,-500000,new Gain(24,24),l,q,true,1234,0,0);
        var cells=row.Csv().Split(',');
        if(cells.Length!=Observation.Header.Split(',').Length||cells[14]!="10.00000"||cells[16]!="20.0000"||cells[17]!="")
            throw new Exception("CSV fidelity");
        var noisy=Signals.Generate(Wave.QPSK,8000000,-500000,.25,new(Extra:new(Snr:10)));
        var snr=SignalNoise(noisy,8000000,-500000,337500);
        if(!snr.HasValue||Math.Abs(snr.Value-(10+10*Math.Log10(8000000/337500)))>2)throw new Exception("Channel SNR "+snr);
    }
}

internal sealed record Observation(DateTime Utc,double Seconds,string Lane,int Rate,long Lo,double Shift,
    Gain Gain,Level Level,Quality Quality,bool Dc,ulong Pairs,int? Shortfalls,ulong Lost,double? Center=null,double? Width=null)
{
    public const string Header="utc,elapsed_s,lane,rate_sps,lo_hz,display_shift_hz,lna_db,vga_db,adc_peak_pct,adc_rms_pct,rail_pairs,frame_pairs,mean_i,mean_q,evm_pct,evm_db,mer_db,snr_est_db,dc_removed,pairs,shortfalls,host_lost,snr_center_hz,snr_bw_hz,format";
    public string Csv()=>FormattableString.Invariant($"{Utc:O},{Seconds:F6},{Lane},{Rate},{Lo},{Shift:F3},{Gain.Lna},{Gain.Vga},{100*Level.Peak:F4},{100*Level.Rms:F4},{Level.Rails},{Level.Samples},{Level.I:G8},{Level.Q:G8},{100*Quality.Evm:F5},{-Quality.Mer:F4},{Quality.Mer:F4},{Quality.Snr:F4},{Dc},{Pairs},{Shortfalls},{Lost},{Center:F3},{Width:F3},{Quality.Format}");
}
