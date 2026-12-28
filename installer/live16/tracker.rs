// Atlas, offline minimap to terrain registration. Angle convention & wrapping from
// Genshin-Helper gh-cv/heading360.rs (6957c5df), MIT, see LICENSE-Helper.txt.
// Follow-view uses a clockwise minimap-to-reference transform. The compact
// correlation search below operates on Atlas tiles, without an external index.
use std::collections::VecDeque;
use std::io::{self, Read, Write};
#[allow(dead_code)]
mod gh514 {
    pub use gh_core::frame;
    pub use gh_cv::{heading360 as heading, minimap_tracker as state};
    pub mod adapter;
    pub mod hdr;
}
mod hybrid;
mod position56;
mod view;
mod worlds;
mod navigation52;
use gh514::heading::{shortest_angle_delta, wrap_angle_360};

#[derive(Default, Copy, Clone, Debug)]
struct Hit {
    x: f32,
    y: f32,
    r: f32,
    a: f32,
    score: f32,
}
struct Terrain {
    key: u32,
    w: usize,
    h: usize,
    pix: Vec<u8>,
    blocks: Vec<(u8, u8)>,
}
const BLOCK: usize = 16;
impl Terrain {
    fn new(key: u32, w: usize, h: usize, pix: Vec<u8>) -> Self {
        let stride = w.div_ceil(BLOCK);
        let mut blocks = vec![(255u8, 0u8); stride * h.div_ceil(BLOCK)];
        for (y, line) in pix.chunks_exact(w).enumerate() {
            for (x, group) in line.chunks(BLOCK).enumerate() {
                let (lo, hi) = &mut blocks[y / BLOCK * stride + x];
                for &v in group {
                    *lo = (*lo).min(v);
                    *hi = (*hi).max(v)
                }
            }
        }
        Self {
            key,
            w,
            h,
            pix,
            blocks,
        }
    }
    // A window whose entire luminance range is under 10 cannot attain
    // the minimum variance of 24. Skip only provably flat map blocks.
    fn runs(&self, x1: i32, x2: i32, y1: i32, y2: i32, border: i32, step: i32) -> Vec<(i32, i32)> {
        let mut runs = Vec::new();
        let stride = self.w.div_ceil(BLOCK);
        let n = BLOCK as i32;
        let mut y = y1;
        while y <= y2 {
            let last_y = y2.min(y + n - 1);
            let mut x = x1;
            let mut line = Vec::<(i32, i32)>::new();
            while x <= x2 {
                let last_x = x2.min(x + n - 1);
                let mut lo = 255u8;
                let mut hi = 0u8;
                'test: for j in (y - border) / n..=(last_y + border) / n {
                    for i in (x - border) / n..=(last_x + border) / n {
                        let (a, b) = self.blocks[j as usize * stride + i as usize];
                        lo = lo.min(a);
                        hi = hi.max(b);
                        if hi - lo >= 10 {
                            break 'test;
                        }
                    }
                }
                if hi - lo >= 10 {
                    if let Some(last) = line.last_mut().filter(|last| last.1 + 1 == x) {
                        last.1 = last_x
                    } else {
                        line.push((x, last_x))
                    }
                }
                x = last_x + 1;
            }
            while y <= last_y {
                for &(l, r) in &line {
                    let left = l + (x1 - l).rem_euclid(step);
                    if left <= r {
                        runs.push((y * self.w as i32 + left, y * self.w as i32 + r))
                    }
                }
                y += step
            }
        }
        runs
    }
}
struct Sample {
    u: f32,
    v: f32,
    p: f32,
}
struct Template {
    bias: f32,
    energy: f32,
    offset: [i32; 256],
    p: [f32; 256],
    n: usize,
    border: i32,
}
impl Template {
    fn new(s: &[Sample], w: usize, r: f32, angle: f32, n: usize) -> Self {
        let (sn, cs) = angle.to_radians().sin_cos();
        let n = n.min(s.len());
        let mut t = Self {
            bias: 0.,
            energy: 0.,
            offset: [0; 256],
            p: [0.; 256],
            n,
            border: 0,
        };
        let avg = s[..n].iter().map(|q| q.p).sum::<f32>() / (n as f32);
        for (j, q) in s[..n].iter().enumerate() {
            let x = ((q.u * cs - q.v * sn) * r).round() as i32;
            let y = ((q.u * sn + q.v * cs) * r).round() as i32;
            t.border = t.border.max(x.abs()).max(y.abs());
            t.offset[j] = y * w as i32 + x;
            let p = (q.p - avg).clamp(-48., 48.);
            t.p[j] = p;
            t.energy += p * p;
            t.bias += p;
        }
        t.energy -= t.bias * t.bias / n as f32;
        t
    }
    #[inline(always)]
    fn score(&self, buf: &[u8], k: i32) -> f32 {
        let (mut sum, mut sq, mut dot) = (0f32, 0f32, 0f32);
        for j in 0..self.n {
            let b = buf[(k + self.offset[j]) as usize] as f32;
            sum += b;
            sq += b * b;
            dot += b * self.p[j]
        }
        let var = sq - sum * sum / self.n as f32;
        if var < 24. * self.n as f32 || self.energy < 1. {
            return -1.;
        }
        (dot - sum * self.bias / self.n as f32) / (self.energy * var).sqrt()
    }
}
fn keep(v: &mut Vec<Hit>, h: Hit, k: usize) {
    if h.score < 0.24 || (v.len() >= k && h.score <= v.last().unwrap().score) {
        return;
    }
    if let Some(i) = v.iter().position(|b| {
        (h.x - b.x).powi(2) + (h.y - b.y).powi(2) < (h.r * 0.24).max(2.).powi(2)
            && shortest_angle_delta(h.a.into(), b.a.into()).abs() < 32.
            && (h.r / b.r).ln().abs() < 0.20
    }) {
        if v[i].score >= h.score {
            return;
        }
        v.remove(i);
    }
    let at = v.partition_point(|b| b.score > h.score);
    v.insert(at, h);
    if v.len() > k {
        v.pop();
    }
}
struct Search<'a> {
    t: &'a Terrain,
    s: &'a [Sample],
    cx: f32,
    cy: f32,
    span: f32,
    base: f32,
    sweep: f32,
}
impl<'a> Search<'a> {
    fn coarse(&self, r: f32) -> Vec<Hit> {
        let mut hits = Vec::new();
        let w = self.t.w as i32;
        let h = self.t.h as i32;
        let b = (r * 0.98).ceil() as i32 + 1;
        let x1 = b.max((self.cx - self.span).round() as i32);
        let x2 = (w - 1 - b).min((self.cx + self.span).round() as i32);
        let y1 = b.max((self.cy - self.span).round() as i32);
        let y2 = (h - 1 - b).min((self.cy + self.span).round() as i32);
        if x1 > x2 || y1 > y2 {
            return hits;
        }
        let wide = self.span > 250.;
        let full = self.sweep >= 179.;
        let steps = if full {
            24
        } else {
            (self.sweep / 5.).ceil() as i32
        };
        // A river bend can be just one pixel wide at overview scale.
        // Keep the full grid on the north-up pass, never on a rotation sweep.
        let step = if wide && self.sweep == 0. && r <= 24. {
            1.
        } else if wide {
            (r / 12.).round().max(1.)
        } else {
            (r / if full { 28. } else { 16. }).round().max(1.)
        } as i32;
        let runs = if wide {
            self.t.runs(x1, x2, y1, y2, b, step)
        } else {
            (y1..=y2)
                .step_by(step as usize)
                .map(|y| (y * w + x1, y * w + x2))
                .collect()
        };
        for a in -steps..=steps {
            if a == steps && full {
                continue;
            }
            let angle = self.base
                + if steps == 0 {
                    0.
                } else {
                    self.sweep * (a as f32) / (steps as f32)
                };
            let q = Template::new(self.s, self.t.w, r, angle, 16);
            let t = Template::new(self.s, self.t.w, r, angle, 72);
            let min = if wide { 0.40 } else { 0.28 };
            for &(start, end) in &runs {
                let mut k = start;
                while k <= end {
                    if q.score(&self.t.pix, k) > min {
                        let score = t.score(&self.t.pix, k);
                        if score > 0.34 {
                            keep(
                                &mut hits,
                                Hit {
                                    x: (k % w) as f32,
                                    y: (k / w) as f32,
                                    r,
                                    a: angle,
                                    score,
                                },
                                if wide { 18 } else { 6 },
                            )
                        }
                    }
                    k += step;
                }
            }
        }
        hits
    }
    fn improve(&self, start: Hit, inc: f32, da: f32, z: f32, steps: i32, n: usize) -> Hit {
        let mut best = Hit {
            score: -1.,
            ..start
        };
        let w = self.t.w as i32;
        let h = self.t.h as i32;
        let angles = if self.sweep == 0. { 0 } else { steps };
        for rot in -angles..=angles {
            let a = start.a + rot as f32 * da;
            for j in -steps..=steps {
                let r = start.r * (1. + j as f32 * z);
                let t = Template::new(self.s, self.t.w, r, a, n);
                let b = t.border;
                for dy in -steps..=steps {
                    let y = (start.y + dy as f32 * inc).round() as i32;
                    if y < b || y >= h - b {
                        continue;
                    }
                    for dx in -steps..=steps {
                        let x = (start.x + dx as f32 * inc).round() as i32;
                        if x < b || x >= w - b {
                            continue;
                        }
                        let score = t.score(&self.t.pix, y * w + x);
                        if score > best.score {
                            best = Hit {
                                x: x as f32,
                                y: y as f32,
                                r,
                                a,
                                score,
                            }
                        }
                    }
                }
            }
        }
        best
    }
    fn solve(&self, radii: &[f32]) -> Option<(Hit, f32)> {
        let mut list = Vec::new();
        let wide = self.span > 250.;
        let full = self.sweep >= 179.;
        if !wide && !full && self.span < 48. {
            let start = Hit {
                x: self.cx.round(),
                y: self.cy.round(),
                r: radii[0],
                a: self.base,
                score: 0.,
            };
            let m = self.improve(start, 1., 2., 0.015, 1, 160);
            if m.score > 0.93 {
                return Some((m, 0.2));
            }
        }
        let jobs = if wide || full && self.span > 80. {
            std::thread::available_parallelism()
                .map(|n| (n.get() / 2).clamp(1, 4))
                .unwrap_or(1)
        } else {
            1
        };
        let mut add = |hs: Vec<Hit>| {
            for h in hs {
                keep(&mut list, h, if wide { 24 } else { 8 })
            }
        };
        if jobs > 1 && radii.len() > 1 {
            std::thread::scope(|scope| {
                for group in radii.chunks(jobs) {
                    let batch = group
                        .iter()
                        .map(|&r| scope.spawn(move || self.coarse(r)))
                        .collect::<Vec<_>>();
                    for runner in batch {
                        if let Ok(rows) = runner.join() {
                            add(rows)
                        }
                    }
                }
            });
        } else {
            for &r in radii {
                add(self.coarse(r))
            }
        }
        let mut rank = Vec::new();
        for hit in list {
            let m = self.improve(
                hit,
                (hit.r / if wide { 20. } else { 40. }).round().max(1.),
                if full { 1.9 } else { 2. },
                if wide { 0.052 } else { 0.026 },
                2,
                112,
            );
            keep(&mut rank, m, 5);
        }
        let mut finals = Vec::new();
        for m in rank {
            let k = self.improve(m, (m.r / 70.).round().max(1.), 1.4, 0.019, 2, 218);
            keep(&mut finals, k, 5);
        }
        for m in &mut finals {
            *m = self.improve(*m, 1., 0.5, 0.008, 1, 256);
        }
        finals.sort_by(|a, b| b.score.total_cmp(&a.score));
        let best = *finals.first()?;
        let rival = finals.iter().find(|h| {
            (h.x - best.x).hypot(h.y - best.y) > best.r * 0.65
                || shortest_angle_delta(h.a.into(), best.a.into()).abs() > 50.
        });
        Some((best, best.score - rival.map_or(0., |h| h.score)))
    }
}
fn u(b: &[u8], i: usize) -> u32 {
    u32::from_le_bytes(b[i..i + 4].try_into().unwrap())
}
fn f(b: &[u8], i: usize) -> f32 {
    f32::from_bits(u(b, i))
}
fn rpc(maps: &mut VecDeque<Terrain>, data: &[u8]) -> Option<String> {
    if data.len() < 16 {
        return None;
    }
    let op = u(data, 0);
    let key = u(data, 4);
    let a = u(data, 8) as usize;
    let b = u(data, 12) as usize;
    if op == 16 {
        if !(16..=12000).contains(&a)
            || !(16..=12000).contains(&b)
            || a * b > 26_000_000
            || data.len() != 16 + a * b
        {
            return None;
        }
        maps.retain(|t| t.key != key);
        maps.push_front(Terrain::new(key, a, b, data[16..].to_vec()));
        while maps.len() > 16 || maps.iter().map(|m| m.pix.len()).sum::<usize>() > 60_000_000 {
            maps.pop_back();
        }
        return Some("{\"stored\":true}".into());
    }
    if op != 17
        || !(80..=320).contains(&a)
        || !(1..=16).contains(&b)
        || data.len() != 36 + b * 4 + a * 12
    {
        return None;
    }
    let Some(index) = maps.iter().position(|m| m.key == key) else {
        return Some("{\"missing\":true}".into());
    };
    maps.swap(0, index);
    let valid = |i: usize| f(data, i).is_finite() && f(data, i).abs() <= 50000.;
    if !(16..data.len()).step_by(4).all(valid) {
        return None;
    }
    let mut samples = Vec::with_capacity(a);
    for q in (36 + b * 4..data.len()).step_by(12) {
        let (u, v, p) = (f(data, q), f(data, q + 4), f(data, q + 8));
        if u * u + v * v > 0.93 || !(0.0..=500.).contains(&p) {
            return None;
        }
        samples.push(Sample { u, v, p });
    }
    let rs = (0..b).map(|i| f(data, 36 + i * 4)).collect::<Vec<_>>();
    if rs.iter().any(|r| !(3.0..=1800.).contains(r)) {
        return None;
    }
    let s = Search {
        t: &maps[0],
        s: &samples,
        cx: f(data, 16),
        cy: f(data, 20),
        span: f(data, 24).clamp(1., 30000.),
        base: f(data, 28),
        sweep: f(data, 32).clamp(0., 180.),
    };
    Some(match s.solve(&rs) {
        Some((m, gap)) => format!(
            "{{\"x\":{},\"y\":{},\"r\":{},\"a\":{},\"score\":{},\"margin\":{}}}",
            m.x,
            m.y,
            m.r,
            wrap_angle_360(m.a as f64),
            m.score,
            gap
        ),
        None => "{\"lost\":true}".into(),
    })
}
fn run() -> io::Result<()> {
    let mut maps = VecDeque::new();
    let mut helper = gh514::adapter::Session::new(0);
    let mut hybrid = hybrid::Session::default();
    let mut position = position56::Session::default();
    let mut worlds = worlds::Worlds::default();
    let mut cave = navigation52::Floors::default();
    let mut floors = hybrid::FloorCheck::default();
    let mut input = io::stdin().lock();
    let mut out = io::stdout().lock();
    loop {
        let mut header = [0u8; 4];
        input.read_exact(&mut header)?;
        let len = u32::from_le_bytes(header) as usize;
        if !(16..=26_000_016).contains(&len) {
            return Ok(());
        }
        let mut body = vec![0u8; len];
        input.read_exact(&mut body)?;
        let result = if u(&body, 0) == 24 {
            position.packet(&body)
        } else if u(&body, 0) == 18 {
            helper.packet(&body)
        } else if u(&body, 0) == 19 {
            hybrid.packet(&maps, &body)
        } else if u(&body, 0) == 23 {
            cave.query(&maps, &body)
        } else if matches!(u(&body, 0), 20 | 22) {
            worlds.packet(&body)
        } else if u(&body, 0) == 21 {
            floors.packet(&body)
        } else {
            if u(&body, 0) == 16 {
                hybrid.invalidate(u(&body, 4));
            }
            rpc(&mut maps, &body)
        };
        writeln!(out, "{}", result.as_deref().unwrap_or("{\"error\":true}"))?;
        out.flush()?;
    }
}
#[unsafe(no_mangle)]
pub extern "C" fn atlas_engine() -> i32 {
    let _ = run();
    0
}

