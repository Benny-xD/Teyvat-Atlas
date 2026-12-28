//! Adapter for the original MIT Genshin-Helper 5.15.0 tracking stack.
//! One worker and one continuous tracker per LIVE session. Never send HUD
//! pixels to the renderer or expose this packet through the HTTP endpoint.
use super::{u, worlds};
use gh_core::{
    frame::{FrameView, PixelFormat},
    npz::{NpyArray, NpzArchive},
    traits::{OcrProvider, TileProvider, UndergroundOverlaySource},
};
use gh_cv::{
    global_relocator::TeyvatGlobalRelocator,
    locator::{LocatorPaths, MapLocator},
    map_state::MapScreenStateMachine,
    minimap_tracker::{
        HybridMinimapTracker, MinimapMode, MinimapPose, MinimapTrackerConfig, TrackerState,
    },
    teleport_select::{is_teleport_panel_open, read_teleport_selection},
    tile_cache::{LruTerrainTileCache, TileCacheConfig},
};
use ndarray::Array3;
use serde_json::{Value, json};
use std::{
    env, fs,
    path::{Path, PathBuf},
    sync::{Arc, OnceLock},
};

// The desktop companion already has the Windows OCR engine. Only the small
// region and floor labels selected by the locator cross this synchronous FFI.
type Reader = extern "C" fn(*const u8, i32, i32, i32, *mut u8, i32) -> i32;
static OCR: OnceLock<Reader> = OnceLock::new();
#[unsafe(no_mangle)]
pub extern "C" fn atlas_ocr56(read: Reader) {
    let _ = OCR.set(read);
}
struct Labels(Reader);
impl OcrProvider for Labels {
    fn recognize_text(&self, frame: FrameView<'_>) -> gh_core::CoreResult<String> {
        let mut buf = [0_u8; 4096];
        if frame.format != PixelFormat::Bgr8 || frame.stride > 32768
            || frame.height > 4096 || frame.width > 4096
            || frame.stride < frame.width as usize * 3
            || frame.data.len() < frame.height as usize * frame.stride {
            return Ok(String::new());
        }
        let n = (self.0)(frame.data.as_ptr(), frame.width as i32, frame.height as i32,
            frame.stride as i32, buf.as_mut_ptr(), buf.len() as i32);
        Ok(String::from_utf8_lossy(buf.get(..n as usize).unwrap_or_default()).into_owned())
    }
}

