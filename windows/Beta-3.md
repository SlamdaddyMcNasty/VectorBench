# Vector Bench 2.0 Beta 3 | Digital modulation verification

Extract the whole portable ZIP into a new directory. Keep the matching Engine.dll beside VectorBench.exe. The new engine exposes the exact symbol sequence used by TX before pulse shaping. Use your existing Windows x64 HackRF drivers.

## First try without hardware

Press F6 or click Verify and select Simulation. This uses six deterministic, noisy signals with 91 pairs of circular delay and 12 Hz carrier offset. No radio opens. Click any result to inspect the constellation and eyes. Toggle Adaptive EQ to rescore the same samples.

## Check the two HackRF Ones

1. In Sequence open Symbols-6.vb2.json. Lane A sends three seconds each of BPSK, QPSK, PSK8, QAM16, QAM64 and QAM256. The single pass takes 18 seconds.
2. In Hardware scan and verify the A TX and B RX serials. Confirm matching LO and rate, hardware sync, one pass and Match TX passes. Use Check clock. Verify the RX gain before starting. For a repeatable comparison, use a fixed gain without ADC rail hits throughout the run.
3. Review the start confirmation and run to completion. Live monitoring is optional. Record CS8 is optional. Check the final shortfall and host loss counters. If samples were lost, repeat before drawing conclusions.
4. Open Verify (F6) and select Paired sweep. All available steps are scored automatically. Inspect QAM64 and QAM256 with Adaptive EQ unchecked, then enable it and compare BER and reference EVM. Export CSV for each setting before the next run.
5. A BER limit of 0 requires zero observed bit errors. For a different test criterion enter a fraction such as 0.001 for 0.1%. The summary lists the highest passing format among the captured steps.

## What gets measured

For a paired TX/RX run with matching sample rate and LO, the app retains up to eight consecutive 65,536-pair blocks at the middle of each of the first 12 supported steps in pass one. Step location is estimated by RX sample count and TX timeline. The shared start is recommended. Short steps, muting, early stops or timing mismatch can leave a window incomplete or on a different signal. The app retains the actual TX settings with each window. The next stream replaces these in-memory results.

Last RX + step instead uses the current Sequence selection and up to eight blocks at Start pair in the retained recording. Choose a contiguous region inside that step. The ring holds up to 16,777,216 pairs, about 2.1 seconds at 8 MS/s. An incorrect seed, offset or format can prevent acquisition.

The verifier aligns a periodic clean reference by circular correlation, estimates carrier error and phase, applies a matched root raised cosine filter and refines timing. Repeated blocks refine the carrier estimate. The first quarter of the usable sequence in each block trains a complex gain or, with Adaptive EQ, a five-tap symbol-spaced equalizer. The fit is recalculated per block. Guard and training positions are excluded from error counts. Acquisition uses the known reference. Signals need at least 256 symbols per waveform table, two samples per symbol and a small residual frequency difference. Correlation below 0.35 on acquisition or below 0.65 on any training block prevents scoring.

- **LOCKED** means alignment passed the correlation checks. Symbol decisions can still be wrong. NO LOCK gives no BER. Select the row for details.
- **SER** counts incorrect nearest-constellation decisions divided by evaluated symbols. **BER** counts differing bits divided by evaluated bits. PSK uses circular Gray order starting at positive I, with QPSK starting at 45 degrees. Square QAM uses independent Gray labels on increasing I and Q, I in the high bits. These labels describe the generated symbols before channel coding.
- **Ref EVM** is the RMS complex error against the actual seeded symbols, normalized by their RMS amplitude. The CSV stores fractions. The Live display still estimates EVM from nearest decisions, which can hide incorrect symbols.
- **Delay** is circular lag within a waveform period. Phase refers to the beginning of the first capture block. Neither establishes absolute propagation delay or oscillator phase.
- The plot shows up to 32,768 decisions. Green marks correct symbols, red marks incorrect symbols, and gold crosses mark ideal positions. The I and Q eye diagrams overlay up to 120 two-symbol traces with the sampling instant centered.

At 8 MS/s and 250 kBd the paired preset scores 12,032 symbols per format over eight repeated tables. This samples about 65.5 ms of each step. A pass describes those received samples. Repeated data, training, gain changes and the finite observation window limit what can be inferred about long-term reliability. Repeat the sweep at the same settings and compare results across runs.
