import tkinter as tk
from tkinter import ttk, messagebox, filedialog
import threading
from queue import Queue,Empty
from signals import H,R,P,X,profiles,fields,generate,np,ROUTES
from radios import play,sequence
from analyzer import Analyzer

bg="#091119"
panel="#111e2a"
line="#243747"
ink="#edf6ff"
muted="#9bb3c6"
cyan="#47e2cf"
amber="#ffbd66"
labels=dict(period="Period   us",width="Pulse width   us",rise="Rise   us",fall="Fall   us",rate="Sample rate   MS/s",lo="Center   MHz",level="Digital peak   FS",offset="Offset   kHz",
    spacing="Spacing   kHz",ratio="Tone ratio",span="Span   kHz",sweeps="Sweeps / loop",tone="Tone   kHz",
    depth="AM depth",deviation="Peak deviation   kHz",index="Phase index   rad",baud="Symbol rate   kBd",
    roll="RRC rolloff",seed="Data seed",bt="Gaussian BT",carriers="Active carriers",fft="FFT size",cp="Prefix   samples")

from guidance import Badge,numeric,number
from checks import field_check,mark_error,show_status
from lab import Lab
from workspace import Workspace,SESSION,MODES
import time

class Studio(Workspace,Lab):
    def __init__(self,w,restore=False):
        self.w=w
        w.title("Vector Bench 1.4   /   IQ waveform generator")
        w.geometry("1220x820")
        w.minsize(980,720)
        w.configure(bg=bg)
        w.option_add("*Font","{Segoe UI} 10")
        s=ttk.Style()
        s.theme_use("clam")
        s.configure("TCombobox",padding=5,fieldbackground=line,foreground=ink,arrowcolor=cyan,background=line,bordercolor=line)
        s.map("TCombobox",fieldbackground=[("readonly",line)],foreground=[("readonly",ink)])
        self.job=None
        self.busy=False
        self.events=Queue()
        self.stop=threading.Event()
        self.vars={}
        self.badges={}
        top=tk.Frame(w,bg=bg)
        top.pack(fill="x",padx=20,pady=14)
        self.label(top,"VECTOR  /  BENCH",ink,16).pack(side="left")
        self.label(top,"    IQ WAVEFORM GENERATOR",muted).pack(side="left")
        self.state=self.label(top,"●  OFFLINE",cyan,11)
        self.state.pack(side="right")
        side=tk.Frame(w,bg=panel,width=330)
        side.pack(side="left",fill="y",padx=(18,12),pady=(0,16))
        side.pack_propagate(False)
        self.side=side
        def selector(title,opts,cb):
            header=tk.Frame(side,bg=panel)
            header.pack(fill="x",padx=15,pady=(6,2))
            self.label(header,title,cyan).pack(side="left")
            key="device" if opts is profiles else "mode"
            self.badges[key]=Badge(header,key,title)
            self.badges[key].pack(side="left")
            box=ttk.Combobox(side,values=list(opts),state="readonly")
            box.current(0)
            box.pack(fill="x",padx=15)
            box.bind("<<ComboboxSelected>>",cb)
            return box
        self.device=selector("01    OUTPUT DEVICE",profiles,self.setup)
        self.hardware=tk.Frame(side,bg=panel)
        self.hardware.pack(fill="x")
        self.mode=selector("02    MODULATION",MODES,self.parameters)
        self.mode.set("QPSK")
        self.params=tk.Frame(side,bg=panel)
        self.params.pack(fill="x")
        self.note=self.label(side,"",muted)
        self.note.configure(wraplength=300,justify="left")
        self.note.pack(anchor="w",padx=15,pady=10)
        main=tk.Frame(w,bg=bg)
        main.pack(fill="both",expand=True,padx=(0,18),pady=(0,16))
        self.tracks={}
        self.tab=tk.StringVar(value="Waveform")
        self.tabs=tk.Frame(main,bg=bg)
        self.tabs.pack(fill="x",pady=(0,6))
        for title in ("Waveform","Sequence"):
            tk.Radiobutton(self.tabs,text=title,variable=self.tab,value=title,indicatoron=False,
                           command=self.switch,bg=line,fg=ink,selectcolor="#14685f",relief="flat",
                           padx=18,pady=4).pack(side="left",padx=(0,4))
        self.timeline=tk.Frame(main,bg=panel)
        controls=tk.Frame(self.timeline,bg=panel)
        controls.pack(fill="x",padx=6,pady=5)
        dwell_label=self.label(controls,"Dwell (s)",muted)
        dwell_label.pack(side="left")
        self.dwell_badge=Badge(controls,"dwell","Dwell")
        self.dwell_badge.pack(side="left")
        self.dwell_var=tk.StringVar()
        self.dwell_var.trace_add("write",lambda *_:show_status(self.dwell_badge,"dwell",self.dwell_var.get()))
        self.dwell=tk.Entry(controls,textvariable=self.dwell_var,width=6,bg=line,fg=ink,insertbackground=cyan,relief="flat")
        self.dwell.insert(0,"2")
        numeric(self.dwell,"dwell",self.dwell_var,2,dwell_label)
        self.dwell.pack(side="left",padx=5,ipady=4)
        for caption,action in [("+ Add step",lambda:self.capture(False)),("Update",lambda:self.capture(True)),
                               ("↑",lambda:self.move(-1)),("↓",lambda:self.move(1)),("Remove",lambda:self.move(0))]:
            tk.Button(controls,text=caption,command=action,relief="flat",bg=line,fg=cyan,padx=5).pack(side="left",padx=2)
        for title,cmd in (("Gap",self.gap),("On/off",self.toggle)):
            tk.Button(controls,text=title,command=cmd,relief="flat",bg=line,fg=cyan).pack(side="left",padx=2)
        self.total=self.label(controls,"",ink)
        self.total.pack(side="right")
        self.strip=tk.Canvas(self.timeline,bg=bg,height=30,highlightthickness=0)
        self.strip.pack(fill="x",padx=8)
        self.strip.bind("<Configure>",self.paint)
        self.listing=tk.Listbox(self.timeline,height=4,exportselection=False,bg=panel,fg=ink,
                                selectbackground="#14685f",relief="flat",highlightthickness=0,font=("Consolas",10))
        self.listing.pack(fill="x",padx=8,pady=3)
        self.listing.bind("<<ListboxSelect>>",self.restore)
        self.timing=self.label(self.timeline,"",amber)
        self.timing.pack(anchor="w",padx=8)
        bar=tk.Frame(main,bg=bg)
        bar.pack(side="bottom",fill="x",pady=(10,0))
        def button(name,color,fn):
            b=tk.Button(bar,text=name,bg=color,fg=bg,relief="flat",font=("Segoe UI",10,"bold"),command=fn,padx=12,pady=7)
            b.pack(side="right",padx=4)
            return b
        self.halt=button("■   STOP",amber,self.stop.set)
        self.halt.configure(state="disabled")
        self.start=button("▶   START TX",cyan,self.transmit)
        self.save=button("Export CF32",muted,self.export)
        self.msg=self.label(bar,"",muted)
        self.msg.configure(wraplength=265,justify="left")
        self.msg.pack(side="left")
        self.main=main
        self.readout=self.label(main,"",ink,11)
        self.readout.pack(anchor="w",pady=(0,8))
        self.dock=tk.PanedWindow(main,orient="horizontal",sashwidth=6,bg=line,borderwidth=0)
        self.dock.pack(fill="both",expand=True)
        rootplot=tk.Frame(self.dock,bg=bg)
        self.dock.add(rootplot,minsize=335,stretch="always")
        self.analyzer=Analyzer(rootplot)
        self.scope=self.analyzer.canvas
        w.protocol("WM_DELETE_WINDOW",self.close)
        self.setup()
        self.install(restore)
        self.lab_init()
        self.poll()

    @property
    def track(self):
        key=(self.device.get(),self.route.get() if self.device.get()==R else "")
        return self.tracks.setdefault(key,[])

    def switch(self):
        loop=self.tab.get()=="Sequence"
        if loop:
            self.timeline.pack(fill="x",before=self.readout,pady=(0,5))
        else:
            self.timeline.pack_forget()
        self.start.configure(text="▶   LOOP TX" if loop else "▶   START TX")
        self.save.configure(text="Export draft" if loop else "Export CF32")
        self.populate()
        self.refresh()

    def paint(self,*_):
        c=self.strip
        c.delete("all")
        total=sum(t+p.get("_gap",0) for _,t,p in self.track if not p.get("_off"))
        span=sum(t+p.get("_gap",0) for _,t,p in self.track)
        self.total.configure(text=f"↻ {total:g} s")
        x=0
        for i,(name,t,p) in enumerate(self.track):
            end=x+c.winfo_width()*t/span
            tag=f"step{i}"
            c.create_rectangle(x,0,end,30,fill=line if p.get("_off") else ("#166960","#26507a","#744c24")[i%3],outline=bg,tags=tag)
            if end-x>22:
                c.create_text((x+end)/2,15,text=f"{i+1} {name}" if end-x>100 else str(i+1),fill=ink,tags=tag)
            c.tag_bind(tag,"<Button-1>",lambda _,j=i:self.select(j))
            x=end+c.winfo_width()*p.get("_gap",0)/span

    def populate(self):
        self.listing.delete(0,"end")
        for i,(name,t,params) in enumerate(self.track,1):
            self.listing.insert("end",f" {i:02}   {name:<12} {t:8g} s    {params['offset']:10g} kHz    {params['level']:g} FS  {params.get('_gap',0):g}s gap  {'OFF' if params.get('_off') else ''}")
        self.timing.configure(text="Edit the draft, then Add or Update. "+("Sample-timed loop." if self.device.get()==H else "Approximate dwell • reload gaps between steps."))
        self.paint()

    def select(self,i):
        if not self.busy:
            self.listing.selection_clear(0,"end")
            self.listing.selection_set(i)
            self.listing.see(i)
            self.restore()

    def restore(self,*_):
        if self.busy or not self.listing.curselection():
            return
        name,t,params=self.track[self.listing.curselection()[0]]
        self.mode.set(name)
        self.parameters()
        self.extra=params["extra"].copy()
        for key,value in params.items():
            if key in self.vars:
                self.vars[key].set(str(value))
        self.dwell.delete(0,"end")
        self.dwell.insert(0,str(t))

    def capture(self,update):
        self.preview()
        if not self.data:
            return
        try:
            t=number("dwell",self.dwell.get())
            if not .01<=t<=86400:
                raise ValueError
        except ValueError:
            return messagebox.showerror("Dwell","Enter 0.01 to 86400 seconds.")
        name=self.mode.get()
        step=(name,t,{k:self.data[1][k] for k in ("level","offset","extra",*fields.get(name,{}))})
        if update:
            if not self.listing.curselection():
                return messagebox.showinfo("Update","Select a step to update.")
            i=self.listing.curselection()[0]
            step[2].update({k:v for k,v in self.track[i][2].items() if k.startswith("_")})
            self.track[i]=step
        else:
            i=len(self.track)
            self.track.append(step)
        self.populate()
        self.select(i)

    def move(self,delta):
        if not self.listing.curselection():
            return
        i=self.listing.curselection()[0]
        j=i+delta
        if not 0<=j<len(self.track):
            return
        step=self.track.pop(i)
        if delta:
            self.track.insert(j,step)
        self.populate()
        if self.track:
            self.select(min(j,len(self.track)-1))
        self.refresh()

    def compile_track(self):
        d,v,addr,_,_=self.data
        steps=[]
        for i,(name,t,params) in enumerate(self.track,1):
            settings={k:v[k] for k in ("lo","gain","rate","rf","route","amp") if k in v}
            if params.get("_off"):
                continue
            settings.update({k:value for k,value in params.items() if not k.startswith("_")})
            try:
                samples,_,edge=generate(d,name,settings)
            except ValueError as err:
                raise ValueError(f"Step {i} ({name}) — {err}") from err
            settings["index"]=i-1
            steps.append((name,t,(d,settings,addr,samples,edge)))
            gap=params.get("_gap",0)
            if gap:
                steps.append(("Gap",gap,(d,settings,addr,np.zeros(8192,dtype="<c8"),0)))
        return steps

    def label(self,parent,text,color,size=10):
        return tk.Label(parent,text=text,bg=parent["bg"],fg=color,font=("Segoe UI",size,"bold" if size>10 else "normal"))

    def row(self,parent,key,value,title=None):
        r=tk.Frame(parent,bg=panel)
        r.pack(fill="x",padx=15,pady=3)
        label=self.label(r,title or labels[key],muted)
        label.pack(side="left")
        self.badges[key]=Badge(r,key,title or labels[key])
        self.badges[key].pack(side="left")
        val=tk.StringVar(value=value)
        val.trace_add("write",self.refresh)
        self.vars[key]=val
        entry=tk.Entry(r,textvariable=val,width=13,justify="right",bg=line,fg=ink,insertbackground=cyan,
                 relief="flat",font=("Consolas",10))
        entry.pack(side="right",ipady=3)
        numeric(entry,key,val,value,label)

    def frequency_digits(self):
        row=tk.Frame(self.hardware,bg=line)
        row.pack(fill="x",padx=15,pady=1)
        digits=[]
        def change(i,direction):
            if self.busy:
                return
            try:
                current=round(number("lo",self.vars["lo"].get())*1e6)
                self.vars["lo"].set(f"{(current+direction*10**(9-i))/1e6:.6f}")
            except (ValueError,OverflowError):
                return
        def update(*_):
            try:
                value=round(number("lo",self.vars["lo"].get())*1e6)
                text=f"{value:010d}" if 0<=value<10**10 else "----------"
            except (ValueError,OverflowError):
                text="----------"
            for digit,char in zip(digits,text):
                digit.configure(text=char)
        for i in range(10):
            digit=tk.Label(row,bg=line,fg=cyan,font=("Consolas",12,"bold"),width=1,cursor="hand2",takefocus=1)
            digit.pack(side="left",padx=(7 if i in (0,1,4,7) else 1,1))
            digit.bind("<Enter>",lambda e:e.widget.configure(bg="#24605c"))
            digit.bind("<Leave>",lambda e:e.widget.configure(bg=line))
            digit.bind("<Button-1>",lambda e:e.widget.focus_set())
            digit.bind("<MouseWheel>",lambda e,j=i:change(j,1 if e.delta>0 else -1))
            digit.bind("<Up>",lambda e,j=i:change(j,1))
            digit.bind("<Down>",lambda e,j=i:change(j,-1))
            digits.append(digit)
        self.label(row,"Hz",muted).pack(side="left")
        self.badges["digits"]=Badge(row,"lo","Frequency digits")
        self.badges["digits"].pack(side="right")
        self.vars["lo"].trace_add("write",update)
        update()

    def setup(self,*_):
        for child in self.hardware.winfo_children():
            child.destroy()
        self.vars={}
        d=self.device.get()
        a,b,c,e,_,_=profiles[d]
        self.row(self.hardware,"rate",8)
        if d!=R:
            self.row(self.hardware,"lo",915)
            self.frequency_digits()
        if d!=H:
            self.row(self.hardware,"addr","rp.local" if d==R else "ip:192.168.2.1","SCPI host" if d==R else "IIO URI")
        self.row(self.hardware,"gain",0 if d==H else .2 if d==R else -40,"VGA   dB" if d==H else "Full scale   Vpk" if d==R else "TX gain   dB")
        if d==H:
            self.amp=tk.BooleanVar(value=False)
            row=tk.Frame(self.hardware,bg=panel)
            row.pack(fill="x",padx=13)
            tk.Checkbutton(row,text="RF amplifier",variable=self.amp,command=self.refresh,
                           bg=panel,fg=amber,selectcolor=line,activebackground=panel,activeforeground=amber,
                           highlightthickness=0).pack(side="left")
            self.badges["amp"]=Badge(row,"amp","RF amplifier")
            self.badges["amp"].pack(side="left")
        self.row(self.hardware,"level",.75)
        if d==R:
            r=tk.Frame(self.hardware,bg=panel)
            r.pack(fill="x",padx=15,pady=3)
            self.label(r,"Output",muted).pack(side="left")
            Badge(r,"route","Output").pack(side="left")
            self.route=ttk.Combobox(r,values=ROUTES,state="readonly",width=14)
            self.route.current(0)
            self.route.pack(side="right")
            self.route.bind("<<ComboboxSelected>>",self.routing)
            self.freqrow=tk.Frame(self.hardware,bg=panel)
            self.freqrow.pack(fill="x")
            self.split=False
            self.row(self.freqrow,"offset",2000,"Carrier   kHz")
        else:
            self.row(self.hardware,"offset",0)
        note=f"{a}–{b} MS/s   •   "
        note+=("16,384 samples\nBoth duplicates RF · Split I/Q sends I to OUT1 and Q to OUT2" if d==R else f"{c}–{e} MHz\n"+("8-bit IQ · antenna port power off" if d==H else "TX1 · cyclic IIO · verify firmware mode"))
        self.note.configure(text=note)
        self.parameters()
        self.populate()

    def routing(self,*_):
        split=self.route.get()=="Split I/Q"
        if split!=self.split:
            self.split=split
            for child in self.freqrow.winfo_children():
                child.destroy()
            self.row(self.freqrow,"offset",0 if split else 2000,"Offset   kHz" if split else "Carrier   kHz")
        self.populate()
        self.refresh()

    def parameters(self,*_):
        for key in list(self.vars):
            if key not in ("rate","lo","addr","gain","level","offset"):
                self.vars.pop(key)
        for child in self.params.winfo_children():
            child.destroy()
        for key,value in fields.get(self.mode.get(),{}).items():
            self.row(self.params,key,0 if key=="cp" and self.device.get()==R else value)
        if self.mode.get()=="Pulse":
            tk.Button(self.params,text="Set duty cycle (%)",command=self.set_duty,bg=line,fg=cyan,relief="flat").pack(anchor="w",padx=15)
        self.refresh()

    def set_duty(self):
        from workspace import dialog
        value=dialog(self.w,"Pulse",dict(duty=25.),dict(duty="Duty cycle (%)")).get("duty")
        if value is not None:
            try:
                self.vars["width"].set(str(number("period",self.vars["period"].get())*value/100))
            except ValueError:
                messagebox.showerror("Pulse","Enter a period first.")

    def refresh(self,*_):
        if self.job:
            self.w.after_cancel(self.job)
        self.job=self.w.after(100,self.preview)

    def preview(self):
        if self.job:
            self.w.after_cancel(self.job)
        self.job=None
        self.data=None
        self.analyzer.clear()
        try:
            self.badges["mode"].status("Valid","The waveform fits the selected profile.")
            v={"lo":0.,**field_check(self)}
            d,m=self.device.get(),self.mode.get()
            v["extra"]=self.extra.copy()
            v["amp"]=d==H and self.amp.get()
            v["rf"]=d==R and self.route.get()!="Split I/Q"
            z,info,edge=generate(d,m,v)
            if d==R:
                v["route"]=self.route.get()
            self.data=(d,v,self.vars["addr"].get().strip() if "addr" in self.vars else "",z,edge)
            display=z.real if v["rf"] else z
            power=10*np.log10(np.mean(abs(display)**2))
            self.readout.configure(text=f"{m}    /    {len(z):,} samples     {len(z)/v['rate']/1000:.3f} ms     {power:.1f} dBFS RMS",fg=ink)
            self.msg.configure(text=info)
            self.analyzer.update_signal(z,m,v)
            peak=20*np.log10(max(abs(display).max(),1e-12))
            self.readout.configure(text=f"{m}   {len(z):,} samples   Peak {peak:.1f} / RMS {power:.1f} dBFS   PAPR {peak-power:.1f} dB")
            self.msg.configure(text=info+" | "+self.analyzer.peak)
            self.start.configure(text="TX "+("Loop" if not self.config["count"] else str(self.config["count"])+"x"))
            if not self.busy:
                self.clock.configure(text=f"Limit {self.config['timeout'] or 'off'}" + (" s" if self.config["timeout"] else ""))
        except (ValueError,OverflowError,OSError,ZeroDivisionError,TypeError) as err:
            self.data=None
            mark_error(self,str(err))
            self.readout.configure(text="Check settings",fg=amber)
            self.msg.configure(text=str(err))
        if hasattr(self,"history"):
            self.lab_update()
        ready=self.data and not self.busy and (self.tab.get()=="Waveform" or self.track)
        self.start.configure(state="normal" if ready else "disabled")

    def export(self):
        self.preview()
        if self.data:
            path=filedialog.asksaveasfilename(defaultextension=".cf32",filetypes=[("Complex float32","*.cf32")])
            if path:
                self.data[3].tofile(path)

    def lock(self,active):
        self.busy=active
        def change(parent):
            for child in parent.winfo_children():
                if isinstance(child,(tk.Entry,ttk.Combobox,tk.Button,tk.Checkbutton,tk.Radiobutton,tk.Listbox)):
                    child.configure(state="disabled" if active else "readonly" if isinstance(child,ttk.Combobox) else "normal")
                change(child)
        change(self.side)
        change(self.tabs)
        change(self.timeline)
        self.halt.configure(state="normal" if active else "disabled")
        self.start.configure(state="disabled")
        self.save.configure(state="disabled" if active else "normal")
        if not active:
            self.refresh()

    def transmit(self,simulate=False):
        if self.busy:
            return
        self.preview()
        if not self.data:
            return
        d,v,addr,z,edge=self.data
        try:
            steps=self.compile_track() if self.tab.get()=="Sequence" else [(self.mode.get(),self.config["duration"],self.data)]
        except (ValueError,OSError) as err:
            return messagebox.showerror("Playback settings",str(err))
        if not steps:
            return messagebox.showinfo("Playback","Enable at least one step.")
        cycles=self.config["count"]
        timeout=self.config["timeout"]
        summary=f"{cycles or 'Continuous'} cycles, {sum(t for _,t,_ in steps):g} s per cycle"
        detail=f"LO {v['lo']} MHz | gain {v['gain']} dB"
        if d==H:
            detail+=" | RF amp "+("ON" if v["amp"] else "off")
        if d==R:
            detail=f"Resets both outputs. Selected: {v['route']} | {v['gain']} Vpk full scale"
        if not simulate and not messagebox.askokcancel("Enable physical output?",f"{d} {addr}\n{detail}\n{summary} at {v['rate']} MS/s\nTimeout: {timeout or 'disabled'} s\n"+", ".join(f"{m} ({args[1]['offset']:g} kHz)" for m,_,args in steps)[:500]+"\nConfirm authorized setup and verify shutdown externally.",default="cancel"):
            return
        self.lock(True)
        self.stop.clear()
        self.state.configure(text="SIMULATION" if simulate else "Connecting...",fg=amber)
        self.active_steps=steps
        self.sim=simulate
        self.rate=""
        self.started=time.monotonic()
        self.position=None
        self.limit=timeout if not simulate else 0
        def run():
            timer=None
            try:
                if self.limit:
                    timer=threading.Timer(self.limit,self.stop.set)
                    timer.daemon=True
                    timer.start()
                if simulate:
                    if cycles:
                        self.stop.wait(sum(t for _,t,_ in steps)*cycles)
                    else:
                        self.stop.wait()
                elif self.tab_mode=="Waveform" and not cycles:
                    play(*steps[0][2],self.stop,self.events.put)
                else:
                    sequence(steps,self.stop,self.events.put,cycles)
            except Exception as err:
                self.events.put(("error",str(err)))
            finally:
                if timer:
                    timer.cancel()
                self.events.put(None)
        self.tab_mode=self.tab.get()
        threading.Thread(target=run,daemon=True).start()

    def tick(self):
        elapsed=time.monotonic()-self.started
        self.clock.configure(text=f"{elapsed:.1f}s {self.rate}")
        length=sum(t for _,t,_ in self.active_steps)
        current=elapsed%length
        for j,(m,t,args) in enumerate(self.active_steps):
            if current<t:
                break
            current-=t
        if self.position!=j:
            self.position=j
            if self.sim:
                self.state.configure(text=f"SIMULATION | {m}")
                if m=="Gap":
                    self.analyzer.clear()
                else:
                    self.analyzer.update_signal(args[3],m,args[1])
                self.readout.configure(text=f"Simulation    {m}    {t:g} s")
            if self.tab_mode=="Sequence":
                self.listing.selection_clear(0,"end")
                self.listing.selection_set(args[1]["index"])
                self.listing.see(args[1]["index"])
        if self.tab_mode=="Sequence":
            widths=[t+p.get("_gap",0) for _,t,p in self.track]
            i=args[1]["index"]
            x=self.strip.winfo_width()*(sum(widths[:i])+current+(self.track[i][1] if m=="Gap" else 0))/sum(widths)
            self.strip.delete("playhead")
            self.strip.create_line(x,0,x,30,fill="white",width=3,tags="playhead")

    def poll(self):
        try:
            while True:
                event=self.events.get_nowait()
                if event is None:
                    self.active_steps=[]
                    self.strip.delete("playhead")
                    self.clock.configure(text="")
                    self.lock(False)
                    self.state.configure(text="●  OFFLINE",fg=cyan)
                elif isinstance(event,tuple) and event[0]=="rate":
                    self.rate=f"{event[1]:.1f} MB/s"
                elif isinstance(event,tuple) and event[0]=="scan":
                    if not self.busy and "Found HackRF" in event[1]:
                        self.state.configure(text="HackRF detected | OFFLINE")
                elif isinstance(event,tuple):
                    self.last_error=event[1]
                    messagebox.showerror("Output error",event[1]+"\nVerify hardware output is off.")
                else:
                    self.state.configure(text=event)
        except Empty:
            self.poll_job=self.w.after(75,self.poll)
            if self.busy and getattr(self,"active_steps",None):
                self.tick()

    def close(self):
        self.stop.set()
        if self.busy:
            self.w.after(200,self.close)
        else:
            self.w.after_cancel(self.poll_job)
            self.save_preferences()
            self.store(True,SESSION)
            self.w.destroy()

if __name__=="__main__":
    root=tk.Tk()
    import sys
    if "--self-test" in sys.argv:
        root.attributes("-alpha",0)
        app=Studio(root)
        root.update()
        app.preview()
        assert app.data is not None
        app.expand("Waterfall")
        app.badges["rate"].pin()
        app.calculations()
        app.chain()
        app.library()
        root.update()
        assert any(hasattr(win,"panel") and hasattr(win.panel,"photo") for win in root.winfo_children())
        root.destroy()
    else:
        Studio(root,True)
        root.mainloop()
