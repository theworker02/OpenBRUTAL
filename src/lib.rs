//! Numeric OpenBRUTAL Script interpreter. Each evaluation owns its local state.
use std::collections::HashMap;
type Result<T> = std::result::Result<T, String>;
fn finite(x: f64) -> Result<f64> {
    if x.is_finite() {
        Ok(x)
    } else {
        Err("non-finite number".into())
    }
}
fn builtin(name: &str, args: &[f64]) -> Result<f64> {
    let edge = |x: f64| (x - x.round()).abs();
    let x = match (name, args) {
        ("sin", [a]) => a.sin(),
        ("cos", [a]) => a.cos(),
        ("abs", [a]) => a.abs(),
        ("floor", [a]) => a.floor(),
        ("sqrt", [a]) => a.sqrt(),
        ("min", [a, b]) => a.min(*b),
        ("max", [a, b]) => a.max(*b),
        ("pow", [a, b]) => a.powf(*b),
        ("clamp", [a, b, c]) if b <= c => a.clamp(*b, *c),
        ("lerp", [a, b, t]) => a + (b - a) * t,
        ("pingPong", [x, n]) if *n > 0. => n - (x.rem_euclid(2. * n) - n).abs(),
        ("decay", [a, b, t]) if *b >= 0. && *t >= 0. => a * (-b * t).exp(),
        ("tileEdge", [a, b]) => edge(*a).min(edge(*b)),
        ("checker2", [a, b]) => (a.floor() + b.floor()).rem_euclid(2.),
        ("remapClamped", [x, a, b, c, d]) if a != b => {
            c + (d - c) * ((x - a) / (b - a)).clamp(0., 1.)
        }
        ("smootherstep", [a, b, x]) if a < b => {
            let t = ((x - a) / (b - a)).clamp(0., 1.);
            t * t * t * (t * (6. * t - 15.) + 10.)
        }
        ("hermite", [a, b, m, n, t]) => {
            let d = b - a;
            a + t * (m + t * (3. * d - 2. * m - n + t * (m + n - 2. * d)))
        }
        ("halton", [x, b]) if *x >= 0. && *b >= 2. && x.fract() == 0. && b.fract() == 0. => {
            let (mut i, mut f, mut v) = (*x, 1., 0.);
            while i > 0. {
                f /= b;
                v += f * (i % b);
                i = (i / b).floor();
            }
            v
        }
        _ => return Err(format!("invalid function or arguments: {name}")),
    };
    finite(x)
}
fn prec(s: &str) -> u8 {
    match s {
        "||" => 1,
        "&&" => 2,
        "==" | "!=" => 3,
        "<" | ">" | "<=" | ">=" => 4,
        "+" | "-" => 5,
        "*" | "/" | "%" => 6,
        _ => 0,
    }
}
fn apply(op: &str, a: f64, b: f64) -> Result<f64> {
    let flag = |v: bool| if v { 1. } else { 0. };
    finite(match op {
        "+" => a + b,
        "-" => a - b,
        "*" => a * b,
        "/" => a / b,
        "%" => a % b,
        "==" => flag(a == b),
        "!=" => flag(a != b),
        "<" => flag(a < b),
        ">" => flag(a > b),
        "<=" => flag(a <= b),
        ">=" => flag(a >= b),
        "&&" => flag(a != 0. && b != 0.),
        "||" => flag(a != 0. || b != 0.),
        _ => return Err("invalid operation".into()),
    })
}

