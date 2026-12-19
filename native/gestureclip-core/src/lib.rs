mod pinyin_ranges;

use pinyin_ranges::PINYIN_RANGES;

const MAX_SCAN_CHARS: usize = 2048;
const MAX_TARGET_LEN: usize = 64;

#[no_mangle]
pub extern "C" fn gc_pinyin_initials_len(text: *const u16, text_len: usize) -> usize {
    let text = unsafe { std::slice::from_raw_parts(text, text_len) };
    let mut count = 0;
    for unit in text.iter().take(MAX_SCAN_CHARS) {
        if is_ascii_alphanumeric(*unit) || initial_for_code_unit(*unit).is_some() {
            count += 1;
        }
    }
    count
}

#[no_mangle]
pub extern "C" fn gc_pinyin_initials(
    text: *const u16,
    text_len: usize,
    output: *mut u8,
    output_len: usize,
) -> usize {
    write_initials(text, text_len, output, output_len, MAX_SCAN_CHARS)
}

/// Number of UTF-16 code units needed for the full initial sequence.
#[no_mangle]
pub extern "C" fn gc_pinyin_initials_len_unbounded(
    text: *const u16,
    text_len: usize,
) -> usize {
    let text = unsafe { std::slice::from_raw_parts(text, text_len) };
    text.iter()
        .filter(|unit| is_ascii_alphanumeric(**unit) || initial_for_code_unit(**unit).is_some())
        .count()
}

/// Converts every UTF-16 code unit without the 2048-character search cap.
#[no_mangle]
pub extern "C" fn gc_pinyin_initials_unbounded(
    text: *const u16,
    text_len: usize,
    output: *mut u8,
    output_len: usize,
) -> usize {
    write_initials(text, text_len, output, output_len, usize::MAX)
}

fn write_initials(
    text: *const u16,
    text_len: usize,
    output: *mut u8,
    output_len: usize,
    scan_limit: usize,
) -> usize {
    let text = unsafe { std::slice::from_raw_parts(text, text_len) };
    let output = unsafe { std::slice::from_raw_parts_mut(output, output_len) };
    let mut written = 0;
    for unit in text.iter().take(scan_limit) {
        if written == output.len() {
            break;
        }
        if is_ascii_alphanumeric(*unit) {
            output[written] = (*unit as u8).to_ascii_lowercase();
            written += 1;
            continue;
        }
        if let Some(initial) = initial_for_code_unit(*unit) {
            output[written] = initial;
            written += 1;
        }
    }
    written
}

#[no_mangle]
pub extern "C" fn gc_pinyin_matches(
    text: *const u16,
    text_len: usize,
    initials: *const u16,
    initials_len: usize,
) -> u8 {
    let text = unsafe { std::slice::from_raw_parts(text, text_len) };
    let initials = unsafe { std::slice::from_raw_parts(initials, initials_len) };
    let mut target = [0u8; MAX_TARGET_LEN];
    let target_len = write_target(initials, &mut target);
    if target_len == 0 {
        return 0;
    }

    let target = &target[..target_len];
    let mut sequence = [0u8; MAX_SCAN_CHARS];
    let mut matched = 0usize;
    for unit in text.iter().take(MAX_SCAN_CHARS) {
        let next = if is_ascii_alphanumeric(*unit) {
            (*unit as u8).to_ascii_lowercase()
        } else if let Some(initial) = initial_for_code_unit(*unit) {
            initial
        } else {
            continue;
        };

        sequence[matched] = next;
        matched += 1;
        if matched >= target_len {
            if &sequence[matched - target_len..matched] == target {
                return 1;
            }
        }
    }
    0
}

/// Exposes one generated initial for tests and the C# GetInitial facade.
#[no_mangle]
pub extern "C" fn gc_pinyin_initial(code_unit: u16) -> u8 {
    initial_for_code_unit(code_unit).unwrap_or(0)
}

fn is_ascii_alphanumeric(unit: u16) -> bool {
    unit <= u8::MAX as u16 && (unit as u8).is_ascii_alphanumeric()
}

