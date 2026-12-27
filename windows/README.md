# Vector Bench 2.0.0 • Windows x64

See [Release notes](RELEASE.md) for installation and hardware support. The linked development guides describe features included in this release.

See [Recovery and gain guide](Beta-4.md) for IQ replay, coherent averaging, diagnostics and RX gain sweeps.

See [Acquisition diagnostics](Beta-3.1.md) for the paired order check, channel correlation and raw step export.

See [Verify and the modulation sweep](Beta-3.md) for reference-based BER, SER and EVM, eye diagrams and adaptive equalization.

See [Beta 2 measurements](Beta-2.md) for the six-format test, analyzer controls, gain objectives, log plots, TX/RX comparison and setup files.

See [Beta 1 workspace guide](Beta-1.md) for shortcuts, live panels, saved preferences and the paired bench check.

Extract the full portable ZIP to a new directory. Launch VectorBench.exe. Keep your working build available. The .NET runtime and native engine are included. Physical output uses the trusted 64-bit Radioconda HackRF library on the bench PC. No Python is required.

See Bench-check.md for the four-step paired test. Open Four-step-TX-RX.vb2.json from the extracted folder to try it. That example preselects A TX and B RX. It does not start equipment automatically.

See [Alpha 7 receiver measurements](Alpha-7.md) for the 24/24 test project, live gain controls, measurement definitions and CSV export.

## First run

The default project has CW at −500 kHz on A and FM at +500 kHz on B, each followed by idle. Both lanes use 8 MS/s and 915 MHz. Both hardware outputs start disabled. Run preview is offline. No radio starts on opening a project.

* Select a tile and use Edit step or + Add. Duplicate inserts after the selected step. Drag a tile onto another position in the same lane to reorder. Drag its right edge for coarse duration changes. Use the editor for exact milliseconds. Use ‹ and › for short steps. Insert Idle for a gap.
* Lane settings controls sample rate, LO, VGA and delay. Shift either lane later with a nonnegative delay in integer samples, ns or µs. Values round to the nearest sample, with ties rounded up. At 8 MS/s a sample takes 125 ns. The lane summary shows the applied value. Each cycle begins with the specified leading zero IQ and ends with zero padding on the shorter lane. Preview and dual TX share a common cycle length. In single TX and mixed modes only the transmitting lane determines TX duration, including its own delay and explicit Idle steps. Up to 256 steps per lane. Step boundaries use rounded cumulative durations.
* TX default preselects transmitter roles. Check the final roles in Hardware. Mute IQ keeps it in the sequence with zero IQ. During TX the separate live mute controls temporarily change mute state for that run. They take effect after queued samples. Mute and Idle can leak LO. Use STOP to end TX.
* Open and Save as use .vb2.json files. These store both timelines, modulation parameters, rates, delays, frequencies, VGA, serial assignments, enable/mute states, sync and timer settings. No driver path or RF amp enable is saved. Apply in Hardware commits hardware settings before saving. Scan again after loading. Matching serials are selected automatically. Check assignments before starting. Use Save as before opening another project or closing.

## Analyzer

Select a step to inspect the two waveform tables at that step's start. Run preview follows the timeline at desktop refresh speed and can skip very short events. Teal is A, amber is B. RF spectrum uses programmed LO frequencies. Baseband references both lanes to zero. Traces are separate normalized predictions before quantization and gain. They are not a coherent sum or a receiver capture. Bandwidth uses the central 99% of integrated FFT power per lane. Levels use a Hann window and dBFS per bin.

Time IQ displays the first 64 µs of each active periodic table, I solid and Q dotted. The display is a table inspection, not a continuous record across step boundaries. Scroll over the graph to zoom. Select a measurement lane and left/right click for cursor 1/2. X values use pointer positions. Amplitude uses the nearest time sample magnitude or the strongest FFT bin within about half a display pixel of the cursor. Delta is cursor 2 minus cursor 1. Reset zoom clears cursors.

## Hardware

