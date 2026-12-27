# Vector Bench 2.0 Beta 1 | Windows x64

Extract the complete portable ZIP into its own folder and run VectorBench.exe. Keep Alpha 7 available for comparison. The app includes its runtime. Use the existing x64 HackRF DLL and USB drivers on the bench. Opening a project, scanning and restoring the workspace never start transmission.

## Finding your controls

| Key | Workspace | Purpose |
| --- | --- | --- |
| F1 | Waveform | Inspect and edit the selected step with more room for its preview. |
| F2 | Sequence | Edit both lanes and preview the timeline offline. Hardware playback uses the complete sequence for each active transmitter. |
| F3 | Hardware | Choose roles and serials, check the clock, set limits and start a session. |
| F4 | Live | Use the whole workspace for the running session. This replaces Expand plots. |
| F5 | Analysis | Inspect a capture or generated data and export measurements. |

Hardware and Live share one session. While streaming, editing and offline analysis are locked. Use STOP ALL or Esc in the main workspace or a detached plot to request cancellation. Wait for the driver to finish. Check the status strip for any shutdown error. Stop TX and Stop RX control the two directions separately.

## Live plots

Drag dividers to resize the panels. Double-click a title or use the square to maximize and restore it. Use ↗ to detach a plot, then move it to another display. Closing it returns it to the workspace. Swap exchanges the two sides. Dock all brings panels back and Reset layout restores the default arrangement. Expand **Display, live gain and history** below the plots for averaging, persistence, DC removal, gain, SNR and CSV tools.

## Editing and persistence

Focus a numeric editor and use the wheel or arrow keys. Shift increases the step and Ctrl provides fine steps for fractional values. FFT and sweep counts use powers of two. Hover over an info icon or a numeric field to see guidance. Teal indicates a valid numeric entry, amber indicates an unlimited timer or pass count, and red flags an invalid entry. Applying the edit checks related settings together.

Use **Apply** in Hardware before leaving setup to commit edits without starting a run. Save the project separately with Ctrl+S. Scan again after loading and verify the serials. Project assignments take precedence over the last used serials. The TX RF amplifier must be explicitly enabled again for a new run.

On clean exit, the app saves the last page, theme, window size, units, panel proportions, sidebar widths and remembered serials under %LOCALAPPDATA%\VectorBench\workspace.json. Detached plots return docked. To restore defaults, close Vector Bench and rename workspace.json. Project files are separate.

## Paired bench check

1. Open QPSK-24-24.vb2.json in Sequence. Check the generated spectrum and confirm the −500 kHz offset.
2. In Hardware, scan, verify A TX and B RX by serial, and check the shared clock with your existing trigger wiring. Confirm the gain settings and keep the TX RF amplifier off.
3. For a bounded test, set 10 passes and select Match TX passes. Leave Record CS8 off for a rolling capture. Review the start confirmation before running.
4. Switch to Live, choose Follow TX and check for four clusters. Try detaching the constellation and restoring it. Check firmware shortfalls, host loss and ADC rail hits. Compare EVM under the same gain and display settings.
5. Verify the session ends, then use Analyze B. Check the four-step project separately using Bench-check.md.

The Alpha 7 notes describe the existing receiver metrics. Older references to Hardware control and Expand plots correspond to F3 and F4. This beta targets HackRF One. Physical timing, signal quality and mixed-DPI monitor behavior need verification on your bench.
