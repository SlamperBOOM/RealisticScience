import re, sys, collections

# usage: python audit_cache.py [path to ModuleManager.ConfigCache]
PATH = sys.argv[1] if len(sys.argv) > 1 else r"E:\Games\Kerbal Space Program\GameData\ModuleManager.ConfigCache"

parts = {}            # name -> list of (module name, dict of values)
exp_defs = set()
cur = None            # current top-level capture: ('PART'|'EXPERIMENT_DEFINITION', depth0, data)
depth = 0
stack = []
pending = None

class Node:
    __slots__ = ("name", "vals", "kids")
    def __init__(self, name):
        self.name = name; self.vals = {}; self.kids = []

capture_root = None
node_stack = []

with open(PATH, encoding="utf-8", errors="replace") as f:
    for raw in f:
        s = raw.strip()
        if not s:
            continue
        if s == "{":
            depth += 1
            if pending is not None:
                if capture_root is None and depth == 2 and pending in ("PART", "EXPERIMENT_DEFINITION"):
                    capture_root = Node(pending)
                    node_stack = [capture_root]
                elif capture_root is not None:
                    n = Node(pending)
                    node_stack[-1].kids.append(n)
                    node_stack.append(n)
                pending = None
            continue
        if s == "}":
            if capture_root is not None:
                node_stack.pop()
                if not node_stack:
                    root = capture_root
                    capture_root = None
                    if root.name == "PART":
                        name = root.vals.get("name", "?")
                        parts[name] = (root.vals, [(k.vals.get("name", "?"), k) for k in root.kids if k.name == "MODULE"])
                    else:
                        exp_defs.add(root.vals.get("id", "?"))
            depth -= 1
            continue
        if "=" in s and not s.startswith("//"):
            k, v = s.split("=", 1)
            if capture_root is not None and node_stack:
                node_stack[-1].vals.setdefault(k.strip(), v.strip())
            continue
        pending = s

print("parts:", len(parts), " experiment definitions:", len(exp_defs))

def mods(p, name):
    return [m for n, m in parts[p][1] if n == name]

long_exp_ids = collections.Counter()
missing = collections.defaultdict(list)
dups = []
for pn in parts:
    ids = [m.vals.get("experimentID", "") for m in mods(pn, "RealisticExperiment")]
    for i in ids:
        long_exp_ids[i] += 1
        if i not in exp_defs:
            missing[i].append(pn)
    for i, c in collections.Counter(ids).items():
        if c > 1: dups.append((pn, i, c))

print("\nparts with RealisticDrive:", sum(1 for p in parts if mods(p, "RealisticDrive")))
print("parts with RealisticLab:", sum(1 for p in parts if mods(p, "RealisticLab")))
print("parts with RealisticConfigure:", sum(1 for p in parts if mods(p, "RealisticConfigure")))
print("parts with RealisticExperiment:", sum(1 for p in parts if mods(p, "RealisticExperiment")))

print("\nRealisticExperiment ids used (count of modules):")
for i, c in sorted(long_exp_ids.items()):
    print("  %-34s %4d %s" % (i, c, "" if i in exp_defs else "   <-- NO DEFINITION"))

print("\nids without definition ->", {i: v[:4] for i, v in missing.items()})
print("duplicate experiment ids on one part:", dups[:10], len(dups))

left = [(p, [m.vals.get("experimentID") for m in mods(p, "ModuleScienceExperiment")]) for p in parts if mods(p, "ModuleScienceExperiment")]
print("\nparts still with ModuleScienceExperiment:", len(left))
cnt = collections.Counter(i for _, ids in left for i in ids)
print("  by experiment id:", dict(cnt))
print("  sample:", left[:12])

labs_no_ll = [p for p in parts if mods(p, "ModuleScienceLab") and not mods(p, "RealisticLab")]
print("\nparts with ModuleScienceLab but no RealisticLab:", labs_no_ll)
ll_no_drive = [p for p in parts if mods(p, "RealisticLab") and not mods(p, "RealisticDrive")]
print("parts with RealisticLab but no RealisticDrive:", ll_no_drive)
cmd_no_drive = [p for p in parts if mods(p, "ModuleCommand") and not mods(p, "RealisticDrive")]
print("command parts without RealisticDrive:", len(cmd_no_drive), cmd_no_drive[:10])

# configure groups
grp = collections.defaultdict(list)
for pn in parts:
    for c in mods(pn, "RealisticConfigure"):
        gid = c.vals.get("configureId", "?")
        n = sum(1 for e in mods(pn, "RealisticExperiment") if e.vals.get("configureId") == gid)
        grp[gid].append((pn, n))
print("\nconfigure groups:")
for g, lst in grp.items():
    print("  %-24s parts=%d  e.g. %s" % (g, len(lst), lst[:3]))

# configure without candidates
bad = [(pn, c.vals.get("configureId")) for pn in parts for c in mods(pn, "RealisticConfigure")
       if not any(e.vals.get("configureId") == c.vals.get("configureId") for e in mods(pn, "RealisticExperiment"))]
print("RealisticConfigure without experiments:", bad[:10], len(bad))

# unconfigured RealisticExperiment whose configureId has no RealisticConfigure
orph = [(pn, e.vals.get("experimentID")) for pn in parts for e in mods(pn, "RealisticExperiment")
        if e.vals.get("configureId") and not any(c.vals.get("configureId") == e.vals.get("configureId") for c in mods(pn, "RealisticConfigure"))]
print("RealisticExperiment with configureId but no RealisticConfigure:", orph[:10], len(orph))

# module order of one lab part
for pn in ("sspx-lab-5-1", "Large_Crewed_Lab", "probeCoreOcto2_v2", "mk1pod_v2"):
    if pn in parts:
        print("\n", pn, [n for n, _ in parts[pn][1] if n.startswith(("Realistic","ModuleScience", "ModuleCommand"))])
