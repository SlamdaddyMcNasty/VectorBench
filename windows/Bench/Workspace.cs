using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
namespace VectorBench;

internal sealed class Preferences
{
    public AnalyzerOptions Analyzer {get;set;}=new();
    public bool Light {get;set;}
    public int Page {get;set;}=1;
    public int Hz {get;set;}=1;
    public int Time {get;set;}=1;
    public double Width {get;set;}=1370;
    public double Height {get;set;}=890;
    public bool Maximized {get;set;}
    public double Left {get;set;}=.61;
    public double Upper {get;set;}=.50;
    public double Sidebar {get;set;}=365;
    public string A {get;set;}="";
    public string B {get;set;}="";
    public bool Swap {get;set;}
    public double DesignWidth {get;set;}=320;
    public bool Details {get;set;}
    static string FileName=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"VectorBench","workspace.json");
    public static Preferences Load(){
        try{
            var prefs=JsonSerializer.Deserialize<Preferences>(File.ReadAllText(FileName))??new();
            prefs.Analyzer.Validate();return prefs;
        }
        catch{return new();}
    }
    public void Save(){
        string path=FileName;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp=path+"."+Guid.NewGuid()+".tmp";
        File.WriteAllText(temp,JsonSerializer.Serialize(this));
        File.Move(temp,path,true);
    }
}

