#include "snapshot.hpp"
#include <fstream>
#include <iterator>
using namespace openbrutal;
template <class F> bool rejected(F f) {
  try {
    f();
    return false;
  } catch (const std::invalid_argument &) {
    return true;
  }
}
int main() {
  std::ifstream input("tests/reference.obq", std::ios::binary);
  std::string bytes{std::istreambuf_iterator<char>(input), {}};
  Pose a{-7, {-32, 32767.f / 1024, 1.5f}},
      b{101, {.5f / 1024, 1.5f / 1024, -2.5f / 1024}};
  const auto tick = 0xf123456789abcdefULL;
  if (encode({tick, {a, b}}) != bytes)
    return 1;
  auto snap = decode(bytes);
  if (snap.tick != tick || snap.poses.at(1).position[2] != -2.f / 1024 ||
      encode(snap) != bytes)
    return 1;
  if (!rejected([&] { encode({tick, {a, a}}); }) ||
      !rejected([&] { decode(bytes.substr(0, 31)); }))
    return 1;
  if (!rejected([&] { decode(bytes.substr(0, 22) + bytes.substr(12, 10)); }))
    return 1;
  a.position[0] = 32;
  return rejected([&] { encode({tick, {a}}); }) ? 0 : 1;
}
