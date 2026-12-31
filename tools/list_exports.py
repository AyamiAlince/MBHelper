import pefile
p=r"C:\Program Files\Honor\HunterCamp\HNSDK.dll"
pe=pefile.PE(p,fast_load=True)
pe.parse_data_directories(directories=[pefile.DIRECTORY_ENTRY['IMAGE_DIRECTORY_ENTRY_EXPORT']])
for e in pe.DIRECTORY_ENTRY_EXPORT.symbols:
    n=e.name.decode(errors='ignore') if e.name else ''
    if 'Fan' in n or 'Bright' in n or 'Perf' in n:
        print(n)
