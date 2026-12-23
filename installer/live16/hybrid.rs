//! HybridMinimapTracker runs inside the existing, per-LIVE matcher. Terrain
//! comes from Atlas' current raster only. A map/layer swap has its own key.
use super::{Terrain, f, u};
use gh_cv::{
    locator::TerrainRaster,
    minimap_tracker::{HybridMinimapTracker, MinimapTrackerConfig, TrackerState},
    tile_cache::{LruTerrainTileCache, TileCacheConfig},
};
use ndarray::{Array2, ArrayView3};
use serde_json::json;
use std::{collections::VecDeque, sync::Arc, time::Instant};

const SIZE: usize = 112;
const LOCAL: i32 = 2; // local metric plane, not a claim about the player's world
#[derive(Default)]
pub struct Session(Option<Active>);
struct Active {
    epoch: u32,
    key: u32,
    radius: f64,
    tracker: HybridMinimapTracker,
    start: Instant,
    last: (f64, f64, f64),
}
impl Active {
    fn new(t: &Terrain, epoch: u32, x: f64, y: f64, radius: f64) -> Option<Self> {
        // Atlas local terrain has two world units per pixel. Samples in Atlas
        // are centred at integer pixels, whereas gh-cv uses half-pixel centres.
        let raster = TerrainRaster {
            gray: Array2::from_shape_vec((t.h, t.w), t.pix.clone()).ok()?,
            meta: [0., 0., -1., 1., 1.],
        };
        let cache = LruTerrainTileCache::from_config(TileCacheConfig {
            max_tiles: 48,
            tile_size: 256,
            terrain_data: [(LOCAL, Arc::new(raster))].into(),
            use_default_npz: false,
            disk_cache_dir: Some("NUL/AtlasMemoryOnly".into()),
            npz_path: None,
            tile_provider: None,
            async_fetch: false,
        })
        .ok()?;
        let mut cfg = MinimapTrackerConfig::production_defaults();
        cfg.open_world_span_world = 2. * radius;
        // Only the final cross-checked pose is smoothed by the shared FSM.
        cfg.smoothing_alpha = 1.;
        let mut tracker = HybridMinimapTracker::new(cache, cfg).ok()?;
        tracker
            .set_manual_anchor(LOCAL, x, y, false, None, "G", false, Some(0.))
            .ok()?;
        Some(Self {
            epoch,
            key: t.key,
            radius,
            tracker,
            start: Instant::now(),
            last: (x, y, 0.),
        })
    }
}
impl Session {
    pub fn invalidate(&mut self, key: u32) {
        if self.0.as_ref().is_some_and(|s| s.key == key) {
            self.0 = None;
        }
    }
    // op, epoch, terrain key, channels, previous X/Y, radius, unit. All lengths
    // are in local raster pixels. A subfloor can have a nonstandard native zoom.
    pub fn packet(&mut self, maps: &VecDeque<Terrain>, b: &[u8]) -> Option<String> {
        if b.len() < 32 {
            return None;
        }
        let (epoch, key, channels) = (u(b, 4), u(b, 8), u(b, 12) as usize);
        if epoch == 0
            || key == 0
            || !matches!(channels, 1 | 3)
            || b.len() != 32 + channels * SIZE * SIZE
        {
            return None;
        }
        let Some(t) = maps.iter().find(|t| t.key == key) else {
            return Some(r#"{"missing":true}"#.into());
        };
        let (px, py, r, unit) = (f(b, 16), f(b, 20), f(b, 24), f(b, 28));
        if t.w > 2400
            || t.h > 2400
            || !(1.0..=32.).contains(&unit)
            || !(14.0..=230.).contains(&r)
            || !(r..=(t.w as f32 - r)).contains(&px)
            || !(r..=(t.h as f32 - r)).contains(&py)
        {
            return None;
        }
        let (x, y, radius) = (px as f64 * 2., py as f64 * 2., r as f64 * 2.);
        if self.0.as_ref().is_none_or(|a| {
            a.key != key
                || a.epoch != epoch
                || (a.radius / radius - 1.).abs() > 0.09
                || (x - a.last.0).hypot(y - a.last.1) > 16.
                || a.start.elapsed().as_secs_f64() - a.last.2 > 1.5
        }) {
            self.0 = Active::new(t, epoch, x, y, radius);
        }
        let a = self.0.as_mut()?;
        let now = 0.033 + a.start.elapsed().as_secs_f64();
        let gray;
        let pixels = if channels == 1 {
            gray = b[32..].iter().flat_map(|&p| [p, p, p]).collect::<Vec<_>>();
            gray.as_slice()
        } else {
            &b[32..]
        };
        let image = ArrayView3::from_shape((SIZE, SIZE, 3), pixels).ok()?;
        let Ok(p) = a.tracker.step_array3(Some(image), Some(now), None) else {
            self.0 = None;
            return Some(r#"{"lost":true}"#.into());
        };
        let (nx, ny) = (p.world_x.unwrap_or(f64::NAN), p.world_y.unwrap_or(f64::NAN));
        // A held pose, an unconfirmed jump or phase-only motion must never
        // produce a new Atlas fix or a pickup. The worker verifies terrain too.
        let absolute = matches!(
            p.match_method.as_str(),
            "hd_sobel_fast" | "hd_sobel" | "hd_sobel_resume" | "hd_sift" | "annulus_template"
        );
        let good = p.map_id == Some(LOCAL)
            && p.state == TrackerState::Tracking
            && absolute
            && p.confidence >= 0.34
            && (nx - x).hypot(ny - y) <= 60.;
        a.last = (nx, ny, now);
        let reply = json!({"ok":good,"x":nx/2.,"y":ny/2.,"confidence":p.confidence,
                         "method":p.match_method,"reason":p.reason});
        if !nx.is_finite() || !ny.is_finite() || p.state != TrackerState::Tracking {
            self.0 = None
        }
        Some(reply.to_string())
    }
}

// Separate from motion state. The incoming pair of patches already shares
// the measured rotation, radius, center and pixel grid of this minimap.
// The main FSM still requires confirmation before changing the active floor.
#[derive(Default)]
pub struct FloorCheck(Option<Active>);
impl FloorCheck {
    pub fn packet(&mut self, b: &[u8]) -> Option<String> {
        use ndarray::ArrayView2;
        const LEN: usize = SIZE * SIZE;
        if b.len() != 16 + 3 * LEN || u(b, 4) != SIZE as u32 || u(b, 8) != 0 || u(b, 12) != 0 {
            return None;
        }
        let patch = |n: usize| {
            ArrayView2::from_shape((SIZE, SIZE), &b[16 + n * LEN..16 + (n + 1) * LEN]).ok()
        };
        if self.0.is_none() {
            let terrain = Terrain::new(1, SIZE, SIZE, b[16 + LEN..16 + 2 * LEN].to_vec());
            self.0 = Active::new(&terrain, 1, 112., 112., 112.);
        }
        let result = self
            .0
            .as_mut()?
            .tracker
            .compare_surface_vs_underground_gray(
                patch(0)?,
                patch(1),
                patch(2),
                Some(1),
                "UG",
                None,
                false,
            );
        Some(json!({"surface":result.surface_score,"floor":result.underground_score}).to_string())
    }
}
