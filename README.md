# Vector Bench 2.0.0

Windows x64 waveform generation, synchronized HackRF One sequencing, IQ analysis and reference-based verification.

**[Download the portable Windows app](https://github.com/SlamdaddyMcNasty/VectorBench/releases/download/v2.0.0/VectorBench-2.0.0-win-x64.zip)** · [Release notes](windows/RELEASE.md) · [User guide](windows/README.md)

Extract the entire archive and run VectorBench.exe. Offline preview and file analysis work without a radio. For hardware operation supply a compatible 64-bit libhackrf and USB driver. The 2.0 application supports HackRF One.

### Build from source

Open [windows/VectorBench.slnx](windows/VectorBench.slnx) with Visual Studio 2026, C++ desktop tools (v145 and Windows SDK) and .NET 10 desktop development. From the repository root run the following in PowerShell.

~~~powershell
./windows/Build.ps1
./windows/Tests/Run.ps1
~~~

The build runs offline engine and UI checks. The second command exercises a mock HackRF driver.

---

## Legacy Vector Bench 1.4

The following instructions apply only to the earlier Python implementation in the repository root.

Vector Bench 1.4 generates modulated IQ, previews time and frequency plots, and plays waveform sequences. Start in simulation mode to explore the controls without transmitting.

## Quick start

Use Python 3.10 or newer with Tk. From the project directory, run

```shell
python -m pip install -r requirements.txt
python studio.py
```

Choose **Simulate** for offline playback. Press **F1** for the modulation library or **F4** for calculated measurements.

- [Version 1.4 features and shortcuts](WhatsNew.md)
- [Waveform and sequence guide](ReleaseGuide.md)
- [Windows HackRF setup](START%20HERE.txt)
- [MIT license](LICENSE)

## Development

Run `python -m unittest -v` in a graphical desktop session. Hardware access is mocked in the tests. To build the Windows application, install PyInstaller and run `python -m PyInstaller VectorBench.spec`. For the installer, run `./Build-Windows.ps1` in PowerShell with the .NET Framework 4.x compiler installed. The standalone build excludes optional Pluto dependencies. Use the source edition for Pluto hardware.

## Operating notes

The plots show generated samples before hardware filtering and quantization. The FFT uses a Hann window with coherent gain correction and displays peak bins per pixel. RMS is relative to a unit complex sinusoid. Digital peak sets the largest complex magnitude. These readings do not measure RF power.

## Preview controls

- Scroll over the spectrum to zoom around the pointer. Fit frames the 99% occupied bandwidth. Reset restores both plots and clears markers. The time plot has independent wheel zoom.
- Absolute adds the configured radio center to each FFT frequency. Clear it for baseband. Red Pitaya direct RF uses a positive-frequency axis with no LO.
- Click twice within the same plot to place A and B, then drag either marker. Right-click clears both. Frequency markers pick the strongest bin near the pointer and report dBFS per bin, absolute frequency separation and B minus A level. Time markers read normalized samples and time separation.
- Constellation replaces the time plot. ASK, PSK and QAM use matched filtering and symbol timing. OFDM shows active subcarriers after prefix removal. Other signals show IQ samples. All points are frequency corrected for the programmed offset and peak normalized. Red Pitaya uses the complex waveform before real projection.
- The shaded 99% OBW spans whole FFT bins from the 0.5% to the 99.5% cumulative power points of the unwindowed periodic buffer. A single tone reads one bin. The displayed spectrum defaults to a Hann window. Direct RF uses one-sided power. Measurements describe the current generated draft before DAC quantization, gain and analog filtering. They do not measure hardware output or the combined sequence.

## Hardware setup

- **HackRF One** requires [HackRF host tools](https://hackrf.readthedocs.io/en/stable/installing_hackrf_software.html) including hackrf_transfer on PATH and a working USB driver. Check hackrf_info first. The app streams signed 8-bit interleaved IQ through a local binary named pipe on Windows (stdin on other systems), with antenna port power disabled. RF amplifier defaults off. Stop playback before changing it. Its setting applies to the whole sequence and appears in the TX confirmation. The app uses 8–20 MS/s per the [sampling guidance](https://hackrf.readthedocs.io/en/stable/sampling_rate.html). USB throughput can limit playback.
- **Red Pitaya** requires the board's [SCPI server](https://redpitaya.readthedocs.io/en/latest/appsFeatures/introAcqGen.html) on TCP 5000. Replace rp.local with the board IP or hostname. The app resets both outputs at start and stop. It uploads a 16,384-point table to each selected channel. Sample rate sets the effective table playback rate via repetition frequency Fs/16384. The DAC clock remains fixed. The profile assumes standard ±1 V outputs and limits estimated signal edges to 50 MHz. Verify amplitude under your actual load. Use CP 0 for OFDM.
- **Pluto+** assumes the [OpenSourceSDRLab Pluto+](https://blog.opensourcesdrlab.com/archives/pluto-plus-sdr-user-manual). Install [libiio](https://github.com/analogdevicesinc/libiio/releases) compatible with [pyadi-iio](https://analogdevicesinc.github.io/pyadi-iio/), then run `python -m pip install pyadi-iio`. Use an IIO URI such as ip:192.168.2.1. Verify the board with iio_info -u ip:192.168.2.1. TX1 uses cyclic playback. The conservative AD9363 profile uses 325–3800 MHz and 2.1–20 MS/s. Only select the expanded profile if your board and firmware support it. It allows 70–6000 MHz and 2.1–61.44 MS/s with up to 56 MHz nominal bandwidth. The app does not modify firmware or detect capabilities.

## Red Pitaya routing

Choose OUT1 (default), OUT2 or Both. The selected outputs play the real signal I cos(2?ft) ? Q sin(2?ft). Both uses identical tables and a shared trigger. The unused output is disabled. Starting or stopping interrupts any other generator waveform on this board.

Carrier defaults to 2 MHz at 8 MS/s and rounds to a whole number of cycles per table. The time display shows the real output and the two-sided spectrum includes its negative-frequency mirror. CF32 export retains the complex carrier-shifted waveform. Its real component is the output table.

Split I/Q is for an external quadrature modulator. OUT1 carries I and OUT2 carries Q. The carrier field changes to baseband offset and the preview shows both components.

## Sequence playback

Select **Sequence**, set up a waveform on the left, enter its dwell in seconds and choose **Add step**. Repeat for each segment. For example, add 2 seconds of FM, 1 second of QPSK and 3 seconds of chirp. **TX Loop** repeats those six seconds of programmed dwell up to the configured timeout.

The colored strip shows relative durations. Select a block or list entry to recall its settings and preview. Change settings and press **Update** to replace the selected step. Arrows move it in the list. **Remove** deletes it. Edits stay in the draft until added or updated. Export writes only the current draft's CF32 waveform.

Each step captures modulation parameters, digital peak, frequency offset or Red Pitaya carrier, and dwell (0.01–86400 seconds). Device, routing, address, sample rate, gain and SDR center frequency are shared. Each device profile and Red Pitaya route has a separate list saved on normal exit. All steps are regenerated and validated before starting.

HackRF uses a single stream with dwell rounded to whole samples. Buffering can delay the displayed transition relative to the connector. Red Pitaya and Pluto use host-timed playback and reload the generator between steps. Expect gaps and extra time per cycle, particularly for short steps. The displayed total excludes reload time. Waveform phase restarts at each step and abrupt transitions can produce spectral splatter.

## Bench operation

Use an authorized, terminated setup. Start TX requires confirmation. Stop before editing settings. Verify output independently, especially after a disconnect or crash. SCPI commands are sent without readback. A running transfer does not confirm RF output. Hardware and firmware compatibility have not been bench-tested.

Playback follows the cycle count and timeout. The seed controls simulated data. Single-carrier ASK, PSK and QAM use root-raised-cosine shaping. FSK deviation is the outer tone distance. USB and LSB use a single test tone. OFDM uses generated symbols without pilots or framing. These are generic test signals. Frequencies and rates may round to loop bins. Bandwidth estimates are approximate and do not enforce spectral masks or local band allocations.

Run `python -m unittest -v` for offline checks with mocked hardware.
