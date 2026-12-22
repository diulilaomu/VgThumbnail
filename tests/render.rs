mod support;
use support::*;
use vg_thumbnail::{MAX_SIDE, thumbnail};

fn curve(state: u32) -> Vec<u8> {
    let mut b = MAGIC.to_vec();
    base(&mut b, 2, state, "Curve");
    u(&mut b, 4);
    for p in [[-1., -1., 0.], [1., -1., 0.], [1., 1., 0.], [-1., 1., 0.]] {
        point(&mut b, p)
    }
    for v in [0, 0, 1, 0] {
        u(&mut b, v)
    }
    b.extend([0, 0, b'#']);
    b
}
fn transform(data: &mut Vec<u8>, size: f32) {
    xyz(
        data,
        &[
            size, 0., 0., 0., 0., size, 0., 0., 0., 0., size, 0., 0., 0., 0., 1.,
        ],
    )
}
fn group(data: &mut Vec<u8>, mode: u16) {
    base(data, 32, 0, "");
    transform(data, 1.);
    data.extend(mode.to_le_bytes())
}

#[test]
fn ring_is_antialiased_and_has_a_transparent_centre() {
    let bytes = sample();
    for size in [32, 96, 256] {
        let pixels = thumbnail(&bytes, size).unwrap();
        assert_eq!(pixels.len(), size * size * 4);
        assert_eq!(pixels[(size / 2 * size + size / 2) * 4 + 3], 0);
        let mut partial = 0;
        let mut visible = 0;
        for p in pixels.chunks_exact(4) {
            assert!(p[..3].iter().all(|c| *c <= p[3]));
            if p[3] != 0 {
                visible += 1;
                if p[3] != 255 {
                    partial += 1
                }
            }
        }
        assert!(partial > size);
        assert!((size * size / 10..size * size / 2).contains(&visible));
    }
}
#[test]
fn curves_render_without_solid_geometry() {
    let image = thumbnail(&curve(0), 96).unwrap();
    let filled = image.chunks_exact(4).filter(|p| p[3] > 0).count();
    assert!((100..1200).contains(&filled));
    assert_eq!(image, thumbnail(&curve(1), 96).unwrap());
    assert!(thumbnail(&curve(4), 96).is_none());
}
#[test]
fn empty_unknown_hidden_and_invalid_sizes_fail() {
    assert!(thumbnail(b"SILKIDEASIGN0100#", 256).is_none());
    assert!(thumbnail(&[7; 50], 96).is_none());
    let mut b = curve(0);
    assert!(thumbnail(&b, 0).is_none());
    assert!(thumbnail(&b, MAX_SIDE + 1).is_none());
    b[17] = 84;
    assert!(thumbnail(&b, 32).is_none());
}
#[test]
fn truncated_and_trailing_bytes_are_rejected() {
    let b = curve(0);
    for n in 0..b.len() {
        assert!(thumbnail(&b[..n], 64).is_none())
    }
    let mut b = sample();
    b.push(0);
    assert!(thumbnail(&b, 32).is_none());
}
#[test]
fn oversized_arrays_invalid_indices_and_nan_fail() {
    let mut b = MAGIC.to_vec();
    base(&mut b, 4, 0, "Silver");
    let count = b.len();
    u(&mut b, 3);
    for p in [[0., 0., 0.], [2., 0., 0.], [1., 0., 1.]] {
        point(&mut b, p)
    }
    for v in [1, 3, 0, 1, 2] {
        u(&mut b, v)
    }
    b.push(b'#');
    assert!(thumbnail(&b, 32).is_some());
    let index = b.len() - 5;
    for (slot, val) in [
        (index, 3u32),
        (count, u32::MAX),
        (count + 4, f32::NAN.to_bits()),
    ] {
        let mut invalid = b.clone();
        invalid[slot..slot + 4].copy_from_slice(&val.to_le_bytes());
        assert!(thumbnail(&invalid, 32).is_none());
    }
}
#[test]
fn cut_group_does_not_promote_its_subtractors() {
    for (state, r, expected) in [
        (0, 0.5, true),
        (0, 2., false),
        (2, 0.5, false),
        ((-99i16) as u16 as u32, 0.25, true),
    ] {
        let mut b = MAGIC.to_vec();
        group(&mut b, 4);
        for (s, size) in [(state, 1.), (0, r)] {
            base(&mut b, 99, s, "Diamond");
            transform(&mut b, size);
            u(&mut b, 0)
        }
        b.extend(b"%#");
        assert_eq!(thumbnail(&b, 64).is_some(), expected);
    }
}
#[test]
fn bounded_group_depth() {
    let mut b = MAGIC.to_vec();
    for _ in 0..64 {
        group(&mut b, 2)
    }
    b.extend_from_slice(&sample()[16..sample().len() - 1]);
    b.extend([b'%'; 64]);
    b.push(b'#');
    assert!(thumbnail(&b, 64).is_none());
}
#[test]
fn block_has_two_flat_ends_and_sides() {
    let mut b = MAGIC.to_vec();
    base(&mut b, 5, 0, "Gold");
    transform(&mut b, 1.);
    for v in [1, 0, 1, 2, 0, 0, 1f32.to_bits(), 0, 4, 0] {
        u(&mut b, v)
    }
    xyz(
        &mut b,
        &[-1., -1., 0., 1., -1., 0., 1., 1., 0., -1., 1., 0.],
    );
    b.push(b'#');
    let img = thumbnail(&b, 96).unwrap();
    assert!(img.chunks_exact(4).filter(|p| p[3] != 0).count() > 3000);
}
