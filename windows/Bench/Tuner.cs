namespace VectorBench;

// Compare short runs at adjacent receive gains. Never touch the TX chain or RF amplifier.
internal sealed class Tuner
{
    Gain? best;
    double score;
    int direction=1;
    int count,failures;
    double sum;
    string key="";
    public void Reset(){best=null;direction=1;count=failures=0;sum=0;key="";}
    public Gain Step(Gain g,Level level,Quality quality,int goal,string channel){
        if(goal==0||level.Rails>0||level.Peak>.82){
            Reset();return g.Adjust(level.Peak,level.Rails>0||level.Peak>.82);
        }
        if(channel!=key){Reset();key=channel;}
        double? merit=goal==1?quality.Mer:quality.Snr;
        if(merit==null){
            count=0;sum=0;
            if(best is not null)return best;
            return g;
        }
        if(failures>=2)return g;
        sum+=merit.Value;
        if(++count<4)return g;
        double mean=sum/count;count=0;sum=0;
        if(best==null||mean>score+.2){best=g;score=mean;failures=0;}
        else{direction=-direction;failures++;}
        if(failures>=2)return best;
        Gain Trial(int sign){
            int v=best.Vga+sign*2;
            if(v>=0&&v<=62)return best with{Vga=v};
            if(sign>0&&best.Lna<40)return new(best.Lna+8,56);
            if(sign<0&&best.Lna>0)return new(best.Lna-8,6);
            return best;
        }
        if(direction>0&&level.Peak>.62){if(failures>0){failures=2;return best;}direction=-1;}
        var trial=Trial(direction);
        if(trial==best){direction=-direction;trial=Trial(direction);}
        return trial;
    }
    public static void Test(){
        foreach(int goal in new[]{1,2}){
            var tuner=new Tuner();var gain=new Gain(24,24);
            for(int j=0;j<24;j++){
                double db=30-Math.Abs(gain.Vga-28);
                gain=tuner.Step(gain,new(.4,.12,0,512,0,0),new(Math.Pow(10,-db/20),db),goal,"A");
            }
            if(gain.Vga!=28||tuner.Step(gain,new(1,.3,1,512,0,0),default,goal,"A").Vga>=28)throw new Exception("Gain search");
        }
    }
}
