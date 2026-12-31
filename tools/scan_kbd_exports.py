import pefile, glob
files = glob.glob(r"C:\Program Files\Honor\**\*.dll", recursive=True)[:1000]
for p in files:
    try:
        pe = pefile.PE(p, fast_load=True)
        pe.parse_data_directories(directories=[pefile.DIRECTORY_ENTRY['IMAGE_DIRECTORY_ENTRY_EXPORT']])
        if not hasattr(pe, 'DIRECTORY_ENTRY_EXPORT'): continue
        for e in pe.DIRECTORY_ENTRY_EXPORT.symbols:
            n = (e.name or b'').decode(errors='ignore')
            if 'Keyboard' in n or 'Backlight' in n or 'KeyboardLight' in n:
                print(p, n, hex(e.address))
    except Exception as ex:
        pass
