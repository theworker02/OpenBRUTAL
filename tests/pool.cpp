#include "pool.hpp"
using openbrutal::IndexPool;
template <class F> bool rejected(F f) {
  try {
    f();
    return false;
  } catch (const std::logic_error &) {
    return true;
  }
}
int main() {
  IndexPool p(0, false);
  if (p.try_add())
    return 1;
  p.set_capacity(2);
  if (p.add() != 0 || p.add() != 1 || p.try_add())
    return 1;
  p.set(0, -1);
  if (p.is_free(0))
    return 1;
  p.remove(0);
  p.remove(1);
  if (!rejected([&] { p.remove(1); }) || !rejected([&] { p.set(0, 9); }) ||
      !rejected([&] { p.set_capacity(1); }))
    return 1;
  if (p.get(1) != 0 || p.add() != 1 || p.add() != 0)
    return 1;
  p.clear();
  IndexPool grow;
  return (p.add() == 0 && grow.add() == 0 && grow.capacity() > 0) ? 0 : 1;
}