public partial class MainWindow
{
    static readonly Brush Base=ColorOf("#08121B"),Accent=ColorOf("#021C1B"),LaneA=ColorOf("#12514E"),LaneB=ColorOf("#66462B");
    static readonly bool testing=Environment.GetCommandLineArgs().Contains("--smoke");
    Preferences prefs=testing?new():Preferences.Load();
    readonly ContentControl surface=new(){HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
    readonly TextBlock hardwareState=Label("IDLE   /   Outputs closed",Muted,13);
    readonly Button[] tabs=new Button[6];
    readonly List<UIElement> sequenceOnly=[];
    readonly List<UIElement> locked=[];
    readonly Button panic=new(){Content="■   STOP ALL     Esc",Background=ColorOf("#AD352B"),Foreground=Brushes.White,
        BorderThickness=new(0),Margin=new(5),Padding=new(17,9,17,9),FontWeight=FontWeights.SemiBold};
    FrameworkElement designer=null!;
    int page=-1;
    bool busy,closing;
    Action? cancelHardware,releaseWorkspace;
    Action<bool>? changeDisplay;
    void Emergency(){
        Stop();cancelHardware?.Invoke();
        if(busy)hardwareState.Text="STOPPING    /    Waiting for driver";
    }
    void LockSession(bool running,string state){
        busy=running;
        hardwareState.Text=state;
        hardwareState.Foreground=running?Gold:Muted;
        foreach(var action in locked)action.IsEnabled=!running;
        if(closing&&!running)Dispatcher.InvokeAsync(Close,DispatcherPriority.Background);
    }
    void Page(int next){
        page=next;
        for(int i=0;i<tabs.Length;i++){
            tabs[i].Background=i==next?Teal:Panel;
            tabs[i].Foreground=i==next?Accent:Text;
        }
    }
    void Leave(){
        releaseWorkspace?.Invoke();releaseWorkspace=null;changeDisplay=null;cancelHardware=null;
        surface.Content=null;
    }
    void Design(bool sequence=true){
        if(busy)return;
        Leave();Page(sequence?1:0);
        foreach(var e in sequenceOnly)e.Visibility=sequence?Visibility.Visible:Visibility.Collapsed;
        surface.Content=designer;
        DrawTimeline();Plot();
    }
    void Radios(bool live=false,bool rx=false){
        if(changeDisplay==null||rx&&!busy){
            Leave();Controller(rx);
        }
        changeDisplay?.Invoke(live);
    }
    void ApplyTheme(){
        void Edit(Brush b,string dark,string light)=>((SolidColorBrush)b).Color=(Color)ColorConverter.ConvertFromString(prefs.Light?light:dark);
        Edit(Base,"#08121B","#E7EEF3");Edit(Panel,"#112232","#FAFCFE");
        Edit(Teal,"#54E2C9","#006D63");Edit(Gold,"#FFC276","#944900");
        Edit(Text,"#E6F0F7","#102636");Edit(Muted,"#A2B8CA","#445F75");
        Edit(GridLine,"#293E51","#CCDCE7");Edit(Accent,"#021C1B","#FFFFFF");
        Edit(LaneA,"#12514E","#B9E6DF");Edit(LaneB,"#66462B","#FFE1B9");
    }
    void BuildShell(FrameworkElement design){
        designer=design;
        var work=SystemParameters.WorkArea;
        MinWidth=Math.Min(920,work.Width);MinHeight=Math.Min(580,work.Height);
        Width=Math.Clamp(prefs.Width,MinWidth,Math.Max(MinWidth,work.Width));
        Height=Math.Clamp(prefs.Height,MinHeight,Math.Max(MinHeight,work.Height));
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        if(prefs.Maximized)WindowState=WindowState.Maximized;
        Background=Base;ApplyTheme();
        var root=new DockPanel{Margin=new(12,8,12,8),Background=Base};
        Content=root;
        void At(UIElement x,Dock edge){DockPanel.SetDock(x,edge);root.Children.Add(x);}
        var header=new DockPanel();
        var theme=ActionButton(prefs.Light?"Dark":"Light",()=>{});
        themeKey=theme;
        theme.Click+=(_,_)=>{prefs.Light=!prefs.Light;ApplyTheme();theme.Content=prefs.Light?"Dark":"Light";};
        theme.ToolTip="Switch instrument color theme";
        DockPanel.SetDock(theme,Dock.Right);header.Children.Add(theme);
        var title=Row(Label("VECTOR",Text,21),Label("/ BENCH",Teal,21),Label("2.0.0",Muted,12));
        header.Children.Add(title);
        var nav=new WrapPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new(14,0,0,0)};
        string[] names=["Waveform","Sequence","Hardware","Live","Analysis","Verify"];
        for(int i=0;i<tabs.Length;i++){
            int k=i;
            var b=tabs[i]=ActionButton(names[i],()=>{
                if(k<2)Design(k==1);else if(k<4)Radios(k==3);else if(k==4)Lab(false);else Verify();
            });
            b.ToolTip="F"+(i+1);b.Padding=new(13,8,13,8);
            nav.Children.Add(b);if(i is 0 or 1 or 4 or 5)locked.Add(b);
        }
        header.Children.Add(nav);At(header,Dock.Top);
        var foot=new DockPanel{Background=Panel,Margin=new(0,6,0,0)};
        panic.Template=KeyShape;panic.Click+=(_,_)=>Emergency();DockPanel.SetDock(panic,Dock.Right);foot.Children.Add(panic);
        foot.Children.Add(Label("HACKRF ONE    /",Teal,13));hardwareState.TextTrimming=TextTrimming.CharacterEllipsis;
        foot.Children.Add(hardwareState);At(foot,Dock.Bottom);
        root.Children.Add(surface);
        PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Escape){Emergency();e.Handled=true;}
            int i=(int)e.Key-(int)Key.F1;
            if(i>=0&&i<tabs.Length&&tabs[i].IsEnabled){
                tabs[i].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));e.Handled=true;
            }
        };
        Closing+=(_,e)=>{
            if(busy){closing=true;e.Cancel=true;Emergency();return;}
            prefs.Page=page;Leave();
            if(testing)return;
            prefs.Width=RestoreBounds.Width;prefs.Height=RestoreBounds.Height;
            prefs.Maximized=WindowState==WindowState.Maximized;
            prefs.Hz=frequencyUnits.SelectedIndex;prefs.Time=durationUnits.SelectedIndex;
            try{prefs.Save();}catch(Exception ex){MessageBox.Show(this,ex.Message,"Workspace settings could not be saved");}
        };
        Design();
    }
    void RestorePage(){
        frequencyUnits.SelectedIndex=Math.Clamp(prefs.Hz,0,2);durationUnits.SelectedIndex=Math.Clamp(prefs.Time,0,2);
        if(prefs.Page is 2 or 3)Radios(prefs.Page==3);
        else if(prefs.Page==4)Lab(false);
        else if(prefs.Page==5)Verify();
        else Design(prefs.Page!=0);
    }
}
