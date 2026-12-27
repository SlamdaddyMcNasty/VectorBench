using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
namespace VectorBench;

internal record TrialResult(Gain Gain,Level Level,double? Evm,double? Ber,string Status);
internal static class GainTrials
{
    public static Gain[] Grid(Gain initial,int radius){
        return (from l in new[]{initial.Lna-8,initial.Lna,initial.Lna+8}
                from v in new[]{initial.Vga-radius,initial.Vga,initial.Vga+radius}
                where l>=0&&l<=40&&v>=0&&v<=62
                orderby l+v,l
                select new Gain(l,v)).ToArray();
    }
    public static TrialResult Score(Gain g,CheckInput input){
        var level=Level.Read(input.Data);
        if(level.Rails>0||level.Peak>=.88)return new(g,level,null,null,"Headroom");
        try{
            var r=Verification.Run(input,false);
            return new(g,level,r.Evm,r.Ber,"Locked");
        }catch(ArgumentException){return new(g,level,null,null,"No lock");}
    }
    public static TrialResult? Best(IEnumerable<TrialResult> rows)=>
        rows.Where(x=>x.Evm.HasValue&&x.Level.Rails==0&&x.Level.Peak<.88).OrderBy(x=>x.Evm).FirstOrDefault();
    public static void Test(){
        var grid=Grid(new(24,24),4);
        if(grid.Length!=9||Grid(new(40,62),8).Length!=4||grid.First()!=new Gain(16,20))throw new Exception("Gain grid");
        var data=Sweep.Demo()[3];
        var bad=Score(grid[0],data with{Data=[-1,0]});
        var good=Score(grid[1],data);
        if(bad.Evm!=null||good.Evm==null||Best([bad,good])!=good)throw new Exception("Gain selection");
    }
}