struct Content {
    paths: Value,
    images: Value,
    media: PathBuf,
}
fn bounded(p: &Path, limit: u64) -> Option<Vec<u8>> {
    let m = fs::metadata(p).ok()?;
    if m.is_file() && m.len() > 0 && m.len() <= limit {
        fs::read(p).ok()
    } else {
        None
    }
}
impl TileProvider for Content {
    fn request_tile(&self, id: i32, z: i32, x: i32, y: i32, _: bool) -> Option<Vec<u8>> {
        if !(-4..=0).contains(&z) || x < 0 || y < 0 {
            return None;
        }
        let tile = Path::new(self.paths.get(id.to_string())?["tiles"].as_str()?);
        let suffix = if z == 0 {
            "P0".into()
        } else {
            format!("N{}", -z)
        };
        bounded(&tile.join(format!("{x}_{y}_{suffix}.webp")), 2_000_000)
    }
}
impl UndergroundOverlaySource for Content {
    fn get_cached_overlay_bytes(&self, id: i32, key: &str) -> Option<Vec<u8>> {
        let (g, f) = key.split_once(':')?;
        let (g, f) = (g.parse::<i32>().ok()?, f.parse::<i32>().ok()?);
        if let Some(name) = self
            .images
            .get(format!("{id}_{g}:{f}"))
            .and_then(Value::as_str)
            && name.len() == 64
            && name.bytes().all(|v| v.is_ascii_hexdigit())
            && let Some(data) = bounded(&self.media.join(format!("{name}.img")), 25_000_000)
        {
            return Some(data);
        }
        None
    }
    fn get_overlay_bytes(&self, id: i32, key: &str, _: bool) -> Option<Vec<u8>> {
        self.get_cached_overlay_bytes(id, key)
    }
}
fn path(key: &str) -> Option<PathBuf> {
    env::var_os(key)
        .filter(|s| !s.is_empty())
        .map(PathBuf::from)
        .filter(|p| p.is_absolute())
}
// Derive the raster format exclusively from the local
// versioned Atlas tile installation. Retain the generated index between runs.
fn atlas_npz(paths: &Value, out: &Path) -> Option<()> {
    let mut archive = NpzArchive::new();
    for id in [2, 7, 9, 34, 36, 37, 40] {
        if paths.get(id.to_string()).is_none() {
            continue;
        }
        let (mut r, _) = worlds::raster(id)?;
        // Drop strictly empty outer tiles, maintaining the raster's world origin.
        let (h,w)=r.gray.dim();
        let data=r.gray.as_slice()?;
        let (mut top,mut left,mut right,mut bottom)=(h,w,0,0);
        for (y,row) in data.chunks_exact(w).enumerate(){
            if let Some(first)=row.iter().position(|v|*v!=0){
                top=top.min(y);bottom=y+1;left=left.min(first);
                right=right.max(row.iter().rposition(|v|*v!=0)?+1);
            }
        }
        if bottom>top && right>left {
            top=top/256*256;left=left/256*256;right=right.div_ceil(256)*256;bottom=bottom.div_ceil(256)*256;
            if (top,left,right,bottom)!=(0,0,w,h) {
                r.gray=r.gray.slice(ndarray::s![top..bottom,left..right]).to_owned();
                r.meta[0]+=(left/256) as f64;
                r.meta[1]+=(top/256) as f64;
            }
        }
        let dims = r.gray.shape().to_vec();
        archive.insert(
            format!("map_{id}_gray"),
            NpyArray::from_u8(dims, r.gray.into_raw_vec_and_offset().0).ok()?,
        );
        archive.insert(
            format!("map_{id}_meta"),
            NpyArray::from_f32(vec![5], r.meta.map(|v| v as f32).to_vec()).ok()?,
        );
    }
    archive.write_file_atomic(out).ok()
}
include!("live570.rs");

