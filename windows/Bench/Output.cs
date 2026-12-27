using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
namespace VectorBench;

public partial class MainWindow
{
    // T and R are the only active roles. Lane order always follows the physical wiring.
    static readonly string[] Roles=["--","T-","-T","R-","-R","TT","RR","TR","RT"];
    string? diskFolder;
    void Controller(bool receiveOnly)
    {
        Stop();
        var tracks=project.Tracks;
        var options=project.Hardware??new HardwareOptions(0,10,false,0,0,0,0);
        int lastMode=options.Mode;
        var dialog=this;
        var dock=new DockPanel{Margin=new(0,5,0,0)};
        var top=new StackPanel();
        DockPanel.SetDock(top,Dock.Top);dock.Children.Add(top);
        var setup=new StackPanel{Margin=new(6)};
        var status=Label("Scan, assign serials and verify the roles. Scan does not start RF.",Gold,13);
        status.TextWrapping=TextWrapping.Wrap;
        var timing=Label("",Teal,13);
        var summary=Label("",Muted,13);
        var plot=new LivePlot{Settings=prefs.Analyzer};
        var rack=new MonitorDock(this,plot);
        var mode=Choice(["Select roles","A TX   •   B off","A off   •   B TX","A RX   •   B off","A off   •   B RX",
            "A TX   •   B TX","A RX   •   B RX","A TX   •   B RX","A RX   •   B TX"],0);mode.Width=200;
        var txDefaults=tracks[0].Enabled?(tracks[1].Enabled?5:1):tracks[1].Enabled?2:0;
        mode.SelectedIndex=receiveOnly?4:lastMode>0&&Roles[lastMode].Contains('R')&&
            (Roles[lastMode][0]=='T')==tracks[0].Enabled&&(Roles[lastMode][1]=='T')==tracks[1].Enabled?lastMode:txDefaults;
        string RolesNow()=>Roles[mode.SelectedIndex];
        CheckBox Toggle(string label)=>new(){Content=label,Foreground=Text,VerticalAlignment=VerticalAlignment.Center,Margin=new(8)};
        var sync=Toggle("Hardware sync");sync.IsChecked=project.Sync;
        sync.ToolTip="Use A as the clock source and trigger for B. Connect A CLKOUT to B CLKIN and the trigger wiring. Both lanes must use the same sample rate.";
        var disk=Toggle("Record CS8");
        var cycles=Numeric(Input(project.Cycles.ToString()),"Passes","Number of complete TX timeline repeats. Zero loops until the time limit or Stop.");
        var txTime=Numeric(Input(project.Timeout.ToString()),"TX limit","Maximum transmit time in whole seconds. Zero disables this timer.");
        var rxTime=Numeric(Input(options.RxSeconds.ToString()),"RX length","Capture duration in seconds. Zero continues until Stop.");
        var follow=Toggle("Match TX passes");
        follow.IsChecked=options.Match;
        follow.ToolTip="Capture the complete programmed sequence, including leading delay, for a finite cycle count. Use equal rates and hardware sync for a shared start.";
        var folder=ActionButton("Folder…",()=>{
            var f=new OpenFolderDialog{Title="Choose CS8 recording folder"};
            if(f.ShowDialog(dialog)==true){diskFolder=f.FolderName;disk.ToolTip=diskFolder;status.Text=diskFolder;}
        });
        var device=new ComboBox[2];var lna=new ComboBox[2];var vga=new ComboBox[2];
        var amp=new CheckBox[2];var roleLabel=new TextBlock[2];
        var live=new CheckBox[2];var muted=new bool[2];
        var readings=new TextBlock[2];var bars=new ProgressBar[2];
        var inspect=new Button[2];
        var watchLane=Choice(["View A","View B"],1);
        var pick=ActionButton("Select DLL",()=>{
            var f=new OpenFileDialog{Filter="HackRF driver|hackrf-0.dll;hackrf.dll;libhackrf.dll"};
            if(f.ShowDialog(dialog)==true){dllPath=f.FileName;status.Text=dllPath;}
        });
        pick.IsEnabled=!HackRF.Loaded;
        var scan=ActionButton("Scan",()=>{
            if(dllPath==null){status.Text="Select the trusted x64 Radioconda DLL.";return;}
            try{
                var found=HackRF.Scan(dllPath);
                for(int i=0;i<2;i++){
                    device[i].ItemsSource=found.Serials;
                    device[i].SelectedIndex=Array.IndexOf(found.Serials,tracks[i].Serial.Length>0?tracks[i].Serial:i==0?prefs.A:prefs.B);
                }
                status.Text=$"libhackrf {found.Release}    /    {found.Serials.Length} HackRF One device(s). Check both serials.";
            }catch(Exception ex){status.Text=ex.Message;}
            pick.IsEnabled=!HackRF.Loaded;
        });
        setup.Children.Add(Row(Label("01   ROUTING",Teal,14),mode));
        setup.Children.Add(Row(pick,scan,sync));
        setup.Children.Add(Row(Label("A CLKOUT + trigger → B",Muted,12)));
        for(int i=0;i<2;i++){
            int n=i;
            var t=tracks[i];
            roleLabel[i]=Label("",i==0?Teal:Gold);roleLabel[i].Width=48;
            device[i]=Choice([],-1);device[i].Width=260;device[i].FontSize=12;
            lna[i]=Choice(Enumerable.Range(0,6).Select(k=>(8*k).ToString()).ToArray(),i==0?options.LnaA:options.LnaB);
            vga[i]=Choice(Enumerable.Range(0,32).Select(k=>(2*k).ToString()).ToArray(),i==0?options.VgaA:options.VgaB);
            lna[i].Width=vga[i].Width=64;
            lna[i].ToolTip="RX low-noise amplifier gain in dB. Use 8 dB steps.";
            vga[i].ToolTip="RX variable gain amplifier in dB. Use 2 dB steps.";
            amp[i]=Toggle("RF amp");
            amp[i].ToolTip="Enable the radio frequency amplifier for this lane. Check signal levels before enabling. This setting is session-only.";
            setup.Children.Add(Row(roleLabel[i],device[i]));
            setup.Children.Add(Label($"{t.LO/1e6:g} MHz   /   {t.Rate/1e6:g} MS/s   /   TX VGA {t.Gain} dB",Muted,12));
            setup.Children.Add(Row(amp[i],Label("LNA",Muted,12),lna[i],Label("VGA",Muted,12),vga[i]));
            readings[i]=Label("",i==0?Teal:Gold,12);
            bars[i]=new ProgressBar{Height=4,Margin=new(6,0,6,0),Maximum=1,Foreground=i==0?Teal:Gold,Background=GridLine,BorderThickness=new(0)};
            live[i]=Toggle("Mute "+LaneName(i));live[i].IsEnabled=false;
            live[i].Click+=(_,_)=>Volatile.Write(ref muted[n],live[n].IsChecked==true);
            inspect[i]=ActionButton("Analyze "+LaneName(i),()=>{
                if(captures[n] is not {} c)return;
                recording=c.Data;recordingRate=c.Rate;recordingLo=c.Lo;
                Lab(true);
            });
            inspect[i].IsEnabled=captures[i]!=null;
        }
        setup.Children.Add(Row(Label("02   TIMING    /    0 means unlimited",Teal,13),
            Hint("Amber means this limit is disabled. TX finishes at the first enabled limit. RX is independent unless Match TX passes is selected.")));
        cycles.Width=60;txTime.Width=70;rxTime.Width=70;
        setup.Children.Add(Row(Label("Passes",Muted),cycles,Label("TX limit s",Muted),txTime));
        setup.Children.Add(Row(Label("RX s",Muted),rxTime,follow));
        summary.TextWrapping=TextWrapping.Wrap;
        setup.Children.Add(summary);
        setup.Children.Add(Row(disk,folder));
        var depth=Choice(["8","16","32"],2);
        depth.ToolTip="Maximum complete 65,536-pair copies retained per verification step. Shorter steps use fewer.";
        setup.Children.Add(Row(Label("Verify copies",Muted),depth));
        CancellationTokenSource? session=null;
        Transport? ctrl=null;
        var stopTx=ActionButton("Stop TX",()=>{if(ctrl!=null)ctrl.StopTx=true;});
        var stopRx=ActionButton("Stop RX",()=>{if(ctrl!=null)ctrl.StopRx=true;});
        stopTx.IsEnabled=stopRx.IsEnabled=false;
        var scatterMode=Choice(["Follow TX","Auto IQ","Raw ±1 FS"],prefs.Analyzer.Mode);scatterMode.Width=150;
        var instrument=new Instrument(observations,dialog,plot,watchLane,()=>session?.Cancel());
        var commands=Row();
        var timelineText=Label("",Text,16);timelineText.TextWrapping=TextWrapping.Wrap;
        var check=ActionButton("Check clock",()=>Start(true));
        var start=ActionButton("Start…",()=>Start(false),true);
        var apply=ActionButton("Apply",()=>Start(false,true));
        commands.Children.Add(check);commands.Children.Add(apply);commands.Children.Add(start);
        var sidebar=new DockPanel{Background=Panel,Margin=new(0,0,4,0)};
        DockPanel.SetDock(commands,Dock.Bottom);sidebar.Children.Add(commands);
        sidebar.Children.Add(new ScrollViewer{Content=setup,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        top.Children.Add(Row(stopTx,stopRx,live[0],live[1],watchLane,inspect[0],inspect[1]));
        var work=new Grid();
        var side=new ColumnDefinition{Width=new GridLength(Math.Clamp(prefs.Sidebar,350,530)),MinWidth=345,MaxWidth=560};
        work.ColumnDefinitions.Add(side);
        work.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(7)});
        work.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star),MinWidth=350});
        var split=new GridSplitter{ResizeDirection=GridResizeDirection.Columns,ResizeBehavior=GridResizeBehavior.PreviousAndNext,HorizontalAlignment=HorizontalAlignment.Stretch,Background=GridLine};
        split.DragCompleted+=(_,_)=>prefs.Sidebar=side.ActualWidth;
        Grid.SetColumn(split,1);work.Children.Add(sidebar);work.Children.Add(split);
        var monitor=new DockPanel{Margin=new(6,0,0,0)};
        Grid.SetColumn(monitor,2);work.Children.Add(monitor);
        dock.Children.Add(work);
        void At(FrameworkElement e,Dock edge=Dock.Top){DockPanel.SetDock(e,edge);monitor.Children.Add(e);}
        At(status);At(timing);
        for(int i=0;i<2;i++){
            readings[i].Visibility=bars[i].Visibility=Visibility.Collapsed;
            readings[i].TextTrimming=TextTrimming.CharacterEllipsis;At(readings[i]);At(bars[i]);
        }
        var tools=Row(scatterMode,ActionButton("Swap",rack.Swap),ActionButton("Dock all",rack.DockAll),ActionButton("Reset layout",rack.Reset));
        scatterMode.ToolTip="Follow TX centers the display at the active transmit offset. Raw IQ keeps the full digital scale.";
        plot.Controls(instrument.Body,tools);
        scatterMode.SelectionChanged+=(_,_)=>{prefs.Analyzer.Mode=scatterMode.SelectedIndex;plot.Reset();};
        At(tools);
        plot.MarkerText.TextWrapping=TextWrapping.Wrap;
        At(plot.MarkerText);
        var detail=new Expander{Header="Display, gain, history, spectrum and waterfall",Foreground=Text,IsExpanded=prefs.Details,
            Content=new ScrollViewer{Content=instrument.Body,MaxHeight=212,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},Margin=new(3)};
        At(detail,Dock.Bottom);
        monitor.SizeChanged+=(_,_)=>((ScrollViewer)detail.Content).MaxHeight=Math.Clamp(monitor.ActualHeight-480,80,314);
        var metrics=new WrapPanel{Background=Panel,Margin=new(2)};
        metrics.Children.Add(plot.Accuracy);metrics.Children.Add(plot.LevelText);metrics.Children.Add(plot.Means);
        At(metrics,Dock.Bottom);
        monitor.Children.Add(rack.Root);
        var txOnly=new StackPanel{Margin=new(20),VerticalAlignment=VerticalAlignment.Center};
        txOnly.Children.Add(Label("TRANSMIT    /    PROGRAM",Teal,16));
        txOnly.Children.Add(timelineText);
        var txContent=new ScrollViewer{Content=txOnly,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var center=new Grid();monitor.Children.Remove(rack.Root);center.Children.Add(rack.Root);center.Children.Add(txContent);monitor.Children.Add(center);
        changeDisplay=value=>{
            Page(value?3:2);
            sidebar.Visibility=split.Visibility=value?Visibility.Collapsed:Visibility.Visible;
            side.MinWidth=value?0:345;side.Width=new GridLength(value?0:Math.Clamp(prefs.Sidebar,345,560));
            work.ColumnDefinitions[1].Width=new GridLength(value?0:7);
            if(value&&RolesNow()=="--")status.Text="Select roles and start the session in Hardware.";
        };
        cancelHardware=()=>session?.Cancel();
        releaseWorkspace=()=>{prefs.Details=detail.IsExpanded;rack.DockAll();instrument.CloseLog();};
        surface.Content=dock;
        void Layout(){
            string roles=RolesNow();
            bool tx=roles.Contains('T'),rx=roles.Contains('R');
            sync.IsEnabled=!roles.Contains('-');check.IsEnabled=sync.IsEnabled&&sync.IsChecked==true;
            start.IsEnabled=tx||rx;
            cycles.IsEnabled=tx;follow.IsEnabled=tx&&rx;
            bool match=tx&&rx&&follow.IsChecked==true;
            txTime.IsEnabled=tx&&!match;rxTime.IsEnabled=rx&&!match;
            disk.IsEnabled=rx;folder.IsEnabled=rx&&disk.IsChecked==true;
            watchLane.IsEnabled=roles=="RR";
            plot.MarkerText.Visibility=tools.Visibility=detail.Visibility=metrics.Visibility=rack.Root.Visibility=rx?Visibility.Visible:Visibility.Collapsed;
            txContent.Visibility=rx?Visibility.Collapsed:Visibility.Visible;
            timelineText.Text=tx?string.Join("\n\n",Enumerable.Range(0,2).Where(i=>roles[i]=='T').Select(i=>
                LaneName(i)+"    /    "+string.Join("   →   ",tracks[i].Steps.Select(s=>$"{s.Wave}  {s.Ms:g} ms")))):"Choose radio roles in Hardware to begin.";
            if(!rx)rack.DockAll();
            if(rx&&!watchLane.IsEnabled)watchLane.SelectedIndex=roles.IndexOf('R');
            decimal duration=roles=="TT"?Total:tx?tracks[roles.IndexOf('T')].Duration:0;
            double speed=0;
            for(int i=0;i<2;i++){
                char r=roles[i];
                roleLabel[i].Text=LaneName(i)+" "+(r=='T'?"TX":r=='R'?"RX":"off");
                device[i].IsEnabled=r!='-';amp[i].IsEnabled=r=='T';
                if(r!='T')amp[i].IsChecked=false;
                lna[i].IsEnabled=vga[i].IsEnabled=r=='R';
                if(r=='R')speed+=2*tracks[i].Rate/1e6;
            }
            summary.Text=(tx?$"TX pass {duration:g} ms    •    ":"")+(rx?$"RX {speed:g} MB/s    •    {(disk.IsChecked==true?$"{speed*3.6:g} GB/hour to disk":"Rolling memory only")}":"Zero passes and zero limit run until stopped.");
            timing.Text=check.IsEnabled?"Hardware start selected. Check CLKIN before running.":"Software start";
        }
        mode.SelectionChanged+=(_,_)=>Layout();
        foreach(var box in new[]{sync,disk,follow})box.Click+=(_,_)=>Layout();
        watchLane.SelectionChanged+=(_,_)=>plot.Reset();
        Layout();
        if(testing){
            foreach(int k in Enumerable.Range(1,8))mode.SelectedIndex=k;
            mode.SelectedIndex=7;
            plot.TestAnalyzer(tracks[1]);
            plot.Draw(recording,tracks[0],"Test");
            var demo=Session.Decode(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"QPSK-24-24.vb2.json")));
            if(demo.Hardware is not {LnaB:3,VgaB:12}||demo.Tracks[0].Gain!=15)throw new Exception("Invalid reference preset");
            var tx=demo.Tracks[0];
            var plan=new RadioPlan("demo",tx.Rate,tx.LO,0,false,0,1,demo.Transmission(0,false),new());
            var frame=Signals.Generate(Wave.QPSK,tx.Rate,-500000,.25,new(Extra:new(Snr:18)));
            var same=frame.ToArray();
            plot.Dc=plot.Hold=true;plot.Persistence=4;
            plot.Draw(frame,tracks[1],"Test",0,plan);
            if(plot.Metrics.Evm==null||!frame.SequenceEqual(same))throw new Exception("Live analysis test");
            instrument.Test(frame,tracks[1],plan);
            int count=Environment.GetCommandLineArgs().Contains("--snapshots")?112:1;
            for(int j=0;j<count;j++)plot.Draw(frame,tracks[1],"Sim B",0,plan);
            if(Environment.GetCommandLineArgs().Contains("--snapshots"))detail.IsExpanded=true;
            rack.Maximize(2);rack.Maximize(2);rack.Float(0);rack.DockAll();rack.Swap();rack.Reset();
        }
        async void Start(bool checkOnly,bool remember=false)
        {
            if(session!=null)return;
            try{
                string roles=RolesNow();
                bool tx=roles.Contains('T'),rx=roles.Contains('R');
                bool hardware=sync.IsEnabled&&sync.IsChecked==true;
                bool match=follow.IsEnabled&&follow.IsChecked==true;
                bool save=rx&&disk.IsChecked==true&&!checkOnly&&!remember;
                if(!tx&&!rx)throw new ArgumentException("Select radio roles.");
                if(hardware&&tracks[0].Rate!=tracks[1].Rate)throw new ArgumentException("Hardware sync requires matching sample rates.");
                int repeats=project.Cycles,seconds=project.Timeout;
                double duration=0;
                if(!checkOnly){
                    if(tx&&(!int.TryParse(cycles.Text,out repeats)||repeats is <0 or >100000))
                        throw new ArgumentException("Choose 0–100000 passes.");
                    if(tx&&!match&&(!int.TryParse(txTime.Text,out seconds)||seconds is <0 or >86400))
                        throw new ArgumentException("TX limit must be 0–86400 whole seconds.");
                    if(match){
                        if(repeats<1)throw new ArgumentException("Match TX passes needs a nonzero pass count.");
                        int sender=roles.IndexOf('T');
                        duration=project.Transmission(sender,false)[^1].End*(double)repeats/tracks[sender].Rate;
                    }else if(rx&&(!double.TryParse(rxTime.Text,out duration)||!(duration>=0&&duration<=86400)))
                        throw new ArgumentException("RX duration must be 0–86400 seconds.");
                }
                if(save&&!Directory.Exists(diskFolder))throw new ArgumentException("Select a recording folder.");
                var active=new List<RadioPlan>();
                var map=new List<int>();
                var lines=new List<string>();
                string stamp=DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
                for(int i=0;i<2;i++){
                    char r=roles[i];if(r=='-')continue;
                    var t=tracks[i];
                    string serial=device[i].SelectedItem as string??(remember?t.Serial:"");
                    if(serial.Length==0&&!remember)throw new ArgumentException("Scan and select a serial for "+LaneName(i)+".");
                    if(serial.Length>0&&active.Any(p=>p.Serial==serial))throw new ArgumentException("Select separate serials.");
                    bool power=r=='T'&&amp[i].IsChecked==true;
                    string? file=save&&r=='R'?Path.Combine(diskFolder!,$"VB-{stamp}-{LaneName(i)}-{t.LO}Hz-{t.Rate}sps.cs8"):null;
                    long count=duration==0?0:Math.Max(1,(long)Math.Round(duration*t.Rate));
                    Receiver? receiver=r=='R'?new Receiver(lna[i].SelectedIndex*8,vga[i].SelectedIndex*2,count,file):null;
                    active.Add(new(serial,t.Rate,t.LO,t.Gain,power,0,1,r=='T'?project.Transmission(i,roles=="TT"):[],new(),t.Mute,receiver));
                    map.Add(i);
                    lines.Add($"{LaneName(i)} {(r=='T'?"TX":"RX")}   {serial}   {t.LO/1e6:g} MHz"+
                        (r=='T'?$"\nVGA {t.Gain} dB, RF amp {(power?"ON":"off")}, peak ≤ {t.Steps.Max(s=>s.Peak)} FS, mute {t.Mute}":""));
                }
                if(!checkOnly){
                    if(save&&duration>0){
                        var root=Path.GetPathRoot(diskFolder!)!;
                        if(!root.StartsWith(@"\\")&&new DriveInfo(root).AvailableFreeSpace<active.Sum(p=>2L*(p.Rx?.Count??0)))
                            throw new IOException("Insufficient free space for the requested capture.");
                    }
                    string limit=match||seconds==0?"no time limit":$"{seconds} s limit";
                    if(tx&&!remember&&MessageBox.Show(dialog,string.Join("\n",lines)+
                        $"\nTX   {(repeats==0?"repeating":repeats+" passes")}, {limit}. "+
                        (rx?$"RX   {(duration==0?"continuous":duration.ToString("G6")+" s")}.\nRX and TX stop independently.":"")+
                        "\nVerify authorized setup and receiver protection. Mute can leak RF. Do not directly connect antenna ports.",
                        "Confirm physical transmission",MessageBoxButton.OKCancel,MessageBoxImage.Warning,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
                    lastMode=mode.SelectedIndex;
                    project=project with {Cycles=repeats,Timeout=seconds,Sync=hardware,
                        Hardware=new(lastMode,rx&&!match?duration:options.RxSeconds,match,
                            lna[0].SelectedIndex,lna[1].SelectedIndex,vga[0].SelectedIndex,vga[1].SelectedIndex)};
                    for(int i=0;i<2;i++){
                        tracks[i]=tracks[i] with {Enabled=roles[i]=='T',Serial=device[i].SelectedItem as string??tracks[i].Serial};
                        enabled[i].IsChecked=tracks[i].Enabled;
                    }
                    if(tracks[0].Serial.Length>0)prefs.A=tracks[0].Serial;
                    if(tracks[1].Serial.Length>0)prefs.B=tracks[1].Serial;
                    History();
                }
                if(remember){Design();return;}
                using var source=new CancellationTokenSource();
                session=source;LockSession(true,checkOnly?"Checking reference clock…":"Preparing "+mode.Text);
                commands.IsEnabled=false;ctrl=new Transport{TxSeconds=match?0:seconds};
                setup.IsEnabled=false;stopTx.IsEnabled=tx&&!checkOnly;stopRx.IsEnabled=rx&&!checkOnly;
                plot.Reset();
                Sweep? sweep=null;
                if(!checkOnly){
                    instrument.Start(ctrl,active,map);
                    paired=[];captureNote="Run a paired TX/RX sequence with matching LO and rate.";
                    if(tx&&rx){
                        var sender=active.Single(p=>p.Rx==null);
                        var listener=active.Single(p=>p.Rx!=null);
                        if(sender.Rate==listener.Rate&&sender.Frequency==listener.Frequency){
                            sweep=new Sweep(sender,8<<depth.SelectedIndex);
                            listener.Rx!.ObserveBlock=sweep.Collect;
                        }
                    }
                }
                for(int i=0;i<2;i++){
                    live[i].IsEnabled=roles[i]=='T'&&!checkOnly;
                    live[i].IsChecked=muted[i]=tracks[i].Mute;inspect[i].IsEnabled=false;
                    bars[i].Value=0;readings[i].Text="";
                    readings[i].Visibility=bars[i].Visibility=roles[i]!='-'&&!checkOnly?Visibility.Visible:Visibility.Collapsed;
                }
                status.Text=checkOnly?"Clock check • no RF streaming":"Preparing streams…";
                double previous=0;ulong[] prior=[0,0];int pending=0;
                ctrl.Update=(time,data)=>{
                    if(Interlocked.Exchange(ref pending,1)!=0)return;
                    Dispatcher.InvokeAsync(()=>{
                        Interlocked.Exchange(ref pending,0);
                        if(session!=source)return;
                        for(int k=0;k<data.Length;k++){
                            var m=data[k];int i=map[k];var p=active[k];
                            double speed=(m.Pairs-prior[k])*2e-6/Math.Max(.001,time-previous);
                            prior[k]=m.Pairs;
                            string state=m.Done?"Finished":p.Rx==null?PlayPosition(p,time):p.Rx.Path==null?"Rolling":"Recording";
                            readings[i].Text=$"{LaneName(i)} {(p.Rx==null?"TX":"RX")}    {m.Pairs:N0} pairs    {speed:F2} MB/s    •    firmware shortfalls {m.Shortfalls?.ToString()??"n/a"}    {(p.Rx==null?"":$"•    host loss {m.Lost}")}    •    {state}";
                            bool plotted=false;
                            if(m.Done)bars[i].Value=1;
                            else if(p.Rx==null)bars[i].Value=time*p.Rate/p.Spans[^1].End%1;
                            if(p.Rx!=null){
                                if(!m.Done)bars[i].Value=p.Rx.Count>0?Math.Min(1,(double)m.Pairs/p.Rx.Count):time%1;
                                if(i==watchLane.SelectedIndex&&m.Frame!=null&&(!m.Done||!plot.HasFrame)){
                                    int other=1-k;
                                    var sender=active.Count==2&&!data[other].Done?active[other]:null;
                                    plot.Draw(m.Frame,tracks[i],LaneName(i),scatterMode.SelectedIndex,
                                        sender?.Rx==null?sender:null,hardware?Math.Max(0,(m.Pairs-m.Frame.Length/4.0)/p.Rate):time);
                                    plotted=m.Frame.Length>=1024;
                                }
                                instrument.SenderState(active.Count==2&&active[1-k].Rx==null&&!data[1-k].Done&&!muted[map[1-k]]);
                                instrument.Observe(i,m,time,tracks[i],plotted);
                            }
                        }
                        previous=time;
                        hardwareState.Text=$"{mode.Text}   /   {time:F2} s    •    "+string.Join("    ",data.Select((x,j)=>LaneName(map[j])+(x.Done?" done":$" {x.Pairs:N0} pairs")));
                        if(hardware)timing.Text="CLKIN detected at start   •   B armed before A   •   Trigger arrival unmeasured";
                        if(tx&&!rx)timelineText.Text=string.Join("\n\n",active.Select((p,j)=>LaneName(map[j])+"   /   "+PlayPosition(p,time)+"\n"+string.Join("  →  ",p.Spans.Select(s=>s.Wave))));

                        status.Text=$"{time:F2} s    •    TX position estimated from elapsed time    •    STOP ALL cancels both lanes";
                    });
                };
                void Report(string message)=>Dispatcher.InvokeAsync(()=>{if(session==source)timing.Text=message;});
                var run=ctrl;
                await Task.Run(()=>HackRF.Run(active.ToArray(),repeats,source.Token,_=>{},hardware,checkOnly,Report,
                    muted:k=>Volatile.Read(ref muted[map[k]]),control:run));
                if(checkOnly){timing.Text="B detected CLKIN. A CLKOUT switched off. Trigger not tested.";status.Text="Clock check complete.";return;}
                foreach(var p in active)if(p.Rx is {Data.Length:>0} rec){
                    int i=map[active.IndexOf(p)];
                    captures[i]=(rec.Data,p.Rate,p.Frequency);
                    recording=rec.Data;recordingRate=p.Rate;recordingLo=p.Frequency;
                }
                for(int k=0;k<active.Count;k++){
                    int i=map[k];
                    var p=active[k];
                    if(p.Rx is Receiver receiver)
                        readings[i].Text=$"{LaneName(i)} RX    {receiver.Received:N0} pairs    •    retained {receiver.Data.Length/2:N0}    •    firmware shortfalls {receiver.Shortfalls?.ToString()??"n/a"}    •    host loss {receiver.Lost}";
                    else readings[i].Text=$"{LaneName(i)} TX closed    •    "+readings[i].Text;
                }
                timing.Text=hardware?"CLKIN detected at start. B armed before A. Trigger arrival unmeasured.":"Software start";
                if(sweep!=null){
                    paired=sweep.Finish();
                    captureNote=(hardware?"Hardware trigger":"Software start • check step alignment")+"    /    First pass    /    "+DateTime.Now.ToString("HH:mm:ss");
                    if(active.Any(p=>p.Rx?.Lost>0||p.Rx?.Shortfalls>0))captureNote+="    •    RX losses reported";
                    if(paired.Length>0)captureNote+="    •    "+paired.Length+" steps";
                }
                status.Text="Streams closed. "+(paired.Length>0?"F6 Verify   /   ":"")+(save?$"Files in {diskFolder}":"")+
                    string.Join(" ",active.Where(p=>p.Rx!=null).Select(p=>$"   {LaneName(map[active.IndexOf(p)])} RX {p.Rx!.Received:N0} pairs."));
            }catch(OperationCanceledException){status.Text="Start canceled.";}
            catch(Exception ex){status.Text=ex.Message+" Verify output is off.";}
            finally{
                instrument.Stop();session=null;commands.IsEnabled=true;
                LockSession(false,status.Text.Contains("Verify output")?"CHECK OUTPUT   /   "+status.Text:"IDLE   /   "+status.Text);
                ctrl=null;setup.IsEnabled=true;
                stopTx.IsEnabled=stopRx.IsEnabled=false;
                for(int i=0;i<2;i++){live[i].IsEnabled=false;inspect[i].IsEnabled=captures[i]!=null;if(!checkOnly)amp[i].IsChecked=false;}
            }
        }

    }
}