// SAFETY: WGC supplies a writable, non-null, exclusively borrowed 65536-byte table.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn atlas_hdr(raw_white: u32, dst: *mut u8, len: usize) -> i32 {
    if dst.is_null() || len != 65_536 {
        return 0;
    }
    let table = unsafe { std::slice::from_raw_parts_mut(dst, len) };
    gh514::hdr::fill_table(raw_white, table);
    1
}

// SAFETY: Atlas pins a read-only BGRA32 crop during the call. The output
// doubles are disjoint from the bitmap. The bitmap is never retained.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn atlas_cone(
    src: *const u8,
    side: i32,
    stride: i32,
    prior: f64,
    deg: *mut f64,
    conf: *mut f64,
    body: *mut f64,
    body_conf: *mut f64,
) -> i32 {
    if src.is_null()
        || deg.is_null()
        || conf.is_null()
        || body.is_null()
        || body_conf.is_null()
        || !(40..=1024).contains(&side)
        || !(side * 4..=8192).contains(&stride)
    {
        return 0;
    }
    let bytes = unsafe { std::slice::from_raw_parts(src, (stride * side) as usize) };
    let prior = (0.0..360.0).contains(&prior).then_some(prior);
    use ndarray::{ArrayView3, ShapeBuilder, s};
    let size = side as usize;
    let Ok(bgra) = ArrayView3::from_shape((size, size, 4).strides((stride as usize, 4, 1)), bytes)
    else {
        return 0;
    };
    // GDI may leave A unset. Supply BGR to both original detectors.
    let bgr = bgra.slice(s![.., .., 0..3]);
    let arrow = gh514::heading::extract_player_arrow_360(bgr);
    unsafe {
        *deg = -1.0;
        *conf = 0.0;
        *body = arrow.heading_deg.unwrap_or(-1.0);
        *body_conf = arrow.confidence;
    }
    let cone = gh514::heading::extract_camera_view_cone_with_prior(bgr, prior);
    if let Some(yaw) = cone.heading_deg {
        let quality = cone.confidence;
        let trusted = cone.method.is_trusted();
        if yaw.is_finite() && quality.is_finite() && (trusted || quality >= 0.42) {
            unsafe {
                *deg = yaw;
                *conf = quality;
            }
            return if trusted { 2 } else { 1 };
        }
    }
    0
}
