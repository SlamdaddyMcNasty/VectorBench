import numpy as np
from sources import DEFAULT,Payload,import_iq,impair

H = "HackRF One"
R = "Red Pitaya STEMlab 125-14"
ROUTES = ("OUT1", "OUT2", "Both", "Split I/Q")
P = "Pluto+ / AD9363"
X = "Pluto+ / AD9361 mode"
# Minimum and maximum MS/s, minimum and maximum LO MHz, output setting range
profiles = {H:(8,20,1,6000,0,47), R:(0.1,125,0,0,.001,1),
            P:(2.1,20,325,3800,-89.75,0), X:(2.1,61.44,70,6000,-89.75,0)}
fields = {}
def group(names, **kw):
    for name in names.split():
        fields[name] = kw

group("CW")
group("Pulse",period=128,width=32,rise=2,fall=2)
group("Multitone")
group("Dual-tone", spacing=200, ratio=.7)
group("Chirp", span=1000, sweeps=4)
group("AM", tone=20, depth=.6)
group("DSB-SC USB LSB", tone=20)
group("FM", tone=20, deviation=75)
group("PM", tone=20, index=1)
group("OOK 4-ASK BPSK DBPSK QPSK DQPSK 8-PSK 16-PSK 16-QAM 64-QAM 256-QAM",
      baud=250, roll=.35, seed=42)
group("2-FSK 4-FSK 8-FSK", baud=250, deviation=150, seed=42)
group("MSK", baud=250, seed=42)
group("GMSK", baud=250, bt=.3, seed=42)
group("OFDM-QPSK OFDM-16QAM", carriers=48, fft=256, cp=32, seed=42)
tau = 2*np.pi

def check(ok, msg):
    if not ok:
        raise ValueError(msg)

def points(mode, n, rng):
    if "QAM" in mode:
        k = int(np.sqrt(int(mode.removesuffix("QAM").rstrip("-"))))
        a,b = 2*rng.integers(k,size=(2,*np.atleast_1d(n)))-k+1
        return a+1j*b
    if mode in ("OOK","4-ASK"):
        return rng.integers(2 if mode=="OOK" else 4,size=n)
    k = 2 if "BPSK" in mode else 4 if "QPSK" in mode else int(mode.split("-")[0])
    a = rng.integers(k,size=n)
    if mode.startswith("D"):
        a = np.cumsum(a)%k
    return np.exp(1j*tau*(a+.5*(k==4))/k)

