using System.Numerics;
namespace VectorBench;

internal static class Decisions
{
    public static readonly Wave[] Modes=[Wave.BPSK,Wave.QPSK,Wave.PSK8,Wave.QAM16,Wave.QAM64,Wave.QAM256];
    static int Side(Wave w)=>w switch{Wave.QAM16=>4,Wave.QAM64=>8,Wave.QAM256=>16,_=>0};
    static int Order(Wave w)=>w switch{Wave.BPSK=>2,Wave.PSK8=>8,_=>4};
    static double Unit(int n)=>Math.Sqrt(3.0/(2*(n*n-1)));
    static double Origin(Wave w)=>w==Wave.QPSK?Math.PI/4:0;
    public static IEnumerable<Complex> Grid(Wave w){
        int n=Side(w);
        if(n==0){
            for(int i=0;i<Order(w);i++)yield return Complex.FromPolarCoordinates(1,Origin(w)+Math.Tau*i/Order(w));
        }else for(int i=1-n;i<n;i+=2)for(int j=1-n;j<n;j+=2)yield return new Complex(i,j)*Unit(n);
    }
    public static Complex Slice(Complex x,Wave w){
        int n=Side(w);
        if(n==0){
            double step=Math.Tau/Order(w);
            return Complex.FromPolarCoordinates(1,Origin(w)+step*Math.Round((x.Phase-Origin(w))/step));
        }
        double u=Unit(n);
        double Quantize(double a)=>u*Math.Clamp(2*Math.Round((a/u-1)/2)+1,1-n,n-1);
        return new(Quantize(x.Real),Quantize(x.Imaginary));
    }
    static double Power(Complex x)=>x.Real*x.Real+x.Imaginary*x.Imaginary;
    public static Complex Fit(Complex[] x,Wave w){
        int n=Side(w);
        double scale=1/Math.Sqrt(x.Average(Power));
        Complex fit=scale;
        if(n==0){
            Complex moment=0;
            foreach(var a in x){
                var v=a*scale;v*=v;
                if(Order(w)>=4)v*=v;
                if(Order(w)==8)v*=v;
                moment+=v;
            }
            fit*=Complex.FromPolarCoordinates(1,Origin(w)-moment.Phase/Order(w));
        }else{
            // Search a quadrant for the closest square grid, then refine by least squares.
            double best=double.PositiveInfinity;
            for(int p=0;p<4*n;p++){
                var test=Complex.FromPolarCoordinates(scale,p*Math.PI/(8*n));
                double cost=0;
                for(int k=0;k<Math.Min(x.Length,384);k++){
                    var y=x[k]*test;cost+=Power(y-Slice(y,w));
                }
                if(cost<best){best=cost;fit=test;}
            }
        }
        for(int pass=0;pass<5;pass++){
            Complex dot=0;double energy=0;
            foreach(var a in x){
                var d=Slice(a*fit,w);
                dot+=a*Complex.Conjugate(d);energy+=Power(d);
            }
            if(dot.Magnitude>1e-12)fit=energy/dot;
        }
        return fit;
    }
    public static double? Evm(float[]? x,Wave w){
        if(x==null||x.Length<64)return null;
        double err=0,refPower=0;var visits=new HashSet<Complex>();
        for(int i=0;i<x.Length;i+=2){
            var a=new Complex(x[i],x[i+1]);var d=Slice(a,w);
            visits.Add(d);err+=Power(a-d);refPower+=Power(d);
        }
        double rms=Math.Sqrt(err/refPower);
        return visits.Count>=Math.Min(Order(w),4)&&rms<.55?Math.Max(1e-12,rms):null;
    }
    public static void Test(){
        foreach(var w in Modes){
            var x=Signals.Generate(w,8000000,-500000,.25,new());
            var rx=new float[16384];
            for(int i=0;i<rx.Length/2;i++){
                var z=new Complex(x[2*i+22],x[2*i+23])*Complex.FromPolarCoordinates(.18,.47);
                rx[2*i]=(float)z.Real;rx[2*i+1]=(float)z.Imaginary;
            }
            var e=Evm(Constellation.Symbols(rx,8000000,-500000,250000,.35,w),w);
            if(!(e<.035))throw new Exception($"{w} recovery {e}");
        }
    }
}
