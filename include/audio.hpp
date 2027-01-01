#pragma once
#include <algorithm>
#include <cmath>
#include <cstdint>
#include <stdexcept>
#include <string>
#include <vector>
namespace openbrutal {
class ImpactMix {
  std::vector<std::int64_t> samples;
  int events = 0;

public:
  explicit ImpactMix(int ticks) {
    if (ticks < 1 || ticks > 3600)
      throw std::out_of_range("tick count");
    samples.resize(ticks * 400);
  }
  int hits() const { return events; }
  void hit(size_t tick, int id) {
    if (tick >= samples.size() / 400 || id < 0 || id > 2)
      throw std::out_of_range("impact");
    ++events;
    int period = 80 - 16 * id;
    for (int k = 0; k < 4800; ++k) {
      size_t i = tick * 400 + 2 * k;
      if (i >= samples.size())
        break;
      int tri = 4 * std::abs(k % period - period / 2) - period;
      int sample = tri * (4800 - k) / period;
      samples[i] += sample * (3 - id);
      samples[i + 1] += sample * (1 + id);
    }
  }
  std::string wave() const {
    std::string out = "RIFF";
    auto put = [&](std::uint32_t value, int count) {
      while (count--) {
        out += static_cast<char>(value & 255);
        value >>= 8;
      }
    };
    auto bytes = static_cast<std::uint32_t>(samples.size() * 2);
    put(bytes + 36, 4);
    out += "WAVEfmt ";
    put(16, 4);
    put(1, 2);
    put(2, 2);
    put(24000, 4);
    put(96000, 4);
    put(4, 2);
    put(16, 2);
    out += "data";
    put(bytes, 4);
    for (auto s : samples)
      put(static_cast<std::uint32_t>(
              std::clamp<std::int64_t>(s, -32768, 32767)),
          2);
    return out;
  }
};
} // namespace openbrutal