pub struct Script<'a> {
    tokens: Vec<&'a str>,
    ends: HashMap<usize, usize>,
}
impl<'a> Script<'a> {
    pub fn compile(source: &'a str) -> Result<Self> {
        let (mut tokens, mut ends, mut stack) = (Vec::new(), HashMap::new(), Vec::new());
        for line in source.lines() {
            let mut s = line.split('#').next().unwrap_or("").trim();
            if !s.is_ascii() {
                return Err("expected ASCII code".into());
            }
            while !s.is_empty() {
                let c = s.as_bytes()[0];
                let n = if c.is_ascii_digit() {
                    s.bytes()
                        .take_while(|b| b.is_ascii_digit() || *b == b'.')
                        .count()
                } else if c.is_ascii_alphabetic() || c == b'_' {
                    s.bytes()
                        .take_while(|b| b.is_ascii_alphanumeric() || *b == b'_')
                        .count()
                } else if matches!(
                    s.get(..2),
                    Some("==" | "!=" | "<=" | ">=" | "&&" | "||" | "+=" | "-=" | "*=" | "/=")
                ) {
                    2
                } else {
                    1
                };
                let t = &s[..n];
                if t == "{" {
                    stack.push(tokens.len())
                } else if t == "}" {
                    ends.insert(stack.pop().ok_or("unexpected closing brace")?, tokens.len());
                }
                tokens.push(t);
                s = s[n..].trim_start();
            }
        }
        if !stack.is_empty() {
            return Err("unclosed block".into());
        }
        Ok(Self { tokens, ends })
    }
    pub fn run(&self, inputs: &[f64]) -> Result<f64> {
        let mut vm = Vm {
            code: self,
            inputs,
            pos: 0,
            steps: 0,
            input: 0,
            scopes: vec![HashMap::new()],
            functions: HashMap::new(),
            depth: 0,
        };
        let v = vm.block()?.ok_or("missing return")?;
        if vm.input != inputs.len() {
            return Err("extra inputs".into());
        }
        Ok(v)
    }
}
struct Slot {
    data: Vec<f64>,
    array: bool,
    constant: bool,
}
impl Slot {
    fn scalar(x: f64) -> Self {
        Self {
            data: vec![x],
            array: false,
            constant: false,
        }
    }
}
type Scope<'a> = HashMap<&'a str, Slot>;
#[derive(Clone)]
struct Function<'a> {
    args: Vec<&'a str>,
    start: usize,
    simple: bool,
}
struct Vm<'a, 'b> {
    code: &'b Script<'a>,
    inputs: &'b [f64],
    pos: usize,
    input: usize,
    steps: usize,
    depth: usize,
    scopes: Vec<Scope<'a>>,
    functions: HashMap<&'a str, Function<'a>>,
}
impl<'a> Vm<'a, '_> {
    fn peek(&self) -> &'a str {
        self.code.tokens.get(self.pos).copied().unwrap_or("")
    }
    fn take(&mut self) -> Result<&'a str> {
        self.steps += 1;
        if self.steps > 100000 {
            return Err("instruction limit".into());
        }
        let s = self.peek();
        if s.is_empty() {
            return Err("unexpected end".into());
        }
        self.pos += 1;
        Ok(s)
    }
    fn eat(&mut self, s: &str) -> Result<bool> {
        if self.peek() == s {
            self.take()?;
            Ok(true)
        } else {
            Ok(false)
        }
    }
    fn need(&mut self, s: &str) -> Result<()> {
        if self.eat(s)? {
            Ok(())
        } else {
            Err(format!("expected {s} at token {}", self.pos))
        }
    }
    fn slot(&mut self, k: &str) -> Result<&mut Slot> {
        self.scopes
            .iter_mut()
            .rev()
            .find_map(|s| s.get_mut(k))
            .ok_or_else(|| format!("unknown name {k}"))
    }
    fn call(&mut self, name: &str, args: Vec<f64>) -> Result<f64> {
        let Some(f) = self.functions.get(name).cloned() else {
            return builtin(name, &args);
        };
        if args.len() != f.args.len() {
            return Err("argument count".into());
        }
        let saved = self.pos;
        let outer = self.scopes.split_off(1);
        self.scopes.push(
            f.args
                .into_iter()
                .zip(args.into_iter().map(Slot::scalar))
                .collect(),
        );
        self.pos = f.start;
        let v = if f.simple {
            let n = self.expr(0, true)?;
            self.need(";")?;
            n
        } else {
            self.block()?.ok_or("function needs return")?
        };
        self.scopes.truncate(1);
        self.scopes.extend(outer);
        self.pos = saved;
        Ok(v)
    }
    fn index(&mut self, active: bool) -> Result<Option<usize>> {
        if !self.eat("[")? {
            return Ok(None);
        }
        let x = self.expr(0, active)?;
        self.need("]")?;
        if x.fract() != 0. || x < 0. {
            return Err("invalid index".into());
        }
        Ok(Some(x as usize))
    }
    fn expr(&mut self, limit: u8, active: bool) -> Result<f64> {
        self.depth += 1;
        if self.depth > 64 {
            return Err("expression depth".into());
        }
        let k = self.take()?;
        let mut x = match k {
            "-" => -self.expr(7, active)?,
            "!" => {
                if self.expr(7, active)? == 0. {
                    1.
                } else {
                    0.
                }
            }
            "(" => {
                let v = self.expr(0, active)?;
                self.need(")")?;
                v
            }
            _ if self.eat("(")? => {
                if k == "len" {
                    let id = self.take()?;
                    self.need(")")?;
                    if active {
                        let slot = self.slot(id)?;
                        if !slot.array {
                            return Err("expected array".into());
                        }
                        slot.data.len() as f64
                    } else {
                        0.
                    }
                } else {
                    let mut args = vec![];
                    if !self.eat(")")? {
                        loop {
                            args.push(self.expr(0, active)?);
                            if !self.eat(",")? {
                                break;
                            }
                        }
                        self.need(")")?
                    }
                    if active {
                        self.call(k, args)?
                    } else {
                        0.
                    }
                }
            }
            _ => {
                if let Ok(v) = k.parse::<f64>() {
                    v
                } else {
                    let idx = self.index(active)?;
                    if active {
                        let s = self.slot(k)?;
                        if s.array != idx.is_some() {
                            return Err("expected matching index".into());
                        }
                        *s.data.get(idx.unwrap_or(0)).ok_or("array bounds")?
                    } else {
                        0.
                    }
                }
            }
        };
        x = if active { finite(x)? } else { 0. };
        while prec(self.peek()) > limit {
            let op = self.take()?;
            let rhs = self.expr(
                prec(op),
                active && !(op == "&&" && x == 0. || op == "||" && x != 0.),
            )?;
            if active {
                x = apply(op, x, rhs)?
            }
        }
        if limit == 0 && self.eat("?")? {
            let a = self.expr(0, active && x != 0.)?;
            self.need(":")?;
            let b = self.expr(0, active && x == 0.)?;
            x = if x != 0. { a } else { b }
        }
        self.depth -= 1;
        Ok(x)
    }
    fn body(&mut self, run: bool) -> Result<Option<f64>> {
        let end = *self.code.ends.get(&self.pos).ok_or("expected block")?;
        self.need("{")?;
        let mut result = None;
        if run {
            if self.scopes.len() > 64 {
                return Err("block depth".into());
            }
            self.scopes.push(HashMap::new());
            result = self.block()?;
            self.scopes.pop();
        }
        self.pos = end + 1;
        Ok(result)
    }
    fn block(&mut self) -> Result<Option<f64>> {
        while !matches!(self.peek(), "" | "}") {
            let k = self.take()?;
            match k {
                "return" => {
                    let v = self.expr(0, true)?;
                    self.need(";")?;
                    return Ok(Some(v));
                }
                "if" | "repeat" => {
                    self.need("(")?;
                    let x = self.expr(0, true)?;
                    self.need(")")?;
                    if k == "if" {
                        if let Some(v) = self.body(x != 0.)? {
                            return Ok(Some(v));
                        }
                        if self.eat("else")? {
                            if let Some(v) = self.body(x == 0.)? {
                                return Ok(Some(v));
                            }
                        }
                    } else {
                        if !(0.0..=10000.).contains(&x) || x.fract() != 0. {
                            return Err("repeat count".into());
                        }
                        let start = self.pos;
                        if x == 0. {
                            self.body(false)?;
                        }
                        for _ in 0..x as usize {
                            self.pos = start;
                            if let Some(v) = self.body(true)? {
                                return Ok(Some(v));
                            }
                        }
                    }
                    continue;
                }
                "fn" => {
                    let name = self.take()?;
                    let mut args = vec![];
                    self.need("(")?;
                    if !self.eat(")")? {
                        loop {
                            args.push(self.take()?);
                            if !self.eat(",")? {
                                break;
                            }
                        }
                        self.need(")")?;
                    }
                    let simple = self.eat("=")?;
                    self.functions.insert(
                        name,
                        Function {
                            args,
                            start: self.pos + usize::from(!simple),
                            simple,
                        },
                    );
                    if simple {
                        while !self.eat(";")? {
                            self.take()?;
                        }
                    } else {
                        self.body(false)?;
                    }
                    continue;
                }
                "input" | "const" | "let" => {
                    let name = self.take()?;
                    let mut value = if k == "input" {
                        let x = *self.inputs.get(self.input).ok_or("missing input")?;
                        self.input += 1;
                        Slot::scalar(finite(x)?)
                    } else {
                        self.need("=")?;
                        if self.eat("[")? {
                            let mut data = vec![];
                            loop {
                                data.push(self.expr(0, true)?);
                                if !self.eat(",")? {
                                    break;
                                }
                            }
                            self.need("]")?;
                            Slot {
                                data,
                                array: true,
                                constant: false,
                            }
                        } else {
                            Slot::scalar(self.expr(0, true)?)
                        }
                    };
                    value.constant = k == "const";
                    if self
                        .scopes
                        .last_mut()
                        .unwrap()
                        .insert(name, value)
                        .is_some()
                    {
                        return Err("duplicate name".into());
                    }
                }
                _ => {
                    let idx = self.index(true)?;
                    let op = self.take()?;
                    let x = self.expr(0, true)?;
                    let slot = self.slot(k)?;
                    if slot.constant || slot.array != idx.is_some() {
                        return Err("invalid assignment".into());
                    }
                    let dst = slot.data.get_mut(idx.unwrap_or(0)).ok_or("array bounds")?;
                    *dst = match op {
                        "=" => x,
                        "+=" | "-=" | "*=" | "/=" => apply(&op[..1], *dst, x)?,
                        _ => return Err("assignment".into()),
                    }
                }
            }
            self.need(";")?;
        }
        Ok(None)
    }
}
pub mod physics;
pub mod pool;
pub mod snapshot;
