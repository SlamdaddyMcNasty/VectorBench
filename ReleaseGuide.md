# Vector Bench 1.4 | Windows x64

See WhatsNew.md for field help, calculations and panel controls.

## Start here

Stop any current output and close the previous app. Run VectorBench-1.4-Setup.exe to install under your user account, or run VectorBench.exe directly. Both files are unsigned. The installer adds a Start menu shortcut under your account and requires no changes to the radio drivers. To uninstall, remove the shortcut and the VectorBench folder under %LOCALAPPDATA%\Programs. Settings are separate.

Keep your existing HackRF utilities and USB driver. Check **Hardware → Diagnostics** for the tool paths, serial, firmware and hardware revision. At startup the app runs hackrf_info, which may briefly open the radio. If the tools are missing, choose **Hardware → Select HackRF tools folder** and point it to the folder containing hackrf_info.exe and hackrf_transfer.exe, typically %USERPROFILE%\radioconda\Library\bin. Connect one HackRF at a time. Automatic detection covers HackRF. Red Pitaya uses your specified SCPI host. Pluto hardware playback still requires the Python source edition with pyadi-iio and libiio installed.

For the source edition, extract the entire source ZIP and run Setup HackRF.cmd in the radioconda Prompt. The additional package for PNG export and waterfall rendering is Pillow. Run python studio.py. Run python -m unittest -v for offline tests.

## Try a sequence offline

1. Select Sequence. Add a QPSK step, a Pulse step and a Multitone step.
2. Drag a block or list item to reorder. Select a row and use Gap to add seconds of silence after it. On/off skips a step and its gap. Disabled blocks stay visible in gray.
3. Under Playback set cycles to 1 for single-shot, 2 or higher for finite repeats, or 0 to loop. The duration field applies to the Waveform tab. The separate output timeout defaults to 60 seconds. Enter 0 to disable it.
4. Click Simulate. The timer, white playhead and selected preview follow the programmed timing without starting a transmitter. Stop or Escape ends playback. Very short steps can pass between display refreshes.
5. Open Display → Waterfall on the Sequence tab to see the programmed cycle, sampled at 512 time positions from top to bottom. A very short step may fall between rows. On the Waveform tab it shows a single waveform buffer.
6. Use File → Save sequence for a JSON project including all device tracks. Save preset stores the current draft and settings without tracks. External IQ and payload files are referenced by path. Keep those files accessible. Load only trusted settings. Closing normally preserves the last workspace in %LOCALAPPDATA%\VectorBench\session.json. RF amp selection resets to off.

## Signal controls

**Signal** opens the options for the draft. Update a captured step to apply changes. Options persist until changed or reset. Digital modes accept seeded random symbols, ASCII, hex bytes, binary files and PRBS7. Data repeats or truncates to fill the buffer. Bits are read MSB first. QAM draws the I block then the Q block. These are test vectors without packet framing.

**Pulse** sets period and width in microseconds. Set duty cycle converts percent to width. Rise and fall are part of the pulse width and can be zero. The actual period snaps to an integer number of pulses per loop.

**Multitone** accepts semicolon-separated rows with frequency in kHz relative to the offset, relative amplitude and phase in degrees. For example, enter -200,1,0;0,0.5,90;200,1,0.

**Signal → Import IQ file** reads headerless CF32, CS16 or CS8 interleaved I then Q. Multibyte values are little-endian. Supply the original sample rate yourself. Digital peak renormalizes the result. Use 32 to 4,194,304 pairs, or exactly 16,384 for Red Pitaya. Large files and sequences use additional memory.

Impairments include additive white Gaussian noise (0 disables the SNR control), frequency error in Hz rounded to the loop grid, independent Gaussian phase jitter, Q gain error, quadrature skew and I/Q DC bias before peak normalization. The noise pattern repeats with the buffer. The phase control is a simple jitter model.

## Measurement and output

Use Display to open independent resizable snapshots for time, spectrum, constellation, waterfall and eye. The eye plot shows two periods of the I waveform at the generated symbol rate. PNG saves the plotted area. FFT size, window, linear power averaging, peak hold and axis units are under Display. Peak hold persists across compatible previews until you reapply display settings. The 99% OBW always uses the complete periodic signal. Peak, RMS, PAPR and the strongest spectral bin describe generated samples. Cursor readings use MHz and microseconds.

The playhead estimates programmed time from the host clock. Device startup, buffers, and reloads can shift actual output. The Windows HackRF MB/s counter measures bytes accepted by the local transfer pipe, not confirmed USB delivery. An IQ gap sends zero samples on HackRF and does not eliminate analog LO leakage. The other profiles stop output between steps. A software timeout requests Stop and cannot guarantee shutdown if hardware or the process hangs. Verify cessation independently.
