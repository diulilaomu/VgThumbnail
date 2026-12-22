//! Offline JCD thumbnails. All rendering is in memory.
mod color;
mod jcd;
mod math;
mod raster;
mod scene;
mod spline;
pub const MAX_BYTES: usize = 64 * 1024 * 1024;
pub const MAX_SIDE: usize = 1024;

/// Top-down, square, premultiplied BGRA. None means no usable thumbnail.
pub fn thumbnail(bytes: &[u8], side: usize) -> Option<Vec<u8>> {
    if !(1..=MAX_SIDE).contains(&side) {
        return None;
    }
    let parts = jcd::read(bytes)?;
    scene::draw(&parts, side)
}

#[cfg(windows)]
mod shell;

#[cfg(all(windows, test))]
#[path = "../tests/support/mod.rs"]
mod support;
