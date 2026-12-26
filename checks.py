from guidance import validate
from signals import profiles,H,R
import numpy as np

def field_check(s):
    values={}
    errors=[]
    d=s.device.get()
    a,b,c,e,g,h=profiles[d]
    for key,var in s.vars.items():
        badge=s.badges[key]
        try:
            v=validate(key,var.get())
            info=f"{var.get()} is within the input limits."
            if key in ("rate","lo","gain"):
                lower,upper={"rate":(a,b),"lo":(c,e),"gain":(g,h)}[key]
                info=f"{d} allows {lower} to {upper} in the displayed units."
                if not lower<=v<=upper:
                    raise ValueError(info)
                if key=="gain" and d!=R and not (v*(1 if d==H else 4)).is_integer():
                    raise ValueError("Use steps of 1 dB." if d==H else "Use steps of 0.25 dB.")
            badge.status("Valid",info)
            if key=="level" and v>.95:
                badge.status("Check","Within range but less than 5% digital headroom remains. Reduce peak to leave margin.")
            if key=="depth" and v>1:
                badge.status("Check","Depth exceeds 100%. Reduce to 1 or less to avoid envelope inversion.")
            if key=="rate" and d==H and v>=16:
                badge.status("Check",f"The stream requires {2*v:g} MB/s. If the host cannot sustain this, reduce the sample rate.")
            if key!="addr":
                values[key]=v
        except (ValueError,OverflowError) as err:
            badge.status("Invalid",str(err))
            errors.append(badge.title+" — "+str(err))
    if "lo" in s.vars:
        x=s.badges["lo"]
        s.badges["digits"].status(x.kind,x.reason+" Scroll on a digit to change that decade in hertz.")
    if d==H:
        s.badges["amp"].status(*(("Check","Enabled. Extra analog gain can cause compression. Reduce VGA or turn off the amplifier.") if s.amp.get() else ("Valid","RF amplifier is disabled.")))
    if errors:
        raise ValueError(errors[0])
    if "roll" in values:
        width=values["baud"]*(1+values["roll"])
        s.badges["roll"].status("Valid",f"Requested width {width:.5g} kHz at {values['baud']:g} kBd.")
    return values

def mark_error(s,reason):
    mapping=[("bt ","bt"),("rolloff","roll"),("rise","rise"),("fall","fall"),("pulse","period width rise fall"),("ramp","width rise fall"),("offset","offset rate"),("carrier above","offset"),
             ("fft","fft cp carriers"),("cp 0","cp"),("power of two","sweeps"),("symbol","baud rate"),
             ("tone","tone"),("spacing","spacing"),("nyquist","offset rate"),("band","rate offset baud roll deviation span carriers"),
             ("waveform resolution","tone"),("seed","seed")]
    for word,fields in mapping:
        if word in reason.lower():
            for key in fields.split():
                if key in s.vars:
                    s.badges[key].status("Invalid",reason+" Adjust the highlighted settings together.")
            break
    if not any(s.badges[k].kind=="Invalid" for k in s.vars):
        for k in s.vars:
            if reason.lower()=="invalid "+k:
                s.badges[k].status("Invalid",reason+". Choose a value within the stated limits.")
    s.badges["mode"].status("Invalid",reason)

def show_status(badge,key,val):
    try:
        x=validate(key,val)
        if key=="timeout" and x==0:
            badge.status("Check","The timer is disabled. Use a positive value to request an automatic stop.")
        elif key in ("snr","imbalance","skew","phase","dc_i","dc_q","error") and x:
            badge.status("Check","This impairment is enabled. Set it to zero to remove it.")
        else:
            badge.status("Valid","Input accepted. Waveform-dependent limits are evaluated in the preview.")
    except (ValueError,OverflowError,OSError) as err:
        badge.status("Invalid",str(err))

