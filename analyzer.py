"""Measurements on the periodic, unquantized transmit buffer."""
import tkinter as tk
import numpy as np

PANEL="#111e2a"
GRID="#284052"
INK="#edf6ff"
MUTED="#a5bdcf"
CYAN="#47e2cf"
GOLD="#ffbd66"


def spectrum(x,fs,percent=99):
    n=len(x)
    real=np.isrealobj(x)
    fft=np.fft.rfft if real else lambda a:np.fft.fftshift(np.fft.fft(a))
    f=np.fft.rfftfreq(n,1/fs) if real else np.fft.fftshift(np.fft.fftfreq(n,1/fs))
    # Use exact loop harmonics for power integration. Window only the display.
    power=abs(fft(x))**2
    if real:
        power[1:len(power)-(n%2==0)]*=2
    cumulative=np.cumsum(power)
    tail=(100-percent)/200
    a,b=np.searchsorted(cumulative,cumulative[-1]*np.array([tail,1-tail]))
    window=np.hanning(n)
    mag=abs(fft(x*window))/window.sum()
    if real:
        mag[1:len(mag)-(n%2==0)]*=2
    return f,20*np.log10(np.maximum(mag,1e-12)),(a,b)


def constellation(z,m,v):
    n=len(z)
    df=v["rate"]*1000/n
    shift=round(v["offset"]/df)
    base=z*np.exp(-2j*np.pi*shift*np.arange(n)/n)
    if "roll" in v:
        count=round(v["baud"]/df)
        bins=np.rint(np.fft.fftfreq(n)*n).astype(int)
        alpha=v["roll"]
        u=np.clip((abs(bins)/count-(1-alpha)/2)/alpha,0,1)
        # Matched RRC filter and symbol-rate sampling by folding FFT bins.
        folded=np.zeros(count,complex)
        np.add.at(folded,bins%count,np.fft.fft(base)*np.cos(np.pi*u/2))
        points=np.fft.ifft(folded)
        title="Matched symbols"
    elif m.startswith("OFDM"):
        k,p,h=int(v["fft"]),int(v["cp"]),int(v["carriers"])//2
        tones=np.fft.fft(base.reshape(-1,k+p)[:,p:])
        points=tones[:,np.r_[1:h+1,-h:0]].ravel()
        title="OFDM subcarriers"
    else:
        points=base
        title="IQ samples"
    return points/max(abs(points).max(),1e-20),title


from plots import Plots,display_fft
from guidance import Badge,mask_points

