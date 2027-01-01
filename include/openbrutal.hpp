#pragma once
#include <algorithm>
#include <cctype>
#include <cmath>
#include <map>
#include <stdexcept>
#include <string>
#include <utility>
#include <vector>

namespace openbrutal {
namespace detail {
using std::string;
using Values = std::vector<double>;
inline void require(bool yes, const string &message) {
  if (!yes)
    throw std::runtime_error(message);
}
inline double checked(double n) {
  require(std::isfinite(n), "non-finite number");
  return n;
}
inline int prec(const string &k) {
  if (k == "||")
    return 1;
  if (k == "&&")
    return 2;
  if (k == "==" || k == "!=")
    return 3;
  if (k == "<" || k == ">" || k == "<=" || k == ">=")
    return 4;
  if (k == "+" || k == "-")
    return 5;
  if (k == "*" || k == "/" || k == "%")
    return 6;
  return 0;
}
inline double apply(const string &k, double a, double b) {
  if (k == "+")
    return a + b;
  if (k == "-")
    return a - b;
  if (k == "*")
    return a * b;
  if (k == "/") {
    require(b != 0, "division by zero");
    return a / b;
  }
  if (k == "%")
    return std::fmod(a, b);
  if (k == "==")
    return a == b;
  if (k == "!=")
    return a != b;
  if (k == "<")
    return a < b;
  if (k == ">")
    return a > b;
  if (k == "<=")
    return a <= b;
  if (k == ">=")
    return a >= b;
  if (k == "&&")
    return a && b;
  if (k == "||")
    return a || b;
  throw std::runtime_error("bad operator");
}
inline double math(const string &k, const Values &v) {
  const double a = v.at(0);
  if (v.size() == 1) {
    if (k == "round")
      return std::nearbyint(a);
    if (k == "sin")
      return std::sin(a);
    if (k == "cos")
      return std::cos(a);
    if (k == "sqrt")
      return std::sqrt(a);
    if (k == "abs")
      return std::abs(a);
    if (k == "floor")
      return std::floor(a);
  }
  const double b = v.at(1);
  if (v.size() == 2) {
    if (k == "hypot")
      return std::hypot(a, b);
    if (k == "min")
      return std::min(a, b);
    if (k == "max")
      return std::max(a, b);
    if (k == "pow")
      return std::pow(a, b);
    if (k == "tileEdge")
      return std::min(std::abs(a - std::round(a)), std::abs(b - std::round(b)));
    if (k == "checker2")
      return std::abs(std::fmod(std::floor(a) + std::floor(b), 2.));
    if (k == "pingPong" && b > 0) {
      double p = std::fmod(a, 2 * b);
      return b - std::abs((p < 0 ? p + 2 * b : p) - b);
    }
    if (k == "halton" && a >= 0 && b >= 2 && a == std::floor(a) &&
        b == std::floor(b)) {
      double f = 1, r = 0;
      for (double i = a; i > 0; i = std::floor(i / b)) {
        f /= b;
        r += f * std::fmod(i, b);
      }
      return r;
    }
  }
  const double c = v.at(2);
  if (v.size() == 3) {
    if (k == "approach" && c >= 0)
      return a + std::clamp(b - a, -c, c);
    if (k == "clamp" && b <= c)
      return std::clamp(a, b, c);
    if (k == "lerp")
      return a + (b - a) * c;
    if (k == "decay" && b >= 0 && c >= 0)
      return a * std::exp(-b * c);
    if (k == "smootherstep" && a < b) {
      double t = std::clamp((c - a) / (b - a), 0., 1.);
      return t * t * t * (t * (6 * t - 15) + 10);
    }
  }
  if (v.size() == 5) {
    double d = v[3], t = v[4];
    if (k == "remapClamped" && b != c)
      return d + (t - d) * std::clamp((a - b) / (c - b), 0., 1.);
    if (k == "hermite") {
      double delta = b - a;
      return a +
             t * (c + t * (3 * delta - 2 * c - d + t * (c + d - 2 * delta)));
    }
  }
  throw std::runtime_error("invalid function or arguments: " + k);
}
struct Code {
  std::vector<string> tokens;
  std::map<size_t, size_t> ends;
  explicit Code(const string &s) {
    std::vector<size_t> stack;
    for (size_t i = 0; i < s.size();) {
      unsigned char c = s[i];
      if (c == '#') {
        i = s.find('\n', i);
        continue;
      }
      if (std::isspace(c)) {
        ++i;
        continue;
      }
      const size_t start = i++;
      if (std::isdigit(c)) {
        while (i < s.size() &&
               (std::isdigit(static_cast<unsigned char>(s[i])) || s[i] == '.'))
          ++i;
      } else if (std::isalpha(c) || c == '_') {
        while (i < s.size() &&
               (std::isalnum(static_cast<unsigned char>(s[i])) || s[i] == '_'))
          ++i;
      } else if (i < s.size() &&
                 ((s[i] == '=' && string("=<>!+-*/").find(c) != string::npos) ||
                  ((c == '&' || c == '|') && s[i] == c)))
        ++i;
      if (c == '{')
        stack.push_back(tokens.size());
      if (c == '}') {
        require(!stack.empty(), "unexpected }");
        ends[stack.back()] = tokens.size();
        stack.pop_back();
      }
      tokens.push_back(s.substr(start, i - start));
    }
    require(stack.empty(), "unclosed block");
  }
};
struct Slot {
  Values data;
  bool array = false, constant = false;
};
struct Function {
  std::vector<string> args;
  size_t start;
  bool simple;
};
struct VM {
  using Scope = std::map<string, Slot>;
  const Code &code;
  const Values &inputs;
  Scope saved;
  std::vector<Scope> scopes{Scope{}};
  std::map<string, Function> functions;
  size_t pos = 0, steps = 0, depth = 0, input = 0;
  VM(const Code &c, const Values &args) : code(c), inputs(args) {}
  string peek() const {
    return pos < code.tokens.size() ? code.tokens[pos] : "";
  }
  string take() {
    require(++steps <= 100000, "instruction limit");
    return code.tokens.at(pos++);
  }
  bool eat(const string &s) {
    if (peek() != s)
      return false;
    take();
    return true;
  }
  void need(const string &s) {
    require(eat(s), "expected " + s + " at token " + std::to_string(pos));
  }
  Slot &find(const string &k) {
    for (auto i = scopes.rbegin(); i != scopes.rend(); ++i)
      if (i->count(k))
        return i->at(k);
    throw std::runtime_error("unknown name " + k);
  }
  double call(const string &k, const Values &args) {
    if (!functions.count(k))
      return math(k, args);
    auto f = functions.at(k);
    require(args.size() == f.args.size(), "argument count");
    const auto saved = pos;
    auto outer = std::move(scopes);
    scopes = {std::move(outer.front()), Scope{}};
    for (size_t i = 0; i < args.size(); ++i)
      scopes.back()[f.args[i]] = {{args[i]}};
    pos = f.start;
    double result = 0;
    if (f.simple) {
      result = expr();
      need(";");
    } else
      require(block(result), "missing function return");
    outer.front() = std::move(scopes.front());
    scopes = std::move(outer);
    pos = saved;
    return result;
  }
  size_t index(bool active) {
    double x = expr(0, active);
    need("]");
    require(x >= 0 && x <= 100000 && x == std::floor(x), "invalid index");
    return static_cast<size_t>(x);
  }
  double expr(int level = 0, bool active = true) {
    require(++depth <= 64, "expression depth");
    string k = take();
    double x = 0;
    if (k == "-")
      x = -expr(7, active);
    else if (k == "!")
      x = !expr(7, active);
    else if (k == "(") {
      x = expr(0, active);
      need(")");
    } else if (std::isdigit(static_cast<unsigned char>(k.front()))) {
      size_t n;
      x = std::stod(k, &n);
      require(n == k.size(), "invalid literal");
    } else if (eat("(")) {
      if (k == "len") {
        auto id = take();
        need(")");
        if (active) {
          auto &s = find(id);
          require(s.array, "expected array");
          x = static_cast<double>(s.data.size());
        }
      } else {
        Values args;
        if (!eat(")")) {
          do {
            args.push_back(expr(0, active));
          } while (eat(","));
          need(")");
        }
        if (active)
          x = call(k, args);
      }
    } else {
      bool array = eat("[");
      size_t i = array ? index(active) : 0;
      if (active) {
        auto &s = find(k);
        require(s.array == array, "index mismatch");
        x = s.data.at(i);
      }
    }
    x = active ? checked(x) : 0;
    while (prec(peek()) > level) {
      auto op = take();
      double y =
          expr(prec(op), active && !((op == "&&" && !x) || (op == "||" && x)));
      if (active)
        x = checked(apply(op, x, y));
    }
    if (level == 0 && eat("?")) {
      double yes = expr(0, active && x);
      need(":");
      double no = expr(0, active && !x);
      x = x ? yes : no;
    }
    --depth;
    return x;
  }
  bool body(bool run, double &out) {
    size_t end = code.ends.at(pos);
    need("{");
    bool done = false;
    if (run) {
      require(scopes.size() <= 64, "block depth");
      scopes.emplace_back();
      done = block(out);
      scopes.pop_back();
    }
    pos = end + 1;
    return done;
  }
  bool block(double &out) {
    while (pos < code.tokens.size() && peek() != "}") {
      auto k = take();
      if (k == "return") {
        out = expr();
        need(";");
        return true;
      }
      if (k == "do" || k == "while") {
        auto start = pos;
        for (int i = 0;; i++) {
          pos = start;
          if (k == "while") {
            need("(");
            auto test = expr();
            need(")");
            if (test == 0) {
              body(false, out);
              break;
            }
          }
          require(i < 10000, "loop limit");
          if (body(true, out))
            return true;
          if (k == "do") {
            need("while");
            need("(");
            auto test = expr();
            need(")");
            need(";");
            if (test == 0)
              break;
          }
        }
        continue;
      }
      if (k == "if" || k == "repeat") {
        need("(");
        double x = expr();
        need(")");
        if (k == "if") {
          if (body(x != 0, out))
            return true;
          bool taken = x != 0;
          while (eat("else")) {
            if (!eat("if")) {
              if (body(!taken, out))
                return true;
              break;
            }
            need("(");
            double test = expr(0, !taken);
            need(")");
            if (body(!taken && test != 0, out))
              return true;
            taken = taken || test != 0;
          }
        } else {
          require(x >= 0 && x <= 10000 && std::floor(x) == x, "repeat count");
          auto start = pos;
          if (x == 0)
            body(false, out);
          for (int i = 0; i < x; ++i) {
            pos = start;
            if (body(true, out))
              return true;
          }
        }
        continue;
      }
      if (k == "fn") {
        auto name = take();
        need("(");
        std::vector<string> names;
        if (!eat(")")) {
          do {
            names.push_back(take());
          } while (eat(","));
          need(")");
        }
        bool simple = eat("=");
        functions[name] = {names, pos + !simple, simple};
        if (simple) {
          while (!eat(";"))
            take();
        } else
          body(false, out);
        continue;
      }
      if (k == "assert") {
        need("(");
        require(expr() != 0, "assertion failed");
        need(")");
        need(";");
        continue;
      }
      if (k == "for") {
        need("(");
        auto id = take();
        need("in");
        need("range");
        need("(");
        double lo = expr();
        need(",");
        double hi = expr();
        need(")");
        need(")");
        require(std::floor(lo) == lo && std::floor(hi) == hi &&
                    std::abs(lo) <= 2147483647 && std::abs(hi) <= 2147483647 &&
                    hi - lo <= 10000,
                "range bounds");
        auto begin = pos;
        if (lo >= hi)
          body(false, out);
        for (double i = lo; i < hi; i++) {
          pos = begin;
          scopes.emplace_back();
          scopes.back()[id] = {{i}, false, true};
          bool done = body(true, out);
          scopes.pop_back();
          if (done)
            return true;
        }
        continue;
      }
      if (k == "state" || k == "let" || k == "const" || k == "input") {
        auto name = take();
        Slot value;
        value.constant = k == "const";
        if (k == "state" && saved.count(name)) {
          need("=");
          while (peek() != ";")
            take();
          value = saved.at(name);
        } else if (k == "input")
          value.data.push_back(checked(inputs.at(input++)));
        else {
          need("=");
          value.array = eat("[");
          if (value.array) {
            do {
              value.data.push_back(expr());
            } while (eat(","));
            need("]");
          } else
            value.data.push_back(expr());
        }
        if (k == "state") {
          require(scopes.size() == 1 && depth == 0, "state must be global");
          value = saved.emplace(name, value).first->second;
        }
        require(scopes.back().emplace(name, std::move(value)).second,
                "duplicate name");
      } else {
        bool array = eat("[");
        size_t idx = array ? index(true) : 0;
        auto op = take();
        double x = expr();
        auto &slot = find(k);
        require(!slot.constant && slot.array == array, "invalid assignment");
        double &dest = slot.data.at(idx);
        if (op == "=")
          dest = x;
        else {
          require(op == "+=" || op == "-=" || op == "*=" || op == "/=",
                  "assignment");
          dest = checked(apply(op.substr(0, 1), dest, x));
        }
      }
      need(";");
    }
    return false;
  }
};
} // namespace detail
class Script {
  detail::Code code;

public:
  explicit Script(const std::string &source) : code(source) {}
  class Session {
    detail::Code code;
    detail::VM::Scope state;

  public:
    explicit Session(const detail::Code &program) : code(program) {}
    void reset() { state.clear(); }
    double get(const std::string &name, size_t i = 0) const {
      return state.at(name).data.at(i);
    }
    double step(const std::vector<double> &args = {}) {
      detail::VM vm(code, args);
      vm.saved = state;
      double result = 0;
      detail::require(vm.block(result), "missing return");
      detail::require(vm.input == args.size(), "unexpected inputs");
      for (auto &entry : vm.saved)
        if (vm.scopes.front().count(entry.first))
          entry.second = vm.scopes.front().at(entry.first);
      state = std::move(vm.saved);
      return result;
    }
  };
  Session session() const { return Session(code); }
  double run(const std::vector<double> &args = {}) const {
    return session().step(args);
  }
};
} // namespace openbrutal
