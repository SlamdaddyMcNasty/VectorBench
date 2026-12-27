using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace VectorBench;

public partial class MainWindow : Window
{
    static readonly Brush Teal = ColorOf("#4DDECA"), Gold=ColorOf("#FFC47B"), Text=ColorOf("#E3EEF7"),
        Muted=ColorOf("#9FB7CB"), Panel=ColorOf("#142333"), GridLine=ColorOf("#283E51");
    static Brush ColorOf(string hex) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    static TextBlock Label(string s,Brush color,double size=14)=>new(){Text=s,Foreground=color,FontSize=size,VerticalAlignment=VerticalAlignment.Center,Margin=new(6)};
    static ComboBox Choice(string[] values,int index)=>new(){ItemsSource=values,SelectedIndex=index,Width=100,Margin=new(5),
        Background=Base,Foreground=Text,BorderBrush=GridLine,Template=SelectShape,ItemContainerStyle=OptionShape,
        Padding=new(6),VerticalContentAlignment=VerticalAlignment.Center};
    static TextBox Input(string s)=>new(){Text=s,Width=92,Margin=new(5),Padding=new(6),Background=Panel,Foreground=Text,BorderBrush=GridLine};
    static Button ActionButton(string s,Action act,bool primary=false)
    {
        var b=new Button{Content=s,Background=primary?Teal:GridLine,Foreground=primary?Accent:Text,BorderThickness=new(0),Margin=new(4),Padding=new(12,7,12,7)};
        b.Template=KeyShape;b.Cursor=System.Windows.Input.Cursors.Hand;
        b.Click+=(_,_)=>act();
        return b;
    }
    static WrapPanel Row(params UIElement[] children)
    {
        var row=new WrapPanel{Margin=new(0,4,0,4)};
        foreach(var child in children) row.Children.Add(child);
        return row;
    }

