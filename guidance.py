import tkinter as tk
from tkinter import simpledialog
import math,re
from pathlib import Path

HELP={
"device":"Hardware profile. Sets frequency, output level, sample rate and waveform buffer limits. Selecting a profile does not verify a connection.",
"mode":"Modulation determines how information changes the waveform. Open Help → Modulation library for the selected signal.",
"rate":"Sample rate • MS/s means million samples per second. Higher rates increase bandwidth and data throughput. HackRF uses two bytes per complex sample.",
"lo":"LO • Local oscillator. The center frequency in megahertz. Add the digital offset to obtain the nominal signal center. Try 915M or 915000000Hz.",
"gain":"VGA • Variable gain amplifier. Gain in decibels changes analog amplification, not calibrated output power. Red Pitaya uses peak volts instead.",
"amp":"RF • Radio frequency amplifier. This additional analog gain stage is independent of VGA. Start with it off.",
"route":"Select one real output, identical signals on both outputs or separate in-phase (I) and quadrature (Q) outputs.",
"addr":"SCPI • Standard Commands for Programmable Instruments host, or IIO • Industrial I/O device URI such as ip:192.168.2.1. Connectivity is checked separately.",
"level":"FS • Full scale. Maximum complex magnitude after scaling. 0.5 is about −6 dBFS. Range above 0 through 1.",
"offset":"Signed frequency shift relative to the center in kHz. On a real output this is the carrier. Frequencies snap to a complete number of cycles per buffer.",
"roll":"RRC • Root raised cosine. Rolloff α controls excess bandwidth. Lower values narrow the transition. Here 0 < α ≤ 1. Typical choices are 0.2, 0.25 and 0.35. Width = symbol rate × (1 + α).",
"baud":"kBd • Thousands of symbols per second. Each symbol may carry several bits. Keep at least two samples per symbol.",
"seed":"Seed for the pseudorandom generator. Use a nonnegative integer for reproducible data and noise.",
"bt":"Gaussian bandwidth × symbol time. Lower BT smooths transitions and increases memory between symbols. Range 0.1 through 1.",
"fft":"FFT • Fast Fourier transform. In OFDM this sets subcarrier spacing (sample rate divided by FFT size). In Display this selects the analysis length. Zero padding adds bins without improving resolution.",
"cp":"CP • Cyclic prefix. Number of samples copied from the end of each OFDM symbol. It adds overhead and helps with multipath. Use zero on Red Pitaya.",
"carriers":"Number of occupied OFDM subcarriers excluding DC. Use an even number below the transform size.",
"period":"Time between pulse starts in microseconds. The actual period fits whole pulses into the buffer.",
"width":"Total pulse duration including both ramps. Duty cycle is width divided by period.",
"rise":"Linear leading edge duration in microseconds. Zero gives a sharp edge.",
"fall":"Linear trailing edge duration in microseconds. Rise plus fall cannot exceed pulse width.",
"duty":"Percentage of a pulse period occupied by the pulse. Setting this updates width.",
"tone":"Modulating sinusoid frequency in kilohertz. One kilohertz is 1,000 cycles per second.",
"depth":"AM • Amplitude modulation. 1 means 100% modulation. Values above 1 invert the envelope for part of the cycle.",
"deviation":"Maximum shift away from the carrier in kilohertz. In frequency-shift keying this sets the outer tones.",
"index":"Peak phase modulation in radians. Increasing the index introduces more sidebands.",
"spacing":"Separation between the two tones, in kHz. Each sits half the spacing from the center.",
"ratio":"Second tone amplitude divided by first tone amplitude. 1 gives equal amplitudes.",
"span":"Full sweep width in kHz centered on the chosen frequency.",
"sweeps":"Number of sweeps in one waveform buffer. Choose a power of two with at least 16 samples per sweep.",
"dwell":"Time to play this waveform in seconds, before any gap. Range 0.01 to 86,400.",
"gap":"Silence after a step in seconds. Zero IQ does not guarantee zero RF leakage.",
"payload":"PRBS7 • Pseudorandom binary sequence with a seven-stage register. ASCII is text. Hex encodes bytes as hexadecimal pairs. Data repeats to fill a digital waveform.",
"message":"Enter ASCII text, pairs of hexadecimal digits or a local binary file path according to payload mode.",
"tones":"For each tone enter frequency in kHz, relative amplitude and phase in degrees. Separate tones with semicolons.",
"iq":"IQ • In-phase and quadrature pairs. CF32 uses floating point, CS16 and CS8 use signed integers. Choose a headerless file and enter the original sample rate.",
"snr":"AWGN • Additive white Gaussian noise. SNR is signal-to-noise power ratio in decibels. Lower values add more noise. Zero disables noise.",
"error":"Frequency error in hertz, rounded to the nearest loop bin. It shifts the entire signal.",
"phase":"Independent phase jitter. RMS means root mean square, specified here in degrees.",
"imbalance":"Q gain error relative to I, in decibels. A positive setting increases Q.",
"skew":"Quadrature phase error in degrees. Zero retains the ideal 90 degree separation.",
"dc_i":"DC • Direct current. Constant real bias before final normalization.",
"dc_q":"DC • Direct current. Constant imaginary bias before final normalization.",
"count":"Number of cycles. 0 repeats continuously until stopped or timed out. 1 plays once. Maximum 100,000.",
"duration":"Duration in seconds for each finite cycle on the Waveform tab. Sequence steps use dwell instead.",
"timeout":"Software stop timer in seconds from start of output setup. Zero disables the timer. Maximum 86,400.",
"window":"The spectrum window trades narrow peaks for reduced leakage. Hann is a general-purpose choice.",
"averaging":"Power averaging combines spectra from segments of the buffer. Shorter segments reduce true frequency resolution.",
"hold":"Persistence retains maximum or minimum levels per bin across compatible previews. Apply display settings to clear.",
"unit":"Frequency labels can show hertz, kilohertz or megahertz. Cursor readings retain fixed units.",
"time":"Time divisions in microseconds, milliseconds or seconds.",
"iqview":"Constellation plots symbol decisions or complex samples in the I/Q plane.",
"absolute":"Add the radio LO (local oscillator) to the baseband frequency scale.",
"obw":"OBW • Occupied bandwidth. Includes the requested percentage of buffer power with equal discarded tails. Use a value above 0 through 100.",
"channel":"Channel width in kHz. The main channel is centered on the programmed offset. Adjacent channels have the same width.",
"mask":"Optional spectral limit. Enter offset in kHz relative to the signal and dB below peak as signed pairs, e.g. -500,-40;-250,0;250,0;500,-40. Outside the points no mask applies.",
"step":"Choose the increment in displayed units. Enter zero for automatic step size. Click a digit to override by place value.",
"derived":"Calculated from the current generated buffer. Changes when the input settings change. This is not a hardware reading."}

