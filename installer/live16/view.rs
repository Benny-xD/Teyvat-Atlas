//! M-map tracking on the capture thread. Keep desktop pixels inside AtlasLive.
use gh_cv::view_tracker::{SliderScale, TrackerConfig, ViewTracker, ViewTransform};
use gh_cv::zoom_slider::ZoomSliderDetector;
use ndarray::{ArrayView3, ShapeBuilder};
use std::cell::RefCell;
thread_local! {
    static VIEW:RefCell<Option<ViewTracker>>=const{RefCell::new(None)};
}
// SAFETY: the C# caller pins its existing slider crop until we return.
// No full-screen buffer or pointer is retained.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn atlas_read_slider(
    src: *const u8,
    w: i32,
    h: i32,
    stride: i32,
    fw: i32,
    fh: i32,
    x: i32,
    y: i32,
    map: i32,
) -> f64 {
    if src.is_null()
        || !(15..=600).contains(&w)
        || !(15..=2160).contains(&h)
        || !(4 * w..=4096).contains(&stride)
        || !(640..=16384).contains(&fw)
        || !(400..=10000).contains(&fh)
        || !(0..=fw - w).contains(&x)
        || !(0..=fh - h).contains(&y)
    {
        return 0.;
    }
    let bytes = unsafe { std::slice::from_raw_parts(src, (stride * h) as usize) };
    let Ok(frame) = ArrayView3::from_shape(
        (h as usize, w as usize, 4).strides((stride as usize, 4, 1)),
        bytes,
    ) else {
        return 0.;
    };
    // The automatic M detector receives the original Helper probe rectangle.
    // Keep scale measurement separate from deciding if the map is open.
    if map == -1 {
        let (hit, _) = gh_cv::map_state::MapScreenStateMachine::is_slider_probe(
            Some(frame), fw as usize, fh as usize
        );
        return if hit { 1. } else { 0. };
    }
    let read =
        ZoomSliderDetector::detect_in_roi(frame, fw as usize, fh as usize, x as usize, y as usize);
    // Correlation alone can also accept a uniform white loading screen.
    let read = read
        .filter(|v| v.ccoeff >= 0.63 && v.match_score >= 0.965 && (0.08..=0.92).contains(&v.rho));
    ZoomSliderDetector::get_map_scale_for_dims(read.as_ref(), map, fw as usize, fh as usize)
        .unwrap_or(0.)
}
// SAFETY: As for atlas_cone, the managed caller pins BGRA32 and supplies a
// separate 3-double result. The transform describes the current frame relative
// to the previous crop, in units of one previous half-width.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn atlas_map_motion(
    src: *const u8,
    side: i32,
    stride: i32,
    reset: i32,
    cursor_x: f64,
    cursor_y: f64,
    map: i32,
    scale_hint: f64,
    out: *mut f64,
) -> i32 {
    if src.is_null()
        || out.is_null()
        || !(640..=2400).contains(&side)
        || !(side * 4..=16384).contains(&stride)
    {
        return 0;
    }
    let bytes = unsafe { std::slice::from_raw_parts(src, (stride * side) as usize) };
    let n = side as usize;
    let Ok(frame) = ArrayView3::from_shape((n, n, 4).strides((stride as usize, 4, 1)), bytes)
    else {
        return 0;
    };
    VIEW.with(|cell| {
        let mut state = cell.borrow_mut();
        let tracker =
            state.get_or_insert_with(|| ViewTracker::new_in_current_pool(TrackerConfig::default()));
        if reset != 0 {
            tracker.reset()
        }
        let d = side as f64;
        let cursor = ((0.0..d).contains(&cursor_x) && (0.0..d).contains(&cursor_y))
            .then_some((cursor_x, cursor_y));
        let slider = (scale_hint.is_finite() && scale_hint > 0. && scale_hint < 16.).then_some(
            SliderScale {
                map_id: map,
                scale: scale_hint,
            },
        );
        tracker.on_frame(frame, slider, cursor);
        let prediction = tracker.output().transform;
        tracker.seed_external_transform(
            ViewTransform {
                map_id: map,
                scale: 2. / d,
                tx: -1.,
                ty: -1.,
            },
            true,
        );
        if let Some(t) = prediction {
            let (x, y) = t.screen_to_world(d / 2., d / 2.);
            let scale = t.scale * d / 2.;
            if x.hypot(y) < 1.6 && (0.6..=1.6).contains(&scale) {
                unsafe {
                    out.write(x);
                    out.add(1).write(y);
                    out.add(2).write(scale);
                }
                return 1;
            }
        }
        0
    })
}