1. Set lane rates, frequency and gain. Open Hardware and choose roles. Scan for HackRF Ones. If necessary select hackrf-0.dll in the original Radioconda Library/bin folder. Keep USB dependencies there. Restart to change a loaded DLL.
2. Software start is sequential. Hardware sync requires equal rates and two radios. Assign A as CLKOUT and P28 pin 15 source. Assign B as CLKIN and P28 pin 16 follower. Check clock temporarily enables A CLKOUT and queries B for a reference without TX. Firmware API 1.06 or later is required on B. See the [hardware trigger guide](https://hackrf.readthedocs.io/en/latest/hardware_triggering.html).
3. Transmission requires explicit confirmation. Verify the setup, connections and levels. Hardware sync checks for clock presence before arming B and starting A. Counters measure samples queued to the driver. Clock status is a startup check. The app cannot verify the trigger edge, relative RF timing or phase, or detect later reference loss. Use an independent measurement for those.
4. Zero passes repeats until the TX limit or Stop. Zero TX limit disables the timer. Timing starts after the driver start calls. STOP ALL, Esc and closing the dialog request cancellation. A software stop cannot guarantee shutdown if a device or driver hangs. Verify output independently.

## Waveforms and build

32 choices including Idle. RRC-shaped OOK, 4-ASK, BPSK, DBPSK, QPSK, DQPSK, 8/16/32-PSK and 16/64/256/1024-QAM. Continuous-phase 2/4/8-FSK and MSK. CW, AM, FM, PM, DSB-SC, USB, LSB and chirp. Digital symbols are seeded test data. FSK uses peak deviation to the outer tones and an even symbol count. MSK uses one quarter of the realized symbol rate as deviation. Legacy periodic tables contain 65,536 samples and restart at each step. Rates, tones and offsets snap to the table grid. High-order QAM is subject to 8-bit device quantization. Alpha 5 adds GMSK, OFDM with QPSK or 16-QAM, Pulse, Multitone and IQ_File. Other SDR models remain outside this build.

Build with Visual Studio 2026 C++ and .NET desktop workloads. Run Build.ps1, then Tests/Run.ps1 for mock hardware tests. Publish with dotnet publish Bench/Bench.csproj -c Release -r win-x64 --self-contained true -o bin/portable. The driver is separate.

## Included delay demo

Open Delay-demo.vb2.json. The first CW bursts use ±500 kHz. B starts 25 ms after A (200,000 samples at 8 MS/s). A uses four steps and B uses three. A receives 25 ms of trailing zero IQ. A pass takes 2.025 s. Five passes take 10.125 s. Both TX lanes are disabled and no serials are assigned. To reproduce the original simultaneous-start test, set B delay to zero.


## Alpha 5 quick tour

Open Analyzer-demo.vb2.json. Use Run preview to inspect four step pairs. B1 shows QPSK with noise and imbalance. Select B1, press Ctrl+E, select Constellation, select QPSK symbols at 250 kBd and rolloff 0.35 and click Measure. Select B3 for a swept CW waterfall. Both radio outputs are disabled. Alpha 4 and 5 projects load into version 6. Save under a new name to keep older copies usable.

### Generation

* Edit step selects modulation. GMSK accepts Gaussian bandwidth-time product and symbol rate. OFDM uses random uncoded QPSK or 16-QAM on evenly split positive and negative carriers, omits DC and prepends a cyclic prefix. Choose FFT size, carriers and prefix. These are test signals without protocol framing.
* Pulse uses period, total width including both edges, rise and fall in µs. Period rounds to whole samples. Multitone takes 1–64 semicolon-separated rows of offset in kHz, relative amplitude and phase in degrees. Use a decimal point. Example `-250 1 0; 150 0.5 90`.
* Sweeps & impairments applies per step. Start/end amplitude are linear weights. Start/end frequency shifts in Hz add to the step offset. Drift adds Hz/s. The sweep lasts one generated buffer and repeats with it. Use the displayed pair count divided by sample rate for buffer duration. Use multiple steps for slower changes.
* AWGN takes a positive SNR in dB with 0 disabling noise. Q gain and quadrature errors model imbalance. Phase noise uses independent Gaussian phase jitter in RMS degrees. DC components are relative to the clean unit peak. Seed controls repeatability. Peak normalization follows processing. Idle stays zero. The entire noise realization also repeats. Check simulated spectra for images, aliasing and wrap discontinuities.
* IQ_File accepts raw little-endian signed CS8, signed CS16 or float CF32 interleaved I then Q. No header or resampling. Set the lane rate to match the file. Up to 1,048,576 pairs per step. Samples embed in the project, repeat to fill dwell and scale to digital peak. Peak normalization can change absolute file levels. Keep projects below 64 MiB.
* Ctrl+C / V copies the selected step and inserts it after the destination. Ctrl+Z / Y undo and redo up to 32 project changes. Ctrl+P opens factory presets and custom .vbpreset files. Ctrl+O / S opens or saves projects. Units affect step offset and dwell entry. Captures, driver paths and RF amp state are outside project history.

### Capture

Ctrl+R opens Hardware with B RX preselected. Use Hardware in the main toolbar for your saved roles. Choose single TX or RX on A or B, dual TX, dual RX, A TX with B RX or A RX with B TX. Scan, check serial numbers, and set RX LNA (0–40 dB in steps of 8) and VGA (0–62 dB in steps of 2). Receivers keep the RF amp and antenna power off. A mixed role uses only the TX lane timeline. Software start requests RX before TX in mixed operation. For hardware sync, B always arms first regardless of roles.

* Use Match TX passes for a complete sequence capture. Set a positive pass count. This bypasses the TX time limit and requests the matching RX sample count. Use hardware sync for a shared start. Independent timing is the default. A finite TX stops at the first pass-count or timer limit. RX length in seconds can include decimals. Zero removes each respective limit. Stop TX and Stop RX affect only their respective directions. One direction can remain active after the other stops. STOP ALL or Esc requests both stops.
* Live plots show the selected RX lane, using snapshots up to about six times per second. The waterfall uses the most recent 512-point Hann FFT per update. The scatter panel uses the latest IQ samples. Short events can fall between snapshots. TX step and progress are wall-clock estimates. Throughput is measured from host IQ pairs, excludes USB protocol overhead and may show initial TX prefill. Firmware shortfalls are event counts when supported. Host loss measures receive queue overflow. These indicators cannot certify lossless USB transport.
* Each receiver retains up to the most recent 16,777,216 IQ pairs in memory, about 2.097 s at 8 MS/s. Analyze A and Analyze B open the corresponding retained excerpt after streaming. Recording pauses are not supported. Use Record CS8 and Folder before starting for full raw signed 8-bit IQ files. Each RX creates a separate file with lane, center frequency and rate in its name. Check available disk space. Each 8 MS/s receiver produces 16 MB/s or 57.6 GB/hour. A full queue, failed write or stalled stream ends the session with an error. Check any partial files. Record enable, paths and RF amp state are never restored from project files.

Protect the receiver. Do not directly connect TX and RX antenna ports. See the manufacturer's [HackRF One input limits](https://hackrf.readthedocs.io/en/stable/hackrf_one.html) and [libhackrf API](https://github.com/greatscottgadgets/hackrf/blob/v2024.02.1/host/libhackrf/src/hackrf.h).

### Measurements and export

Ctrl+E opens Analyze / export. Choose the selected step's generated table or last RX buffer. Use Measure after editing fields. Matching LO and sample rate allow an amber generated spectrum behind the teal RX spectrum. The overlay compares amplitudes in digital full scale without calibration, time alignment or phase correction.

* Spectrum marks up to five local peaks. Channel power integrates rectangular FFT bins inside the center offset and width specified in kHz. OBW covers 99% of frame power. The mask is a piecewise linear maximum envelope in dBFS per Hann bin. Enter increasing baseband kHz and limit pairs separated by semicolons, for example `-500 -40; -250 0; 250 0; 500 -40`. The outer values extend to both edges. Pass/fail applies to the current 65,536-sample frame with wrap, not a regulatory measurement.
* Waterfall uses 224 evenly spaced 1024-point Hann FFTs over the full buffer. It can miss brief events. Constellation supports raw or scaled IQ at the selected stride, plus QPSK symbols with estimated timing and phase.
* Export IQ saves the complete selected table or retained RX excerpt in .cf32, .cs16 or .cs8. Supply the sample rate and tuning separately. Insert RX excerpt adds up to 1,048,576 pairs from the chosen start to a matching-rate lane at 0.25 FS. It does not start playback.




## Alpha 6.1 • QPSK display check

Open QPSK-check.vb2.json. Select Hardware, scan and confirm A TX + B RX serial assignments. Keep Hardware sync on with the existing A to B wiring and use Follow TX. Five two-second passes give ten seconds of QPSK at −500 kHz relative to 915 MHz. No gain change is required to use the display controls.

Follow TX uses the programmed TX offset and both LO frequencies to center the scatter view, estimated step timing and automatic display scaling. For QPSK it uses the programmed symbol rate and root raised cosine rolloff for a matched filter followed by sample timing and common phase estimation. The phase has a 90-degree ambiguity. This is a visual check, with no continuous carrier recovery or lock detection. With other waveforms, insufficient symbols, or no active paired TX, the view can show scaled IQ instead. Auto IQ skips TX tracking. Raw ±1 FS keeps the original fixed scale. Display gain also magnifies noise. None of these choices change gains, transmitted IQ or recorded bytes.

For a closer look, use Analyze B after capture. Choose Constellation and QPSK symbols. Use center −500 kHz, 250 kBd and rolloff 0.35. Click Measure. Stride is ignored in symbol mode. The original four-step project only has QPSK between seconds 1 and 2. At 8 MS/s, the final rolling capture from that test retains only the end of that step.
