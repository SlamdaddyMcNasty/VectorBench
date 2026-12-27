# Vector Bench 2.0.0 for Windows x64

Download **VectorBench-2.0.0-win-x64.zip**, extract the entire archive to a new folder and open **VectorBench.exe**. The portable build includes .NET 10 and the native C++ engine. No Python or Visual Studio installation is needed to run it.

## Highlights

- Design waveforms and arrange two independent timelines with delays, idle segments and sample-based playback.
- Run one or two HackRF One radios with TX, RX, paired operation and optional shared clock and trigger.
- Inspect live spectra, waterfall, constellations, ADC levels and saved IQ. Sweep receiver gain against reference EVM.
- Verify BPSK, QPSK, 8-PSK and 16/64/256-QAM with known data, bit and symbol error counts, eye diagrams and optional adaptive equalization.
- Compare single-copy recovery with coherent combining up to 32×. Combining needs identical repeated data and reduces effective throughput. A pass applies to the evaluated bits only.

## Getting started

Use **Run preview** to explore without a radio. Open **Symbols-6.vb2.json** for the six-format example. See README.md for hardware configuration and Beta-4.md for the replay and gain sweep procedure.

Hardware support in this release is limited to HackRF One. Supply a compatible 64-bit libhackrf and USB driver separately. Review radio roles, gain, frequency and connections before starting. Esc stops both lanes. This build is unsigned.

The source archive includes the Windows project under windows/ and the earlier Python implementation at the root. Use windows/Build.ps1 for 2.0.0.
