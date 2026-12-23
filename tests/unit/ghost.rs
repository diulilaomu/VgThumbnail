use crate::{
    jcd::{self, Part, Shape},
    support::{MAGIC, base, point, torus, u, xyz},
    thumbnail,
};

fn word(layer: i16, state: u16) -> u32 {
    (u32::from(layer as u16) << 16) | u32::from(state)
}

fn sheet(b: &mut Vec<u8>, layer: i16, shift: f32, tag: u32) {
    let start = b.len();
    base(b, 3, word(layer, 0), "");
    // marker, type, packed state, first matrix, flags, then second matrix.
    let tx = start + 1 + 4 + 4 + 64 + 4 + 12 * 4;
    b[tx..tx + 4].copy_from_slice(&shift.to_le_bytes());
    u(b, 4);
    for v in [[0., 0., 0.], [0., 1., 0.], [1., 0., 0.], [1., 1., 0.]] {
        xyz(b, &v);
        u(b, tag);
    }
    for n in [2, 2, 0, 0, 0, 1, 1, 0, 0, 0, 1, 1, 0] {
        u(b, n);
    }
    b.extend([0, 0]);
    u(b, u32::MAX);
}

fn group(b: &mut Vec<u8>, layer: i16, mode: u8) {
    base(b, 32, word(layer, 0), "");
    b.extend([0; 64]);
    b.extend([mode, 0]);
}

fn gem(b: &mut Vec<u8>, state: u32) {
    base(b, 99, state, "");
    for n in 0..16 {
        u(b, if n % 5 == 0 { 1f32.to_bits() } else { 0 })
    }
    u(b, 0);
}

fn count(parts: &[Part<'_>]) -> usize {
    parts
        .iter()
        .map(|p| match &p.shape {
            Shape::Empty => 0,
            Shape::Group(_, items) => count(items),
            _ => 1,
        })
        .sum()
}
fn remaining(mut b: Vec<u8>) -> usize {
    b.push(b'#');
    count(&jcd::read(&b).unwrap())
}

#[test]
fn coincident_sheets_use_xyz_only_with_world_center_and_layer_protection() {
    for (n, offset, layer, remaining_count) in [
        (7, 0., 19, 7),
        (8, 0., 19, 0),
        (8, 0.0009, 19, 0),
        (8, 0.002, 19, 8),
        (9, 3., 19, 9),
        (8, 0., 20, 8),
        (8, f32::NAN, 19, 8),
    ] {
        let mut b = MAGIC.to_vec();
        for i in 0..n - 1 {
            sheet(&mut b, 19, 0., i);
        }
        sheet(&mut b, layer, offset, 100);
        assert_eq!(remaining(b), remaining_count);
    }
    let mut ring = MAGIC.to_vec();
    for i in 0..12 {
        sheet(
            &mut ring,
            0,
            (i as f32 * std::f32::consts::TAU / 12.).cos(),
            0,
        );
    }
    assert_eq!(remaining(ring), 12);
}

#[test]
fn volume_and_detached_layers_have_distinct_precedence() {
    for layer in [0, -1] {
        let mut b = MAGIC.to_vec();
        for _ in 0..8 {
            let start = b.len();
            torus(&mut b, true, 2., 0.65, 0.);
            b[start + 5..start + 9].copy_from_slice(&word(layer, 0).to_le_bytes());
        }
        assert_eq!(remaining(b), if layer == 0 { 8 } else { 0 });
    }
}

#[test]
fn detached_ancestors_clipboard_and_cut_base() {
    let mut b = MAGIC.to_vec();
    group(&mut b, -1, 2);
    gem(&mut b, 0);
    b.push(b'%');
    gem(&mut b, word(-1, 0));
    assert_eq!(remaining(b), 0);

    let mut c = MAGIC.to_vec();
    group(&mut c, 0, 2);
    group(&mut c, -2, 2);
    sheet(&mut c, 12, 0., 0);
    c.extend(b"%%");
    assert_eq!(remaining(c), 0);

    let mut d = MAGIC.to_vec();
    group(&mut d, -1, 2);
    gem(&mut d, 4);
    gem(&mut d, 0);
    d.push(b'%');
    assert_eq!(remaining(d), 1);

    let mut e = MAGIC.to_vec();
    group(&mut e, 0, 4);
    gem(&mut e, (-99i32) as u32);
    e.push(b'%');
    assert_eq!(remaining(e), 1);
}

#[test]
fn empty_surface_and_detached_curves_do_not_change_framing_or_source() {
    let mut b = MAGIC.to_vec();
    base(&mut b, 3, 0, "");
    u(&mut b, 0);
    for v in [4u32; 13] {
        u(&mut b, v)
    }
    b.extend([0, 0]);
    u(&mut b, u32::MAX);
    base(&mut b, 2, word(-3, 0), "");
    u(&mut b, 2);
    point(&mut b, [1e6, 0., 0.]);
    point(&mut b, [0., 1e6, 0.]);
    b.extend([0; 18]);
    assert_eq!(remaining(b.clone()), 0);
    let clean = crate::support::sample();
    b.extend_from_slice(&clean[16..]);
    let original = b.clone();
    let pixels = thumbnail(&b, 96).unwrap();
    assert_eq!(pixels, thumbnail(&clean, 96).unwrap());
    assert_eq!(original, b);
}
