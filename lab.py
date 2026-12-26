import tkinter as tk
from tkinter import ttk,messagebox,colorchooser
import json,copy,math
from signals import H,R,generate,np,fields
from analyzer import Analyzer,constellation
from workspace import SESSION,MODES,BG,FG,ACC,dialog
from guidance import Badge,HELP
from reference import reference

PREF=SESSION.with_name("preferences.json")

def figures(d,m,v,z,a):
    fs=v["rate"]*1e6
    n=len(z)
    data=[("Buffer",f"{n/fs*1e3:.5g} ms"),("FFT bin spacing",f"{fs/a.nfft:.6g} Hz"),
          ("99% OBW" if a.options["obw"]==99 else "OBW",f"{a.width*1000:.6g} kHz"),
          ("Crest factor",f"{20*np.log10(np.max(abs(a.x))/np.sqrt(np.mean(abs(a.x)**2))):.3g} dB")]
    if d==H:
        data.append(("Stream",f"{fs*2/1e6:g} MB/s"))
    if "baud" in v:
        rate=round(v["baud"]*1000*n/fs)*fs/n
        k=2 if m in ("MSK","GMSK","OOK","BPSK","DBPSK") else 4 if "QPSK" in m else int(m.split("-")[0])
        data.extend([("Samples/symbol",f"{fs/rate:.6g}"),("Symbol duration",f"{1e6/rate:.6g} µs"),("Raw bit rate",f"{rate*math.log2(k)/1e6:.6g} Mb/s")])
        if "roll" in v:
            data.append(("RRC width",f"{rate*(1+v['roll'])/1000:.6g} kHz"))
    if m.startswith("OFDM"):
        data.extend([("Spacing",f"{fs/v['fft']/1000:.4g} kHz"),("Raw bit rate",f"{fs*v['carriers']*(2 if 'QPSK' in m else 4)/(v['fft']+v['cp'])/1e6:.5g} Mb/s")])
    for threshold in (3,6,10,20,40):
        bins=np.flatnonzero(a.db>=a.db.max()-threshold)
        data.append((f"−{threshold} dB span",f"{len(range(bins[0],bins[-1]+1))*fs/a.nfft/1000:.6g} kHz"))
    x=a.x
    power=abs(np.fft.fft(x)/n)**2
    freq=np.fft.fftfreq(n,1/fs)/1000
    if np.isrealobj(x):
        power[freq>0]*=2
        power[freq<0]=0
    width=a.options["channel"]
    def band(i):
        center=v["offset"]+i*width
        low,high=center-width/2,center+width/2
        if low<(0 if np.isrealobj(x) else -fs/2000) or high>fs/2000:
            return None
        return power[(freq>=low)&(freq<high)].sum()
    main=band(0)
    if main is not None and main>0:
        data.append(("Channel power",f"{10*np.log10(main):.3f} dBFS"))
        for i,label in [(-1,"Lower ACPR"),(1,"Upper ACPR")]:
            adj=band(i)
            data.append((label,"Outside span" if adj is None else f"{10*np.log10(max(adj,1e-24)/main):.3f} dBc"))
    else:
        data.append(("Channel power","Check span"))
    if "roll" in v or m.startswith("OFDM"):
        clean=dict(v,extra={**v["extra"],**dict.fromkeys(("error","phase","snr","dc_i","dc_q","skew","imbalance"),0)})
        expected=constellation(generate(d,m,clean)[0],m,v)[0]
        measured=a.points
        fit=expected*np.vdot(expected,measured)/np.vdot(expected,expected)
        data.append(("RMS EVM",f"{100*np.linalg.norm(measured-fit)/max(1e-15,np.linalg.norm(fit)):.5g}%"))
    return data

