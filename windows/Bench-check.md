# Alpha 6 bench check

This is an engineering preview. Retain the earlier build. Record both serials, firmware revisions, host driver version, USB topology, sample rates and target drive for each run. Mark results only after physically checking the bench.

## Reproduce the short-capture issue

1. Open Four-step-TX-RX.vb2.json. A sequences CW, QPSK, FM and chirp, one second each. B's timeline is ignored in receive mode. A and B use 8 MS/s, 915 MHz, zero gain and no RF amp by default. Verify the setup and receiver protection before confirming any transmission.
2. Run preview, then open Hardware control. Use the main toolbar. Ctrl+R deliberately opens receive-only mode. Scan and assign A to the clock and trigger source and B to the follower. Check clock. Confirm A TX and B RX, Hardware sync, one TX pass and Match TX passes.
3. Select Record CS8 and a folder with enough space to keep all four seconds. Start and inspect the live spectrum and TX position. The estimate may skip very short steps. After shutdown expect 32,000,000 B pairs and a 64,000,000-byte raw signed 8-bit IQ file. Verify all four steps independently. The in-memory excerpt retains only the latest 16,777,216 pairs. Matching counts alone cannot verify sample alignment or absence of hardware gaps.
4. Repeat with Match TX passes off, one TX pass, TX limit 0 and RX length 0.1 s. RX should end at 800,000 pairs while A finishes the remaining steps. Verify the RF output externally.
5. Reverse the timing. Set one TX pass and 7 s RX. A stops after the fourth step and B finishes later. Check the two stop buttons separately on another run. STOP ALL or Esc should cancel all streams. Verify externally.

## Further release checks

* Test both single TX roles with the unused lane much longer. Verify only the intended radio opens and pass length follows the TX lane. Test both single RX roles for zero TX.
* Check dual TX and dual RX. Switch live views. Each RX file should have its own lane and expected size. Check mixed roles in both directions. Keep clock and trigger wiring A to B regardless of signal direction.
* For deliberate continuous operation clear Match TX passes, set TX passes, TX limit and RX length to zero, and use Stop. Plan disk space before recording. Avoid unattended unlimited recording. Check for firmware shortfalls, host loss, runtime errors, memory growth and disk space. Review the entire file with a suitable external IQ reader when it exceeds the import limit.
* Before release, record the proposed eight-hour single TX, synchronized dual TX and paired TX/RX runs. Test cancellation, device unplug and recovery, clean installation and numerical waveform references. No hardware acceptance is implied by a successful mock test.
