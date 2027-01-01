#include "openbrutal.hpp"
#include <fstream>
#include <iterator>
using openbrutal::Script;
int main() {
  std::ifstream f("samples/steering.obr");
  auto steer =
      Script(std::string{std::istreambuf_iterator<char>(f), {}}).session();
  for (int i = 1; i <= 3; ++i)
    if (steer.step({1, 0, 0}) != 12 * i)
      return 1;
  if (steer.get("velocity") != 36 || steer.step({0, 0, 1}) != 6)
    return 1;
  for (int i = 0; i < 4; ++i)
    if (steer.step({0, 0, 1}) != 0)
      return 1;
  std::ifstream file("samples/docking.obr");
  auto dock =
      Script(std::string{std::istreambuf_iterator<char>(file), {}}).session();
  for (double expected : {2., 4., 5., 6., 7., 7.5, 8., 8.})
    if (dock.step({8}) != expected)
      return 1;
  if (Script("let x=0; while(x<4){x+=1;} return x;").run() != 4)
    return 1;
  auto init = Script("input n; state x=1/n; return x;").session();
  if (init.step({2}) != 0.5 || init.step({0}) != 0.5)
    return 1;
  steer.reset();
  if (steer.step({0, 0, 0}) != 0)
    return 1;
  auto s = Script("input ok; state x=[0]; x[0]+=1; assert(ok); return x[0];")
               .session();
  if (s.step({1}) != 1)
    return 1;
  try {
    s.step({0});
    return 1;
  } catch (const std::runtime_error &) {
  }
  if (s.step({1}) != 2)
    return 1;
  try {
    Script("for(i in range(0,10001)){} return 0;").run();
    return 1;
  } catch (const std::runtime_error &) {
  }
}