fn write_target(initials: &[u16], output: &mut [u8; MAX_TARGET_LEN]) -> usize {
    let mut written = 0;
    for unit in initials {
        if !is_ascii_alphanumeric(*unit) || written == output.len() {
            continue;
        }
        output[written] = (*unit as u8).to_ascii_lowercase();
        written += 1;
    }
    written
}

fn initial_for_code_unit(unit: u16) -> Option<u8> {
    let index = PINYIN_RANGES.partition_point(|range| range.1 < unit);
    PINYIN_RANGES
        .get(index)
        .filter(|range| range.0 <= unit)
        .map(|range| range.2)
}
#[cfg(test)]
mod tests {
    use super::*;

    fn initials(text: &str) -> String {
        let units: Vec<u16> = text.encode_utf16().collect();
        let length = gc_pinyin_initials_len(units.as_ptr(), units.len());
        let mut output = vec![0; length];
        let written = gc_pinyin_initials(units.as_ptr(), units.len(), output.as_mut_ptr(), output.len());
        output.truncate(written);
        String::from_utf8(output).unwrap()
    }

    fn matches(text: &str, query: &str) -> bool {
        let text_units: Vec<u16> = text.encode_utf16().collect();
        let query_units: Vec<u16> = query.encode_utf16().collect();
        gc_pinyin_matches(
            text_units.as_ptr(),
            text_units.len(),
            query_units.as_ptr(),
            query_units.len(),
        ) == 1
    }

    #[test]
    fn generated_table_matches_known_collation_results() {
        for (character, initial) in [
            ('微', b'w'),
            ('信', b'x'),
            ('支', b'z'),
            ('付', b'f'),
            ('宝', b'b'),
            ('你', b'n'),
            ('好', b'h'),
            ('世', b's'),
            ('界', b'j'),
            ('一', b'y'),
            ('丁', b'd'),
        ] {
            assert_eq!(gc_pinyin_initial(character as u16), initial);
        }
        assert_eq!(gc_pinyin_initial('a' as u16), 0);
        assert_eq!(gc_pinyin_initial(0x9fff), b'z');
    }

    #[test]
    fn builds_lowercase_initials() {
        assert_eq!(initials("微信"), "wx");
        assert_eq!(initials("A b-C…1 2#3"), "abc123");
        assert_eq!(initials("支付宝"), "zfb");
    }

    #[test]
    fn matches_common_words() {
        assert!(matches("微信", "wx"));
        assert!(matches("支付宝", "zfb"));
        assert!(matches("你好世界", "nhsj"));
        assert!(matches("会议纪要 2026", "hyjy"));
        assert!(matches("发送到微信 group", "wx"));
        assert!(!matches("微信", "ab"));
        assert!(!matches("支付宝", "wx"));
        assert!(!matches("微信", "  "));
    }

    #[test]
    fn ignores_non_cjk_characters() {
        assert!(initial_for_code_unit(b'a' as u16).is_none());
        assert!(initial_for_code_unit(b'1' as u16).is_none());
        assert!(initial_for_code_unit(b'!' as u16).is_none());
    }

    #[test]
    fn stops_at_max_scan_chars() {
        let text = "微".repeat(MAX_SCAN_CHARS + 1);
        assert_eq!(initials(&text).len(), MAX_SCAN_CHARS);
    }

    #[test]
    fn unbounded_conversion_covers_whole_text() {
        let text = "微".repeat(MAX_SCAN_CHARS + 1);
        let units: Vec<u16> = text.encode_utf16().collect();
        let length = gc_pinyin_initials_len_unbounded(units.as_ptr(), units.len());
        assert_eq!(length, MAX_SCAN_CHARS + 1);

        let mut output = vec![0; length];
        let written = gc_pinyin_initials_unbounded(
            units.as_ptr(),
            units.len(),
            output.as_mut_ptr(),
            output.len(),
        );
        assert_eq!(written, length);
    }
}