    Session project=new([new([new(Wave.CW,500,-500000,.25,new()),new(Wave.Idle,500,0,.25,new())]),
        new([new(Wave.FM,500,500000,.25,new()),new(Wave.Idle,500,0,.25,new())])]);
    SpanInfo[][] plans=[[],[]];
    readonly Canvas strip=new(){Height=106,Background=Panel,ClipToBounds=true};
    readonly Canvas graph=new(){Background=Panel,ClipToBounds=true,MinHeight=170};
    readonly TextBlock info=Label("",Gold),clock=Label("",Teal),readout=Label("",Text,13);
    readonly ComboBox view=Choice(["RF spectrum","Baseband","Time IQ"],0);
    readonly ComboBox target=Choice(["Lane A","Lane B"],0);
    readonly TextBlock[] laneInfo=[Label("",Teal,13),Label("",Gold,13)];
    readonly CheckBox[] enabled=[new(),new()],mute=[new(),new()];
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(32)};
    readonly Stopwatch watch=new();
    readonly Line playhead=new(){Stroke=Text,StrokeThickness=2,Y1=0,Y2=106,IsHitTestVisible=false};
    int lane,index;
    decimal position;

    Track Current=>project.Tracks[lane];
    decimal Total=>project.Total;
    static string LaneName(int i)=>i==0?"A":"B";
    public MainWindow()
    {
        Title="Vector Bench   /   2.0.0";
        FontSize=14;
        var dock=new DockPanel{Margin=new(8,0,0,0),MinHeight=540};
        var left=new StackPanel{Margin=new(10)};
        var layout=new Grid{Margin=new(0,6,0,5)};
        var sidebar=new ColumnDefinition{MinWidth=260,MaxWidth=440,Width=new GridLength(Math.Clamp(prefs.DesignWidth,260,440))};
        designSide=sidebar;
        layout.ColumnDefinitions.Add(sidebar);
        layout.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(6)});
        layout.ColumnDefinitions.Add(new ColumnDefinition{MinWidth=460});
        layout.Children.Add(new ScrollViewer{Content=left,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Background=Panel});
        var gutter=new GridSplitter{Background=GridLine,HorizontalAlignment=HorizontalAlignment.Stretch,
            ResizeDirection=GridResizeDirection.Columns,ResizeBehavior=GridResizeBehavior.PreviousAndNext};
        gutter.DragCompleted+=(_,_)=>prefs.DesignWidth=sidebar.ActualWidth;
        Grid.SetColumn(gutter,1);layout.Children.Add(gutter);
        var right=new ScrollViewer{Content=dock,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        Grid.SetColumn(right,2);layout.Children.Add(right);
        void Top(UIElement e){DockPanel.SetDock(e,Dock.Top);dock.Children.Add(e);}
        left.Children.Add(Label("01     PROJECT",Muted,12));
        left.Children.Add(Row(ActionButton("Open…",Open),ActionButton("Save as…",Save),ActionButton("Presets",Library)));
        left.Children.Add(Row(ActionButton("Load setup…",()=>Setup(false)),ActionButton("Save setup…",()=>Setup(true))));
        left.Children.Add(new Border{Background=GridLine,Height=1,Margin=new(6,8,6,9)});
        left.Children.Add(Label("02     SIGNAL PATHS",Muted,12));
        Top(Row(Label("OFFLINE",Teal,12),ActionButton("▶   Run preview",Run,true),
            ActionButton("Stop preview",Stop),clock));
        for(int i=0;i<2;i++){
            int n=i;
            void Toggle(CheckBox box,string caption){
                box.Content=caption;box.Foreground=Text;box.Margin=new(7);box.VerticalAlignment=VerticalAlignment.Center;
                box.Click+=(_,_)=>{
                    project.Tracks[n]=project.Tracks[n] with {Enabled=enabled[n].IsChecked==true,Mute=mute[n].IsChecked==true};
                    Refresh();
                };
            }
            Toggle(enabled[i],"TX default");Toggle(mute[i],"Mute IQ");
            mute[i].ToolTip="Send zero IQ while preserving timing. LO leakage is possible.";
            enabled[i].ToolTip="Preselect this lane for TX. Hardware Control shows the final roles before start.";
            var badge=Label($"LANE   {LaneName(i)}",i==0?Teal:Gold,15);
            badge.FontWeight=FontWeights.SemiBold;
            left.Children.Add(Row(badge,ActionButton("Settings",()=>LaneEdit(n)),
                ActionButton("Select",()=>Select(n,Math.Min(index,project.Tracks[n].Steps.Count-1)))));
            laneInfo[i].TextWrapping=TextWrapping.Wrap;left.Children.Add(laneInfo[i]);
            left.Children.Add(Row(enabled[i],mute[i]));
            left.Children.Add(new Border{Background=GridLine,Height=1,Margin=new(6,6,6,8)});
        }
        left.Children.Add(Label("03     EDITING",Muted,12));left.Children.Add(Workflow());
        left.Children.Add(Row(Label("Step units",Muted,13),frequencyUnits,durationUnits));
        left.Children.Add(Row(ActionButton("Analyze / export",()=>Lab(false)),ActionButton("RX setup",CaptureDialog)));
        var scroll=new ScrollViewer{Content=strip,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility=ScrollBarVisibility.Disabled};
        int scale=1;
        var zoomLabel=Label("1×",Teal,12);
        void Scale(int value,double fraction=.5){
            double width=Math.Max(1,scroll.ViewportWidth);
            double focus=(scroll.HorizontalOffset+fraction*width)/Math.Max(width,strip.Width>0?strip.Width:width);
            scale=Math.Clamp(value,1,128);strip.Width=width*scale;
            zoomLabel.Text=scale+"×";scroll.ScrollToHorizontalOffset(Math.Max(0,focus*strip.Width-fraction*width));
        }
        scroll.SizeChanged+=(_,_)=>{if(scroll.ActualWidth>0)strip.Width=scroll.ActualWidth*scale;};
        scroll.PreviewMouseWheel+=(_,e)=>{
            if(System.Windows.Input.Keyboard.Modifiers!=System.Windows.Input.ModifierKeys.Control)return;
            Scale(e.Delta>0?scale*2:scale/2,e.GetPosition(scroll).X/Math.Max(1,scroll.ActualWidth));e.Handled=true;
        };
        Top(scroll);sequenceOnly.Add(scroll);
        var zoomBar=Row(Label("TIMELINE",Muted,12),ActionButton("−",()=>Scale(scale/2)),zoomLabel,ActionButton("+",()=>Scale(scale*2)),
            ActionButton("Fit",()=>Scale(1)),Label("Ctrl + wheel to zoom    /    Drag to reorder or resize at the right edge",Muted,12));
        Top(zoomBar);sequenceOnly.Add(zoomBar);
        Top(Row(ActionButton("‹",()=>Select(lane,Math.Max(0,index-1))),ActionButton("›",()=>Select(lane,Math.Min(Current.Steps.Count-1,index+1))),
            ActionButton("Edit step",()=>StepEdit(false),true),ActionButton("+ Add",()=>StepEdit(true)),
            ActionButton("Duplicate",()=>{try{Insert(Current.Steps[index]);}catch(Exception ex){info.Text=ex.Message;}}),
            ActionButton("Remove",()=>{if(Current.Steps.Count>1){Current.Steps.RemoveAt(index);Select(lane,Math.Min(index,Current.Steps.Count-1));}})));
        readout.TextWrapping=info.TextWrapping=TextWrapping.Wrap;
        Top(info);
        view.Width=145;
        Top(Row(view,Label("Measure",Muted),target,ActionButton("Reset zoom",()=>{zoom=1;ResetPlot();}),
            Label("Wheel zoom   •   Left / right click for cursors 1 / 2",Muted,13)));
        Top(readout);
        dock.Children.Add(graph);
        strip.SizeChanged+=(_,_)=>DrawTimeline();
        graph.SizeChanged+=(_,_)=>Plot();
        view.SelectionChanged+=(_,_)=>{zoom=1;ResetPlot();};
        target.SelectionChanged+=(_,_)=>ResetPlot();
        graph.MouseWheel+=(_,e)=>Zoom(e.GetPosition(graph).X,e.Delta);
        graph.MouseDown+=(_,e)=>Measure(e.GetPosition(graph).X,e.ChangedButton==System.Windows.Input.MouseButton.Left?0:1);
        timer.Tick+=(_,_)=>Seek((decimal)watch.Elapsed.TotalMilliseconds%Total);
        BuildShell(layout);
        Loaded+=(_,_)=>{Select(0,0);RestorePage();};
        Closed+=(_,_)=>timer.Stop();
    }
    void Run(){watch.Restart();timer.Start();Seek(0);}
    void Stop(){timer.Stop();watch.Stop();}
    void Seek(decimal ms)
    {
        position=ms;
        playhead.X1=playhead.X2=strip.ActualWidth*(double)(ms/Total);
        clock.Text=$"{ms:0.###} / {Total:0.###} ms";
        if(plans[0].Length==0)return;
        var next=Enumerable.Range(0,2).Select(i=>plans[i].FirstOrDefault(x=>x.End>ms*project.Tracks[i].Rate/1000)?.Source).ToArray();
        if(!next.SequenceEqual(showing)){showing=next;Plot();}
    }
    void Refresh()
    {
        Stop();
        History();
        plans=project.Compile();
        for(int i=0;i<2;i++){
            var t=project.Tracks[i];
            enabled[i].IsChecked=t.Enabled;mute[i].IsChecked=t.Mute;
            laneInfo[i].Text=$"{t.LO/1e6:0.######} MHz     •     {t.Rate/1e6:g} MS/s     •     VGA {t.Gain} dB\nDelay  {t.Lead:N0} samples  ({t.LeadMs*1000:0.######} µs)\n{t.Steps.Count} {(t.Steps.Count==1?"step":"steps")}     /     {t.Duration:0.######} ms";
        }
        var s=Current.Steps[index];
        info.Text=$"{LaneName(lane)}  /  {index+1}    {s.Wave}     {s.Ms/MsUnit:g} {durationUnits.Text}     {s.Offset/HzUnit:g} {frequencyUnits.Text}     {s.Peak:g} FS      •      Generated IQ preview    /    TX requires confirmation";
        DrawTimeline();
        Seek(Current.LeadMs+Current.Steps.Take(index).Sum(x=>x.Ms));
        ResetPlot();
    }
    void Select(int n,int j){lane=n;index=j;target.SelectedIndex=n;Refresh();}
    void DrawTimeline()
    {
        strip.Children.Clear();
        double w=strip.ActualWidth;
        if(w<1)return;
        for(int i=0;i<2;i++){
            var t=project.Tracks[i];
            decimal at=t.LeadMs;
            for(int j=0;j<t.Steps.Count;j++){
                int n=i,k=j;
                var s=t.Steps[j];
                double width=w*(double)(s.Ms/Total);
                var tile=new Border{Width=width,Height=50,ClipToBounds=true,BorderThickness=new(1),
                    Background=s.Wave==Wave.Idle?GridLine:i==0?LaneA:LaneB,
                    BorderBrush=i==lane&&j==index?Text:Background,
                    ToolTip=$"{LaneName(i)}{j+1}   {s.Wave}   {at:g} → {at+s.Ms:g} ms   {s.Offset/1000:g} kHz",
                    Child=Label($"{LaneName(i)}{j+1}    {s.Wave}     {s.Ms:g} ms",Text,13)};
                Canvas.SetLeft(tile,w*(double)(at/Total));Canvas.SetTop(tile,2+52*i);strip.Children.Add(tile);
                at+=s.Ms;
                double origin=0;
                bool resize=false;
                tile.MouseLeftButtonDown+=(_,e)=>{
                    Stop();origin=e.GetPosition(strip).X;
                    if(e.ClickCount==2){Select(n,k);StepEdit(false);return;}
                    resize=e.GetPosition(tile).X>=width-Math.Min(width*.3,10);
                    tile.CaptureMouse();Canvas.SetZIndex(tile,2);
                };
                tile.MouseMove+=(_,e)=>{
                    if(!tile.IsMouseCaptured){
                        tile.Cursor=e.GetPosition(tile).X>=width-Math.Min(width*.3,10)?System.Windows.Input.Cursors.SizeWE:System.Windows.Input.Cursors.Hand;return;
                    }
                    double dx=e.GetPosition(strip).X-origin;
                    if(resize)tile.Width=Math.Max(1,width+dx);
                    else tile.RenderTransform=new TranslateTransform(dx,0);
                };
                tile.MouseLeftButtonUp+=(_,e)=>{
                    if(!tile.IsMouseCaptured)return;
                    tile.ReleaseMouseCapture();
                    double x=e.GetPosition(strip).X;
                    if(Math.Abs(x-origin)>3){
                        if(resize)t.Steps[k]=s with {Ms=Math.Clamp(Math.Round(s.Ms+Total*(decimal)((x-origin)/w),6),.001m,3600000m)};
                        else {
                            decimal drop=Total*(decimal)(x/w),cursor=t.LeadMs;
                            int dest=0;
                            foreach(var item in t.Steps){if(drop<(cursor+=item.Ms))break;dest++;}
                            dest=Math.Min(dest,t.Steps.Count-1);
                            t.Steps.RemoveAt(k);t.Steps.Insert(dest,s);Select(n,dest);return;
                        }
                    }
                    Select(n,k);
                };
            }
        }
        strip.Children.Add(playhead);
        playhead.X1=playhead.X2=w*(double)(position/Total);
    }
    [STAThread]
    public static int Main(string[] args)
    {
        if(args is ["--check-recovery",var path]){
            try{Offline.Regression(path);return 0;}
            catch(Exception ex){System.IO.File.WriteAllText(System.IO.Path.Combine(path,"Recovery-check.txt"),ex.ToString());return 1;}
        }
        if(args.Contains("--test")){Session.Test();Timeline.Test();Signals.Test();TestSpectrum();Measurements.Test();Constellation.Test();Quality.Test();Decisions.Test();Comparison.Test();Sweep.Test();GainTrials.Test();Tuner.Test();HackRF.Test();return 0;}
        var app=new Application();
        var window=new MainWindow();
        if(args.Contains("--smoke")){
            app.DispatcherUnhandledException+=(_,e)=>{
                System.IO.File.WriteAllText(System.IO.Path.Combine(AppContext.BaseDirectory,"smoke-error.txt"),e.Exception.ToString());
                e.Handled=true;app.Shutdown(1);
            };
            window.Opacity=0;window.ShowInTaskbar=false;
            window.ContentRendered+=(_,_)=>{
                var demo=System.IO.Path.Combine(AppContext.BaseDirectory,"Delay-demo.vb2.json");
                if(System.IO.File.Exists(demo)){
                    window.project=Session.Decode(System.IO.File.ReadAllText(demo));
                    window.Select(0,0);
                    if(window.Total!=2025 || window.project.Tracks[1].Lead!=200000 || window.project.Tracks.Any(t=>t.Enabled))
                        throw new Exception("Demo timing or startup state");
                }
                window.Run();window.Stop();window.Select(1,0);
                foreach(int v in new[]{1,2,0}){window.view.SelectedIndex=v;window.Zoom(420,120);window.Measure(350,0);window.Measure(490,1);}
                var labFile=System.IO.Path.Combine(AppContext.BaseDirectory,"Analyzer-demo.vb2.json");
                window.project=Session.Decode(System.IO.File.ReadAllText(labFile));
                foreach(var track in window.project.Tracks)ValidateTrack(track);
                window.Select(0,1);
                var original=window.project.Encode();
                window.Insert(new Step(Wave.Pulse,100,0,.25,new()));
                window.Restore(true);
                if(original!=window.project.Encode())throw new Exception("Undo");
                window.Restore(false);window.Restore(true);
                window.project=Session.Decode(System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory,"Four-step-TX-RX.vb2.json")));
                foreach(var track in window.project.Tracks)ValidateTrack(track);
                window.Select(0,0);
                if(window.project.Hardware is not {Mode:7,Match:true}||window.project.Transmission(0,false)[^1].End!=32000000)
                    throw new Exception("TX/RX demo failed");
                window.recording=Signals.Generate(Wave.QPSK,8000000,0,.5,new());
                window.recordingRate=8000000;window.recordingLo=915000000;
                void Snapshot(string name){
                    if(!args.Contains("--snapshots"))return;
                    window.UpdateLayout();
                    var root=(FrameworkElement)window.Content;
                    var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap((int)(root.ActualWidth+root.Margin.Left+root.Margin.Right),(int)(root.ActualHeight+root.Margin.Top+root.Margin.Bottom),96,96,PixelFormats.Pbgra32);
                    bmp.Render(root);
                    var enc=new System.Windows.Media.Imaging.PngBitmapEncoder();
                    enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                    using var output=System.IO.File.Create(System.IO.Path.Combine(AppContext.BaseDirectory,name+".png"));
                    enc.Save(output);
                }
                window.UpdateLayout();
                window.frequencyUnits.IsDropDownOpen=true;
                window.frequencyUnits.UpdateLayout();
                if(window.frequencyUnits.Template.FindName("PART_Popup",window.frequencyUnits) is not System.Windows.Controls.Primitives.Popup {IsOpen:true})
                    throw new Exception("Unit dropdown did not open");
                window.frequencyUnits.IsDropDownOpen=false;
                var probe=Numeric(Input("0"),"Passes");
                if(probe.BorderBrush!=Gold)throw new Exception("Unlimited timing indication");
                probe.Text="-1";
                if(probe.BorderBrush!=Brushes.IndianRed||!probe.ToolTip.ToString()!.Contains("Invalid"))throw new Exception("Numeric validation");
                probe.Text="3";
                if(probe.BorderBrush!=Teal)throw new Exception("Numeric recovery");
                window.RestoreSetup(window.EncodeSetup());
                Snapshot("sequence");window.Hardware();Snapshot("hardware");window.Radios(true);Snapshot("live");window.Radios(false);
                window.CaptureDialog();window.Lab(true);window.UpdateLayout();window.Design();
                window.project=Session.Decode(System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory,"Symbols-6.vb2.json")));
                window.Select(0,4);
                var selected=window.Current.Steps[4];
                window.recording=Signals.Generate(selected.Wave,8000000,-500000,.16,new(Extra:new(Snr:26)));
                window.Lab(true);Snapshot("compare");
                int pos=Array.IndexOf(args,"--replay");
                if(pos>=0&&pos+1<args.Length)
                    window.offlineFiles=System.IO.Directory.GetFiles(args[pos+1],"Step-*.cs8").Order().ToArray();
                window.Verify(true);Snapshot("verify");window.Design();
                window.prefs.Light=true;window.ApplyTheme();window.Design(false);window.UpdateLayout();window.Design();Snapshot("light");
                foreach(Action show in new Action[]{()=>window.LaneEdit(0),()=>window.StepEdit(false),
                    window.Library,()=>window.Effects(new(),_=>{})}){
                    window.Dispatcher.InvokeAsync(()=>window.OwnedWindows[0].Close(),DispatcherPriority.ApplicationIdle);
                    show();
                }
                window.Close();
            };
        }
        return app.Run(window);
    }
}