COLORS={"Valid":"#50d999","Check":"#ffc065","Invalid":"#ff737f","Calculated":"#77baff"}
SCALE=dict(rate=1e6,lo=1e6,baud=1e3,offset=1e3,spacing=1e3,tone=1e3,deviation=1e3,channel=1e3,span=1e3,
           period=1e-6,width=1e-6,rise=1e-6,fall=1e-6)
def number(key,value):
    val=str(value).strip()
    try:
        x=float(val)
    except ValueError:
        match=re.fullmatch(r"([+-]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?)\s*([GMkKmunµ]?)(?:Hz|s|Bd|S/s|V)?",val)
        if not match:
            raise ValueError(f"Enter a number for {key}.")
        x=float(match[1])*{"":1,"G":1e9,"M":1e6,"k":1e3,"K":1e3,"m":1e-3,"u":1e-6,"µ":1e-6,"n":1e-9}[match[2]]/SCALE.get(key,1)
    if not math.isfinite(x):
        raise ValueError("Enter a finite number.")
    return x

def validate(key,val):
    if key in ("message","iq","addr","tones","payload","window","unit","time","hold","averaging","mask"):
        if key=="addr" and not val.strip():
            raise ValueError("Enter a host or device URI.")
        if key=="iq" and val and not Path(val).is_file():
            raise ValueError("Choose an existing file.")
        if key=="tones":
            for row in val.split(";"):
                f,a,p=map(float,row.split(","))
                if not (math.isfinite(f) and 0<=a<=100 and abs(p)<=36000):
                    raise ValueError("Use kHz, amplitude 0–100, phase in degrees.")
        if key=="mask" and val:
            mask_points(val)
        return val
    if val=="Buffer" and key=="fft":
        return val
    x=number(key,val)
    bounds=dict(step=(0,1e12),timeout=(0,86400),gap=(0,86400),duration=(.01,86400),dwell=(.01,86400),count=(0,100000),
                roll=(0,1),level=(0,1),bt=(.1,1),obw=(0,100),duty=(0,100))
    low,high=bounds.get(key,(-100,100) if key in ("phase","imbalance","skew","dc_i","dc_q","snr") else (-math.inf,math.inf))
    if not low<=x<=high or (x==0 and key in ("roll","level","obw","duty")):
        raise ValueError(f"Use {'more than ' if key in ('roll','level','obw','duty') else ''}{low} through {high}.")
    if key=="count" and not x.is_integer():
        raise ValueError("Use an integer cycle count.")
    if key in ("count","carriers","cp","seed","fft","sweeps") and (not x.is_integer() or x<0):
        raise ValueError("Use a nonnegative whole number.")
    if key in ("channel","width","period","tone","baud","span","rate","spacing","ratio","index","depth","deviation","sweeps","carriers") and x<=0:
        raise ValueError("Enter a positive value.")
    return x

