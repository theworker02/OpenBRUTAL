#pragma once
#include <array>
#include <bit>
#include <cmath>
#include <cstdint>
#include <set>
#include <span>
#include <stdexcept>
#include <string>
#include <vector>
namespace openbrutal {
struct Pose {
  std::int32_t id;
  std::array<float, 3> position;
};
struct Snapshot {
  std::uint64_t tick;
  std::vector<Pose> poses;
};
inline std::string encode(const Snapshot &frame) {
  if (frame.poses.size() > 74)
    throw std::invalid_argument("too many poses");
  std::string bytes = "OBQ1";
  auto put = [&](std::uint64_t n, int size) {
    while (size--) {
      bytes.push_back(static_cast<char>(n & 255));
      n >>= 8;
    }
  };
  put(frame.tick, 8);
  std::set<std::int32_t> ids;
  for (const auto &p : frame.poses) {
    if (!ids.insert(p.id).second)
      throw std::invalid_argument("duplicate ID");
    put(p.id, 4);
    for (auto x : p.position) {
      float scaled = x * 1024;
      if (!(scaled >= -32768 && scaled <= 32767))
        throw std::invalid_argument("coordinate range");
      auto lo = static_cast<int>(std::floor(scaled));
      auto fraction = scaled - lo;
      if (fraction > 0.5f || (fraction == 0.5f && lo % 2 != 0))
        ++lo;
      put(lo, 2);
    }
  }
  return bytes;
}
inline Snapshot decode(const std::string &bytes) {
  if (bytes.size() < 12 || bytes.size() > 752 ||
      (bytes.size() - 12) % 10 != 0 || !bytes.starts_with("OBQ1"))
    throw std::invalid_argument("invalid packet");
  size_t i = 4;
  auto read = [&](int size) {
    std::uint64_t n = 0;
    for (int j = 0; j < size; ++j)
      n |= std::uint64_t(static_cast<unsigned char>(bytes[i++])) << (8 * j);
    return n;
  };
  Snapshot frame{read(8), {}};
  std::set<std::int32_t> ids;
  while (i < bytes.size()) {
    Pose p{};
    p.id = std::bit_cast<std::int32_t>(static_cast<std::uint32_t>(read(4)));
    if (!ids.insert(p.id).second)
      throw std::invalid_argument("duplicate ID");
    for (auto &v : p.position)
      v = std::bit_cast<std::int16_t>(static_cast<std::uint16_t>(read(2))) /
          1024.f;
    frame.poses.push_back(p);
  }
  return frame;
}
} // namespace openbrutal