public partial class MainWindow
{
    sealed partial class Instrument
    {
        readonly ComboBox radius=Choice(["±2 dB","±4 dB","±8 dB"],1);
        readonly TextBlock progress=Label("Requires one repeating PSK/QAM step with paired RX.",Muted,12);
        readonly List<TrialResult> trials=[];
        readonly CheckBox useBest=Box("Apply best",true);
        readonly ListBox trialRows=new(){Background=Base,Foreground=Text,BorderThickness=new(0),FontFamily=new FontFamily("Consolas"),MaxHeight=133};
        Button begin=null!,cancel=null!,save=null!;
        Step? reference;
        int rxRate,trialLane=-1,trialIndex,revision;
        Gain[] candidates=[];
        Gain? initialGain;
        double confirmed=-1;
        bool calculating,senderReady;
        void AddGainSweep(){
            begin=ActionButton("Sweep RX",BeginTrials,true);
            begin.IsEnabled=false;
            begin.ToolTip="Test adjacent LNA settings (±8 dB) and three VGA settings. Ranks single-copy reference EVM. Use a single steady waveform. Auto gain switches off.";
            radius.ToolTip="VGA range around current gain. Only supported hardware values are tested.";
            cancel=ActionButton("Cancel sweep",()=>EndTrials(false,false));cancel.IsEnabled=false;
            save=ActionButton("Sweep CSV",()=>{
                var f=new SaveFileDialog{Filter="Gain sweep|*.csv",FileName="RX-gain.csv"};
                try{
                    if(f.ShowDialog(owner)==true)File.WriteAllLines(f.FileName,trials.Select(t=>
                        FormattableString.Invariant($"{t.Gain.Lna},{t.Gain.Vga},{t.Level.Peak:G6},{t.Level.Rms:G6},{t.Level.Rails},{t.Evm:G9},{t.Ber:G9},{t.Status}"))
                        .Prepend("lna_db,vga_db,peak_fs,rms_fs,rail_pairs,evm_fraction,ber,status"));
                }catch(Exception ex){MessageBox.Show(owner,ex.Message);}
            });
            save.IsEnabled=false;progress.TextWrapping=TextWrapping.Wrap;
            Body.Children.Add(Row(begin,Label("VGA span",Muted,12),radius,useBest,cancel,save));
            Body.Children.Add(progress);Body.Children.Add(trialRows);
        }
        void PrepareSweep(List<RadioPlan> plans){
            reference=null;senderReady=false;begin.IsEnabled=false;
            var tx=plans.FirstOrDefault(p=>p.Rx==null);
            var rx=plans.FirstOrDefault(p=>p.Rx!=null);
            if(tx==null||rx==null||tx.Rate!=rx.Rate||tx.Frequency!=rx.Frequency||
                tx.Spans.Length!=1||tx.Spans[0].Source is not Step s||!Decisions.Modes.Contains(s.Wave)||
                tx.Spans[0].End<4*Signals.Size){
                progress.Text="Sweep requires one steady PSK/QAM step with paired RX, matching LO and rate.";return;
            }
            reference=s;rxRate=rx.Rate;
            progress.Text="Sweep uses three blocks per setting. Allow 12 seconds with steady TX. Earlier results remain until the next sweep.";
        }
        public void SenderState(bool ready){
            senderReady=ready;
            if(!ready&&trialLane>=0)EndTrials(false,false);
            begin.IsEnabled=ready&&reference!=null&&trialLane<0&&transport!=null&&mapping[selector.SelectedIndex]>=0;
        }
        void BeginTrials(){
            int i=selector.SelectedIndex;
            if(!senderReady||transport==null||reference==null||trialLane>=0||mapping[i]<0||applied[i] is not Gain g)return;
            if(requested[i]!=null){progress.Text="Wait for pending gain change, then retry.";return;}
            initialGain=g;trialLane=i;trialIndex=0;revision++;calculating=false;
            enabled[i]=false;auto.IsChecked=false;
            gainRow.IsEnabled=radius.IsEnabled=begin.IsEnabled=useBest.IsEnabled=save.IsEnabled=false;
            cancel.IsEnabled=true;
            trials.Clear();trialRows.Items.Clear();
            trialRows.Items.Add("LNA  VGA    Peak     EVM        BER       Status");
            candidates=GainTrials.Grid(g,2<<radius.SelectedIndex);NextTrial();
        }
        void NextTrial(){
            var g=candidates[trialIndex];
            progress.Text=$"Measuring {trialIndex+1} / {candidates.Length}   •   RX {g.Lna} / {g.Vga} dB";
            confirmed=-1;Request(trialLane,g);gainRow.IsEnabled=false;
        }
        void EndTrials(bool complete,bool stopped){
            if(transport!=null)transport.SampleTrial=false;
            if(stopped)begin.IsEnabled=false;
            int i=trialLane;
            if(i<0)return;
            revision++;trialLane=-1;
            var best=GainTrials.Best(trials);
            bool apply=complete&&useBest.IsChecked==true&&best!=null;
            var target=apply?best!.Gain:initialGain!;
            if(!stopped&&mapping[i]>=0)Request(i,target);
            progress.Text=(complete?"Completed":"Stopped")+"   /   "+(best==null?"No eligible locks":$"Best RX {best.Gain.Lna} / {best.Gain.Vga} dB   •   EVM {best.Evm:P2}")+
                (stopped?"   •   Session ended":apply?"   •   Best requested":"   •   Initial gain requested");
            cancel.IsEnabled=false;radius.IsEnabled=useBest.IsEnabled=true;save.IsEnabled=trials.Count>0;
            begin.IsEnabled=!stopped&&senderReady;ShowLane();
        }
        async void ObserveTrial(int i,Meter meter,double seconds,Gain g){
            if(i!=trialLane||transport==null||reference==null)return;
            gainRow.IsEnabled=false;
            if(meter.Done){EndTrials(false,true);return;}
            if(calculating||g!=candidates[trialIndex])return;
            if(confirmed<0){confirmed=seconds;return;}
            if(seconds-confirmed<.32)return;
            if(meter.Trial is not {Length:>=393216} data){transport.SampleTrial=true;return;}
            transport.SampleTrial=false;calculating=true;
            int current=revision;
            var input=new CheckInput(1,reference,rxRate,data,"Gain sweep");
            try{
                var result=testing?GainTrials.Score(g,input):await Task.Run(()=>GainTrials.Score(g,input));
                if(revision!=current)return;
                trials.Add(result);
                trialRows.Items.Add($"{g.Lna,3}  {g.Vga,3}  {result.Level.Peak,7:P1} {result.Evm,8:P2} {result.Ber,10:P4}    {result.Status}");
                trialRows.ScrollIntoView(trialRows.Items[trialRows.Items.Count-1]);
                calculating=false;
                if(result.Status=="Headroom"||++trialIndex==candidates.Length)EndTrials(true,false);
                else NextTrial();
            }catch(Exception ex){
                if(current==revision){EndTrials(false,false);progress.Text=ex.Message;}
            }
        }
    }
}