class Analyzer(Plots):
    def __init__(self,parent):
        bar=self.bar=tk.Frame(parent,bg=parent["bg"])
        bar.pack(fill="x",pady=(0,4))
        self.iq=tk.BooleanVar()
        self.absolute=tk.BooleanVar(value=True)
        for title,var in (("Constellation",self.iq),("Absolute",self.absolute)):
            tk.Checkbutton(bar,text=title,variable=var,command=self.draw,bg=bar["bg"],fg=INK,
                           selectcolor=GRID,activebackground=GRID,activeforeground=INK,
                           highlightthickness=0).pack(side="left")
            Badge(bar,"iqview" if var is self.iq else "absolute",title).pack(side="left")
        for title,fn in (("Fit",self.fit),("Reset",self.reset)):
            tk.Button(bar,text=title,command=fn,bg=GRID,fg=INK,relief="flat",padx=6,pady=1).pack(side="left",padx=3)
        self.obw=tk.Label(bar,bg=bar["bg"],fg=CYAN,font=("Segoe UI",10,"bold"))
        self.obw.pack(side="right")
        self.obw_badge=Badge(bar,"obw","Occupied bandwidth")
        self.obw_badge.pack(side="right")
        self.ref=None
        self.icolor=CYAN
        self.qcolor=GOLD
        self.canvas=tk.Canvas(parent,bg=PANEL,highlightthickness=0)
        self.canvas.pack(fill="both",expand=True)
        self.canvas.bind("<Configure>",self.draw)
        self.canvas.bind("<MouseWheel>",self.zoom)
        self.canvas.bind("<Button-1>",self.place)
        self.canvas.bind("<B1-Motion>",self.drag)
        self.canvas.bind("<Button-3>",self.clear_marks)
        self.sequence=None
        self.view="Main"
        self.history=None
        self.options=dict(obw=99.,channel=750.,mask="",fft="Buffer",window="Hann",averaging="1",hold="Off",unit="MHz",time="us")
        tk.Button(bar,text="PNG",command=self.png,bg=GRID,fg=INK,relief="flat",pady=1).pack(side="left")
        self.key=None
        self.x=None
        self.samples=512
        self.marks=[]
        self.boxes={}

    def clear(self):
        self.x=None
        self.canvas.delete("all")
        self.obw.configure(text="")

    def update_signal(self,z,m,v):
        self.base=z
        self.v=v
        self.x=z.real if v["rf"] else z
        self.fs=v["rate"]
        raw,_,(a,b)=spectrum(self.x,self.fs,self.options["obw"])
        width=(b-a+1)*self.fs/len(z)
        self.width=width
        self.nfft,self.db=display_fft(self.x,self.options)
        self.f=np.fft.rfftfreq(self.nfft,1/self.fs) if v["rf"] else np.fft.fftshift(np.fft.fftfreq(self.nfft,1/self.fs))
        self.band=tuple(np.minimum(len(self.f)-1,np.searchsorted(self.f,raw[[a,b]])))
        self.fx={"MHz":1,"kHz":1000,"Hz":1000000}[self.options["unit"]]
        self.tx={"us":1,"ms":.001,"s":.000001}[self.options["time"]]
        idx=int(np.argmax(self.db))
        self.peak=f"{self.f[idx]+v['lo']:.6f} MHz  {self.db[idx]:.1f} dBFS"
        if self.options["hold"]!="Off":
            key=(self.nfft,self.fs,v["lo"],v["rf"])
            if self.history is not None and key==self.history[0]:
                self.db=(np.maximum if self.options["hold"]=="Peak hold" else np.minimum)(self.db,self.history[1])
            self.history=(key,self.db)
        self.points,self.title=constellation(z[:65536] if m=="IQ file" else z,m,v)
        self.obw.configure(text=f"{self.options['obw']:g}% OBW  {width*1000:.5g} kHz")
        self.obw_badge.status("Calculated",f"{width*1000:.5g} kHz in the current waveform. Adjust the power percentage in Measurements.")
        self.signature=(self.nfft,self.fs,v["lo"],v["rf"],self.options["window"],self.options["averaging"])
        key=(self.nfft,len(z),self.fs,v["lo"],v["rf"],v["offset"],m)
        if self.key!=key:
            self.key=key
            self.reset()
        else:
            self.draw()

    def reset(self):
        if self.x is None:
            return
        self.lo,self.hi=0,len(self.f)-int(np.isrealobj(self.x))
        self.samples=512
        self.clear_marks()

    def clear_marks(self,*_):
        self.marks=[]
        self.draw()

    def fit(self):
        if self.x is not None:
            a,b=self.band
            self.range((a+b)/2,max(128,(b-a+1)*1.6),.5)

    def range(self,focus,width,fraction):
        limit=len(self.f)-int(np.isrealobj(self.x))
        width=min(limit,max(32,round(width)))
        self.lo=max(0,min(limit-width,round(focus-width*fraction)))
        self.hi=self.lo+width
        self.draw()

    def hit(self,e):
        for name,(left,top,right,bottom,a,b) in self.boxes.items():
            if left<=e.x<=right and top<=e.y<=bottom:
                return name,a+(b-a)*(e.x-left)/(right-left)
        return None,None

    def zoom(self,e):
        if self.x is None:
            return
        name,j=self.hit(e)
        scale=.5 if e.delta>0 else 2
        if name=="f":
            span=self.hi-self.lo
            self.range(j,span*scale,(j-self.lo)/span)
        if name=="t":
            self.samples=max(32,min(len(self.x),int(self.samples*scale)))
            self.draw()

    def cursor(self,e):
        name,j=self.hit(e)
        if name=="f":
            left,_,right,_,a,b=self.boxes[name]
            radius=int((b-a)/(right-left)/2)
            start=min(len(self.db)-1,max(a,round(j)-radius))
            j=start+np.argmax(self.db[start:min(b,round(j)+radius)+1])
        return name,round(j) if name else 0

    def place(self,e):
        if self.x is None:
            return
        name,j=self.cursor(e)
        if not name:
            return
        if self.marks and self.domain!=name:
            self.marks=[]
        self.domain=name
        if len(self.marks)<2:
            self.marks.append(j)
        self.active=int(np.argmin(np.abs(np.array(self.marks)-j)))
        self.marks[self.active]=j
        self.draw_marks()

    def drag(self,e):
        if self.x is None or not self.marks:
            return
        name,j=self.cursor(e)
        if name==self.domain:
            self.marks[self.active]=j
            self.draw_marks()

    def text(self,x,y,s,color=MUTED,anchor="center",tag="plot"):
        self.canvas.create_text(x,y,text=s,fill=color,font=("Consolas",9),anchor=anchor,tags=tag)

    def draw_marks(self):
        c=self.canvas
        c.delete("marks")
        values=[]
        if self.marks and self.domain in self.boxes:
            left,top,right,bottom,a,b=self.boxes[self.domain]
            for i,j in enumerate(self.marks):
                label="AB"[i]
                color=("#ff88b0","#b4a1ff")[i]
                if a<=j<=b:
                    x=left+(j-a)*(right-left)/(b-a)
                    c.create_line(x,top,x,bottom,fill=color,width=2,tags="marks")
                    self.text(x,top+8,label,color,tag="marks")
                if self.domain=="f":
                    values.append(f"{label} {self.f[j]+self.center:.6f} MHz {self.db[j]:.1f} dBFS")
                else:
                    z=self.x[j]
                    val=f"{z.real:.3f}" if np.isrealobj(self.x) else f"I{z.real:.3f} Q{z.imag:.3f}"
                    values.append(f"{label} {j/self.fs:.4g} µs {val}")
            if len(self.marks)==2:
                a,b=self.marks
                if self.domain=="f":
                    values.append(f"Δ {abs(self.f[b]-self.f[a])*1000:.5g} kHz  {self.db[b]-self.db[a]:+.2f} dB")
                else:
                    values.append(f"Δ {abs(b-a)/self.fs:.5g} µs")
        message="   ".join(values) or "Wheel to zoom   ·   Click for A and B   ·   Drag to move   ·   Right-click to clear"
        c.create_text(10,c.winfo_height()-18,text=message,fill=INK,anchor="w",
                      width=max(100,c.winfo_width()-16),font=("Consolas",9),tags="marks")

    def draw(self,*_):
        c=self.canvas
        c.delete("all")
        self.boxes={}
        w,h=c.winfo_width(),(c.winfo_height()-38)/2
        if self.x is None or w<150 or h<75:
            return
        self.center=self.v["lo"] if self.absolute.get() else 0
        real=np.isrealobj(self.x)
        left,right=55,w-47
        if self.view=="Main":
            if w<555 and self.bar.winfo_manager():
                self.bar.pack_forget()
            elif w>=555 and not self.bar.winfo_manager():
                self.bar.pack(fill="x",pady=(0,4),before=self.canvas)
        if self.view in ("Waterfall","Eye"):
            self.special(w,h*2)
            return
        if self.view!="Main":
            h*=2
        for i,name in enumerate(("t","f")):
            if self.view!="Main" and (self.view=="Spectrum")!=bool(i):
                continue
            y=i*h if self.view=="Main" else 0
            top,bottom=y+30,y+h-23
            if i==0 and self.iq.get():
                self.scatter(w,h)
                continue
            if i:
                a,b=self.lo,self.hi
                title="SPECTRUM   /   dBFS per bin"
                axis="RF" if real or self.center else "Baseband"
                detail=f"{axis} {self.options['unit']}   ·   Span {(b-a)*self.fs*1000/self.nfft:.5g} kHz"
            else:
                a,b=0,min(len(self.x),self.samples)-1
                title="TIME   /   "+self.options["time"] # µs"
                detail="RF · "+self.v["route"] if real else "I  /  Q     normalized"
            self.boxes[name]=(left,top,right,bottom,a,b)
            self.text(15,y+14,title,INK,"w")
            self.text(right,y+14,detail,CYAN,"e")
            def xpos(j):
                return left+(j-a)*(right-left)/(b-a)
            if i:
                low,high=self.band
                x0,x1=max(left,xpos(low)),min(right,xpos(high))
                if x0<=x1:
                    c.create_rectangle(x0,top,x1,bottom,fill="#143237",outline="")
            ticks=2 if right-left<360 else 8 if right-left>=840 and self.fx==1 else 4
            for j in np.linspace(a,b,ticks+1):
                x=xpos(j)
                c.create_line(x,top,x,bottom,fill=GRID)
                value=(self.center+self.f[0]+j*self.fs/self.nfft)*self.fx if i else j/self.fs*self.tx
                decimals={1:6,1000:3,1000000:0}[self.fx]
                label=f"{value:.{decimals}f}" if i else f"{value:.5g}"
                if i and decimals:
                    label=label.rstrip("0").rstrip(".")
                self.text(x,bottom+12,label)
            for k in range(5):
                yy=top+(bottom-top)*k/4
                c.create_line(left,yy,right,yy,fill=GRID)
                self.text(left-7,yy,str(-25*k if i else 1-k*.5),anchor="e")
            def trace(data,color):
                step=max(1,int(len(data)/(right-left)))
                if step>1:
                    blocks=data[:len(data)//step*step].reshape(-1,step)
                    base=np.arange(len(blocks))*step
                    if i:
                        idx=base+blocks.argmin(1)
                    else:
                        idx=np.sort(np.r_[base+blocks.argmin(1),base+blocks.argmax(1)])
                    idx=np.r_[idx,np.arange(blocks.size,len(data))]
                else:
                    idx=np.arange(len(data))
                yy=top+(bottom-top)*data[idx]
                c.create_line(*np.column_stack((xpos(a+idx),yy)).ravel().tolist(),fill=color,width=1.3)
            if i:
                peak=a+int(np.argmax(self.db[a:b+1]))
                c.create_line(xpos(peak),top,xpos(peak),top+9,fill=GOLD,width=2)
                if self.ref and self.ref[0]==self.signature:
                    trace(np.clip(-self.ref[1][a:b+1]/100,0,1),"#bc98ff")
                if self.options["mask"]:
                    xx,yy=zip(*mask_points(self.options["mask"]))
                    mask=np.interp(self.f[a:b+1]*1000-self.v["offset"],xx,yy,left=np.nan,right=np.nan)
                    ids=np.flatnonzero(np.isfinite(mask))
                    if len(ids)>1:
                        ids=ids[::max(1,len(ids)//1200)]
                        ymask=top+(bottom-top)*np.clip(-(mask[ids]+self.db.max())/100,0,1)
                        c.create_line(*np.column_stack((xpos(a+ids),ymask)).ravel(),fill="#fe7993",width=2)
                trace(np.clip(-self.db[a:b+1]/100,0,1),self.icolor)
            else:
                trace((1-self.x[:b+1].real)/2,self.icolor)
                if not real:
                    trace((1-self.x[:b+1].imag)/2,self.qcolor)
        self.draw_marks()

    def scatter(self,w,h):
        c=self.canvas
        cx,cy=w/2,h/2
        r=min(w/4,h/2-10)
        self.text(15,15,"CONSTELLATION",INK,"w")
        self.text(15,35,self.title,CYAN,"w")
        self.text(15,55,"Peak normalized",MUTED,"w")
        c.create_oval(cx-r,cy-r,cx+r,cy+r,outline=GRID)
        c.create_line(cx-r,cy,cx+r,cy,fill=MUTED)
        c.create_line(cx,cy-r,cx,cy+r,fill=MUTED)
        self.text(cx+r+12,cy,"I",INK)
        self.text(cx+12,cy-r,"Q",INK)
        dots=np.unique(np.round(self.points,4))
        if len(dots)>1600:
            dots=dots[np.linspace(0,len(dots)-1,1600,dtype=int)]
        size=3 if len(dots)<100 else 1.3
        for p in dots:
            x,y=cx+p.real*r,cy-p.imag*r
            c.create_oval(x-size,y-size,x+size,y+size,fill=CYAN,outline="")
