//! Fixed 120 Hz equal-mass disk dynamics with normal impulses.
use crate::{Result, Script};
use std::fmt::Write;
#[derive(Clone, Copy, Debug)]
pub struct Disk {
    pub x: f64,
    pub y: f64,
    pub vx: f64,
    pub vy: f64,
}
pub fn start() -> [Disk; 3] {
    [
        (180., 159., 228., 98.),
        (780., 191., -238., 68.),
        (450., 414., 40., -93.),
    ]
    .map(|(x, y, vx, vy)| Disk { x, y, vx, vy })
}
fn wall(x: &mut f64, v: &mut f64, lo: f64, hi: f64) {
    if *x < lo {
        *x = lo;
        *v = v.abs() * 0.94
    } else if *x > hi {
        *x = hi;
        *v = -v.abs() * 0.94
    }
}
pub fn step(bodies: &mut [Disk], drive: &Script, tick: u32) -> Result<()> {
    for (i, b) in bodies.iter_mut().enumerate() {
        b.vx += drive.run(&[i as f64, tick as f64 / 120.])?.clamp(-4., 4.);
        b.x += b.vx / 120.;
        b.y += b.vy / 120.;
    }
    for i in 0..bodies.len() {
        let (first, others) = bodies.split_at_mut(i + 1);
        let a = &mut first[i];
        for b in others {
            let (mut x, mut y) = (b.x - a.x, b.y - a.y);
            let d = (x * x + y * y).sqrt();
            if d >= 60. {
                continue;
            }
            if d == 0. {
                x = 1.;
                y = 0.;
            } else {
                x /= d;
                y /= d;
            }
            let p = (60. - d) / 2.;
            let impulse = -0.96 * ((b.vx - a.vx) * x + (b.vy - a.vy) * y).min(0.);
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
    for b in bodies {
        wall(&mut b.x, &mut b.vx, 62., 898.);
        wall(&mut b.y, &mut b.vy, 94., 466.);
    }
    Ok(())
}
pub fn render(drive: &Script, ticks: u32) -> Result<String> {
    if ticks > 3600 {
        return Err("tick range".into());
    }
    let mut out = String::from(include_str!("../scene.svg.in"));
    let colors = ["#22f7d3", "#ff7948", "#a17cff"];
    let mut bodies = start();
    for tick in 0..ticks {
        if tick % 3 == 0 {
            for (b, color) in bodies.iter().zip(colors) {
                writeln!(
                    &mut out,
                    r#"<circle cx="{}" cy="{}" r="3" fill="{}" opacity=".45"/>"#,
                    b.x.round(),
                    b.y.round(),
                    color
                )
                .unwrap();
            }
        }
        step(&mut bodies, drive, tick)?;
    }
    for (b, color) in bodies.iter().zip(colors) {
        writeln!(&mut out,r##"<g transform="translate({} {})"><use href="#sphere" fill="{}"/><use href="#sphere" fill="url(#ball)"/></g>"##,b.x.round(),b.y.round(),color).unwrap();
    }
    out.push_str("</svg>\n");
    Ok(out)
}
/// Sweep two circles in relative coordinates over one normalized time interval.
/// Return the approaching fraction and outward normal. Tangent contacts miss.
pub fn sweep(offset: [f64; 2], travel: [f64; 2], radius: f64) -> Result<Option<(f64, [f64; 2])>> {
    if !radius.is_finite() || radius <= 0. || !offset.iter().chain(&travel).all(|v| v.is_finite()) {
        return Err("invalid sweep".into());
    }
    let [x, y] = offset;
    let [u, v] = travel;
    let a = u * u + v * v;
    let b = x * u + y * v;
    let c = x * x + y * y - radius * radius;
    let det = b * b - a * c;
    if !det.is_finite() {
        return Err("sweep overflow".into());
    }
    if b >= 0. || det <= 0. {
        return Ok(None);
    }
    let t = if c <= 0. { 0. } else { c / (-b + det.sqrt()) };
    if t > 1. {
        return Ok(None);
    }
    let (nx, ny) = (x + t * u, y + t * v);
    let len = nx.hypot(ny);
    if len == 0. {
        return Ok(None);
    }
    Ok(Some((t, [nx / len, ny / len])))
}
