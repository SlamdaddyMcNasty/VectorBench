using System.Numerics;
namespace VectorBench;

internal static class Constellation
{
    // All adjustments are confined to a temporary display buffer.
    public static double Scale(float[] iq)
    {
        double energy=0;
        foreach(double x in iq)energy+=x*x;
        return energy>0?Math.Min(4096,.58/Math.Sqrt(2*energy/iq.Length)):1;
    }

    // Remove the programmed offset, apply a root raised cosine matched filter,
    // and find the least amplitude variation over one symbol period.
    public static float[]? Symbols(float[] data,int rate,double offset,double baud,double alpha,Wave wave=Wave.QPSK)
    {
        int n=data.Length/2;
        double period=rate/baud;
        if(n<256||(n&(n-1))!=0||period<2||n/period<48||Math.Abs(offset)+baud*(1+alpha)/2>=rate*.5)return null;
        var z=new Complex[n];
        for(int i=0;i<n;i++)
            z[i]=new Complex(data[2*i],data[2*i+1])*Complex.FromPolarCoordinates(1,-Math.Tau*offset*i/rate);
        Dsp.Fft(z);
        for(int i=0;i<n;i++){
            double f=Math.Min(i,n-i)*period/n;
            double u=Math.Clamp((f-.5*(1-alpha))/alpha,0,1);
            z[i]*=Math.Cos(Math.PI*.5*u);
        }
        Dsp.Fft(z,true);
        int count=(int)Math.Floor(n/period)-16;
        Complex At(int j,double phase){
            double t=(j+8+phase)*period;
            int k=(int)t;
            return z[k]+(z[k+1]-z[k])*(t-k);
        }
        double best=double.PositiveInfinity,delay=0;
        for(int p=0;p<32;p++){
            double power=0,fourth=0;
            for(int j=0;j<count;j++){
                var v=At(j,p/32.0);
                double a=v.Real*v.Real+v.Imaginary*v.Imaginary;
                power+=a;fourth+=a*a;
            }
            if(power<1e-18)continue;
            double cost=count*fourth/(power*power);
            if(cost<best){best=cost;delay=p/32.0;}
        }
        if(!double.IsFinite(best))return null;
        var samples=Enumerable.Range(0,count).Select(i=>At(i,delay)).ToArray();
        var factor=Decisions.Fit(samples,wave);
        var points=new float[2*count];
        for(int i=0;i<count;i++){
            var v=samples[i]*factor;
            points[2*i]=(float)v.Real;points[2*i+1]=(float)v.Imaginary;
        }
        return points;
    }
    public static void Test(){
        var tx=Signals.Generate(Wave.QPSK,8000000,-500000,.25,new());
        var original=tx.ToArray();
        var rx=new float[16384];
        var rng=new Random(5);
        for(int j=0;j<rx.Length/2;j++){
            int k=2*(j+11);
            var v=new Complex(tx[k],tx[k+1])*Complex.FromPolarCoordinates(.08,.67);
            rx[2*j]=(float)(Math.Round(128*v.Real+rng.NextDouble()-.5)/128);
            rx[2*j+1]=(float)(Math.Round(128*v.Imaginary+rng.NextDouble()-.5)/128);
        }
        var before=rx.ToArray();
        var symbols=Symbols(rx,8000000,-500000,250000,.35)??throw new Exception("No symbols");
        var quadrants=new int[4];
        double error=0,scale=Scale(symbols)/.58;
        for(int i=0;i<symbols.Length;i+=2){
            quadrants[(symbols[i]>0?1:0)+(symbols[i+1]>0?2:0)]++;
            for(int j=i;j<i+2;j++)error+=Math.Pow(Math.Abs(symbols[j])*scale-Math.Sqrt(.5),2);
        }
        if(quadrants.Min()<15||Math.Sqrt(error*2/symbols.Length)>.2||!before.SequenceEqual(rx)||
           !tx.SequenceEqual(original)||Symbols(new float[16384],8000000,0,250000,.35)!=null)
            throw new Exception("Weak QPSK scatter regression");
    }
}
