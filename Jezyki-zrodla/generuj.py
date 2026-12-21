# Tworzy: src/PocketTopo/Jezyki/jezyk-xx.txt (slownik angielski -> jezyk) i pliki .resx okien PC.
import re, os, json, sys, html
B="D:/^CLAUDE/PocketTopo/src/"
L=os.path.dirname(os.path.abspath(__file__))
LANGS=["de","fr","es","pt","it","sk","cs","hu"]
NEW=["es","pt","it","sk","cs","hu"]
d=json.load(open(L+"/teksty.json",encoding="utf-8"))
en={}
for line in open(L+"/en.txt",encoding="utf-8"):
    i,t=line.rstrip("\n").split("\t",1); en[int(i)]=t
def unesc(s):
    return re.sub(r'\\(.)', lambda m: {"n":"\n","t":"\t","\\":"\\",'"':'"'}.get(m.group(1), "\\"+m.group(1)), s)
def ws(e, t):
    t=t.strip()
    lead=e[:len(e)-len(e.lstrip())]; trail=e[len(e.rstrip()):]
    return lead+t+trail if t else e
code_ids=set(range(1,len(d["code"])+1))
tr={}
for l in LANGS:
    m={}
    for line in open(L+"/"+l+".txt",encoding="utf-8"):
        line=line.rstrip("\n")
        if not line: continue
        i,t=line.split("\t",1); m[int(i)]=t
    missing=[i for i in en if i not in m]; extra=[i for i in m if i not in en]
    assert not missing and not extra, (l, missing[:5], extra[:5])
    tr[l]={i: ws(unesc(en[i]) if i in code_ids else en[i].replace("\\n","\n"), unesc(t)) for i,t in m.items()}
def key(i): return unesc(en[i]) if i in code_ids else en[i].replace("\\n","\n")
os.makedirs(B+"PocketTopo/Jezyki", exist_ok=True)
def esc(s): return s.replace("\\","\\\\").replace("\n","\\n").replace("\t","\\t")
for l in LANGS:
    with open(B+"PocketTopo/Jezyki/jezyk-"+l+".txt","w",encoding="utf-8",newline="\n") as f:
        f.write("# PocketTopo: angielski tekst<TAB>tlumaczenie (%s). Plik tworzony skryptem.\n"%l)
        for i in sorted(en):
            k=key(i); v=tr[l][i]
            if v!=k: f.write(esc(k)+"\t"+esc(v)+"\n")
# resx
byen={}
for i in en: byen.setdefault(key(i), i)
forms={}
for fk,v in d["res"].items():
    form,name=fk.split("|",1); forms.setdefault(form,[]).append((name,v))
HEAD=open(B+"PocketTopo.PortForm.pl.resx",encoding="utf-8-sig").read()
head=HEAD[:HEAD.index("<data ")] if "<data " in HEAD else HEAD[:HEAD.rindex("</root>")]
def data(n,v): return '  <data name="%s" xml:space="preserve">\n    <value>%s</value>\n  </data>\n'%(html.escape(n,quote=True),html.escape(v,quote=False))
made=0; added=0
for form,items in forms.items():
    for l in LANGS:
        path=B+form+"."+l+".resx"
        if l in NEW:
            body="".join(data(n, tr[l][byen[v]]) for n,v in sorted(items) if v in byen)
            # Rozmiary i polozenia z wersji polskiej (polskie teksty tez sa dlugie).
            pl=open(B+form+".pl.resx",encoding="utf-8-sig").read()
            body+="".join(m.group(0).strip()+"\n" for m in re.finditer(r'[ \t]*<data name="[^"]+" type="System\.Drawing\.(?:Size|Point)[^"]*"[^>]*>\s*<value>[^<]*</value>\s*</data>', pl))
            open(path,"w",encoding="utf-8",newline="\r\n").write(head+body+"</root>\n"); made+=1
        elif os.path.exists(path):
            t=open(path,encoding="utf-8-sig").read()
            have=set(re.findall(r'<data name="([^"]+)"',t))
            body="".join(data(n, tr[l][byen[v]]) for n,v in sorted(items) if v in byen and n not in have)
            if body:
                nl="\r\n" if "\r\n" in t else "\n"
                t=t[:t.rindex("</root>")]+body.replace("\n",nl)+"</root>"+nl
                open(path,"w",encoding="utf-8",newline="").write(t); added+=body.count("<data ")
print("resx nowe:",made,"dopisane:",added)
