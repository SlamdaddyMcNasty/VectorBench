from guidance import HELP
from signals import fields

REFERENCE={
"CW":("Continuous wave","x(t) = 1","A steady phasor makes a single line at the offset. Useful for calibration. It carries no data."),
"Pulse":("Pulse train","duty = width / period","A repeated gate produces a comb of lines spaced by the repetition rate. Good for transient tests. Fast edges spread power widely."),
"Multitone":("Multitone sum","Σ Aₖ exp(j(2πfₖt + φₖ))","Individual lines probe gain flatness. Their peaks can add and exhaust headroom."),
"Dual-tone":("Two-tone test","exp(−jπΔft) + r exp(jπΔft)","Two lines symmetrically spaced around the offset let you spot intermodulation products. Equal tones have a variable envelope."),
"Chirp":("Linear frequency sweep","f(t) = f₀ + kt","A rotating phasor sweeps a band. Useful for response testing. Sweep resets create sidelobes."),
"AM":("Amplitude modulation","1 + m sin(2πft)","A carrier and two sidebands support simple envelope detection. Keeping the carrier costs power."),
"DSB-SC":("Double sideband, suppressed carrier","sin(2πft)","A real sinusoid creates two equal sidebands and no intentional carrier. Saves carrier power but needs coherent detection."),
"USB":("Upper sideband","exp(j2πft)","A single positive-frequency test tone illustrates one-sided transmission. Saves bandwidth and requires accurate tuning."),
"LSB":("Lower sideband","exp(−j2πft)","A negative-frequency test tone tests sideband orientation. Saves bandwidth and requires accurate tuning."),
"FM":("Frequency modulation","exp(j Δf/f sin(2πft))","Instantaneous frequency varies. A constant envelope is useful for analog links, with bandwidth increasing with deviation."),
"PM":("Phase modulation","exp(j β sin(2πft))","Phase follows the test tone. The envelope is constant but higher modulation indices create more sidebands."),
"OOK":("On-off keying","aₖ ∈ {0, 1}","Two real-axis levels switch the carrier. Simple for telemetry but sensitive to amplitude variation."),
"4-ASK":("Four-level amplitude shift keying","aₖ ∈ {0, 1, 2, 3}","Four points on the real axis send two bits per symbol. More efficient than binary amplitudes but needs amplitude accuracy."),
"MSK":("Minimum shift keying","Δf = Rₛ / 4","Continuous phase and two frequency states give a constant-envelope link. Detection must account for phase history."),
"GMSK":("Gaussian minimum shift keying","Δf = Rₛ / 4, Gaussian smoothing","A Gaussian filter narrows the MSK spectrum for mobile links. Smaller BT increases intersymbol memory."),
"IQ file":("In-phase and quadrature sample playback","x[n] = I[n] + jQ[n]","Replay recorded samples at their original rate. Spectrum and symbol geometry depend on the file. A discontinuous loop creates extra lines.")}
def reference(m):
    if m in REFERENCE:
        title,formula,text=REFERENCE[m]
    elif m.startswith("OFDM"):
        title="Orthogonal frequency division multiplexing • "+("quadrature phase shift keying" if "QPSK" in m else "16-state quadrature amplitude modulation")
        formula="x[n] = IFFT(X[k]), spacing = Fs / N"
        text="Overlapping orthogonal subcarriers form a broad band with four or sixteen points per carrier. Useful in multipath channels, with high peak power and sensitivity to frequency error."
    elif "QAM" in m:
        k=int(m.split("-")[0])
        title=f"{k}-state quadrature amplitude modulation"
        formula="aₖ = Iₖ + jQₖ"
        text=f"A square grid with {k} points carries {k.bit_length()-1} bits per symbol for high-rate links. Larger grids need better signal-to-noise ratio."
    elif "FSK" in m:
        title=m.split("-")[0]+"-level frequency shift keying"
        formula="phase[n] = phase[n−1] + 2π fₖ / Fs"
        text="Discrete frequency states create a rotating phasor with a constant envelope. Simple telemetry receivers can detect frequency, but wider spacing occupies more bandwidth."
    else:
        k=2 if "BPSK" in m else 4 if "QPSK" in m else int(m.split("-")[0])
        title=("Differential " if m.startswith("D") else "")+{2:"binary",4:"quadrature"}.get(k,str(k)+"-state")+" phase shift keying"
        formula="aₖ = exp(j 2π k / M), up to rotation"
        text=f"{k} phases around a circle carry {k.bit_length()-1} bits per symbol. Efficient for digital links. Closer phases are more sensitive to phase errors."
        if m.startswith("D"):
            text+=" Phase differences encode data so an unknown fixed phase cancels."
    if "roll" in fields.get(m,{}):
        text+=" Root raised cosine shaping limits theoretical bandwidth to Rₛ(1 + α)."
    return title.capitalize()+"\n\n"+formula+"\n\n"+text+"\n\n"+"\n\n".join(HELP[k] for k in fields.get(m,{}))

