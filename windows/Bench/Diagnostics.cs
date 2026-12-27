using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
namespace VectorBench;

public partial class MainWindow
{
    static void Tile(Grid parent,int col,string title,UIElement content,string caption){
        var card=new DockPanel{Margin=new(3),Background=Panel};
        var heading=Label(title,col==0?Teal:Gold,14);
        heading.TextWrapping=TextWrapping.Wrap;
        var subtitle=Label(caption,Muted,12);subtitle.TextWrapping=TextWrapping.Wrap;
        DockPanel.SetDock(heading,Dock.Top);DockPanel.SetDock(subtitle,Dock.Bottom);
        card.Children.Add(heading);card.Children.Add(subtitle);card.Children.Add(content);
        Grid.SetColumn(card,col);parent.Children.Add(card);
    }
    static UIElement Graph(double[] series,double range,Brush color,bool counts=false){
        const int w=600,h=240;
        var c=new Canvas{Width=w,Height=h,Background=Base,ClipToBounds=true};
        for(int i=1;i<8;i++){
            c.Children.Add(new Line{X1=i*w/8,X2=i*w/8,Y2=h,Stroke=GridLine});
            c.Children.Add(new Line{Y1=i*h/8,Y2=i*h/8,X2=w,Stroke=GridLine});
        }
        double Y(double a)=>counts?h-1-(h-4)*a/range:h*.5-(h*.5-3)*a/range;
        if(counts){
            for(int i=0;i<series.Length;i++){
                double x=w*(i+.5)/series.Length;
                c.Children.Add(new Line{X1=x,X2=x,Y1=h,Y2=Y(series[i]),Stroke=i is 0 or 255?Bad:color,StrokeThickness=2});
            }
        }else{
            var lines=new Polyline{Stroke=color,StrokeThickness=1.1};
            int bins=Math.Min(series.Length,w);
            for(int x=0;x<bins;x++){
                double min=double.MaxValue,max=double.MinValue;
                for(int j=x*series.Length/bins;j<(x+1)*series.Length/bins;j++){
                    min=Math.Min(min,series[j]);max=Math.Max(max,series[j]);
                }
                double at=x*(w-1.0)/(bins-1);
                lines.Points.Add(new Point(at,Y(min)));lines.Points.Add(new Point(at,Y(max)));
            }
            c.Children.Add(lines);
        }
        return new Viewbox{Child=c,Stretch=Stretch.Fill,Margin=new(8)};
    }
    static void Diagnostics(Grid charts,CheckResult r,int mode,bool eq){
        var a=r.Stats;
        if(mode==0){
            void Side(int col,SymbolScore s,string title){
                Tile(charts,col,$"{title}   /   EVM {s.Evm:P2}    BER {s.Ber:P4}",ErrorsPlot(r,s),
                    $"{s.BitErrors:N0} errors in {s.Total*Verification.Bits(r.Input.Step.Wave):N0} bits    •    Green correct   /   Red error   /   Gold ideal");
            }
            Side(0,a.Baseline,"1×   •   Single tap");
            Side(1,a.Selected,$"{a.Copies}×   •   {(eq?"Adaptive EQ":"Single tap")}");
        }else if(mode==1){
            double peak=Math.Max(a.I.Max(),a.Q.Max());
            for(int k=0;k<2;k++){
                int[] bins=k==0?a.I:a.Q;
                Tile(charts,k,$"{(k==0?"I":"Q")}   /   {bins[0]+bins[255]:N0} rail-bin samples",
                    Graph(bins.Select(v=>(double)v).ToArray(),peak,k==0?Teal:Gold,true),
                    $"−128    /    0    /    +127     •     0 to {peak:N0} counts per bin");
            }
        }else{
            void Errors(int k,double[] values,string title,string unit){
                double max=Math.Max(.001,values.Max(x=>Math.Abs(x)));
                double rms=Math.Sqrt(values.Average(x=>x*x));
                Tile(charts,k,$"{title}    •    RMS {rms:F2}{unit}",Graph(values,max,k==0?Teal:Gold),
                    $"±{max:F2}{unit}    /    First {values.Length:N0} decisions   •   Min/max envelope");
            }
            Errors(0,a.Amplitude,"Magnitude error","%");Errors(1,a.Phase,"Phase error","°");
        }
    }
}