def generate(d,m,v,stages=None):
    lo,hi,a,b,c,e = profiles[d]
    check(all(np.isfinite(value) for key,value in v.items() if key not in ("route","extra")),"Enter finite values")
    check(lo<=v["rate"]<=hi, f"Sample rate must be {lo} to {hi} MS/s")
    check(a<=v["lo"]<=b, f"LO must be {a} to {b} MHz")
    g = v["gain"]
    check(c<=g<=e and (d==R or float(g*(1 if d==H else 4)).is_integer()),
          f"Output range {c} to {e} • step " + ("1 dB" if d==H else "0.25 dB" if d!=R else "continuous"))
    check(0<v["level"]<=1,"Peak level must be above 0 and at most 1")
    opts={**DEFAULT,**v.get("extra",{})}
    check(all(np.isfinite(opts[k]) and abs(opts[k])<=100 for k in ("snr","phase","imbalance","skew","dc_i","dc_q")) and abs(opts["error"])<v["rate"]*480000,"Invalid impairment settings")
    for key in fields.get(m,{}):
        val=v[key]
        check(0<=val<=1e9 and (val>0 or key in ("cp","seed","rise","fall")),f"Invalid {key}")
        if key in ("sweeps","seed","fft","cp","carriers"):
            check(val==int(val),f"{key} must be an integer")
    fs=v["rate"]*1000
    n=16384 if d==R else 65536
    if m=="IQ file":
        imported=import_iq(opts["iq"],n,d==R)
        n=len(imported)
    j=np.arange(n)
    f=np.fft.fftfreq(n,1/fs)
    binwidth=fs/n
    snap=lambda x: round(x/binwidth)*binwidth
    check(abs(v["offset"])<fs/2,"Offset must be inside the Nyquist band")
    off=snap(v["offset"])
    osc=lambda hz: np.exp(1j*tau*hz*j/fs)
    tone=snap(v.get("tone",0))
    check("tone" not in v or tone>0,"Tone below waveform resolution")
    wave=np.sin(tau*tone*j/fs)
    rng=np.random.default_rng(int(v.get("seed",0)))
    if opts["payload"]!="Random" and "seed" in v:
        rng=Payload(opts)
    if stages is not None:
        if "seed" in v:
            class Capture:
                def __init__(self,generator):
                    self.generator=generator
                def integers(self,k,size):
                    values=self.generator.integers(k,size=size)
                    bits=((values.reshape(-1,1)>>np.arange(int(np.log2(k))-1,-1,-1))&1).ravel()
                    stages["Data bits"]=bits[j*len(bits)//n].astype(complex)
                    return values
            rng=Capture(rng)
        elif "tone" in v:
            stages["Input tone"]=wave.astype(complex)
    bw=tone
    info=f"Offset {off:g} kHz"
    if tone:
        info+=f"   Tone {tone:g} kHz"
    if m=="IQ file":
        z=imported.astype(complex)
        energy=abs(np.fft.fft(z))**2
        bw=max(abs(f[energy>energy.max()*1e-6]),default=0)
    elif m=="Pulse":
        cycles=round(n*1000/(fs*v["period"]))
        check(1<=cycles<=n//4,"Pulse period outside buffer resolution")
        period=n*1000/(fs*cycles)
        width,rise,fall=v["width"],v["rise"],v["fall"]
        check(rise+fall<=width<=period,"Check pulse width and ramps against actual period")
        t=(j*cycles%n)*1000/(cycles*fs)
        z=(t<width)*np.minimum(1,(t/max(rise,1e-15) if rise else 1))*np.clip((width-t)/max(fall,1e-15),0,1)
        bw=1000/width
        info+=f"   {period:.5g} us   {width/period:.2%} duty"
    elif m=="Multitone":
        z=np.zeros(n,complex)
        for row in opts["tones"].split(";"):
            hz,amp,deg=map(float,row.split(","))
            check(abs(hz)<fs/2 and 0<=amp<=100 and abs(deg)<=36000,"Check tone settings")
            z+=amp*osc(snap(hz))*np.exp(1j*np.deg2rad(deg))
            bw=max(bw,abs(snap(hz)))
    elif m=="CW":
        z=np.ones(n)
    elif m=="Dual-tone":
        bw=snap(v["spacing"]/2)
        check(bw>0,"Increase spacing")
        z=osc(-bw)+v["ratio"]*osc(bw)
    elif m=="Chirp":
        bw=v["span"]/2
        count=int(v["sweeps"])
        check(n%count==0 and n//count>=16,"Use a power of two with ≥16 samples per sweep")
        t=(j*count%n)/n
        z=np.exp(1j*tau*bw*n/(count*fs)*(t*t-t))
    elif m=="AM":
        z=1+v["depth"]*wave
    elif m=="DSB-SC":
        z=wave
    elif m in ("USB","LSB"):
        z=osc(tone if m=="USB" else -tone)
    elif m in ("FM","PM"):
        index=v["index"] if m=="PM" else v["deviation"]/tone
        bw=tone*(1+index)
        z=np.exp(1j*index*wave)
    elif m.startswith("OFDM"):
        k,h,p=map(int,(v["fft"],v["carriers"],v["cp"]))
        check(32<=k<=4096 and k&(k-1)==0 and h%2==0 and h<k and p<=k//2,
              "FFT 32–4096 power of two, even carriers < FFT, CP ≤ FFT/2")
        check(n%(k+p)==0 or d!=R,"For Red Pitaya choose CP 0 to fit the buffer")
        frames=n//(k+p)
        bins=np.zeros((frames,k),complex)
        idx=np.r_[1:h//2+1,-h//2:0]
        bins[:,idx]=points(m[5:],(frames,h),rng)
        if stages is not None:
            mapped=bins[:,idx].ravel()
            stages["Subcarriers"]=mapped[j*len(mapped)//n]
        block=np.fft.ifft(bins)
        z=np.hstack((block[:,k-p:],block)).ravel()
        n=len(z)
        j=np.arange(n)
        off=round(v["offset"]*n/fs)*fs/n
        bw=fs*h/(2*k)
        info=f"{frames} symbols   Δf {fs/k:g} kHz   Offset {off:g} kHz"
    else:
        count=round(v["baud"]/binwidth)
        check(4<=count<=n//2,"Need ≥4 symbols and ≥2 samples per symbol")
        rate=count*binwidth
        info+=f"   {rate:g} kBd"
        if "FSK" in m or "MSK" in m:
            k=2 if "MSK" in m else int(m[0])
            dev=rate/4 if "MSK" in m else v["deviation"]
            freq=dev*np.linspace(-1,1,k)[rng.integers(k,size=count)[j*count//n]]
            if m=="GMSK":
                check(.1<=v["bt"]<=1,"BT range 0.1 to 1")
                freq=np.fft.ifft(np.fft.fft(freq)*np.exp(-.5*np.log(2)*(f/(rate*v["bt"]))**2)).real
            freq+=snap(freq.mean())-freq.mean()
            z=np.exp(1j*tau*np.cumsum(freq)/fs)
            bw=dev+rate
        else:
            alpha=v["roll"]
            check(alpha<=1,"Rolloff must be above 0 and ≤1")
            bw=rate*(1+alpha)/2
            u=np.clip((abs(f)/rate-(1-alpha)/2)/alpha,0,1)
            symbols=points(m,count,rng)
            if stages is not None:
                stages["Symbol mapper"]=symbols[j*count//n]
            spectrum=np.fft.fft(symbols)
            z=np.fft.ifft(spectrum[np.rint(f/binwidth).astype(int)%count]*np.cos(np.pi*u/2))
    if stages is not None:
        stages["Pulse shaping" if "roll" in v else "Modulator"]=z
    if any(opts[k] for k in ("snr","phase","error","imbalance","skew","dc_i","dc_q")):
        z=impair(z,opts,fs,int(v.get("seed",42)))
    edge=abs(off)+bw+abs(opts["error"])/1000
    check((m=="IQ file" and not off and not opts["error"]) or edge<fs*.48,"Occupied band exceeds 96% of sample rate")
    if d==R:
        if v.get("rf"):
            check(off>bw,"Raise carrier above the modulation bandwidth to avoid overlap at DC")
            info=info.replace("Offset","Carrier")
        check(edge<=50000,"Keep Red Pitaya outputs below 50 MHz")
    elif d!=H:
        check(edge<= (10000 if d==P else 28000),"Signal exceeds Pluto analog bandwidth")
    peak=np.max(abs(z))
    check(peak>0,"Empty waveform • change seed")
    out=(z*osc(off)*(v["level"]/peak)).astype("<c8")
    if stages is not None:
        stages["Impairments"]=z
        stages["IQ scaling"]=out
        bits=8 if d==H else 14 if d==R else 12
        scale=2**(bits-1)-1
        stages["Device model"]=(np.rint(out.real*scale)+1j*np.rint(out.imag*scale))/scale
    return out,info,edge
