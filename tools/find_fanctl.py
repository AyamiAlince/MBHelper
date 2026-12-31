import pefile, glob, os
roots = [r"C:\Program Files\Honor", r"C:\Program Files\HONOR", r"C:\Windows\System32\DriverStore\FileRepository"]
found = []
for root in roots:
    if not os.path.isdir(root): continue
    for dp, dn, fn in os.walk(root):
        for f in fn:
            if f.lower().endswith('.dll'):
                p = os.path.join(dp, f)
                try:
                    pe = pefile.PE(p, fast_load=True)
                    pe.parse_data_directories(directories=[pefile.DIRECTORY_ENTRY['IMAGE_DIRECTORY_ENTRY_EXPORT']])
                    if hasattr(pe, 'DIRECTORY_ENTRY_EXPORT'):
                        for e in pe.DIRECTORY_ENTRY_EXPORT.symbols:
                            if e.name and b'ctlFan' in e.name:
                                found.append((p, e.name.decode()))
                except Exception:
                    pass
for p, n in found[:40]:
    print(p, n)
print("total", len(found))
