import sys, math, collections
import os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from sfs import parse, get

# usage: python audit_save.py [path to persistent.sfs]
path = sys.argv[1] if len(sys.argv) > 1 else r"E:\Games\Kerbal Space Program\saves\Наука 2\persistent.sfs"
r = parse(path)
g = r["kids"][0]

fs = [k for k in g["kids"] if k["name"] == "FLIGHTSTATE"][0]
vs = [k for k in fs["kids"] if k["name"] == "VESSEL"]
print("UT", get(fs, "UT"), "vessels", len(vs))

def f(x, d=0.0):
    try: return float(x)
    except Exception: return d

totals = collections.Counter()
rows = []
anomalies = []
subjects_used = collections.Counter()

for v in vs:
    name = get(v, "name", "?")
    parts = [k for k in v["kids"] if k["name"] == "PART"]
    exps, running, resetreq, pending = 0, 0, 0, 0.0
    files, fsize, fsend, samples, ssize = 0, 0.0, 0, 0, 0.0
    labs, labs_run = 0, 0
    drives = 0
    for p in parts:
        for m in p["kids"]:
            if m["name"] != "MODULE":
                continue
            mn = get(m, "name")
            if mn == "RealisticExperiment":
                exps += 1
                if get(m, "running") == "True": running += 1
                if get(m, "resetRequired") == "True": resetreq += 1
                pd = f(get(m, "pendingData", 0))
                pending += pd
                if pd < 0 or math.isnan(pd): anomalies.append((name, get(p, "name"), "pendingData", pd))
                sid = get(m, "subjectID", "")
                if sid: subjects_used[sid] += 1
            elif mn == "RealisticDrive":
                drives += 1
                for n in m["kids"]:
                    if n["name"] == "FILE":
                        files += 1
                        sz = f(get(n, "size")); sc = f(get(n, "science"))
                        fsize += sz
                        if get(n, "send") == "True": fsend += 1
                        if sz < 0 or sc < 0 or math.isnan(sz) or math.isnan(sc):
                            anomalies.append((name, get(p, "name"), "FILE", get(n, "title"), sz, sc))
                    elif n["name"] == "SAMPLE":
                        samples += 1
                        ssize += f(get(n, "size"))
            elif mn == "RealisticLab":
                labs += 1
                if get(m, "running") == "True": labs_run += 1
    if exps or drives or labs:
        rows.append((name, get(v, "type"), get(v, "sit"), exps, running, resetreq, drives, files, fsize, fsend, samples, ssize, labs, labs_run, pending))

print("\nvessels with RealisticScience modules:", len(rows))
print("%-34s %-9s %-9s exp run rst drv  files   MB      send smp  labs(run) pending" % ("name", "type", "sit"))
for r_ in rows:
    n, t, s, e, ru, rs, d, fl, fsz, fse, sm, ssz, lb, lbr, pe = r_
    print("%-34s %-9s %-9s %3d %3d %3d %3d %5d %9.1f %4d %4d %3d(%d) %8.2f" % (n[:34], (t or "")[:9], (s or "")[:9], e, ru, rs, d, fl, fsz, fse, sm, lb, lbr, pe))

print("\nanomalies:", anomalies[:20], len(anomalies))

# R&D subjects created by the mod
rd = [k for k in g["kids"] if k["name"] == "SCENARIO" and get(k, "name") == "ResearchAndDevelopment"][0]
sci = [c for c in rd["kids"] if c["name"] == "Science"]
print("\nR&D subjects:", len(sci))
ls = [c for c in sci if get(c, "id", "").startswith(("ls_",))]
print("subjects from ls_ experiments:", len(ls))
for c in ls[:25]:
    print("  %-60s sci=%-8s cap=%s" % (get(c, "id")[:60], get(c, "sci"), get(c, "cap")))
over = [c for c in sci if f(get(c, "sci")) > f(get(c, "cap")) + 1e-3]
print("subjects with science above cap:", len(over), [ (get(c,'id'), get(c,'sci'), get(c,'cap')) for c in over[:5]])
print("\nsubject ids referenced by experiments:", dict(subjects_used.most_common(12)))
