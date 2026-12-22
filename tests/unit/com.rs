use super::*;
use windows::Win32::{Graphics::Gdi::DeleteObject, UI::Shell::SHCreateMemStream};

#[test]
fn factory_handles_stream_reinitialization_and_bitmap_lifetime() {
    unsafe {
        assert_eq!(DllCanUnloadNow(), S_OK);
        let mut raw = ptr::null_mut();
        assert_eq!(
            DllGetClassObject(&GUID::zeroed(), &IClassFactory::IID, &mut raw),
            CLASS_E_CLASSNOTAVAILABLE
        );
        assert!(raw.is_null());
        DllGetClassObject(&ID, &IClassFactory::IID, &mut raw)
            .ok()
            .unwrap();
        let factory = IClassFactory::from_raw(raw);
        assert_eq!(DllCanUnloadNow(), S_FALSE);
        let instance: IThumbnailProvider = factory.CreateInstance(None).unwrap();
        drop(factory);
        assert_eq!(DllCanUnloadNow(), S_FALSE);
        let mut bitmap = HBITMAP::default();
        let mut alpha = WTSAT_UNKNOWN;
        assert!(instance.GetThumbnail(96, &mut bitmap, &mut alpha).is_err());
        assert!(bitmap.is_invalid());
        let stream = SHCreateMemStream(Some(&crate::support::sample())).unwrap();
        let init: IInitializeWithStream = instance.cast().unwrap();
        init.Initialize(&stream, 0).unwrap();
        assert_eq!(
            init.Initialize(&stream, 0).unwrap_err().code(),
            ERROR_ALREADY_INITIALIZED.to_hresult()
        );
        drop(init);
        drop(stream);
        for size in [32, 96, 256] {
            instance
                .GetThumbnail(size, &mut bitmap, &mut alpha)
                .unwrap();
            assert!(!bitmap.is_invalid());
            assert_eq!(alpha, WTSAT_ARGB);
            assert!(DeleteObject(bitmap.into()).as_bool());
        }
        drop(instance);
        assert_eq!(DllCanUnloadNow(), S_OK);
    }
}