struct Active {
    tracker: HybridMinimapTracker,
    locator: Arc<MapLocator>,
    map_screen: MapScreenStateMachine,
    index: Arc<TeyvatGlobalRelocator>,
    last_full: f64,
    last_position: Option<(i32, f64, f64)>,
    last_point: Option<Value>,
    last_fix_at: f64,
    map_prior: Option<(i32, f64, f64)>,
    map_open: bool,
    anchored: bool,
    last_map: f64,
    panel: Panel570,
    rate: Rate570,
    recovery:Recovery571,
    warm:Warm580,
    masks:usize,
    route:Value,
    transition:bool,
    last_clock: f64,
    manual: Option<(i32, i32)>,
}
impl Active {
    fn load(follow: bool) -> Option<Self> {
        let base = path("ATLAS_POSITION_56")?;
        // Use only the Atlas tile catalogue and its local, versioned cache.
        // Keep legacy templates and indexes out of the first frame after upgrade.
        let cache = base.join("atlas570");
        fs::create_dir_all(&cache).ok()?;
        let paths: Value = serde_json::from_str(&env::var("ATLAS_WORLDS_514").ok()?).ok()?;
        let content = Arc::new(Content {
            paths,
            media: path("ATLAS_MEDIA_56")?,
            images: serde_json::from_slice(&fs::read(base.join("floors.json")).ok()?).ok()?,
        });
        let masks=masks570(&content,&cache);
        let data = &cache;
        let terrain = data.join("terrain_n2_v4.npz");
        if !terrain.is_file() {
            atlas_npz(&content.paths, &terrain)?
        }
        let mut locator = MapLocator::with_paths(
            LocatorPaths {
                db_path: Some(base.join("atlas.json")),
                terrain_npz_path: Some(terrain.clone()),
                cave_masks_npz_path: Some(data.join("cave_masks_v4.npz")),
                ui_anchors_npz_path: Some(data.join("ui_anchors_v4.npz")),
                legacy_underground_db_path: Some(data.join("underground_db.json")),
            },
            OCR.get().map(|&f| Arc::new(Labels(f)) as Arc<dyn OcrProvider>),
        );
        if !locator.has_terrain_for_map(2) || locator.map_meta(2).is_none() {
            return None;
        }
        let index = Arc::new(TeyvatGlobalRelocator::from_terrain_data_with_npz(
            locator.terrain_data(),
            Some(terrain.clone()),
            Some(cache.join("teyvat_global_index_v4.npz")),
            true,
            false,
        ));
        locator.set_global_relocator(Some(index.clone()));
        index.warmup_async();
        index.warmup_region_classifier_async();
        // A first visit should not spend a whole classifier cycle just
        // requesting an index we already have on disk.
        for id in [7, 9, 34, 36, 37, 40] {
            if index.submap_cache_path(id).is_file() {
                index.warmup_map_async(id);
            }
        }
        let tiles = LruTerrainTileCache::from_config(TileCacheConfig {
            max_tiles: 72,
            tile_size: 256,
            npz_path: Some(terrain),
            use_default_npz: false,
            disk_cache_dir: Some(cache.join("tiles")),
            terrain_data: locator.terrain_data().clone(),
            tile_provider: Some(content.clone()),
            async_fetch: true,
        })
        .ok()?.local_tiles580();
        let mut tracker =
            HybridMinimapTracker::new(Arc::new(tiles), MinimapTrackerConfig::production_defaults())
                .ok()?
                .with_multimap_db(locator.multimap_db_arc())
                .with_ug_provider(content)
                .with_global_relocator(index.clone())
                .with_paimon_cache_path(cache.join("paimon_tpl.npz"));
        tracker.set_initial_minimap_mode(if follow {
            MinimapMode::FollowView
        } else {
            MinimapMode::LockDirection
        });
        tracker.set_live_clock(true);
        tracker.require_terrain_confirmation();
        Some(Self {
            warm:Warm580::new(&tracker.tile_cache),
            tracker,
            locator: Arc::new(locator),
            map_screen: MapScreenStateMachine::with_anchors_path(Some(&data.join("ui_anchors_v4.npz"))),
            index,
            last_full: -10.,
            last_position: None,
            last_point: None,
            last_fix_at: -100.,
            map_prior: None,
            map_open: false,
            anchored: false,
            last_map: -10.,
            panel:Panel570::default(),
            rate:Rate570::default(),
            recovery:Recovery571::default(),
            masks,
            route:fs::read(base.join("route570.json")).ok().and_then(|b|serde_json::from_slice(&b).ok()).unwrap_or_default(),
            transition:false,
            last_clock: 0.,
            manual: None,
        })
    }
    fn level(&self, id: i32, ug: bool, f: Option<i32>) -> Option<String> {
        if !ug {
            return Some("land".into());
        }
        let fid = f?;
        let group = self.locator.multimap_db().resolve_floor_group_id(id, fid)?;
        Some(format!("f{group}-{fid}"))
    }
    fn map(&mut self, img: FrameView<'_>, t: f64) -> Option<Value> {
        if !self.map_open {
            self.map_prior = self.last_position.filter(|_| t - self.last_fix_at <= 1.8);
            self.map_screen.reset();
            self.map_open = true;
            self.anchored = false;
            self.last_map = -10.;
            self.panel.reset(&mut self.tracker);
        }
        self.tracker.pause(Some(t), "map_m_open", 0.).ok()?;
        let (h, w) = (img.height as usize, img.width as usize);
        let bgr = Array3::from_shape_fn((h, w, 3), |(y, x, c)| img.data[(y * w + x) * 4 + c]);
        let check = self.map_screen.is_map_m_open(Some(bgr.view()));
        let slider = check.slider_res.as_ref().filter(|_| check.is_open);
        if is_teleport_panel_open(bgr.view()) {
            self.panel.inspect(&mut self.tracker,&self.locator,bgr,slider,t);
            return Some(json!({"map":true,"panel570":self.panel.generation,"reads570":self.panel.reads,"selected570":self.panel.solved}));
        }
        // Losing the panel on an open map is a cancellation. A blank
        // transition, in contrast, is where departure can be confirmed.
        if check.is_open && self.panel.open {self.panel.reset(&mut self.tracker);}
        if check.is_open && !self.anchored && t - self.last_map >= 0.30 {
            self.last_map = t;
            if let Some(p) = self.locator.locate_player(bgr.view(), false, slider)
                && p.detected
                && p.has_world_coords
                // The cyan edge indicator points towards a player outside the
                // viewport. Its pixel location is not a map coordinate.
                && p.pixel_x.min(w as f64 - p.pixel_x) >= h as f64 * 0.15
                && p.pixel_y.min(h as f64 - p.pixel_y) >= h as f64 * 0.125
                && let (Some(id), Some(x), Some(y)) = (p.map_id, p.world_x, p.world_y)
                && x.is_finite()
                && y.is_finite()
                && self.map_prior.is_none_or(|(m, a, b)| m == id && (a-x).hypot(b-y) <= 64.)
                && let Some(level) = self.level(id, p.is_underground, p.floor_id)
            {
                self.tracker
                    .set_map_m_anchor(
                        id,
                        x,
                        y,
                        p.is_underground,
                        p.floor_id,
                        &p.floor_name,
                        Some(t),
                    )
                    .ok()?;
                self.anchored = true;
                return Some(
                    json!({"map":true,"id":id,"x":x,"y":y,"level":level,"method":"map_m_anchor"}),
                );
            }
        }
        Some(json!({"map":true}))
    }
    fn result(&mut self, p: MinimapPose) -> Value {
        let method = p.match_method.as_str();
        let heading = p.stationary && matches!(method, "stationary_skip" | "heading_fast");
        let mut out = json!({"state":p.state.as_str(),"method":method,"ready":self.index.is_ready(),
            "reason":p.reason,"shared":false,"visible":p.paimon_score>=0.25,
            "hud565":p.paimon_score>=0.70 && p.state==TrackerState::Tracking
                && !method.contains("pause") && p.reason.as_deref()!=Some("blank_or_flash_frame")});
        if method=="teleport_target_trusted" {
            self.last_point=None; self.last_position=None;
            out["state"]=json!("LOST");out["visible"]=json!(false);return out;
        }
        if p.state != TrackerState::Tracking || (!p.should_broadcast_web && !heading) {
            if p.state!=TrackerState::Tracking {self.last_point=None;}

            return out;
        }
        let (Some(id), Some(x), Some(y)) = (p.map_id, p.world_x, p.world_y) else {
            return out;
        };
        let Some(level) = self.level(id, p.is_underground, p.floor_id) else {
            return out;
        };
        if !x.is_finite()
            || !y.is_finite()
            || !p.confidence.is_finite()
            || !p.span_world.is_finite()
        {
            return out;
        }
        if heading && !p.should_broadcast_web {
            // Keep the last confirmed coordinates while only the
            // camera is moving. Never use a rejected or pre-transition point.
            if let Some(mut point) = self.last_point.clone()
                && point["id"].as_i64()==Some(id as i64)
                && point["level"].as_str()==Some(level.as_str()) {
                point["body"] = json!(p.body_heading.or(p.view_heading));
                point["angle"] = json!(p.camera_heading.or(p.view_heading));
                point["rotation"] = json!(p.map_rotation_deg);
                point["jump"] = json!(false);
                point["headingOnly"] = json!(method == "heading_fast");
                out["visible"] = json!(true);
                out["point"] = point;
                self.last_fix_at = self.last_clock;
            }
            return out;
        }
        let jump = self.transition || self
            .last_position
            .is_some_and(|(m, a, b)| m != id || (x - a).hypot(y - b) > 130.);
        self.transition=false;
        if !heading {
            let distance=self.last_position.map_or(0.,|(_,a,b)|(x-a).hypot(y-b));
            self.rate.movement571(self.last_clock,distance,jump);
            if !p.is_underground && p.confidence>=0.78 && self.manual.is_none(){
                self.warm.observe(self.last_clock,id,x,y,jump);
            }else{self.warm.last=None;}
        }
        self.last_position = Some((id, x, y));
        self.last_fix_at = self.last_clock;
        out["visible"] = json!(true);
        out["point"] = json!({"id":id,"x":x,"y":y,"r":p.span_world*0.5,"level":level,"score":p.confidence,
            "body":p.body_heading.or(p.view_heading),"angle":p.camera_heading.or(p.view_heading),
            "rotation":p.map_rotation_deg,"jump":jump,"headingOnly":method=="heading_fast","mode":p.minimap_mode.as_str()});
        self.last_point = Some(out["point"].clone());
        out
    }
}

