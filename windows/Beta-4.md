# Vector Bench 2.0 Beta 4 • Windows x64

Extract the entire Windows ZIP into a new folder. Run VectorBench.exe. The runtime is included. Keep your existing HackRF driver and libhackrf setup for hardware use. Offline replay needs no radio.

## Replay the six-format experiment

1. Open Symbols-6.vb2.json and select lane A. In Verify (F6), click Load IQ… and select the saved Step-02, Step-05 and Step-06 CS8 files together.
2. Keep Start pair at 0, Adaptive EQ off and BER limit at 0. Select Combine 8× and click Verify all. Select QAM64 and choose Compare. Export CSV for the run.
3. Repeat at 1×, 2× and 4×. Each group of identical repeats produces one set of decisions. A zero BER limit requires zero observed errors in the scored bits. A short clean run cannot establish a zero underlying error rate.

| Format | 1× bit errors / bits | 8× bit errors / bits | Reference EVM at 1× → 8× |
|---|---:|---:|---:|
| QPSK | 0 / 24,064 | 0 / 3,008 | 9.59% → 3.34% |
| 64-QAM | 1,649 / 72,192 | 0 / 9,024 | 12.20% → 4.52% |
| 256-QAM | 8,422 / 96,256 | 61 / 12,032 | 12.30% → 4.53% |

These measurements use the original bench files, which are separate from the distribution. Raw files have no embedded project settings. Match the original seed, sample and symbol rates, offset, tuning and rolloff. Keep Step-xx-format-ratesps filenames for automatic matching. Otherwise select the corresponding TX step. Load up to 12 files of little-endian interleaved I,Q in CS8, CS16 or CF32. Start pair counts from zero.

## Capture longer runs

In Hardware (F3), choose Verify copies 32 for a fresh paired run. Keep the same TX step repeating throughout the measurement. At 8 MS/s, 32 blocks of 65,536 IQ pairs take 262.144 ms. Allow extra time for settling. The paired snapshots cover up to 12 supported steps around their midpoints on the first pass. Disk recording is optional. Use Save step IQ to preserve a snapshot.

Verify combines aligned complex symbols in non-overlapping groups of 1, 2, 4, 8, 16 or 32 before deciding symbols. It skips incomplete groups and reports TOO SHORT if none fit. Combining requires identical repeated data and trades throughput for lower error. Compare shows the synchronized single-tap baseline alongside the selected processing. Adaptive EQ uses five taps trained separately from scored symbols.

- Varying and repeatable RMS estimate how much error changes across repeats and how much persists before averaging. They cannot identify the physical cause. Finite sample correction can yield a repeatable estimate of zero.
- ADC histogram shows I and Q in 256 bins on an 8-bit equivalent scale. Rail pairs count pairs with either component at a limit. Inspect peak and RMS alongside the histogram.
- Magnitude / phase shows magnitude error relative to nominal RMS and phase error in degrees against known symbols. The envelope covers up to 32,768 scored decisions. Eyes shows the signal before combining.

## Sweep receiver gain

Open Gain-QAM64.vb2.json for the 32.768 s paired test at 915 MHz, 8 MS/s and −500 kHz offset. Verify A TX and B RX serials, shared clock and trigger wiring, and run Check clock. Start the test in the shielded bench. In Live (F4), expand Display, gain, history, spectrum and waterfall and click Sweep RX early. Allow at least 12 seconds.

Use a single steady PSK or QAM step, no delay, and matching center frequencies and sample rates. Sweep RX disables auto gain and tries up to nine settings in increasing total gain order around the initial gains. LNA spacing is 8 dB. VGA spacing is selectable at 2, 4 or 8 dB. Each trial allows at least 320 ms after application and scores three blocks at 1× with a single tap. Unlocked trials cannot win. Any rail hit or component peak at or above 88% ends the search and excludes that trial.

Apply best selects the lowest measured reference EVM for the current run. Cancel or clear Apply best to restore the starting gains while RX remains active. Export Sweep CSV before leaving Hardware/Live. These trials use separate samples from the Verify snapshot. Confirm the winner in a fresh fixed-gain capture. The sweep cannot start or extend TX. Esc stops both radios.
