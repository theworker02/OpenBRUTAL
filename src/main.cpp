#include "physics.hpp"
#include <fstream>
#include <iomanip>
#include <iostream>
#include <sstream>
std::string read(const std::string &path) {
  std::ifstream file(path);
  if (!file)
    throw std::runtime_error("cannot read " + path);
  return {std::istreambuf_iterator<char>(file), {}};
}
int main(int argc, char **argv) try {
  if (argc == 5 && std::string(argv[1]) == "--scene") {
    size_t used;
    auto ticks = std::stoul(argv[3], &used);
    if (argv[3][used] || ticks > 3600)
      throw std::runtime_error("invalid ticks");
    auto svg =
        openbrutal::render(openbrutal::Script(read(argv[2])),
                           static_cast<unsigned>(ticks), read("scene.svg.in"));
    std::ofstream output;
    output.exceptions(std::ios::badbit | std::ios::failbit);
    output.open(argv[4], std::ios::binary);
    output << svg;
    output.close();
    return 0;
  }
  if (argc < 3 || std::string(argv[1]) != "--script")
    throw std::runtime_error("usage: openbrutal --script PATH [inputs...]");
  std::vector<double> args;
  for (int i = 3; i < argc; ++i) {
    size_t used;
    auto x = std::stod(argv[i], &used);
    if (argv[i][used])
      throw std::runtime_error("invalid input");
    args.push_back(x);
  }
  std::cout << std::setprecision(17)
            << openbrutal::Script(read(argv[2])).run(args) << '\n';
  return 0;
} catch (const std::exception &e) {
  std::cerr << e.what() << '\n';
  return 1;
}
