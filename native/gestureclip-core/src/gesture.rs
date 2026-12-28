const MAX_PATTERN_SEGMENTS: usize = 8;
const ORTHOGONAL_NOISE_FACTOR: f64 = 1.25;
const DOMINANT_AXIS_FACTOR: f64 = 2.0;
const MINIMUM_LEG_FRACTION: f64 = 0.5;
const MAXIMUM_LEG_SLOPE_RATIO: f64 = 4.0;
const RELATIVE_LINE_TOLERANCE: f64 = 0.08;
const SEGMENT_NOISE_FRACTION: f64 = 0.5;
const LINEAR_SEGMENT_INTEGRAL_DIVISOR: f64 = 3.0;

#[repr(C)]
#[derive(Clone, Copy)]
pub struct GcGesturePoint {
    pub x: i32,
    pub y: i32,
    pub time_ticks: i64,
}

#[derive(Clone, Copy)]
struct Point {
    x: i32,
    y: i32,
}

#[derive(Clone, Copy)]
struct StrokeGeometry {
    start: Point,
    end: Point,
    max_distance_squared: i64,
    horizontal_span: i32,
    vertical_span: i32,
    left_tip: Point,
    right_tip: Point,
    left_tip_index: usize,
    right_tip_index: usize,
}

struct Options {
    trigger_threshold: i32,
    segment_threshold: i32,
}

fn square(value: i32) -> f64 {
    let value = value as f64;
    value * value
}

fn sign(value: f64) -> i32 {
    if value > 0.0 {
        1
    } else if value < 0.0 {
        -1
    } else {
        0
    }
}

fn point_at(points: &[GcGesturePoint], index: usize) -> Point {
    let point = points[index];
    Point { x: point.x, y: point.y }
}

fn distance(start: Point, end: Point) -> f64 {
    let dx = end.x as f64 - start.x as f64;
    let dy = end.y as f64 - start.y as f64;
    (dx * dx + dy * dy).sqrt()
}

/// Recognizes a mouse gesture exactly like the previous C# implementation.
/// Returns the pattern length written to pattern_out; is_valid_out receives the validity flag.
#[no_mangle]
pub extern "C" fn gc_recognize_gesture(
    points: *const GcGesturePoint,
    point_count: usize,
    trigger_threshold: i32,
    segment_threshold: i32,
    max_duration_ms: i32,
    min_gesture_points: i32,
    pattern_out: *mut u8,
    pattern_capacity: usize,
    is_valid_out: *mut u8,
) -> usize {
    if points.is_null() || pattern_out.is_null() || is_valid_out.is_null() {
        return 0;
    }

    let points = unsafe { std::slice::from_raw_parts(points, point_count) };
    let pattern = unsafe { std::slice::from_raw_parts_mut(pattern_out, pattern_capacity) };
    let is_valid = unsafe { &mut *is_valid_out };
    *is_valid = 0;

    if point_count == 0 || point_count < min_gesture_points.max(0) as usize {
        return 0;
    }

    let options = Options { trigger_threshold, segment_threshold };
    let first = points[0];
    let last = points[point_count - 1];
    let duration_ticks = last.time_ticks - first.time_ticks;
    if duration_ticks > max_duration_ms as i64 * 10_000 {
        return 0;
    }

    let geometry = analyze_stroke(points);
    let trigger = options.trigger_threshold as i64;
    if geometry.max_distance_squared < trigger * trigger {
        return 0;
    }

    if let Some(direction) = recognize_stable_straight_stroke(&geometry, &options) {
        *is_valid = 1;
        return write_pattern(pattern, &[direction]);
    }

    if let Some(chevron) = recognize_chevron(points, &options, &geometry) {
        *is_valid = 1;
        return write_pattern(pattern, &[chevron]);
    }

    let length = recognize_directions(points, &options, pattern);
    if length == 0 {
        return 0;
    }
    if length <= MAX_PATTERN_SEGMENTS {
        *is_valid = 1;
    }
    length
}

fn write_pattern(pattern: &mut [u8], value: &[u8]) -> usize {
    let length = value.len().min(pattern.len());
    pattern[..length].copy_from_slice(&value[..length]);
    length
}

