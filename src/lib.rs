//! Offline JCD thumbnails. All rendering is in memory.
mod color;
mod ghost;
mod jcd;
mod math;
mod raster;
mod scene;
mod spline;
pub const MAX_BYTES: usize = 64 * 1024 * 1024;
pub const MAX_SIDE: usize = 1024;

#[derive(Debug, Clone, Copy, PartialEq)]
pub(crate) enum PreviewError {
    Unsupported,
    Invalid,
    Empty,
    Limit,
}

pub(crate) fn render(bytes: &[u8], side: usize) -> Result<Vec<u8>, PreviewError> {
    if !(1..=MAX_SIDE).contains(&side) || bytes.len() > MAX_BYTES {
        return Err(PreviewError::Limit);
    }
    if !bytes.starts_with(b"SILKIDEASIGN0100") {
        return Err(PreviewError::Unsupported);
    }
    let parts = jcd::read(bytes).ok_or(PreviewError::Invalid)?;
    scene::draw(&parts, side)
}

/// Top-down, square, premultiplied BGRA. None means no usable thumbnail.
pub fn thumbnail(bytes: &[u8], side: usize) -> Option<Vec<u8>> {
    render(bytes, side).ok()
}

#[cfg(windows)]
mod shell;

#[cfg(all(windows, test))]
#[path = "../tests/support/mod.rs"]
mod support;
