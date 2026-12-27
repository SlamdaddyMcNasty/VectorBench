#include <cmath>
#include <cstdint>
#include <numbers>

// Stateless, caller-owned interleaved float IQ. Block boundaries never reset phase.
extern "C" __declspec(dllexport) int render(int kind, int rate, int64_t first,
    int count, double offset, double level, float* iq) noexcept {
    if (!iq || first < 0 || count < 0 || count > 1048576 || rate < 1000000 ||
        kind < 0 || kind > 4 || !std::isfinite(offset) || std::abs(offset) > rate * .4 ||
        !(level >= 0 && level <= 1)) return -1;
    constexpr double tau = 2 * std::numbers::pi;
    for (int i = 0; i < count; ++i) {
        double t = (static_cast<double>(first) + i) / rate;
        double phase = tau * offset * t;
        switch (kind) {
        case 2: { // Rectangular QPSK, 250 kBd, deterministic symbol index
            auto x = static_cast<uint32_t>(std::fmod(std::floor(t * 250000),4294967296.0));
            x = (x ^ (x >> 16)) * 0x45d9f3bu;
            phase += tau * (((x ^ (x >> 16)) & 3) + .5) / 4;
            break;
        }
        case 3: phase += 3.75 * std::sin(tau * 20000 * t); break;
        case 4: {
            const double u = std::fmod(t, .001);
            phase += tau * (250000000 * u * u - 250000 * u);
            break;
        }
        }
        iq[2*i] = kind ? static_cast<float>(level * std::cos(phase)) : 0;
        iq[2*i+1] = kind ? static_cast<float>(level * std::sin(phase)) : 0;
    }
    return count;
}