def mask_points(value):
    pairs=[tuple(map(float,s.split(","))) for s in value.split(";")]
    if len(pairs)<2 or any(len(p)!=2 or not all(map(math.isfinite,p)) for p in pairs) or any(a[0]>=b[0] for a,b in zip(pairs,pairs[1:])):
        raise ValueError("Use two or more increasing frequency,level pairs.")
    return pairs

class Badge(tk.Frame):
    def __init__(self,parent,key,title=None):
        super().__init__(parent,bg=parent["bg"])
        self.key=key
        self.title=title or key.title()
        self.popup=None
        self.job=None
        self.fixed=False
        self.info=tk.Label(self,text="ⓘ",font=("Segoe UI Symbol",11),fg="#76c6e7",bg=self["bg"],cursor="hand2",takefocus=1,pady=0)
        self.dot=tk.Label(self,font=("Segoe UI",10,"bold"),bg=self["bg"],cursor="hand2",takefocus=1,pady=0)
        for widget in (self.info,self.dot):
            widget.pack(side="left")
            widget.bind("<Enter>",lambda e:self.schedule())
            widget.bind("<Leave>",lambda e:self.hide())
            widget.bind("<Button-1>",lambda e:self.pin())
            widget.bind("<Return>",lambda e:self.pin())
            widget.bind("<FocusIn>",lambda e:self.schedule())
            widget.bind("<FocusOut>",lambda e:self.hide())
        self.bind("<Destroy>",lambda e:self.hide(True))
        self.status("Valid","Available for this profile.")
    def status(self,kind,reason):
        self.kind,self.reason=kind,reason
        self.dot.configure(text={"Valid":"●","Check":"▲","Invalid":"✕","Calculated":"◆"}[kind],fg=COLORS[kind])
        if self.popup:
            self.update_card()
    def update_card(self):
        self.header.configure(text=self.title+"   /   "+dict(Valid="Green",Check="Amber",Invalid="Red",Calculated="Blue")[self.kind]+" | "+self.kind,fg=COLORS[self.kind])
        self.body.configure(text=self.reason+"\n\n"+HELP[self.key])
    def schedule(self):
        if not self.fixed and not self.job:
            self.job=self.after(270,self.open)
    def open(self):
        self.job=None
        if self.popup:
            return
        self.popup=w=tk.Toplevel(self,bg="#30475b")
        w.overrideredirect(True)
        w.transient(self.winfo_toplevel())
        self.header=tk.Label(w,bg="#102130",font=("Segoe UI",10,"bold"),anchor="w",padx=10,pady=6,wraplength=305)
        self.header.pack(fill="x",padx=1,pady=(1,0))
        self.body=tk.Label(w,bg="#102130",fg="#edf6ff",wraplength=305,justify="left",padx=10,pady=8,anchor="w")
        self.body.pack(fill="both",padx=1)
        self.footer=tk.Label(w,text="Click the icon to pin",fg="#9bb3c6",bg="#102130",pady=4,cursor="hand2")
        self.footer.pack(fill="x",padx=1,pady=(0,1))
        self.footer.bind("<Button-1>",lambda e:self.hide(True))
        self.update_card()
        w.update_idletasks()
        x=self.winfo_rootx()+self.winfo_width()+12
        if self.fixed:
            row=self.master
            x=max(x,row.winfo_rootx()+row.winfo_width()+12)
            if row.winfo_manager()=="grid":
                owner=row.winfo_toplevel()
                x=owner.winfo_rootx()+owner.winfo_width()+5
        if x+w.winfo_reqwidth()>self.winfo_screenwidth():
            x=self.winfo_rootx()-w.winfo_reqwidth()-8
        y=min(self.winfo_rooty(),self.winfo_screenheight()-w.winfo_reqheight()-50)
        w.geometry(f"+{max(0,x)}+{max(0,y)}")
    def pin(self):
        if self.fixed:
            return self.hide(True)
        self.hide()
        self.fixed=True
        self.open()
        self.footer.configure(text="Pinned    ·    Click here to close")
    def hide(self,force=False):
        if self.job:
            self.after_cancel(self.job)
            self.job=None
        if force or not self.fixed:
            self.fixed=False
            if self.popup:
                self.popup.destroy()
                self.popup=None

