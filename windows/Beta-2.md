# Vector Bench 2.0 Beta 2 | Measurement guide

Use a separate directory for this beta. Extract the complete ZIP and launch VectorBench.exe. Use the existing x64 HackRF driver installation. No radio starts automatically. Beta 1 project files remain supported. See Beta-1.md for the workspace shortcuts.

## Check the six constellations

1. In Sequence, open Symbols-6.vb2.json. This is a single 18-second pass with three seconds each of BPSK, QPSK, PSK8, QAM16, QAM64 and QAM256. Each step uses 250 kBd, a −500 kHz offset and 0.35 root raised cosine rolloff.
2. In Hardware, scan and verify A TX and B RX by serial. The preset assumes your shared clock and trigger, 915 MHz tuning, 8 MS/s, TX gain 15 dB and RX LNA/VGA 24/24 dB. Use Check clock. Confirm the setup and leave the RF amplifier off.
3. Start and switch to Live. Select Follow TX. Use persistence 1 first. At a step boundary a frame can contain two waveforms. Follow TX estimates the active step. Its indication is not a timing measurement.
4. Expand **Display, gain, history, spectrum and waterfall**. Scroll within this section to reach the spectrum controls. Compare the constellation against the ideal points. Check ADC peak and rail hits alongside EVM, MER, shortfalls and host loss.
5. For a longer test with a fixed reference, open QPSK-24-24.vb2.json. Set 15 passes with Match TX passes for a 30-second run.

## Measurement controls

- **RBW** selects a 512 to 8,192 point Hann FFT. The displayed resolution is the equivalent noise bandwidth, 1.5 times the sample rate divided by FFT length. At 8 MS/s the 8,192 point setting gives about 1,465 Hz. A short initial buffer can use a smaller FFT.
- **VBW** applies a one-pole filter to linear power using elapsed time between display updates. Its response depends on the display cadence. Set Average to 1 to isolate VBW. Peak hold uses unfiltered bin power.
- **Peak A** positions A at the strongest averaged bin. Left and right clicks on the live spectrum place A and B. The readout gives absolute RF frequencies, bin levels and B minus A. The spectrum compresses bins by peak for display. A click selects the strongest bin in that displayed column.
- **Waterfall** provides four palettes, two dBFS limits shared with the spectrum and 56 to 448 rows. Pause freezes only the waterfall. Display setting changes can clear history. Neither pause nor display correction affects recording.
- **History / CSV** plots the last 500 logged observations by lane and metric. The selected interval is a minimum between entries for each viewed lane. One frame is one display update. Export includes up to 100,000 retained rows across runs, with UTC timestamps and modulation. Blank measurements are unavailable. Save before exiting.
- **Auto gain** starts off. ADC level targets input headroom. Min EVM and Max SNR try adjacent receive gains using groups of four measured frames and a 0.2 dB improvement threshold. These objectives need a valid symbol estimate or SNR band respectively. Use a steady signal. The search stops after two failed trials. Toggle Auto gain to restart. Manual changes disable auto. Check clipping independently. High input peaks and rail hits take priority.

## Reading EVM

Follow TX supplies center, symbol rate and rolloff for the six supported formats. Analysis also lets you select a symbol format manually. The receiver mixes down, applies a matched filter, searches sample timing and fits a common complex gain per frame. It expects a small residual carrier offset. Decisions are made against the nearest constellation point. Phase orientation has the symmetry ambiguity of the selected constellation. Dense QAM can show low decision error even when decoded symbols are wrong. These estimates do not establish bit error rate or instrument calibration.

## Compare a capture against generated IQ

1. Start with the single-step QPSK project. After the run, select Analyze B or open Analysis and select Last capture. The currently selected waveform step supplies the reference. For the six-step project, first select A6 in Sequence, then open Analysis and choose Last capture. The rolling buffer contains the end of the run.
2. Choose TX / RX compare. Use the same LO and sample rate. Choose a start sample that leaves 65,536 contiguous IQ pairs within one step. Press Measure. Remove DC affects the analysis copy.
3. Amber shows aligned TX, teal shows corrected RX and coral shows the difference. The plot shows the first 1,024 in-phase samples. All metrics use the full complex frame.

The fit uses integer circular correlation against one 65,536-pair waveform period, phase slope across 2,048-sample blocks, then complex gain correction. Positive lag means RX is delayed within that period. Phase is relative to the aligned reference at the frame start. Frequency is residual RX minus TX in Hz. The normalized correlation is measured after correction. Residual RMS includes noise, distortion and any remaining timing or carrier error. RX / TX is a digital amplitude ratio. These estimates cannot establish absolute propagation delay or RF power. Use a shared clock and a data-bearing signal. Large frequency errors may prevent acquisition. A correlation below 0.35 is flagged as weak. Tones and short repeated patterns can produce ambiguous results.

## Save a workspace

Click Apply in Hardware to commit routing and timing. In Waveform or Sequence, Save setup writes a .vbw file with the project, assigned serials, selected step and preview, theme, dock proportions, units and analyzer settings. Load setup restores them. The file can include embedded IQ and serial numbers. Keep it private when appropriate. Scan and verify serials again. Live auto gain enable, RF amplifier enable, recording paths, captures, measurement history, paused waterfall and detached window positions are excluded. Save as continues to write a portable .vb2.json project.