#[derive(Default)]
pub struct Session(Option<Active>);
impl Session {
    // Private little-endian wire format. op, kind, pixels w/h, viewport w/h,
    // monotonic ms, flags (gamepad, follow, resume, load), world and floor.
    pub fn packet(&mut self, b: &[u8]) -> Option<String> {
        if b.len() < 40 {
            return None;
        }
        let (kind, w, h, fw, fh, ms, flags) = (
            u(b, 4),
            u(b, 8),
            u(b, 12),
            u(b, 16),
            u(b, 20),
            u(b, 24),
            u(b, 28),
        );
        // Reject legacy search origins before they can change tracker state.
        let capture_ms=(flags>>16).min(255) as f64;
        let flags=flags&0xffff;
        if flags & !15 != 0 {
            return Some(json!({"ok":false,"reason":"unsupported_flags"}).to_string());
        }
        // Only local point IDs are accepted; the server creates route570.json
        // from the installed catalogue. Route candidates never set a pose.
        if kind==4 {
            let a=self.0.as_mut()?;
            if !(1..=17).contains(&w)||h!=1||b.len()!=40+w as usize*4{return None}
            let world=u(b,40) as i32;
            let mut hints=Vec::new();
            for ix in 1..w as usize {
                let key=format!("{}:{}",world,u(b,40+ix*4));
                if let Some(row)=a.route.get(key)
                    && let (Some(x),Some(y),Some(f))=(row[0].as_f64(),row[1].as_f64(),row[2].as_i64())
                    && x.is_finite() && y.is_finite() && f>0 && f<=i32::MAX as i64
                    && a.locator.multimap_db().resolve_floor_group_id(world,f as i32).is_some(){
                    hints.push((world,x,y,Some(f as i32)));
                }
            }
            let n=hints.len();a.tracker.set_route_ug_anchor_hints(hints);
            return Some(json!({"ok":true,"hints570":n}).to_string());
        }
        if kind > 3 || w > 8192 || h > 4320 || b.len() != 40 + (w * h * 4) as usize {
            return None;
        }
        if kind != 0 && (w < 32 || h < 32 || fw < w || fh < h || fw > 16384 || fh > 8640) {
            return None;
        }
        if self.0.is_none() {
            self.0 = Active::load(flags & 2 != 0)
        }
        let a = self.0.as_mut()?;
        if kind == 0 {
            return Some(json!({"ok":true,"masks570":a.masks,"maps":a.locator.multimap_db().maps.len(),"shared":false,"ready":a.index.is_ready()}).to_string());
        }
        let t = (ms as f64 / 1000.).max(a.last_clock + 0.0001);
        a.last_clock = t;
        let img = FrameView {
            width: w,
            height: h,
            stride: w as usize * 4,
            format: PixelFormat::Bgra8,
            data: &b[40..],
        };
        if kind == 3 {
            return a.map(img, t).map(|p| p.to_string());
        }
        let resumed = flags & 12 != 0 || a.map_open;
        if flags&4!=0 && !a.map_open {a.panel.reset(&mut a.tracker);}
        a.panel.receive(&mut a.tracker,t);
        if flags&8!=0 { a.transition=true; }

        if flags & 8 != 0 {
            a.tracker.on_loading_screen(Some(t)).ok()?;
        } else if flags & 4 != 0 && !a.map_open {
            a.tracker.pause(Some(t), "desktop", 0.).ok()?;
        }
        if resumed {
            a.last_full = -10.;a.rate=Rate570::default();a.recovery=Recovery571::default();a.warm.last=None;
            a.last_position = None;
            a.last_point = None;
        }
        a.map_open = false;
        let (mid, fid) = (u(b, 32) as i32, u(b, 36) as i32);
        if fid == -1 {
            a.tracker.clear_manual_floor_lock();
            a.manual = None;
        } else if (!a.tracker.manual_floor_locked() || a.manual != Some((mid, fid)))
            && let Some((m, x, y)) = a.last_position
            && mid == m
        {
            let floor = (fid > 0).then_some(fid);
            let name = floor
                .and_then(|id| a.locator.multimap_db().resolve_floor_label(mid, id))
                .unwrap_or_else(|| "G".into());
            a.tracker
                .set_manual_anchor(m, x, y, floor.is_some(), floor, &name, true, Some(t))
                .ok()?;
            a.manual = Some((mid, fid));
        }
        if kind == 1
            && a.recovery.last_ok && a.rate.headings571(t,a.last_full)
            && a.tracker.state() == TrackerState::Tracking
            && let Ok(rect) = a.tracker.minimap_capture_rect_active(fw, fh)
            && rect.x >= 0
            && rect.y >= 0
            && rect.x + rect.width <= w as i32
            && rect.y + rect.height <= h as i32
        {
            let i = rect.y as usize * img.stride + rect.x as usize * 4;
            let mm = FrameView {
                width: rect.width as u32,
                height: rect.height as u32,
                data: &img.data[i..],
                ..img
            };
            if let Some(p) = a.tracker.step_headings_only(Some(mm), Some(t)) {
                let mut out=a.result(p);
                let valid=out.get("point").is_some();
                let (delay,state)=a.recovery.observe(t,false,valid,0.,a.rate.period(),capture_ms,false);
                out["period570"]=json!((a.rate.interval571(t)*1000.).round() as u32);
                out["delay571"]=json!(delay);out["phase571"]=json!(state);
                out["capture571"]=json!(capture_ms as u32);
                return Some(out.to_string());
            }
        }
        let start=Instant::now();
        a.last_full = t;
        let p = if kind == 1 {
            a.tracker
                .step_from_hud(Some(img), fw, fh, Some(t), flags & 1 != 0, None)
        } else {
            a.tracker.step(Some(img), Some(t), None)
        }
        .ok()?;
        let elapsed=start.elapsed().as_secs_f64()*1000.;
        if p.match_method=="paimon_pause" && a.tracker.take_departure(t).is_some(){
            a.panel.departure=true;
            a.transition=true;
        }
        if p.state==TrackerState::Tracking {
            if !resumed && !a.transition {a.rate.record(t,elapsed,capture_ms);}
            if a.panel.open {a.panel.reset(&mut a.tracker);}
        }
        let pause=p.match_method.contains("pause")||p.reason.as_deref()==Some("blank_or_flash_frame");
        let mut out=a.result(p);
        let valid=out.get("point").is_some();
        let (delay,state)=a.recovery.observe(t,pause,valid,elapsed,a.rate.period(),capture_ms,true);
        out["delay571"]=json!(delay);
        out["phase571"]=json!(state);
        out["capture571"]=json!(capture_ms as u32);
        out["period570"]=json!((a.rate.interval571(t)*1000.).round() as u32);
        out["compute570"]=json!(elapsed.round() as u32);
        out["tiles580"]=json!(a.warm.requested);
        out["departure570"]=json!(a.panel.departure);
        Some(out.to_string())
    }
}
