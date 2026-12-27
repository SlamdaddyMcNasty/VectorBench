# Vector Bench 2.0 Beta 3.1 | Acquisition diagnostics

Extract the entire package to a fresh directory. Keep your existing Beta 3 folder. If you have a failed sweep open in Beta 3, export its CSV before closing. Its in-memory windows cannot be transferred into this build.

## Repeat the order check

Open BPSK-order-check.vb2.json in Sequence. Verify the existing paired radio assignments, clock, gain settings and one matched pass. The project defaults to RX LNA and VGA of 24 dB each. Keep settings consistent with the previous capture. After the 12-second run, open Verify with Adaptive EQ off. Select each step and export CSV. If a row reports NO LOCK, select the row and use Save step IQ before starting another run. The file contains the unmodified signed interleaved 8-bit samples, up to 1 MiB per step.

## Interpret the measurements

- Wide is the full-band correlation that Beta 3 used for acquisition.
- Channel is measured after isolating the selected signal in a temporary IQ buffer. Its passband uses the actual rounded offset and symbol rate, raised-cosine bandwidth and three extra FFT bins on each side. The carrier refinement between repeated blocks also uses that band.
- The channel correlation must reach 0.35. Each block still requires pilot correlation of at least 0.65. The receiver uses the original IQ for matched filtering and symbol decisions. The Analysis comparison remains full-band.
- Low Wide and strong Channel in the same capture show a full-band acquisition limitation. They do not identify a specific source of energy outside the channel. If both are low, inspect signal level, offset and the transmitted reference. A row without lock has no BER estimate.
- Export CSV includes the correlations for locked steps and the reason for any acquisition failure in the diagnostic column.

Offline regression tests include noisy PSK and QAM, a wrong seed, noise alone and off-center BPSK/QPSK with an injected DC term giving full-band correlation near 0.269. Physical bench performance requires a fresh test.
