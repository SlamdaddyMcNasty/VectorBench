# Vector Bench 1.4

## Try the field help

Use Waveform with HackRF One and QPSK. Hover over either ⓘ or the neighboring colored shape for about a quarter second. Click either icon to keep the card open, or focus it with Tab and press Enter. Click the icon again or the pinned footer to dismiss. The card updates as you edit the value. Try changing the sample rate between 8, 20 and 2 MS/s without starting output.

| Indicator | Meaning |
| --- | --- |
| Green circle | The input passes the applicable local checks. This does not confirm hardware state or authorization. |
| Amber triangle | An allowed setting has a tradeoff, such as little digital headroom or high stream throughput. |
| Red cross | An invalid value or incompatible combination needs correction. Read the card for the relevant limits. |
| Blue diamond | A measurement calculated from the preview, such as occupied bandwidth. |

Enter plain numbers in displayed units, or use SI suffixes with base units. For example 915M is 915 MHz, 500k is 500 kBd, and 2.5u is 2.5 microseconds. Capitalization matters. Click a digit then scroll or press Up/Down. Right-click numeric inputs to choose an increment. Double-click a main numeric field label to reset its default. On the frequency strip, hover a digit and scroll to tune that decade in hertz.

## Explore and measure

- **F1** opens the modulation library. **Help** also has shortcuts and release notes.
- **F4** opens or closes the live calculations window. Peak and RMS quantities are digital measurements, with no conversion to watts. FFT bin spacing can differ from true resolution. Bit rates exclude framing and coding.
- **Measure → OBW, channels and mask** sets occupied power percentage and channel width. The spectrum mask is a series of increasing frequency offsets in kHz paired with relative dB levels. Try -500,-40;-250,0;250,0;500,-40. The rose line interpolates between points relative to the peak. This is a visual comparison only.
- The −3/6/10/20/40 dB spans cover the outermost FFT bins above each peak-relative threshold, including gaps. Results depend on window, FFT length and hold. OBW, channel power and adjacent channel power ratio (ACPR) use the unwindowed periodic buffer. Main and adjacent channels have equal widths and use the programmed offset as the main center. ACPR is adjacent power divided by main power in dBc.
- EVM compares recovered matched symbols or OFDM subcarriers to the same synthetic data with impairments off, fitting one complex gain. It is a preview estimate. It excludes RF hardware effects.
- **F5** moves A to the strongest visible peak. **F6** cycles through visible local peaks in descending order. **Measure → Capture reference** retains a violet trace in memory for compatible spectrum settings. Clear it from the same menu. Select min or peak hold in Display.
- **Measure → Signal chain** opens a snapshot of applicable stages. Select a stage for its time, spectrum and IQ plots. Data bits are spread across the buffer for illustration. Intermediate signals above full scale are normalized for plotting. Device model approximates quantization, excluding analog effects.
- **Panels** adds live side-by-side views. Drag the divider, move a panel left, detach to a snapshot or close it. Dock a snapshot to resume following the draft. The Display menu also opens snapshots. The plot area stays dark in light mode.
- **Saved** holds named favorites and recent JSON files. **Ctrl+S** saves a project. **Ctrl+Z / Ctrl+Y** recall draft settings, excluding timeline edits and amplifier state. Recall resets the HackRF RF amp to off. **Escape** requests Stop with the main window focused.
- Keep both editions closed when switching versions. They share session files. Save a JSON backup before updating. Existing 1.3 settings are compatible. Preferences reside in the VectorBench folder under local application data.
