using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
namespace VectorBench;

public partial class MainWindow
{
    readonly Queue<Observation> observations=new();
    sealed partial class Instrument
    {
        readonly Queue<Observation> history;
        readonly Window owner;
        readonly Action stopAll;
        readonly LivePlot plot;
        readonly ComboBox selector;
        readonly ComboBox lna=Choice(Enumerable.Range(0,6).Select(i=>(8*i).ToString()).ToArray(),0);
        readonly ComboBox vga=Choice(Enumerable.Range(0,32).Select(i=>(2*i).ToString()).ToArray(),0);
        readonly CheckBox auto=Box("Auto gain",false);
        readonly TextBlock state=Label("Waiting for RX",Muted,12);
        readonly WrapPanel gainRow;
        public readonly StackPanel Body=new();
        readonly bool[] enabled=[false,false];
        readonly double[] next=[0,0];
        readonly Gain?[] requested=[null,null];
        readonly Gain?[] applied=[null,null];
        readonly int[] mapping=[-1,-1];
        Transport? transport;
        Window? log;
        public void CloseLog()=>log?.Close();
        ListBox? rows;
        bool editing;
        readonly Tuner[] tuning=[new(),new()];
        readonly double[] logAt=[0,0];
        static readonly double[] Intervals=[0,.25,1,5,10];
        Action? trend;
        static CheckBox Box(string label,bool value)=>new(){Content=label,IsChecked=value,Margin=new(7),Foreground=Text,VerticalAlignment=VerticalAlignment.Center};
        public Instrument(Queue<Observation> entries,Window dialog,LivePlot view,ComboBox lane,Action stop)
        {
            stopAll=stop;
            history=entries;owner=dialog;plot=view;selector=lane;
            var config=plot.Settings;
            var avg=Choice(["1","4","8","16","32"],config.Avg);
            var keep=Choice(["1","2","4","8","16","32"],config.Keep);
            var hold=Box("Peak hold",config.Hold);var dc=Box("Remove DC",config.Dc);var ideal=Box("Ideal points",config.Ideal);
            avg.Width=keep.Width=lna.Width=vga.Width=72;
            avg.ToolTip="Exponential averaging of FFT power. 1 shows the latest frame.";
            keep.ToolTip="Number of recent constellation updates retained.";
            dc.ToolTip="Subtract the measured I and Q means on a display copy. Can suppress a real signal at the center.";
            auto.ToolTip="Changes hardware RX gain for the viewed lane. Manual gain input returns to manual mode. RF amp stays off.";
            void Settings(){
                plot.Averaging=int.Parse((string)avg.SelectedItem);plot.Persistence=int.Parse((string)keep.SelectedItem);
                plot.Dc=dc.IsChecked==true;plot.Ideal=ideal.IsChecked==true;plot.Hold=hold.IsChecked==true;
                config.Avg=avg.SelectedIndex;config.Keep=keep.SelectedIndex;
                config.Hold=plot.Hold;config.Ideal=plot.Ideal;config.Dc=plot.Dc;
                plot.Reset();
            }
            Settings();
            var goal=Choice(["ADC level","Min EVM","Max SNR"],config.Goal);goal.Width=114;
            goal.ToolTip="Choose an RX gain objective. EVM and SNR use four measurements per trial and stop after two unsuccessful trials. Toggle Auto gain to restart.";
            goal.SelectionChanged+=(_,_)=>{config.Goal=goal.SelectedIndex;foreach(var tune in tuning)tune.Reset();};
            var period=Choice(["Each frame","250 ms","1 s","5 s","10 s"],config.Interval);period.Width=115;
            period.SelectionChanged+=(_,_)=>{config.Interval=period.SelectedIndex;Array.Clear(logAt);};
            avg.SelectionChanged+=(_,_)=>Settings();keep.SelectionChanged+=(_,_)=>Settings();
            foreach(var box in new[]{hold,dc,ideal})box.Click+=(_,_)=>Settings();
            Body.Children.Add(Row(Label("Average",Muted,12),avg,hold,Label("Persist",Muted,12),keep,ideal,dc,
                ActionButton("Reset",plot.Reset)));
            Body.Children.Add(Row(Label("Log interval",Muted,12),period,ActionButton("History / CSV",ShowLog)));
            gainRow=Row(Label("Live RX   •   LNA dB",Teal,13),lna,Label("VGA dB",Muted,13),vga,auto,goal,state);
            gainRow.IsEnabled=false;Body.Children.Add(gainRow);
            AddGainSweep();
            var manual=Box("Manual SNR band",config.Center!=null);
            var center=Numeric(Input(((config.Center??-500000)/1000).ToString()),"Center kHz","SNR measurement center relative to the receiver LO, in kHz.");
            var span=Numeric(Input((config.Width/1000).ToString()),"BW kHz","Full noise measurement channel width in kHz.");
            var band=Label("Auto uses the symbol bandwidth in Follow TX.",Muted,12);
            void ApplyBand(){
                if(!manual.IsChecked.GetValueOrDefault()){
                    config.Center=null;plot.Band=null;band.Text="Auto uses the symbol bandwidth in Follow TX.";return;
                }
                if(!double.TryParse(center.Text,out var c)||!double.TryParse(span.Text,out var b)||
                    !double.IsFinite(c)||!double.IsFinite(b)||Math.Abs(c)>10000||b>20000||b<=0){
                    manual.IsChecked=false;config.Center=null;plot.Band=null;band.Text="Invalid band. Using auto.";return;
                }
                config.Center=c*1000;config.Width=b*1000;plot.Band=(c*1000,b*1000);band.Text=$"Applied {c:g} ± {b/2:g} kHz";
            }
            ApplyBand();
            manual.Click+=(_,_)=>ApplyBand();
            Body.Children.Add(Row(manual,Label("Center kHz",Muted,12),center,Label("BW kHz",Muted,12),span,
                ActionButton("Apply",ApplyBand),band));
            selector.SelectionChanged+=(_,_)=>ShowLane();
            auto.Click+=(_,_)=>{
                int i=selector.SelectedIndex;enabled[i]=auto.IsChecked==true;next[i]=0;tuning[i].Reset();
            };
            void Manual(){
                if(editing||transport==null)return;
                int i=selector.SelectedIndex;
                if(mapping[i]<0)return;
                auto.IsChecked=enabled[i]=false;
                Request(i,new Gain(lna.SelectedIndex*8,vga.SelectedIndex*2));
            }
            lna.SelectionChanged+=(_,_)=>Manual();vga.SelectionChanged+=(_,_)=>Manual();
        }
        public void Test(float[] data,Track t,RadioPlan plan){
            var test=new Transport();
            int i=selector.SelectedIndex;
            Start(test,[plan with {Rx=new Receiver(24,24,0)}],[i]);
            vga.SelectedIndex=11;
            if(test.TakeGain(0)!=new Gain(24,22))throw new Exception("Manual gain UI");
            Observe(i,new Meter(100,false,0,0,data,new Gain(24,22)),1,t,true);
            if(history.Last().Gain!=new Gain(24,22))throw new Exception("History gain");
            var interval=plot.Settings.Interval;plot.Settings.Interval=2;
            var reading=new Meter(101,false,0,0,data,new Gain(24,22));
            Observe(i,reading,2,t,true);
            int saved=history.Count;
            Observe(i,reading,2.2,t,true);
            if(history.Count!=saved)throw new Exception("Log interval");
            Observe(i,reading,3,t,true);
            if(history.Count!=saved+1)throw new Exception("Log timer");
            plot.Settings.Interval=interval;
            ShowLog();CloseLog();
            Stop();
            if(plan.Spans.Length==1){
                Start(test,[plan,plan with{Rx=new Receiver(24,24,0)}],[1-i,i]);
                SenderState(true);BeginTrials();
                var full=data.Concat(data).Concat(data).ToArray();
                for(int n=0;n<9;n++){
                    var g=test.TakeGain(1)??throw new Exception("Missing gain request");
                    var sample=reading with{Applied=g};
                    Observe(i,sample,2*n,t,false);
                    Observe(i,sample,2*n+.5,t,false);
                    if(!test.SampleTrial)throw new Exception("No IQ requested");
                    Observe(i,sample with{Trial=full},2*n+.7,t,false);
                }
                if(trialLane!=-1||trials.Count!=9||test.TakeGain(1)!=GainTrials.Best(trials)?.Gain)
                    throw new Exception("Gain sweep completion");
                Observe(i,reading with{Applied=GainTrials.Best(trials)!.Gain},19,t,false);
                SenderState(true);BeginTrials();
                if(trialLane!=i)throw new Exception("Gain sweep restart");
                EndTrials(false,false);
                if(test.TakeGain(1)!=initialGain)throw new Exception("Gain restoration");
                Stop();
            }
        }
        void ShowLane(){
            int i=selector.SelectedIndex;if(i<0)return;
            editing=true;
            auto.IsChecked=enabled[i];
            gainRow.IsEnabled=trialLane<0&&transport!=null&&mapping[i]>=0;
            if((requested[i]??applied[i]) is Gain g){
                lna.SelectedIndex=g.Lna/8;vga.SelectedIndex=g.Vga/2;
            }
            editing=false;
        }
        void Request(int i,Gain value){
            if(mapping[i]<0||transport==null)return;
            requested[i]=value;
            transport.SetGain(mapping[i],value);
            if(selector.SelectedIndex==i){state.Text="Applying gain…";plot.Reset();ShowLane();}
        }
        public void Start(Transport ctrl,List<RadioPlan> plans,List<int> indices){
            transport=ctrl;Array.Clear(logAt);foreach(var tune in tuning)tune.Reset();
            Array.Fill(mapping,-1);Array.Clear(requested);Array.Clear(applied);Array.Clear(enabled);Array.Clear(next);
            for(int k=0;k<plans.Count;k++)if(plans[k].Rx is Receiver rx){
                mapping[indices[k]]=k;applied[indices[k]]=new Gain(rx.Lna,rx.Vga);
            }
            state.Text="Manual until Auto gain is selected.";ShowLane();
            PrepareSweep(plans);
        }
        public void Stop(){
            EndTrials(false,true);
            transport=null;gainRow.IsEnabled=false;
            Array.Clear(enabled);auto.IsChecked=false;state.Text="Live gain applies during RX only.";
        }
        public void Observe(int i,Meter m,double seconds,Track track,bool plotted){
            if(m.Applied is not Gain current)return;
            bool changed=applied[i]!=current;
            applied[i]=current;
            if(requested[i]==current)requested[i]=null;
            if(m.Done){mapping[i]=-1;enabled[i]=false;}
            ObserveTrial(i,m,seconds,current);
            if(i==selector.SelectedIndex){
                if(changed||m.Done)ShowLane();
                state.Text=$"{LaneName(i)}   {current.Lna} / {current.Vga} dB   •   {(m.Done?"Stopped":enabled[i]?"Auto":"Manual")}";
            }
            if(m.Frame is not {Length:>=1024} data)return;
            var level=Level.Read(data);
            if(plotted&&seconds>=logAt[i]){
                logAt[i]=seconds+Intervals[plot.Settings.Interval];
                var sample=new Observation(DateTime.UtcNow,seconds,LaneName(i),track.Rate,track.LO,plot.Shift,
                    current,level,plot.Metrics,plot.Dc,m.Pairs,m.Shortfalls,m.Lost,plot.ActualBand?.Center,plot.ActualBand?.Width);
                if(history.Count>=100000)history.Dequeue();
                history.Enqueue(sample);
                if(rows!=null){
                    if(rows.Items.Count>=500)rows.Items.RemoveAt(rows.Items.Count-1);
                    rows.Items.Insert(0,Line(sample));trend?.Invoke();
                }
            }
            if(enabled[i]&&!m.Done&&requested[i]==null&&(seconds>=next[i]||level.Rails>0)&&!changed){
                if(!plotted&&plot.Settings.Goal!=0&&level.Rails==0&&level.Peak<=.82)return;
                var adjusted=tuning[i].Step(current,level,plot.Metrics,plot.Settings.Goal,$"{plot.Metrics.Format}/{plot.Shift}/{plot.ActualBand}");
                if(adjusted!=current)Request(i,adjusted);
                next[i]=seconds+(adjusted!=current||plot.Settings.Goal==0?.75:.15);
            }
        }
        static string Line(Observation x)=>FormattableString.Invariant($"{x.Utc:HH:mm:ss.fff}    {x.Lane}   {x.Gain.Lna,2}/{x.Gain.Vga,-2}   {x.Level.Peak*100,6:F1}%   {x.Level.Rails,5}    {100*x.Quality.Evm,7:F2}   {x.Quality.Mer,7:F2}   {x.Quality.Snr,7:F2}   {x.Pairs,14}");
        void ShowLog(){
            if(log!=null){log.Activate();return;}
            var dock=new DockPanel{Margin=new(12)};
            log=new Window{Owner=owner,Width=960,Height=570,Title="Receiver measurements   /   Latest 500 frames",Background=owner.Background,Content=dock,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            rows=new ListBox{Background=Panel,Foreground=Text,FontFamily=new FontFamily("Consolas"),FontSize=14,BorderThickness=new(0)};
            foreach(var entry in history.TakeLast(500).Reverse())rows.Items.Add(Line(entry));
            void Export(){
                try{
                    var file=new SaveFileDialog{Filter="Measurements|*.csv",FileName="VectorBench-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".csv"};
                    if(file.ShowDialog(log)!=true)return;
                    var copy=history.ToArray();
                    var path=file.FileName;
                    WriteLog(path,copy);
                }catch(Exception ex){MessageBox.Show(ex.Message);}
            }
            async void WriteLog(string path,Observation[] copy){
                try{await Task.Run(()=>File.WriteAllLines(path,copy.Select(x=>x.Csv()).Prepend(Observation.Header)));}
                catch(Exception ex){MessageBox.Show(ex.Message);}
            }
            log.PreviewKeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Escape)stopAll();};
            var bar=Row(ActionButton("Export CSV",Export,true),ActionButton("Stop all",stopAll),Label("Up to 100,000 displayed RX frames   •   Blank = unavailable",Muted,13));
            var measure=Choice(["EVM %","MER dB","SNR dB","Peak %","RMS %"],0);
            var lane=Choice(["Lane A","Lane B"],selector.SelectedIndex);
            var graph=new Canvas{Width=840,Height=120,Background=Base};
            var legend=Label("",Muted,12);
            trend=()=>{
                graph.Children.Clear();
                var data=history.TakeLast(500).Where(r=>r.Lane==LaneName(lane.SelectedIndex)).ToArray();
                double? Value(Observation r)=>measure.SelectedIndex switch{
                    0=>100*r.Quality.Evm,1=>r.Quality.Mer,2=>r.Quality.Snr,3=>100*r.Level.Peak,_=>100*r.Level.Rms};
                var valid=data.Select(Value).OfType<double>().ToArray();
                if(valid.Length<2){legend.Text="Waiting for measurements";return;}
                double lo=valid.Min(),hi=valid.Max(),span=Math.Max(.001,(data[^1].Utc-data[0].Utc).TotalSeconds);
                legend.Text=$"Min {lo:F2}    Max {hi:F2}    Latest {valid[^1]:F2}    /    {span:F1} s";
                System.Windows.Shapes.Polyline? line=null;
                foreach(var r in data){
                    if(Value(r) is not double y){line=null;continue;}
                    var p=new Point(6+828*(r.Utc-data[0].Utc).TotalSeconds/span,hi==lo?60:112-104*(y-lo)/(hi-lo));
                    if(line==null){
                        line=new System.Windows.Shapes.Polyline{Stroke=Teal,StrokeThickness=1.6};
                        graph.Children.Add(line);
                    }
                    line.Points.Add(p);
                }
            };
            lane.SelectionChanged+=(_,_)=>trend?.Invoke();measure.SelectionChanged+=(_,_)=>trend?.Invoke();trend();
            var chart=new Viewbox{Child=graph,Stretch=Stretch.Fill,Height=132,Margin=new(5)};
            var header=Label("UTC              RX   LNA/VGA   Peak     Rails     EVM %     MER dB   SNR dB          Pairs",Teal,14);
            header.FontFamily=rows.FontFamily;
            foreach(FrameworkElement e in new FrameworkElement[]{bar,Row(lane,measure,legend),chart,header}){DockPanel.SetDock(e,Dock.Top);dock.Children.Add(e);}
            dock.Children.Add(rows);
            log.Closed+=(_,_)=>{log=null;rows=null;trend=null;};
            if(testing){log.ShowInTaskbar=false;log.Opacity=0;}
            log.Show();
        }
    }
}
