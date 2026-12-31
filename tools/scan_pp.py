import pefile, os
for p in [r"C:\Program Files\Honor\PCManager\plugins\PowerPolicyPlugin.dll", r"C:\Program Files\Honor\PCManager\plugins\APLBrightnessPlugin.dll"]:
    pe = pefile.PE(p, fast_load=True)
    pe.parse_data_directories(directories=[pefile.DIRECTORY_ENTRY['IMAGE_DIRECTORY_ENTRY_EXPORT']])
    names = [e.name.decode() for e in pe.DIRECTORY_ENTRY_EXPORT.symbols if e.name]
    print("==", p, len(names))
    for n in names:
        if any(k in n.lower() for k in ['fan','ctl','temp','sensor']):
            print("  ", n)
    # also imports
    pe2 = pefile.PE(p)
    for entry in pe2.DIRECTORY_ENTRY_IMPORT:
        dll = entry.dll.decode()
        if any(k in dll.lower() for k in ['fan','sdk','hn','honor','wmi','bios','performance']):
            print("  IMP", dll)
