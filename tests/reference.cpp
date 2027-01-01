#include "physics.hpp"
#include <fstream>
#include <iostream>
#include <sstream>
using openbrutal::Script;
int main() {
  using openbrutal::sweep;
  auto hit = sweep(-10, 0, 20, 0, 2);
  if (!hit || hit->fraction != 0.4 || hit->nx != -1 || hit->ny != 0)
    return 1;
  if (sweep(1, 0, -5, 0, 2).value().fraction != 0)
    return 1;
  if (sweep(1, 0, 2, 0, 2) || sweep(-10, 2, 20, 0, 2) ||
      sweep(-5, 0, 1, 0, 2) || sweep(1, 0, 0, 0, 2))
    return 1;
  try {
    sweep(0, 0, 1, 0, 0);
    return 1;
  } catch (const std::invalid_argument &) {
  }
  std::ifstream data("tests/reference.txt");
  int count = 0;
  for (std::string row; std::getline(data, row);) {
    std::istringstream stream(row);
    std::string name, value;
    stream >> name;
    std::vector<double> args;
    while (stream >> value && value != "=")
      args.push_back(std::stod(value));
    double expected;
    if (!(stream >> expected))
      return 1;
    std::ifstream f("samples/" + name + ".obr");
    std::string source{std::istreambuf_iterator<char>(f), {}};
    if (std::abs(Script(source).run(args) - expected) > 1e-10) {
      std::cerr << row;
      return 1;
    }
    ++count;
  }
  if (count != 30 || Script("return 0 && (1/0) ? 2 : 4;").run() != 4)
    return 1;
  for (auto code :
       {"return 1/0;", "let a=[2]; return a[1];", "const x=1; x=2; return x;",
        "repeat(10001){} return 1;", "fn f()=f(); return f();"}) {
    try {
      Script(code).run();
      return 1;
    } catch (const std::exception &) {
    }
  }
  auto read = [](const std::string &path) {
    std::ifstream f(path);
    return std::string(std::istreambuf_iterator<char>(f), {});
  };
  auto image = openbrutal::render(Script(read("samples/photon.obr")), 360,
                                  read("scene.svg.in"));
  if (image != read("preview.svg"))
    return 1;
  auto disks = openbrutal::start();
  disks[0] = {200, 200, 100, 0};
  disks[1] = {259, 200, -100, 0};
  openbrutal::step(disks, Script("input i; input t; return 0;"), 0);
  if (std::abs(disks[0].vx + 92) > 1e-8 || std::abs(disks[1].vx - 92) > 1e-8)
    return 1;
  std::cout << count << " reference cases and guard checks passed\n";
}
