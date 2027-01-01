#pragma once
#include "openbrutal.hpp"
#include <array>
#include <optional>
#include <span>
#include <sstream>

namespace openbrutal {
struct Hit {
  double fraction, nx, ny;
};
// Relative position, relative displacement, sum of radii.
inline std::optional<Hit> sweep(double x, double y, double u, double v,
                                double radius) {
  double a = u * u + v * v, b = x * u + y * v,
         c = x * x + y * y - radius * radius;
  double det = b * b - a * c;
  if (!std::isfinite(det) || radius <= 0)
    throw std::invalid_argument("invalid sweep");
  if (b >= 0 || det <= 0)
    return {};
  double t = c <= 0 ? 0 : c / (-b + std::sqrt(det));
  if (t > 1)
    return {};
  double nx = x + t * u, ny = y + t * v, len = std::hypot(nx, ny);
  if (!len)
    return {};
  return Hit{t, nx / len, ny / len};
}
struct Disk {
  double x, y, vx, vy;
};
inline auto start() {
  return std::array<Disk, 3>{
      {{180, 159, 228, 98}, {780, 191, -238, 68}, {450, 414, 40, -93}}};
}
inline void step(std::span<Disk> bodies, const Script &drive, unsigned tick) {
  for (size_t i = 0; i < bodies.size(); ++i) {
    auto &b = bodies[i];
    b.vx +=
        std::clamp(drive.run({static_cast<double>(i), tick / 120.}), -4., 4.);
    b.x += b.vx / 120.;
    b.y += b.vy / 120.;
  }
  for (size_t i = 0; i < bodies.size(); ++i) {
    auto &a = bodies[i];
    for (auto &b : bodies.subspan(i + 1)) {
      double x = b.x - a.x, y = b.y - a.y, d = std::sqrt(x * x + y * y);
      if (d >= 60.)
        continue;
      if (d == 0.) {
        x = 1;
        y = 0;
      } else {
        x /= d;
        y /= d;
      }
      double p = (60. - d) / 2.;
      double impulse =
          -0.96 * std::min(0., (b.vx - a.vx) * x + (b.vy - a.vy) * y);
      a.x -= p * x;
      a.y -= p * y;
      b.x += p * x;
      b.y += p * y;
      a.vx -= impulse * x;
      a.vy -= impulse * y;
      b.vx += impulse * x;
      b.vy += impulse * y;
    }
  }
  auto wall = [](double &x, double &v, double lo, double hi) {
    if (x < lo) {
      x = lo;
      v = std::abs(v) * 0.94;
    } else if (x > hi) {
      x = hi;
      v = -std::abs(v) * 0.94;
    }
  };
  for (auto &b : bodies) {
    wall(b.x, b.vx, 62, 898);
    wall(b.y, b.vy, 94, 466);
  }
}
inline std::string render(const Script &drive, unsigned ticks,
                          const std::string &header) {
  detail::require(ticks <= 3600, "tick range");
  auto bodies = start();
  std::ostringstream out;
  out << header;
  const char *colors[] = {"#22f7d3", "#ff7948", "#a17cff"};
  for (unsigned t = 0; t < ticks; ++t) {
    if (t % 3 == 0) {
      for (size_t i = 0; i < bodies.size(); ++i) {
        auto &b = bodies[i];
        out << "<circle cx=\"" << std::lround(b.x) << "\" cy=\""
            << std::lround(b.y) << "\" r=\"3\" fill=\"" << colors[i]
            << "\" opacity=\".45\"/>\n";
      }
    }
    step(bodies, drive, t);
  }
  for (size_t i = 0; i < bodies.size(); ++i) {
    auto &b = bodies[i];
    out << "<g transform=\"translate(" << std::lround(b.x) << " "
        << std::lround(b.y) << ")\"><use href=\"#sphere\" fill=\"" << colors[i]
        << "\"/><use href=\"#sphere\" fill=\"url(#ball)\"/></g>\n";
  }
  return out.str() + "</svg>\n";
}
} // namespace openbrutal