def numeric(entry,key,var,default,label=None):
    entry.step=None
    def reset(e):
        if str(entry["state"])=="normal":
            var.set(default)
    if label:
        label.bind("<Double-Button-1>",reset)
    if key=="addr":
        return
    def digit(e):
        s=var.get()
        i=entry.index("@"+str(e.x))
        if i<len(s) and s[i].isdigit() and re.fullmatch(r"[+-]?[0-9.]+",s):
            point=s.find(".") if "." in s else len(s)
            entry.step=10.**(point-i-(i<point))
            entry.selection_range(i,i+1)
    def bump(e):
        if str(entry["state"])!="normal":
            return "break"
        try:
            current=number(key,var.get())
            step=entry.step or dict(level=.01,depth=.05,roll=.05,bt=.05,ratio=.1,dwell=.1,lo=.001).get(key,1)
            up=e.keysym=="Up" or (e.keysym!="Down" and e.delta>0)
            var.set(f"{current+(1 if up else -1)*step:.12g}")
        except ValueError:
            pass
        return "break"
    def ask(e):
        from workspace import dialog
        v=dialog(entry.winfo_toplevel(),"Step size",dict(step=float(entry.step or 0)),dict(step="Increment (0 for automatic)")).get("step")
        if v is not None:
            entry.step=v
    entry.bind("<ButtonRelease-1>",digit,add="+")
    entry.bind("<Button-3>",ask)
    for event in ("<Up>","<Down>","<MouseWheel>"):
        entry.bind(event,bump)

