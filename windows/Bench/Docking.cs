using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
namespace VectorBench;

public partial class MainWindow
{
    sealed class MonitorDock
    {
        public readonly Grid Root=new(){ClipToBounds=true};
        readonly MainWindow owner;
        readonly Preferences prefs;
        readonly DockPanel[] panels=new DockPanel[3];
        readonly Window?[] floating=new Window?[3];
        readonly Button[] zoom=new Button[3],detach=new Button[3];
        readonly string[] titles=["Spectrum","Waterfall","Constellation"];
        int solo=-1;
        public MonitorDock(MainWindow window,LivePlot live){
            owner=window;prefs=window.prefs;
            for(int i=0;i<3;i++){
                int n=i;
                var card=panels[i]=new DockPanel{Background=Panel,Margin=new(2),ClipToBounds=true};
                var bar=new DockPanel{Background=GridLine};
                void HeaderButton(Button b,string hint){
                    b.Padding=new(6,3,6,3);b.Margin=new(2);b.FontSize=12;b.ToolTip=hint;
                    DockPanel.SetDock(b,Dock.Right);bar.Children.Add(b);
                }
                detach[i]=ActionButton("↗",()=>Float(n));
                zoom[i]=ActionButton("□",()=>Maximize(n));
                HeaderButton(detach[i],"Detach to another window or return to workspace");
                HeaderButton(zoom[i],"Maximize or restore this panel");
                var title=Label(titles[i],Text,13);title.FontWeight=FontWeights.SemiBold;
                title.MouseLeftButtonDown+=(_,e)=>{if(e.ClickCount==2)Maximize(n);};
                bar.Children.Add(title);
                DockPanel.SetDock(bar,Dock.Top);card.Children.Add(bar);
                var foot=live.Captions[i];foot.TextTrimming=TextTrimming.CharacterEllipsis;
                DockPanel.SetDock(foot,Dock.Bottom);card.Children.Add(foot);
                var area=new Grid{Margin=new(6),ClipToBounds=true};
                if(i==0){
                    for(int k=1;k<5;k++){area.ColumnDefinitions.Add(new());area.RowDefinitions.Add(new());}
                    for(int k=0;k<16;k++){
                        var cell=new Border{BorderBrush=GridLine,BorderThickness=new(0,0,1,1)};
                        Grid.SetColumn(cell,k%4);Grid.SetRow(cell,k/4);area.Children.Add(cell);
                    }
                }
                var screen=live.Screens[i];
                Grid.SetColumnSpan(screen,4);Grid.SetRowSpan(screen,4);area.Children.Add(screen);
                card.Children.Add(area);
            }
            Arrange();
        }
        void Remember(){
            if(Root.ColumnDefinitions.Count==3){
                var c=Root.ColumnDefinitions;
                double w=c[0].ActualWidth+c[2].ActualWidth;
                if(w>10)prefs.Left=Math.Clamp(c[0].ActualWidth/w,.2,.8);
            }
            if(Root.RowDefinitions.Count==3){
                var r=Root.RowDefinitions;
                double h=r[0].ActualHeight+r[2].ActualHeight;
                if(h>10)prefs.Upper=Math.Clamp(r[0].ActualHeight/h,.2,.8);
            }
        }
        public void Arrange(){
            Root.Children.Clear();Root.ColumnDefinitions.Clear();Root.RowDefinitions.Clear();
            var available=(prefs.Swap?new[]{1,0,2}:new[]{0,1,2}).Where(i=>floating[i]==null&&(solo<0||i==solo)).ToArray();
            void Add(UIElement e,int x,int y,int span=1){
                Grid.SetRow(e,y);Grid.SetColumn(e,x);Grid.SetRowSpan(e,span);Root.Children.Add(e);
            }
            foreach(int i in Enumerable.Range(0,3)){
                zoom[i].Content=solo==i?"Restore":"□";
                detach[i].Content=floating[i]==null?"↗":"Dock";
            }
            if(available.Length==0){Add(ActionButton("Dock all",DockAll),0,0);return;}
            if(available.Length==1){Add(panels[available[0]],0,0);return;}
            var fraction=Math.Clamp(prefs.Left,.2,.8);
            Root.ColumnDefinitions.Add(new(){Width=new GridLength(fraction,GridUnitType.Star),MinWidth=115});
            Root.ColumnDefinitions.Add(new(){Width=new GridLength(7)});
            Root.ColumnDefinitions.Add(new(){Width=new GridLength(1-fraction,GridUnitType.Star),MinWidth=115});
            var vertical=new GridSplitter{Background=Base,HorizontalAlignment=HorizontalAlignment.Stretch,ResizeDirection=GridResizeDirection.Columns,ResizeBehavior=GridResizeBehavior.PreviousAndNext};
            vertical.DragCompleted+=(_,_)=>Remember();
            Add(vertical,1,0,3);
            Add(panels[available[^1]],2,0,3);Add(panels[available[0]],0,0);
            if(available.Length==3){
                var upper=Math.Clamp(prefs.Upper,.2,.8);
                Root.RowDefinitions.Add(new(){Height=new GridLength(upper,GridUnitType.Star),MinHeight=75});
                Root.RowDefinitions.Add(new(){Height=new GridLength(7)});
                Root.RowDefinitions.Add(new(){Height=new GridLength(1-upper,GridUnitType.Star),MinHeight=75});
                var splitter=new GridSplitter{Background=Base,VerticalAlignment=VerticalAlignment.Stretch,HorizontalAlignment=HorizontalAlignment.Stretch,ResizeDirection=GridResizeDirection.Rows,ResizeBehavior=GridResizeBehavior.PreviousAndNext};
                splitter.DragCompleted+=(_,_)=>Remember();
                Add(splitter,0,1);Add(panels[available[1]],0,2);
            }
        }
        public void Maximize(int n){
            if(floating[n] is Window w){w.WindowState=w.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;return;}
            Remember();solo=solo==n?-1:n;Arrange();
        }
        public void Float(int n){
            if(floating[n] is Window existing){existing.Close();return;}
            Remember();solo=-1;
            var w=floating[n]=new Window{Title="Vector Bench   /   "+titles[n],Background=Base,Owner=owner,
                Width=680,Height=470,MinHeight=200,MinWidth=280,Opacity=owner.Opacity,ShowInTaskbar=owner.Opacity>0};
            Arrange();
            var host=new DockPanel();
            var stop=ActionButton("Stop all   /   Esc",owner.Emergency);stop.Background=Brushes.Firebrick;stop.Foreground=Brushes.White;
            DockPanel.SetDock(stop,Dock.Bottom);host.Children.Add(stop);host.Children.Add(panels[n]);w.Content=host;
            w.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape)owner.Emergency();};
            w.Closed+=(_,_)=>{host.Children.Remove(panels[n]);floating[n]=null;Arrange();};
            w.Show();
        }
        public void DockAll(){
            solo=-1;
            foreach(var w in floating.ToArray())w?.Close();
            Arrange();
        }
        public void Swap(){Remember();prefs.Swap=!prefs.Swap;Arrange();}
        public void Reset(){prefs.Left=.61;prefs.Upper=.50;prefs.Swap=false;DockAll();}
    }
}