class Lab:
    def lab_init(self):
        self.history=[]
        self.future=[]
        self.suppress=False
        self.panels=[]
        self.calc=None
        self.light=False
        self.prefs={"favorites":{},"recent":[]}
        if PREF.exists():
            try:
                self.prefs.update(json.loads(PREF.read_text(encoding="utf8")))
            except (OSError,ValueError):
                pass
        def add(title,items):
            m=tk.Menu(self.menu,tearoff=False)
            self.menu.add_cascade(label=title,menu=m)
            for label,fn in items:
                m.add_command(label=label,command=lambda f=fn:None if self.busy else f())
            return m
        self.edit=add("Edit",[("Undo   Ctrl+Z",lambda:self.undo(False)),("Redo   Ctrl+Y",lambda:self.undo(True))])
        self.saved=add("Saved",[])
        self.update_saved()
        add("Measure",[("Live calculations   F4",self.calculations),("OBW, channels and mask",self.measure_options),
                       ("Marker to peak   F5",lambda:self.find_peak(False)),("Next peak   F6",lambda:self.find_peak(True)),
                       ("Capture reference",lambda:self.reference_trace(True)),("Clear reference",lambda:self.reference_trace(False)),
                       ("Signal chain",self.chain)])
        add("Panels",[("Dock "+n,lambda view=n:self.add_panel(view)) for n in ("Spectrum","Time","Eye","Waterfall","Constellation")]+[
            ("Toggle light / dark",self.theme),("I and spectrum color",lambda:self.color("icolor")),("Q color",lambda:self.color("qcolor"))])
        add("Help",[("Modulation library   F1",self.library),("Controls and status colors",self.guide),
                    ("Version and release notes",lambda:messagebox.showinfo("Vector Bench 1.4","Field help and validation • engineering notation • live calculations • spectrum references and masks • resizable panels • modulation library • signal chain"))])
        for key,fn in [("<Control-z>",lambda:self.undo(False)),("<Control-y>",lambda:self.undo(True)),("<F1>",self.library),
                       ("<F4>",self.calculations),("<F5>",lambda:self.find_peak(False)),("<F6>",lambda:self.find_peak(True)),("<Control-s>",lambda:self.store(True))]:
            self.w.bind(key,lambda e,f=fn:None if self.busy else f())
        self.analyzer.icolor=self.prefs.get("icolor",self.analyzer.icolor)
        self.analyzer.qcolor=self.prefs.get("qcolor",self.analyzer.qcolor)
        if self.prefs.get("light"):
            self.theme()

    def save_preferences(self):
        PREF.parent.mkdir(parents=True,exist_ok=True)
        PREF.write_text(json.dumps(self.prefs),encoding="utf8")

    def remember(self,path,full):
        pair=[str(path),full]
        self.prefs["recent"]=[pair]+[p for p in self.prefs["recent"] if p!=pair][:7]
        self.update_saved()

    def update_saved(self):
        menu=self.saved
        menu.delete(0,"end")
        menu.add_command(label="Add current waveform to favorites",command=self.favorite)
        for name,snap in self.prefs["favorites"].items():
            menu.add_command(label="★  "+name,command=lambda p=snap:self.recall(p))
        menu.add_separator()
        for path,full in self.prefs["recent"]:
            menu.add_command(label=path,command=lambda p=path,f=full:None if self.busy else self.read(f,p))

    def snapshot(self):
        return [self.device.get(),self.route.get() if self.device.get()==R else "",self.mode.get(),
                {k:v.get() for k,v in self.vars.items()},self.extra.copy(),self.config.copy(),self.advanced.copy()]

    def favorite(self):
        from tkinter.simpledialog import askstring
        if not self.busy and self.data:
            name=askstring("Favorites","Name this waveform",initialvalue=self.mode.get())
            if name:
                self.prefs["favorites"][name]=self.snapshot()
                self.update_saved()
                self.save_preferences()

    def recall(self,snap):
        if self.busy:
            return
        d,r,m,values,extra,config,advanced=snap
        self.device.set(d)
        self.setup()
        if d==R:
            self.route.set(r)
            self.routing()
        self.mode.set(m)
        self.parameters()
        for key,val in values.items():
            self.vars[key].set(val)
        self.extra=extra.copy()
        self.config.update(config)
        self.advanced.update(advanced)
        self.preview()

    def undo(self,redo):
        if not redo and self.history and self.snapshot()!=self.history[-1]:
            self.recall(self.history[-1])
            return
        if redo and self.future:
            self.history.append(self.future.pop())
        elif not redo and len(self.history)>1:
            self.future.append(self.history.pop())
        else:
            return
        self.suppress=True
        try:
            self.recall(self.history[-1])
        finally:
            self.suppress=False

    def lab_update(self):
        if self.data and not self.suppress and not self.busy:
            snap=self.snapshot()
            if not self.history or snap!=self.history[-1]:
                self.history=(self.history+[snap])[-50:]
                self.future.clear()
        if self.calc and self.calc.winfo_exists():
            self.calc_text.configure(text="Check settings" if not self.data else self.summary())
        for frame,a in self.panels:
            if self.data:
                a.options.update(self.advanced)
                a.update_signal(self.data[3],self.mode.get(),self.data[1])
            else:
                a.clear()

    def summary(self):
        d,v,_,z,_=self.data
        values=figures(d,self.mode.get(),v,z,self.analyzer)
        return "\n".join(f"{label:<19} {value:>17}" for label,value in values)

    def calculations(self):
        if self.calc and self.calc.winfo_exists():
            self.calc.destroy()
            return
        self.calc=w=tk.Toplevel(self.w,bg=BG)
        w.title("Live calculations   /   F4 to close")
        badge=Badge(w,"derived","Generated waveform")
        badge.pack(anchor="w",padx=12)
        badge.status("Calculated","Blue diamonds mark derived values. These are read-only.")
        self.calc_text=tk.Label(w,bg=BG,fg=FG,justify="left",font=("Consolas",11),padx=15,pady=10)
        self.calc_text.pack()
        tk.Label(w,text="ACPR  ·  Adjacent channel power ratio\nEVM  ·  Error vector magnitude",fg=ACC,bg=BG).pack(pady=8)
        self.lab_update()

    def measure_options(self):
        self.advanced.update(dialog(self.w,"Measurements",self.advanced,dict(obw="Occupied power (%)",channel="Channel width (kHz)",mask="Mask (kHz, dBr)")))
        self.refresh()

    def find_peak(self,next_peak):
        a=self.analyzer
        if a.x is None:
            return
        indices=np.arange(a.lo,min(len(a.db),a.hi+1))
        y=a.db[indices]
        peaks=indices[(y>=np.r_[-np.inf,y[:-1]])&(y>np.r_[y[1:],-np.inf])]
        peaks=peaks[np.argsort(-a.db[peaks])]
        current=a.marks[0] if a.marks and a.domain=="f" else -1
        i=(list(peaks).index(current)+1)%len(peaks) if next_peak and current in peaks else 0
        a.domain="f"
        a.marks=[int(peaks[i])]
        a.active=0
        a.draw_marks()

    def reference_trace(self,capture):
        a=self.analyzer
        if a.x is not None:
            a.ref=(a.signature,a.db.copy()) if capture else None
            a.draw()

    def color(self,key):
        color=colorchooser.askcolor(getattr(self.analyzer,key))[1]
        if color:
            setattr(self.analyzer,key,color)
            self.prefs[key]=color
            self.analyzer.draw()

    def theme(self):
        self.light=not self.light
        self.prefs["light"]=self.light
        palette={"#091119":"#e2eaf0","#111e2a":"#f6f9fc","#243747":"#d1dfea","#edf6ff":"#112333","#9bb3c6":"#354957","#47e2cf":"#006458","#ffbd66":"#884800"}
        if not self.light:
            palette={v:k for k,v in palette.items()}
        def change(widget):
            if isinstance(widget,(tk.Canvas,tk.Menu,tk.Toplevel,Badge)):
                return
            for attr in ("bg","fg","insertbackground","selectcolor","activebackground","activeforeground"):
                try:
                    old=widget.cget(attr)
                    if old in palette:
                        widget.configure(**{attr:palette[old]})
                except tk.TclError:
                    pass
            for child in widget.winfo_children():
                change(child)
        change(self.w)

    def add_panel(self,view):
        frame=tk.Frame(self.dock,bg=BG)
        self.dock.add(frame,minsize=230,stretch="always")
        head=tk.Frame(frame,bg=BG)
        head.pack(fill="x")
        tk.Label(head,text=view,bg=BG,fg=FG).pack(side="left")
        def remove():
            self.panels.remove((frame,a))
            frame.destroy()
        def detach():
            self.expand(view)
            remove()
        def move():
            self.dock.forget(frame)
            self.dock.add(frame,before=self.dock.panes()[0],minsize=230)
        for caption,fn in [("×",remove),("Detach",detach),("←",move)]:
            tk.Button(head,text=caption,command=fn,relief="flat",bg=BG,fg=ACC).pack(side="right")
        a=Analyzer(frame)
        a.bar.pack_forget()
        a.iq.set(view=="Constellation")
        a.view=view
        self.panels.append((frame,a))
        self.lab_update()

    def library(self):
        w=tk.Toplevel(self.w,bg=BG)
        w.title("Modulation library")
        mode=ttk.Combobox(w,values=MODES,state="readonly",width=36)
        mode.set(self.mode.get())
        mode.pack(pady=10)
        text=tk.Label(w,bg=BG,fg=FG,justify="left",wraplength=520,padx=20,pady=12)
        text.pack()
        def update(*_):
            text.configure(text=reference(mode.get()))
        mode.bind("<<ComboboxSelected>>",update)
        update()

    def chain(self):
        if not self.data:
            return
        d,v,_,z,_=self.data
        m=self.mode.get()
        stages={}
        generate(d,m,v,stages)
        w=tk.Toplevel(self.w,bg=BG)
        w.title("Signal chain   /   "+m)
        w.geometry("980x640")
        bar=tk.Frame(w,bg=BG)
        bar.pack(fill="x")
        a=Analyzer(w)
        caption=tk.Label(bar,bg=BG,fg=ACC)
        def inspect(key):
            params=dict(v)
            if key not in ("Device model","IQ scaling"):
                params.update(offset=0,lo=0,rf=False)
            x=stages[key]
            params.pop("roll",None)
            a.update_signal(x/max(1,np.max(abs(x))),"IQ file",params)
            caption.configure(text=key+"  ·  peak "+format(np.max(abs(x)),".4g"))
        for key in stages:
            tk.Button(bar,text=key,command=lambda k=key:inspect(k),bg=BG,fg=FG,relief="flat").pack(side="left")
        caption.pack(side="right")
        inspect(next(iter(stages)))

    def guide(self):
        messagebox.showinfo("Controls and status","Hover over ⓘ or the neighboring status. Click to pin.\n\nGreen circle   Valid input\nAmber triangle   Check a tradeoff\nRed cross   Invalid setting\nBlue diamond   Calculated result\n\nSelect a digit and scroll or use arrows. Right-click for a step. Double-click a label to reset. Use 915M for MHz, 500k for kBd and 2.5u for microseconds.\n\nF1 Library    F4 Calculations    F5/F6 Peaks\nCtrl+S Save sequence    Ctrl+Z/Y Undo/redo draft\nEsc Stop")