fn analyze_stroke(points: &[GcGesturePoint]) -> StrokeGeometry {
    let first = point_at(points, 0);
    let last_index = points.len() - 1;
    let last = point_at(points, last_index);

    let mut min_x = first.x;
    let mut max_x = first.x;
    let mut min_y = first.y;
    let mut max_y = first.y;
    let mut left_tip = first;
    let mut right_tip = first;
    let mut left_tip_index = 0usize;
    let mut right_tip_index = 0usize;
    let mut max_distance_squared = 0i64;

    for index in 1..=last_index {
        let point = if index == last_index { last } else { point_at(points, index) };
        if point.x < min_x {
            left_tip = point;
            left_tip_index = index;
        }
        if point.x > max_x {
            right_tip = point;
            right_tip_index = index;
        }
        min_x = min_x.min(point.x);
        max_x = max_x.max(point.x);
        min_y = min_y.min(point.y);
        max_y = max_y.max(point.y);
        let dx = point.x as i64 - first.x as i64;
        let dy = point.y as i64 - first.y as i64;
        max_distance_squared = max_distance_squared.max(dx * dx + dy * dy);
    }

    StrokeGeometry {
        start: first,
        end: last,
        max_distance_squared,
        horizontal_span: max_x - min_x,
        vertical_span: max_y - min_y,
        left_tip,
        right_tip,
        left_tip_index,
        right_tip_index,
    }
}

fn recognize_stable_straight_stroke(geometry: &StrokeGeometry, options: &Options) -> Option<u8> {
    let dx = geometry.end.x - geometry.start.x;
    let dy = geometry.end.y - geometry.start.y;
    let allowed_orthogonal_noise = options.segment_threshold as f64 * ORTHOGONAL_NOISE_FACTOR;

    if (dx as i64).abs() >= options.trigger_threshold as i64
        && geometry.vertical_span as f64 <= allowed_orthogonal_noise
        && geometry.horizontal_span as f64 >= geometry.vertical_span as f64 * DOMINANT_AXIS_FACTOR
    {
        return Some(if dx < 0 { b'L' } else { b'R' });
    }

    if (dy as i64).abs() >= options.trigger_threshold as i64
        && geometry.horizontal_span as f64 <= allowed_orthogonal_noise
        && geometry.vertical_span as f64 >= geometry.horizontal_span as f64 * DOMINANT_AXIS_FACTOR
    {
        return Some(if dy < 0 { b'U' } else { b'D' });
    }

    None
}

fn recognize_directions(points: &[GcGesturePoint], options: &Options, pattern: &mut [u8]) -> usize {
    let mut previous = point_at(points, 0);
    let segment_threshold_squared = square(options.segment_threshold);
    let mut written = 0usize;
    let mut last_direction = 0u8;

    for index in 1..points.len() {
        let current = point_at(points, index);
        let dx = current.x - previous.x;
        let dy = current.y - previous.y;
        previous = current;

        if (dx as f64) * (dx as f64) + (dy as f64) * (dy as f64) < segment_threshold_squared {
            continue;
        }

        let direction = if dx.abs() >= dy.abs() {
            if dx < 0 { b'L' } else { b'R' }
        } else if dy < 0 {
            b'U'
        } else {
            b'D'
        };

        if written == 0 || last_direction != direction {
            if written == pattern.len() {
                break;
            }
            pattern[written] = direction;
            written += 1;
            last_direction = direction;
        }
    }

    written
}

fn recognize_chevron(points: &[GcGesturePoint], options: &Options, geometry: &StrokeGeometry) -> Option<u8> {
    if (geometry.end.y as f64 - geometry.start.y as f64).abs() < options.trigger_threshold as f64 {
        return None;
    }

    let minimum_leg_travel =
        options.segment_threshold.max(options.trigger_threshold) as f64 * MINIMUM_LEG_FRACTION;
    let start = geometry.start;
    let end = geometry.end;

    if chevron_matches(points, options, minimum_leg_travel, start, end, geometry.left_tip, geometry.left_tip_index) {
        return Some(b'<');
    }
    if chevron_matches(points, options, minimum_leg_travel, start, end, geometry.right_tip, geometry.right_tip_index) {
        return Some(b'>');
    }
    None
}

fn chevron_matches(
    points: &[GcGesturePoint],
    options: &Options,
    minimum_leg_travel: f64,
    start: Point,
    end: Point,
    tip: Point,
    tip_index: usize,
) -> bool {
    if tip_index == 0 || tip_index == points.len() - 1 {
        return false;
    }
    let first_vertical = tip.y as f64 - start.y as f64;
    let last_vertical = end.y as f64 - tip.y as f64;
    if sign(first_vertical) != sign(last_vertical) {
        return false;
    }
    if !is_diagonal(start, tip, minimum_leg_travel) || !is_diagonal(tip, end, minimum_leg_travel) {
        return false;
    }

    fits_leg(points, options, 0, tip_index, start, tip)
        && fits_leg(points, options, tip_index, points.len() - 1, tip, end)
}

fn is_diagonal(start: Point, end: Point, minimum_travel: f64) -> bool {
    let horizontal = (end.x as f64 - start.x as f64).abs();
    let vertical = (end.y as f64 - start.y as f64).abs();
    horizontal >= minimum_travel
        && vertical >= minimum_travel
        && horizontal <= vertical * MAXIMUM_LEG_SLOPE_RATIO
        && vertical <= horizontal * MAXIMUM_LEG_SLOPE_RATIO
}

