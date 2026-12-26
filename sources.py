import numpy as np
from pathlib import Path

DEFAULT=dict(payload="Random",message="TEST",tones="-200,1,0;0,0.5,90;200,1,0",
             iq="",snr=0.,error=0.,phase=0.,imbalance=0.,skew=0.,dc_i=0.,dc_q=0.)
class Payload:
    def __init__(self,p):
        mode=p["payload"]
        s=p["message"]
        if mode=="PRBS7":
            bits=[1]*7
            for i in range(120):
                bits.append(bits[i]^bits[i+1])
            self.bits=np.array(bits)
        else:
            raw=bytes.fromhex(s) if mode=="Hex" else Path(s).read_bytes() if mode=="Binary file" else s.encode("ascii")
            if not raw:
                raise ValueError("Empty payload")
            self.bits=np.unpackbits(np.frombuffer(raw,np.uint8))

    def integers(self,k,size):
        width=int(np.log2(k))
        data=np.resize(self.bits,int(np.prod(size))*width).reshape(-1,width)
        return (data@(2**np.arange(width)[::-1])).reshape(size)

def import_iq(path,n,red):
    file=Path(path)
    dtype={".cs8":"i1",".cs16":"<i2",".cf32":"<f4"}.get(file.suffix.lower())
    if not dtype:
        raise ValueError("Choose a .cf32, .cs16 or .cs8 IQ file in Signal")
    count,extra=divmod(file.stat().st_size,2*np.dtype(dtype).itemsize)
    if extra or count<32 or count>4194304 or (red and count!=n):
        raise ValueError("Use 32 to 4194304 IQ pairs, exactly 16384 for Red Pitaya")
    raw=np.fromfile(file,dtype).astype(np.float32).view(np.complex64)
    if not np.isfinite(raw).all():
        raise ValueError("Invalid IQ samples")
    return raw

def impair(z,p,fs,seed):
    noise=np.random.default_rng(seed)
    def normal():
        return noise.standard_normal(len(z))
    if p["phase"]:
        z=z*np.exp(1j*np.deg2rad(p["phase"])*normal())
    if p["imbalance"] or p["skew"]:
        z=z.real+1j*z.imag*10**(p["imbalance"]/20)*np.exp(1j*np.deg2rad(p["skew"]))
    z=z+complex(p["dc_i"],p["dc_q"])
    if p["snr"]:
        z=z+(normal()+1j*normal())*np.sqrt(np.mean(abs(z)**2)/2)*10**(-p["snr"]/20)
    if p["error"]:
        z=z*np.exp(2j*np.pi*round(p["error"]*len(z)/(fs*1000))*np.arange(len(z))/len(z))
    return z
