using System.Runtime.InteropServices;

namespace VectorBench;

public sealed record SignalSettings(double Baud=250000,double Alpha=.35,double Tone=20000,
    double Deviation=75000,double Depth=.6,double Span=1000000,int Sweeps=4,uint Seed=42,double Index=1,
    Extras? Extra=null);

public static class Signals
{
    public const int Size=65536;
    [DllImport("Engine.dll")]
    static extern int waveform(Wave kind,int rate,double offset,double level,double baud,double alpha,
        double tone,double deviation,double depth,double span,int sweeps,uint seed,double index,[Out] float[] data);

    public static float[] Generate(Wave wave,int rate,double hz,double peak,SignalSettings s)
    {
        var samples=new float[Size*2];
        if(wave>=Wave.GMSK)return Dsp.Create(wave,rate,hz,peak,s);
        int result=waveform(wave,rate,hz,peak,s.Baud,s.Alpha,s.Tone,s.Deviation,s.Depth,s.Span,s.Sweeps,s.Seed,s.Index,samples);
        if(result!=0)throw new ArgumentException(result==-2?
            $"{wave} exceeds the available bandwidth. Reduce offset or bandwidth.":
            "Check modulation values, peak, rate and offset. Sweeps must be a power of two (1–4096).");
        if(wave!=Wave.Idle && s.Extra is Extras e){
            double worst=Math.Max(Math.Abs(hz+e.From),Math.Abs(hz+e.To+e.Drift*Size/rate));
            if(worst>Math.Abs(hz)&&waveform(wave,rate,worst,peak,s.Baud,s.Alpha,s.Tone,s.Deviation,s.Depth,s.Span,s.Sweeps,s.Seed,s.Index,new float[Size*2])!=0)
                throw new ArgumentException("Sweep exceeds available bandwidth.");
            Dsp.Process(samples,rate,hz,peak,s,0);
        }
        return samples;
    }

    public static void Test()
    {
        foreach(Wave wave in Enum.GetValues<Wave>())
        {
            var a=Generate(wave,8000000,125000,.75,wave==Wave.IQ_File?
                new(Extra:new(File:Convert.ToBase64String(BitConverter.GetBytes(1f).Concat(new byte[4]).ToArray()))):new());
            double peak=0;
            for(int j=0;j<a.Length;j+=2)peak=Math.Max(peak,Math.Sqrt(a[j]*a[j]+a[j+1]*a[j+1]));
            if(!(Math.Abs(peak-(wave==Wave.Idle?0:.75))<1e-6))throw new Exception("Invalid peak for "+wave);
        }
        try {Generate(Wave.Chirp,8000000,3500000,.75,new());throw new Exception("Invalid bandwidth accepted");}
        catch(ArgumentException){}
    }
}
