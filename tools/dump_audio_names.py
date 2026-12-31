import pefile, sys, re
sys.stdout.reconfigure(encoding="utf-8")
path = r"C:\Program Files\Honor\PCManager\plugins\SmartAudioPlugin.dll"
pe = pefile.PE(path); base = pe.OPTIONAL_HEADER.ImageBase
d = pe.get_memory_mapped_image()
# list all UTF-16 strings with rva, sorted
out=[]
for m in re.finditer(rb"(?:[ -~]\x00){3,}", d):
    s = m.group().decode("utf-16le","ignore")
    out.append((m.start(), s))
# print strings that look like reg value names / constants near "PlayOutEffect"
for i,(rva,s) in enumerate(out):
    if s in ("PlayOutEffect","HeadphoneSoundEffect","SpeakerSoundEffect","StereoSoundStyle","EarphoneStyle","DtsSoundStyle","DtsSoundEffectStatus","MicScene","CallNoiseStatus","Spatial","Stereo","SpatialAudio","StereoAudio"):
        print("==", hex(rva), repr(s))
        for j in range(max(0,i-6), min(len(out), i+8)):
            print("   ", hex(out[j][0]), repr(out[j][1]))
