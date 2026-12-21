# Collects the texts to translate: L/L.T/Note.L/Local calls in the code and the texts of the PC forms (.resx).
# Usage: python -X utf8 extract.py texts.json
import re, os, glob, json, sys
import xml.etree.ElementTree as ET
B=os.path.dirname(os.path.dirname(os.path.abspath(__file__))).replace("\\","/")+"/"
lit = r'"((?:[^"\\\n]|\\.)*)"'
pat = re.compile(r'(?<![\w.])(?:L\.T|Note\.L|Dialogs\.L|L|Local)\(\s*' + lit + r'\s*,\s*' + lit)
files = [f for f in glob.glob(B+"**/*.cs", recursive=True) if "/obj/" not in f.replace("\\","/") and "/bin/" not in f.replace("\\","/") and "/Test/" not in f.replace("\\","/")]
code = {}
for f in files:
    t = open(f, encoding="utf-8-sig").read()
    for m in pat.finditer(t):
        pl, en = m.group(1), m.group(2)
        code.setdefault(en, pl)
# Local(...) with de and fr
loc = re.compile(r'Local\(\s*' + lit + r'\s*,\s*' + lit + r'\s*,\s*' + lit + r'\s*,\s*' + lit)
known = {}
for f in files:
    t = open(f, encoding="utf-8-sig").read()
    for m in loc.finditer(t):
        known[m.group(2)] = {"de": m.group(3), "fr": m.group(4)}
res = {}
for neutral in glob.glob(B+"PocketTopo.*.resx"):
    if re.search(r'\.[a-z]{2}\.resx$', neutral): continue
    form = os.path.basename(neutral)[:-5]
    pl = B+form+".pl.resx"
    keys = set()
    if os.path.exists(pl):
        for d in ET.parse(pl).getroot().findall("data"):
            if d.get("type") is None: keys.add(d.get("name"))
    for d in ET.parse(neutral).getroot().findall("data"):
        n = d.get("name")
        if d.get("type") is not None or n not in keys: continue
        v = d.find("value").text or ""
        if v.strip()=="" or re.fullmatch(r'[\d\s.,:;\-+/%°]*', v): continue
        res[form+"|"+n] = v
json.dump({"code": code, "known": known, "res": res}, open(sys.argv[1], "w", encoding="utf-8"), ensure_ascii=False, indent=0)
print(len(code), len(known), len(res), len(set(res.values())), len(set(res.values()) | set(code)))
