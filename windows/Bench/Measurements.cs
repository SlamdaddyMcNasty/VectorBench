using System.Numerics;
namespace VectorBench;
public static class Measurements
{
    public static double Power(float[] frame,int rate,double center,double width)
    {
        if(!(width>0&&Math.Abs(center)+width/2<=rate/2.0))throw new ArgumentException("Channel must fit within the sample rate.");
        int n=frame.Length/2;
        var bins=new Complex[n];
        for(int i=0;i<n;i++)bins[i]=new(frame[2*i],frame[2*i+1]);
        Dsp.Fft(bins);
        double sum=0;
        for(int i=0;i<n;i++){
            double f=(i<n/2?i:i-n)*(double)rate/n;
            if(f>=center-width/2&&f<center+width/2)sum+=bins[i].Magnitude*bins[i].Magnitude;
        }
        return 10*Math.Log10(sum/n/n);
    }
    public static int[] Peaks(float[] bins)
    {
        var peaks=new List<int>();
        foreach(int k in Enumerable.Range(1,bins.Length-2).Where(i=>bins[i]>=bins[i-1]&&bins[i]>bins[i+1]&&bins[i]>-120)
            .OrderByDescending(i=>bins[i])){
            if(peaks.All(j=>Math.Abs(j-k)>8))peaks.Add(k);
            if(peaks.Count==5)break;
        }
        return peaks.ToArray();
    }
    public static double[] Mask(string input,int rate,int n)
    {
        var rows=Dsp.Rows(input,2).ToArray();
        if(rows.Length<2||rows.Zip(rows.Skip(1)).Any(p=>p.First[0]>=p.Second[0]))throw new ArgumentException("Use increasing mask offsets in kHz.");
        var limits=new double[n];
        for(int i=0,j=1;i<n;i++){
            double f=(i/(double)n-.5)*rate/1000;
            while(j<rows.Length-1&&f>rows[j][0])j++;
            var a=rows[j-1];var b=rows[j];
            limits[i]=a[1]+(b[1]-a[1])*Math.Clamp((f-a[0])/(b[0]-a[0]),0,1);
        }
        return limits;
    }
    public static void Test()
    {
        var cw=Signals.Generate(Wave.CW,8000000,125000,.5,new());
        if(Math.Abs(Power(cw,8000000,125000,10000)+6.0206)>.001)throw new Exception("Power integral");
        if(Mask("-100 -40; 100 0",8000000,1024)[512]!=-20)throw new Exception("Mask interpolation");
        var ph=new SignalSettings(Extra:new(Snr:18,Phase:3,Start:.3,Drift:1000));
        var a=Signals.Generate(Wave.CW,8000000,0,.5,ph);
        if(!a.SequenceEqual(Signals.Generate(Wave.CW,8000000,0,.5,ph))||a.SequenceEqual(cw))throw new Exception("Seeded effects");
        var gmsk=Signals.Generate(Wave.GMSK,8000000,0,1,new());
        for(int j=0;j<gmsk.Length;j+=2)if(Math.Abs(gmsk[j]*gmsk[j]+gmsk[j+1]*gmsk[j+1]-1)>1e-5)
            throw new Exception("GMSK envelope");
        var ofdm=Signals.Generate(Wave.OFDM_QPSK,8000000,0,1,new());
        try{Signals.Generate(Wave.FM,8000000,0,1,new(Extra:new(To:3800000)));throw new Exception("Sweep accepted");}
        catch(ArgumentException){}
        var ramp=Signals.Generate(Wave.CW,8000000,0,1,new(Extra:new(Start:0,End:1)));
        if(ramp[0]!=0||ramp[^2]!=1)throw new Exception("Ramp endpoints");
        var example=new Session([new([new Step(Wave.OFDM_QAM16,10,0,.5,ph)]),new([new Step(Wave.Pulse,1,0,.75,new())])]);
        if(Session.Decode(example.Encode()).Encode()!=example.Encode())throw new Exception("Alpha 5 save/load");
        if(!ofdm.Take(64).SequenceEqual(ofdm.Skip(512).Take(64)))throw new Exception("Cyclic prefix");
        foreach(var ext in new[]{".cs8",".cs16",".cf32"}){
            var file=System.IO.Path.Combine(System.IO.Path.GetTempPath(),Guid.NewGuid()+ext);
            try{
                float[] pair=[-.5f,0,.25f,.75f];Dsp.Export(file,pair);
                if(!pair.SequenceEqual(Dsp.Import(file)))throw new Exception("IQ round trip");
            }finally{System.IO.File.Delete(file);}
        }
    }
}