fn fits_leg(
    points: &[GcGesturePoint],
    options: &Options,
    start_index: usize,
    end_index: usize,
    leg_start: Point,
    leg_end: Point,
) -> bool {
    let dx = leg_end.x as f64 - leg_start.x as f64;
    let dy = leg_end.y as f64 - leg_start.y as f64;
    let length = (dx * dx + dy * dy).sqrt();
    let inv_length = 1.0 / length;
    let tolerance = (options.segment_threshold as f64 * SEGMENT_NOISE_FRACTION)
        .max(length * RELATIVE_LINE_TOLERANCE);
    let mut furthest = 0.0f64;
    let mut previous_point = leg_start;
    let mut previous_deviation = 0.0f64;
    let mut path_length = 0.0f64;
    let mut deviation_integral = 0.0f64;

    for index in start_index + 1..=end_index {
        let point = point_at(points, index);
        let px = point.x as f64 - leg_start.x as f64;
        let py = point.y as f64 - leg_start.y as f64;
        let along = (px * dx + py * dy) * inv_length;
        let deviation = (px * dy - py * dx) * inv_length;
        if along < furthest - tolerance || along > length + tolerance {
            return false;
        }
        let segment_length = distance(previous_point, point);
        deviation_integral += segment_length
            * (previous_deviation * previous_deviation
                + previous_deviation * deviation
                + deviation * deviation)
            / LINEAR_SEGMENT_INTEGRAL_DIVISOR;
        path_length += segment_length;
        previous_point = point;
        previous_deviation = deviation;
        furthest = furthest.max(along);
    }

    deviation_integral <= tolerance * tolerance * path_length
}

#[cfg(test)]
mod tests {
    use super::*;

    fn points(coordinates: &[(i32, i32)]) -> Vec<GcGesturePoint> {
        coordinates
            .iter()
            .enumerate()
            .map(|(index, (x, y))| GcGesturePoint { x: *x, y: *y, time_ticks: index as i64 * 100_000 })
            .collect()
    }

    fn recognize(coordinates: &[(i32, i32)]) -> (String, bool) {
        let source = points(coordinates);
        let mut pattern = vec![0u8; source.len().max(1)];
        let mut valid = 0u8;
        let length = gc_recognize_gesture(
            source.as_ptr(), source.len(), 20, 16, 2000, 2,
            pattern.as_mut_ptr(), pattern.len(), &mut valid,
        );
        (String::from_utf8(pattern[..length].to_vec()).unwrap(), valid == 1)
    }

    #[test]
    fn recognizes_straight_and_turning_strokes() {
        assert_eq!(recognize(&[(0, 0), (40, 0)]), ("R".into(), true));
        assert_eq!(recognize(&[(0, 0), (-40, 0)]), ("L".into(), true));
        assert_eq!(recognize(&[(0, 0), (0, -40)]), ("U".into(), true));
        assert_eq!(recognize(&[(0, 0), (0, 40)]), ("D".into(), true));
        assert_eq!(recognize(&[(0, 0), (40, 0), (40, 40)]), ("RD".into(), true));
    }

    #[test]
    fn rejects_too_short_and_too_slow_strokes() {
        assert_eq!(recognize(&[(0, 0)]), (String::new(), false));
        let mut source = points(&[(0, 0), (40, 0)]);
        source[1].time_ticks = 2_500 * 10_000;
        let mut pattern = [0u8; 8];
        let mut valid = 0u8;
        let length = gc_recognize_gesture(
            source.as_ptr(), source.len(), 20, 16, 2000, 2,
            pattern.as_mut_ptr(), pattern.len(), &mut valid,
        );
        assert_eq!((length, valid), (0, 0));
    }

    #[test]
    fn recognizes_dense_chevron() {
        let coordinates: Vec<(i32, i32)> = (0..41)
            .map(|index| {
                let y: i32 = index as i32 * 4;
                let x = (y - 80).abs() + 40 + ((index % 3) as i32 - 1) * 2;
                (x, y)
            })
            .collect();
        assert_eq!(recognize(&coordinates), ("<".into(), true));
    }

    #[test]
    fn keeps_full_pattern_but_marks_more_than_eight_segments_invalid() {
        let make = |segments: usize| -> Vec<(i32, i32)> {
            (0..=segments)
                .map(|index| ((index % 2) as i32 * 40, (index / 2) as i32 * 40))
                .collect()
        };
        assert_eq!(recognize(&make(8)), ("RLRLRLRL".into(), true));
        assert_eq!(recognize(&make(9)), ("RLRLRLRLR".into(), false));
    }
}
