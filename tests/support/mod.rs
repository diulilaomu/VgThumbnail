//! Synthetic fixtures only. No user files or external geometry libraries.
use std::f32::consts::TAU;
pub const MAGIC: &[u8] = b"SILKIDEASIGN0100";
pub fn u(data: &mut Vec<u8>, v: u32) {
    data.extend(v.to_le_bytes())
}
pub fn xyz(data: &mut Vec<u8>, values: &[f32]) {
    for &v in values {
        u(data, v.to_bits())
    }
}
pub fn base(out: &mut Vec<u8>, kind: u32, state: u32, name: &str) {
    out.push(b':');
    u(out, kind);
    u(out, state);
    for i in 0..2 {
        for k in 0..16 {
            u(out, if k % 5 == 0 { 1f32.to_bits() } else { 0 });
        }
        if i == 0 {
            u(out, 0)
        }
    }
    u(out, name.len() as u32);
    out.extend(name.as_bytes())
}
pub fn point(out: &mut Vec<u8>, p: [f32; 3]) {
    xyz(out, &p);
    u(out, 0)
}

pub fn torus(out: &mut Vec<u8>, horizontal: bool, r: f32, t: f32, z: f32) {
    base(out, 3, 0, "Gold");
    u(out, 24 * 10);
    for i in 0..24 {
        let (sy, cx) = (TAU * i as f32 / 24.).sin_cos();
        for j in 0..10 {
            let (sn, cs) = (TAU * j as f32 / 10.).sin_cos();
            let radial = r + t * cs;
            let x = cx * radial;
            let y = sy * radial;
            let d = sn * t;
            point(
                out,
                if horizontal {
                    [x, y, z + d]
                } else {
                    [x, d, z + y]
                },
            );
        }
    }
    for v in [24, 10, 0, 0, 1, 8, 8, 0, 0, 1, 8, 8, 1] {
        u(out, v)
    }
    out.extend([0, 0]);
    u(out, u32::MAX);
}
pub fn gem(out: &mut Vec<u8>, name: &str, size: f32, angle: f32, r: f32) {
    base(out, 99, 0, name);
    let size = size * 0.5;
    let (s, c) = angle.sin_cos();
    xyz(
        out,
        &[
            size * c,
            0.,
            -size * s,
            0.,
            0.,
            size,
            0.,
            0.,
            size * s,
            0.,
            size * c,
            0.,
            r * s,
            0.,
            r * c,
            1.,
        ],
    );
    u(out, 0);
}

pub fn sample() -> Vec<u8> {
    let mut out = MAGIC.to_vec();
    torus(&mut out, false, 8., 1.22, 0.);
    torus(&mut out, true, 3.52, 0.47, 8.85);
    torus(&mut out, true, 2.65, 0.49, 8.05);
    gem(&mut out, "Sapphire", 6.84, 0., 9.12);
    for i in 0..5 {
        let a = 0.52 + i as f32 * 0.174;
        for angle in [-a, a] {
            gem(&mut out, "Diamond", 1.25, angle, 9.04);
        }
    }
    out.push(b'#');
    out
}
