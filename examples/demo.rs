//! Build a default preview and several small, synthetic Shell test cases.
#[path = "../tests/support/mod.rs"]
mod support;
use std::fs;
use support::*;

fn main() -> std::io::Result<()> {
    let sample = sample();
    let pixels = vg_thumbnail::thumbnail(&sample, 512).expect("render example");
    fs::write("target/demo.bgra", pixels)?;
    fs::create_dir_all("target/fixtures")?;
    fs::write("target/fixtures/sapphire.jcd", sample)?;

    let mut bands = MAGIC.to_vec();
    for (i, z) in [-2.4, 0., 2.4].into_iter().enumerate() {
        let start = bands.len();
        torus(&mut bands, true, 8., 1.2, z);
        let name = start + 1 + 4 + 140;
        bands[name..name + 4].copy_from_slice([b"Rose", b"Plat", b"Gold"][i]);
    }
    bands.push(b'#');
    fs::write("target/fixtures/bands.jcd", bands)?;

    let mut stones = MAGIC.to_vec();
    for (name, angle) in [("Ruby", -0.63), ("Diamond", 0.), ("Jade", 0.63)] {
        gem(&mut stones, name, 4.6, angle, 8.2);
    }
    stones.push(b'#');
    fs::write("target/fixtures/stones.jcd", stones)?;

    let mut wire = MAGIC.to_vec();
    for r in [0.85f32, 1.] {
        base(&mut wire, 2, 0, "");
        u(&mut wire, 12);
        for i in 0..12 {
            let a = i as f32 * std::f32::consts::TAU / 12.;
            let radius = if i % 2 == 0 { r } else { r * 0.25 };
            point(&mut wire, [radius * a.cos(), 0., radius * a.sin()])
        }
        for v in [0, 0, 1, 8] {
            u(&mut wire, v)
        }
        wire.extend([0, 0])
    }
    wire.push(b'#');
    fs::write("target/fixtures/curve.jcd", wire)
}
