#pragma once
#include <algorithm>
#include <cstdint>
#include <optional>
#include <stdexcept>
#include <vector>

namespace openbrutal {
class IndexPool {
  struct Slot {
    std::int32_t value = -1;
    bool free = false;
  };
  std::vector<Slot> slots;
  std::int32_t head = -1, limit = 0;
  bool grow;

public:
  explicit IndexPool(std::int32_t capacity = 0, bool resize = true)
      : grow(resize) {
    set_capacity(capacity);
  }
  std::int32_t capacity() const { return limit; }
  void set_capacity(std::int32_t value) {
    if (value < 0 || static_cast<std::size_t>(value) < slots.size())
      throw std::invalid_argument("invalid capacity");
    limit = value;
  }
  std::optional<std::int32_t> try_add() {
    if (head >= 0) {
      auto id = head;
      auto &slot = slots.at(id);
      head = slot.value;
      slot = Slot{};
      return id;
    }
    auto index = static_cast<std::int32_t>(slots.size());
    if (index == limit) {
      if (!grow || index == INT32_MAX)
        return std::nullopt;
      limit = static_cast<std::int32_t>(
          std::clamp<std::int64_t>(2LL * index, 4, INT32_MAX));
    }
    slots.emplace_back();
    return index;
  }
  std::int32_t add() {
    auto id = try_add();
    if (!id)
      throw std::length_error("pool full");
    return *id;
  }
  bool is_free(std::size_t id) const { return slots.at(id).free; }
  std::int32_t get(std::size_t id) const { return slots.at(id).value; }
  void set(std::size_t id, std::int32_t value) {
    if (is_free(id))
      throw std::logic_error("protected link");
    slots[id].value = value;
  }
  void remove(std::size_t id) {
    if (is_free(id))
      throw std::logic_error("duplicate release");
    slots[id] = {head, true};
    head = static_cast<std::int32_t>(id);
  }
  void clear() {
    slots.clear();
    head = -1;
  }
};
} // namespace openbrutal
